using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

namespace RaiseYourBannerCoopCompat
{
    /// <summary>
    /// Stands in for Raise your Banner's battle code in a co-op battle. The PC that runs a soldier gives him his banner while he is being
    /// built. Coop reads his weapons right after that and sends them to the others, also to those who join later. So the copies come with
    /// the banner, and nothing may be added to them here. Nobody is spawned.
    /// </summary>
    internal sealed class Banners : MissionLogic
    {
        private const EquipmentIndex BannerSlot = EquipmentIndex.ExtraWeaponSlot;
        private static readonly string[] Kinds = { "Infantry", "Archer", "Cavalry", "HorseArcher", "etc" };

        private readonly Dictionary<string, ItemObject> _items = new Dictionary<string, ItemObject>();
        private readonly HashSet<Agent> _bearers = new HashSet<Agent>();
        private readonly List<Agent> _raise = new List<Agent>();
        private Action<Agent, MissionWeapon> _arm;
        private Settings _settings;
        private bool _siege, _looked;
        private int _large, _small, _spears;

        internal Banners(MissionBehavior core) { if (core != null) Use(core); }

        private void Use(MissionBehavior core)
        {
            _looked = true;
            try
            {
                _arm = Mod.Armourer(core);
                _settings = Mod.Read();
                Log.Line("co-op battle, settings of this PC: " + _settings);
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

        public override void OnAgentBuild(Agent man, Banner banner)
        {
            base.OnAgentBuild(man, banner);
            try { if (_settings != null && man != null && man.IsHuman && Coop.InBattle) Give(man, banner, !Coop.BuildsCopy); }
            catch (Exception e) { Trouble(e); }
        }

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
            switch (Rules.Decide(_settings, _siege, man.Team.IsAttacker, troop.DefaultFormationGroup, troop.Level, seed, name))
            {
                case Carries.Large: if (mine) GiveLarge(man, banner, seed, name); break;
                case Carries.Small: GiveSmall(man, banner, seed, name, mine, soldier); break;
            }
        }

        private void GiveLarge(Agent man, Banner banner, int seed, string name)
        {
            int group = man.Character.DefaultFormationGroup;
            List<ValueTuple<string, int>> choices = Mod.Choices(Mod.Culture(man, _settings.OfKingdom), Kinds[group < 0 || group > 4 ? 4 : group]);
            int total = choices.Sum(c => Math.Max(0, c.Item2));
            if (total <= 0) return;
            int at = Rules.Pick(total, seed, name, "banner");
            ItemObject item = null;
            foreach (ValueTuple<string, int> choice in choices)
            {
                at -= Math.Max(0, choice.Item2);
                if (at >= 0) continue;
                item = Item(choice.Item1);
                break;
            }
            if (item == null || item.ItemType != ItemObject.ItemTypeEnum.Banner) return;
            _arm(man, new MissionWeapon(item, null, Mod.Cloth(man, banner)));
            _large++;
            _bearers.Add(man);
            _raise.Add(man);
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
            _raise.Clear();
            _raise.AddRange(_bearers);
        }

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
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
            if (_settings != null) Log.Line("battle over. Given by this PC: " + _large + " large and " + _small + " small banners. Spears shown with a banner here: " + _spears + ".");
        }

        private static void Trouble(Exception e)
        {
            e = e.GetBaseException();
            Log.Once(e.GetType().Name + e.Message, "ERROR: a soldier goes without a banner: " + e);
        }
    }
}
