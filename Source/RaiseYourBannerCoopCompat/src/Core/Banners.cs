using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

namespace RaiseYourBannerCoopCompat
{
    /// <summary>
    /// Stands in for Raise your Banner's battle code in a co-op battle. The PC that runs a soldier gives him his banner while he is being
    /// built. Coop reads his weapons right after that and sends them to the others, also to those who join later. So the copies come with
    /// the banner, and nothing may be added to them here.
    /// With the mod's "Spawn Banner Bearers" the same PC adds a bearer instead, once the battle runs. He too gets the banner while he is being built.
    /// </summary>
    internal sealed class Banners : MissionLogic
    {
        private const EquipmentIndex BannerSlot = EquipmentIndex.ExtraWeaponSlot;
        private const string ExtraId = "ryb_banner_bearer";
        private static readonly string[] Kinds = { "Infantry", "Archer", "Cavalry", "HorseArcher", "etc" };

        private readonly Dictionary<string, ItemObject> _items = new Dictionary<string, ItemObject>();
        private readonly HashSet<Agent> _bearers = new HashSet<Agent>();
        private readonly List<Agent> _raise = new List<Agent>();
        private readonly List<KeyValuePair<Agent, Banner>> _waiting = new List<KeyValuePair<Agent, Banner>>();
        private Action<Agent, MissionWeapon> _arm;
        private Settings _settings;
        private bool _siege, _looked, _start, _running;
        private CharacterObject _extra;
        private Agent _for;
        private Banner _forBanner;
        private int _large, _small, _spears, _added, _noRoom;

        internal Banners(MissionBehavior core) { if (core != null) Use(core); }

        private void Use(MissionBehavior core)
        {
            _looked = true;
            try
            {
                _arm = Mod.Armourer(core);
                _settings = Mod.Read();
                Log.Line("co-op battle, settings of this PC: " + _settings);
                if (_settings.Extra) _extra = Extra();
            }
            catch (Exception e)
            {
                _settings = null;
                Log.Line("ERROR: no banners in this co-op battle, the mod's settings can't be read: " + e.GetBaseException().Message);
            }
        }

        public override void AfterStart()
        {
            base.AfterStart();
            _siege = Mission.MissionLogics.OfType<SiegeDeploymentMissionController>().Any();
        }

        // The game goes through this list backwards here, so something after this entry can be taken out safely.
        public override void OnPreMissionTick(float dt)
        {
            base.OnPreMissionTick(dt);
            if (_looked) return;
            _looked = true;
            try
            {
                MissionBehavior core = Battle.TakeOut(Mission);
                if (core == null) return;
                Log.Once("order", "this module stands above Raise your Banner in the list. Move it below. It works for now.");
                Use(core);
            }
            catch (Exception e) { Trouble(e); }
        }

        /// <summary>The mod's own troop for extra bearers, or null. Then soldiers carry the banners themselves.</summary>
        private static CharacterObject Extra()
        {
            CharacterObject who = CharacterObject.Find(ExtraId);
            if (who == null) Log.Once("extra", "the game doesn't know the troop " + ExtraId + ". Soldiers carry the banners themselves, nobody is added.");
            else if (!Coop.Knows(who))
            {
                Log.Once("extra", "Coop doesn't know the troop " + ExtraId + ". Soldiers carry the banners themselves, nobody is added. Is Raise your Banner on for the server too?");
                who = null;
            }
            return who;
        }

        public override void OnAgentBuild(Agent man, Banner banner)
        {
            base.OnAgentBuild(man, banner);
            try
            {
                if (_settings == null || man == null || !man.IsHuman || !Coop.InBattle) return;
                if (_for != null && !Coop.BuildsCopy) ArmExtra(man);
                else if (!IsExtra(man)) Give(man, banner, !Coop.BuildsCopy);
            }
            catch (Exception e) { Trouble(e); }
        }

        private static bool IsExtra(Agent man) { return man.Character != null && man.Character.StringId == ExtraId; }

        private void Give(Agent man, Banner banner, bool mine)
        {
            BasicCharacterObject troop = man.Character;
            if (troop == null || troop.IsHero || man.IsMainAgent || man.Team == null || man.Origin == null) return;
            bool soldier = troop.IsSoldier;
            if (!soldier && man.Team != Mission.PlayerTeam) return;
            // The mod leaves out parties without a lord, such as bandits.
            IBattleCombatant party = man.Origin.BattleCombatant;
            if (party == null || party.General == null || !party.General.IsHero) return;
            if (!man.Equipment[BannerSlot].IsEmpty) return;

            int seed = man.Origin.UniqueSeed;
            string name = troop.StringId ?? "";
            Carries what = Rules.Decide(_settings, _siege, man.Team.IsAttacker, troop.DefaultFormationGroup, troop.Level, seed, name);
            if ((what & Carries.Large) != 0)
            {
                // Like the mod: no extra men when the battle comes near the number that the engine can take.
                if (_extra == null || !Coop.CanJoin(man.Origin) || !Room())
                {
                    if (mine) GiveLarge(man, man, banner, false);
                    return;
                }
                if (mine) _waiting.Add(new KeyValuePair<Agent, Banner>(man, banner));
            }
            if ((what & Carries.Small) != 0) GiveSmall(man, banner, seed, name, mine, soldier);
        }

        private bool Room() { return Mission.AllAgents.Count < DefaultBattleMissionAgentSpawnLogic.MaxNumberOfAgentsForMission * (_running ? 0.7f : 0.85f); }

        /// <summary>
        /// Adds a bearer next to a soldier of this PC. Coop takes him for one of this PC's soldiers and sends him to the others.
        /// Not while another soldier is being built: Coop doesn't look if that one is a copy.
        /// </summary>
        private void Add(Agent man, Banner banner)
        {
            if (!man.IsActive() || man.Controller == AgentControllerType.None || man.Team == null) return;
            if (Large(man, true) == null) return;
            if (!Room()) { _noRoom++; return; }
            IAgentOriginBase origin = Coop.Join(man.Origin, _extra);
            Vec3 at = man.Position;
            Vec2 facing = man.GetMovementDirection();
            AgentBuildData like = new AgentBuildData(origin).BodyProperties(man.BodyPropertiesValue).IsFemale(man.IsFemale).Equipment(man.SpawnEquipment)
                .Banner(banner).ClothingColor1(man.ClothingColor1).ClothingColor2(man.ClothingColor2).Team(man.Team).Formation(man.Formation)
                .InitialPosition(at).InitialDirection(facing).NoHorses(_siege);
            Agent bearer;
            _for = man;
            _forBanner = banner;
            try { using (Coop.OnlyForThisBattle()) bearer = Mission.SpawnAgent(like); }
            finally { _for = null; _forBanner = null; }
            if (bearer == null) return;
            _added++;
            KeepPeace(bearer);
            bearer.SetWatchState(Agent.WatchState.Alarmed);
            // To the front, as the mod does at the start.
            if (!_running && man.Formation != null && bearer.Formation == man.Formation) man.Formation.SwitchUnitLocations(man, bearer);
        }

        private void ArmExtra(Agent bearer)
        {
            Agent man = _for;
            Banner banner = _forBanner;
            _for = null;
            GiveLarge(bearer, man, banner, true);
        }

        /// <summary>The mod's "Spawned Banner Bearers Do Not Attack". Only the PC that runs him decides what he does.</summary>
        private void KeepPeace(Agent bearer)
        {
            if (!_settings.Peaceful || bearer.Controller != AgentControllerType.AI || bearer.GetComponent<Peace>() != null) return;
            bearer.AddComponent(new Peace(bearer));
            bearer.SetHasOnAiInputSetCallback(true);
        }

        private sealed class Peace : AgentComponent
        {
            internal Peace(Agent bearer) : base(bearer) { }

            public override void OnAIInputSet(ref Agent.EventControlFlag events, ref Agent.MovementControlFlag movement, ref Vec2 input)
            {
                movement &= ~Agent.MovementControlFlag.AttackMask;
            }
        }

        // When a player leaves, another PC takes over what his PC ran.
        protected override void OnAgentControllerChanged(Agent man, AgentControllerType before)
        {
            base.OnAgentControllerChanged(man, before);
            try { if (_for == null && _settings != null && man != null && man.IsHuman && man.Controller == AgentControllerType.AI && IsExtra(man)) KeepPeace(man); }
            catch (Exception e) { Trouble(e); }
        }

        /// <summary>Arms a bearer with the banner that suits a soldier: himself, or the one he was added for.</summary>
        private void GiveLarge(Agent bearer, Agent man, Banner banner, bool ofKingdom)
        {
            ItemObject item = Large(man, ofKingdom);
            if (item == null) return;
            _arm(bearer, new MissionWeapon(item, null, Mod.Cloth(man, banner)));
            _large++;
            _bearers.Add(bearer);
            _raise.Add(bearer);
        }

        /// <summary>The large banner for a soldier of this culture and kind, or null if there is none that Coop knows.</summary>
        private ItemObject Large(Agent man, bool ofKingdom)
        {
            int seed = man.Origin.UniqueSeed, group = man.Character.DefaultFormationGroup;
            List<ValueTuple<string, int>> choices = Mod.Choices(Mod.Culture(man, ofKingdom), Kinds[group < 0 || group > 4 ? 4 : group]);
            int total = choices.Sum(c => Math.Max(0, c.Item2));
            if (total <= 0) return null;
            int at = Rules.Pick(total, seed, man.Character.StringId ?? "", "banner");
            ItemObject item = null;
            foreach (ValueTuple<string, int> choice in choices)
            {
                at -= Math.Max(0, choice.Item2);
                if (at >= 0) continue;
                item = Item(choice.Item1);
                break;
            }
            return item != null && item.ItemType == ItemObject.ItemTypeEnum.Banner ? item : null;
        }

        private void GiveSmall(Agent man, Banner banner, int seed, string name, bool mine, bool soldier)
        {
            int number = Rules.Pick(9, seed, name, "pennant");
            bool pole = false;
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < BannerSlot; slot++)
            {
                MissionWeapon weapon = man.Equipment[slot];
                WeaponComponentData use = weapon.IsEmpty ? null : weapon.Item.PrimaryWeapon;
                if (use == null || use.WeaponClass != WeaponClass.OneHandedPolearm && use.WeaponClass != WeaponClass.TwoHandedPolearm && use.WeaponClass != WeaponClass.LowGripPolearm) continue;
                pole = true;
                // Only soldiers, because whether someone else counts depends on whose team the player is on.
                if (!_settings.OnSpears || !soldier) break;
                if (use.WeaponClass == WeaponClass.LowGripPolearm || weapon.IsAnyConsumable() || use.SwingDamage > 0 && use.SwingDamageType == DamageTypes.Cut) continue;
                // The spear stays a spear and only looks different. Coop doesn't send looks, so every PC does this for its copy too.
                ItemObject looks = Item("RYB_small_" + number);
                if (looks == null) return;
                Mod.ShowAs(man, slot, weapon, new MissionWeapon(looks, null, banner));
                _spears++;
                return;
            }
            if (!mine) return;
            ItemObject item = Item("RYB_small_" + number + (pole ? "r" : ""));
            if (item == null) return;
            var pennant = new MissionWeapon(item, null, banner);
            man.EquipWeaponWithNewEntity(BannerSlot, ref pennant);
            _small++;
        }

        private ItemObject Item(string id)
        {
            ItemObject item;
            if (_items.TryGetValue(id, out item)) return item;
            item = MBObjectManager.Instance.GetObject<ItemObject>(id);
            if (item == null) Log.Once("item " + id, "the game doesn't know the item " + id + ". Nobody gets it.");
            else if (!Coop.Knows(item))
            {
                Log.Once("item " + id, "Coop doesn't know the item " + id + ". Nobody gets it. Is Raise your Banner on for the server too?");
                item = null;
            }
            return _items[id] = item;
        }

        // The game puts the soldier's usual weapons in his hands after he is built, and the mod raises the banners when the battle starts.
        public override void OnDeploymentFinished()
        {
            base.OnDeploymentFinished();
            _start = true;
            _raise.Clear();
            _raise.AddRange(_bearers);
        }

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            if (_start && _waiting.Count > 0)
            {
                KeyValuePair<Agent, Banner>[] waiting = _waiting.ToArray();
                _waiting.Clear();
                foreach (KeyValuePair<Agent, Banner> next in waiting)
                {
                    try { Add(next.Key, next.Value); }
                    catch (Exception e) { Trouble(e); }
                }
            }
            _running |= _start;
            if (_raise.Count == 0) return;
            foreach (Agent man in _raise)
            {
                try
                {
                    if (!man.IsActive() || man.Controller == AgentControllerType.None || man.GetOffhandWieldedItemIndex() == BannerSlot) continue;
                    ItemObject held = man.Equipment[BannerSlot].Item;
                    if (held != null && held.ItemType == ItemObject.ItemTypeEnum.Banner) man.TryToWieldWeaponInSlot(BannerSlot, Agent.WeaponWieldActionType.InstantAfterPickUp, false);
                }
                catch (Exception e) { Trouble(e); }
            }
            _raise.Clear();
        }

        // What a fallen bearer drops is left to the game: it drops the banner he holds once on every PC, as it does in any co-op battle.
        public override void OnAgentRemoved(Agent man, Agent by, AgentState state, KillingBlow blow)
        {
            base.OnAgentRemoved(man, by, state, blow);
            if (man != null) _bearers.Remove(man);
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            if (_settings != null) Log.Line("battle over. Given by this PC: " + _large + " large banners (" + _added + " to extra bearers) and " + _small + " small ones" + (_noRoom == 0 ? "" : " (no room for " + _noRoom + " more)") + ". Spears shown with a banner here: " + _spears + ".");
        }

        private static void Trouble(Exception e)
        {
            e = e.GetBaseException();
            Log.Once(e.GetType().Name + e.Message, "ERROR: a soldier goes without a banner: " + e);
        }
    }
}
