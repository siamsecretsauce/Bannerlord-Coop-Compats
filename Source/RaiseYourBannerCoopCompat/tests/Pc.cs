// One player's PC, as a process of its own. Real: Raise your Banner with its data and settings files, Coop's capture of spawned
// soldiers, spawn records and their bytes, puppet spawner, agent registry, weapon data, damage router, death reporter and death
// applier, the game's weapon and mission classes, Harmony, and this module started by its own loader. Made up: the engine behind the
// game's classes. That is the making of an agent (Mission.SpawnAgent), what he holds, and how a blow kills.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Serilog;
using Autofac;
using Common;
using Common.Messaging;
using Common.Serialization;
using GameInterface;
using GameInterface.Services.Entity;
using GameInterface.Services.MapEvents;
using GameInterface.Services.MapEvents.Messages;
using GameInterface.Services.MapEvents.TroopSupply;
using GameInterface.Services.ObjectManager;
using GameInterface.Services.Players;
using HarmonyLib;
using Missions;
using Missions.Agents;
using Missions.Agents.Handlers;
using Missions.Agents.Messages;
using Missions.Agents.Packets;
using Missions.Battles;
using Missions.Data;
using Missions.Messages;
using Missions.Missiles.Handlers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.DotNet;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.ModuleManager;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;
using Path = System.IO.Path;

class Fake : DispatchProxy
{
    Func<MethodInfo, object[], object> _answer;
    protected override object Invoke(MethodInfo method, object[] arguments)
    {
        object result = _answer(method, arguments);
        ParameterInfo[] parameters = method.GetParameters();
        for (int i = 0; i < parameters.Length; i++) if (parameters[i].IsOut && arguments[i] == null && parameters[i].ParameterType.GetElementType().IsValueType) arguments[i] = Activator.CreateInstance(parameters[i].ParameterType.GetElementType());
        return result == null && method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : result;
    }
    public static T Of<T>(Func<MethodInfo, object[], object> answer) where T : class
    {
        T fake = DispatchProxy.Create<T, Fake>();
        ((Fake)(object)fake)._answer = answer;
        return fake;
    }
}

/// <summary>Coop's own log. SHOW=1 prints its warnings.</summary>
class CoopLog : Serilog.Core.ILogEventSink
{
    public static readonly List<string> Lines = new();
    public void Emit(Serilog.Events.LogEvent e)
    {
        if (e.Level < Serilog.Events.LogEventLevel.Warning) return;
        string line = e.RenderMessage() + (e.Exception == null ? "" : " " + e.Exception.GetBaseException());
        Lines.Add(line);
        Console.Error.WriteLine("coop: " + line);
    }
}

/// <summary>The engine's side of a soldier.</summary>
class Body
{
    public AgentState State = AgentState.Active;
    public AgentControllerType Controller;
    public EquipmentIndex Main = EquipmentIndex.None, Off = EquipmentIndex.None;
    public readonly string[] Shown = new string[5];
    public Formation Formation;
    public int Drops;
}

/// <summary>Where Coop's own battle behavior hears of a death. It is in the list before the mod's, as in the game.</summary>
class CoopSide : MissionBehavior
{
    public IAgentDeathReporter Reporter;
    public override MissionBehaviorType BehaviorType => MissionBehaviorType.Other;
    public override void OnAgentRemoved(Agent a, Agent b, AgentState s, KillingBlow k) => Reporter.OnAgentRemoved(a, b, s, k);
}

static class Pc
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static readonly Dictionary<Agent, Body> Bodies = new(ReferenceEqualityComparer.Instance as IEqualityComparer<Agent>);
    static readonly Dictionary<string, CharacterObject> Troops = new();
    static readonly Dictionary<string, PartyBase> Parties = new();
    static readonly Dictionary<PartyBase, Hero> Leaders = new(ReferenceEqualityComparer.Instance as IEqualityComparer<PartyBase>);
    static readonly Dictionary<Hero, Banner> Cloths = new(ReferenceEqualityComparer.Instance as IEqualityComparer<Hero>);
    static readonly Dictionary<string, MapEventParty> EventParties = new();
    static readonly HashSet<string> Unknown = new();
    static readonly Harmony H = new("test.engine");
    static string _me;
    static bool _host, _committed, _coop = true;
    static int _spawned, _index, _announced, _night, _hits;
    static TextWriter _out;
    static Mission _mission;
    static Team _attackers, _defenders;
    static Assembly _mod;
    static MBSubModuleBase _submodule, _rybMain;
    static ProtoBufSerializer _serializer;
    static NetworkAgentRegistry _registry;
    static OwnedAgentReplicator _replicator;
    static PuppetSpawner _puppets;
    static BattleDamageRouter _router;
    static PuppetDeathApplier _applier;
    static CoopSide _coopSide;
    static List<string> _active = new();

    static void Say(string line) { _out.WriteLine("#" + line); _out.Flush(); }
    static object Get(object of, string field) => Field(of.GetType(), field).GetValue(of);
    static void Set(object of, string field, object value) => Field(of.GetType(), field).SetValue(of, value);
    static FieldInfo Field(Type type, string name)
    {
        for (Type t = type; t != null; t = t.BaseType) { FieldInfo f = t.GetField(name, Any | BindingFlags.DeclaredOnly) ?? t.GetField("<" + name + ">k__BackingField", Any | BindingFlags.DeclaredOnly); if (f != null) return f; }
        throw new MissingFieldException(type.Name, name);
    }
    static ulong _pointer = 1000;
    static T Raw<T>() => (T)Raw(typeof(T));
    static object Raw(Type type)
    {
        object o = RuntimeHelpers.GetUninitializedObject(type);
        GC.SuppressFinalize(o);
        if (o is NativeObject) Set(o, "Pointer", new UIntPtr(++_pointer));
        return o;
    }

    public static void Run(string name)
    {
        _out = Console.Out;
        Console.SetOut(Console.Error);
        _me = name;
        GameThread.Instance.MarkGameThread();
        Common.Logging.LogManager.Configuration = new Serilog.LoggerConfiguration().WriteTo.Sink(new CoopLog());
        for (string line; (line = Console.In.ReadLine()) != null;)
        {
            try { Do(line.Split(' ')); }
            catch (Exception e) { Say("ERR " + line.Split(' ')[0] + ": " + e.GetBaseException().ToString().Replace("\r", "").Replace("\n", " | ")); }
            Say("END");
        }
    }

    static void Do(string[] c)
    {
        switch (c[0])
        {
            case "start": Start(c.Skip(1).ToHashSet()); break;
            case "set": SetSetting(c[1], c[2]); break;
            case "battle": OpenBattle(c.Skip(1).ToHashSet()); break;
            case "spawn": Spawn(int.Parse(c[1]), c[2], c[3], c[4]); break;
            case "flush": _replicator.FlushPendingSpawns(); _puppets.DrainPendingPuppets(); break;
            case "commit": _committed = true; _replicator.BroadcastOwnDeployedTroops(); _puppets.DrainPendingPuppets(); break;
            case "deployed": Deployed(); break;
            case "tick": Tick(); break;
            case "join": _replicator.ReplicateCurrentAgentsTo(c[1]); break;
            case "recv": Receive(Convert.FromBase64String(c[1])); break;
            case "look": foreach (Agent a in _mission.AllAgents) Say("MAN " + Look(a)); break;
            case "count": Say("OUT spawned=" + _spawned + " agents=" + _mission.AllAgents.Count + " announced=" + _announced); break;
            case "told": Say("OUT " + string.Join(",", _mission.MissionBehaviors.Select(b => b.GetType().Name))); break;
            case "acts": Acts(); break;
            case "act": Act(Guid.Parse(c[1]), Convert.FromBase64String(c[2])); break;
            case "ghosthit": GhostHit(Guid.Parse(c[1]), c[2]); break;
            case "cooplog": Say("OUT " + CoopLog.Lines.Count(l => l.Contains(c[1]))); break;
            case "hits": Say("OUT " + _hits); break;
            case "kill": Kill(By(Guid.Parse(c[1])), AgentState.Killed); break;
            case "rout": Kill(By(Guid.Parse(c[1])), AgentState.Routed); break;
            case "adopt": Adopt(c[1]); break;
            case "end": foreach (MissionBehavior b in _mission.MissionBehaviors.Where(Ours)) typeof(MissionBehavior).GetMethod("OnEndMission", Any).Invoke(b, null); break;
            case "most": _most = int.Parse(c[1]); break;
            case "unknown": Unknown.Add(c[1]); break;
            case "log": { string file = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Boot.Value("MODULE_DLL")))), "RaiseYourBannerCoopCompat.log"); Say("OUT " + (File.Exists(file) ? File.ReadAllText(file).Replace("\r", "").Replace("\n", " | ") : "")); break; }
            case "random": Say("OUT " + MBRandom.RandomInt(1000000)); break;
            default: throw new ArgumentException(c[0]);
        }
    }

    static Agent By(Guid id) => _registry.TryGetAgentInfo(id, out CoopAgentInfo info) ? info.Agent : throw new InvalidOperationException("nobody is " + id);
    static string PartyOf(Agent a) => Parties.FirstOrDefault(p => ReferenceEquals(p.Value, a.Origin.BattleCombatant)).Key ?? "-";
    static Guid Id(Agent a) => _registry.TryGetAgentInfo(a, out CoopAgentInfo info) ? info.AgentId : _registry.TryGetCosmeticAgentId(a, out Guid old) ? old : Guid.Empty;

    /// <summary>id seed troop controller state main off drops | items | how they look | cloth of the banner | what Coop calls his origin | whether Coop knows him</summary>
    static string Look(Agent a)
    {
        Body b = Bodies[a];
        string items = string.Join(",", Enumerable.Range(0, 5).Select(i => a.Equipment[i].Item?.StringId ?? "-"));
        return string.Join(" ", Id(a), a.Origin.UniqueSeed, a.Character.StringId, b.Controller, b.State, (int)b.Main, (int)b.Off, b.Drops, items, string.Join(",", b.Shown.Select(s => s ?? "-")), a.Equipment[4].Banner?.Serialize() ?? "-", a.Origin.GetType().Name, _registry.TryGetAgentInfo(a, out _), Strikes(a), PartyOf(a));
    }

    // ----- The engine -----

    static void Patch(MethodBase method, string with) => H.Patch(method ?? throw new MissingMethodException(with), new HarmonyMethod(typeof(Pc).GetMethod(with, Any)) { priority = Priority.Last });
    static MethodInfo G(Type t, string property) => t.GetProperty(property, Any).GetGetMethod(true);
    static MethodInfo S(Type t, string property) => t.GetProperty(property, Any).GetSetMethod(true);
    static bool State(Agent __instance, ref AgentState __result) { __result = Bodies[__instance].State; return false; }
    static bool StateSet(Agent __instance, AgentState value) { Bodies[__instance].State = value; return false; }
    static bool Flags(ref AgentFlag __result) { __result = AgentFlag.IsHumanoid | AgentFlag.CanAttack | AgentFlag.CanWieldWeapon; return false; }
    static bool Controls(Agent __instance, ref AgentControllerType __result) { __result = Bodies[__instance].Controller; return false; }
    static bool ControlsSet(Agent __instance, AgentControllerType value)
    {
        AgentControllerType before = Bodies[__instance].Controller;
        Bodies[__instance].Controller = value;
        foreach (MissionBehavior b in _mission.MissionBehaviors.Where(Ours)) typeof(MissionBehavior).GetMethod("OnAgentControllerChanged", Any).Invoke(b, new object[] { __instance, before });
        return false;
    }
    static bool Found(string idString, ref CharacterObject __result) { __result = Troops.GetValueOrDefault(idString); return false; }
    /// <summary>The engine asks an AI soldier's components what he may do. He wants to strike.</summary>
    static bool Strikes(Agent a)
    {
        var events = default(Agent.EventControlFlag); var moves = Agent.MovementControlFlag.AttackMask; var input = Vec2.Zero;
        foreach (AgentComponent c in (IEnumerable<AgentComponent>)Get(a, "_components")) c.OnAIInputSet(ref events, ref moves, ref input);
        return moves != 0;
    }
    static bool FormationOf(Agent __instance, ref Formation __result) { __result = Bodies.TryGetValue(__instance, out Body b) ? b.Formation : null; return false; }
    static bool FormationSet(Agent __instance, Formation value) { Bodies[__instance].Formation = value; return false; }
    static bool MainHand(Agent __instance, ref EquipmentIndex __result) { __result = Bodies[__instance].Main; return false; }
    static bool OffHand(Agent __instance, ref EquipmentIndex __result) { __result = Bodies[__instance].Off; return false; }
    static bool Null(ref object __result) { __result = null; return false; }
    static bool Skip() => false;
    static bool No(ref bool __result) { __result = false; return false; }
    static bool Ground(ref Vec3 __result) { __result = new Vec3(1f, 2f, 3f); return false; }
    static int _most = 2000;
    static bool Most(ref int __result) { __result = _most; return false; }
    static bool Battles(ref Mission.MissionCombatType __result) { __result = Mission.MissionCombatType.Combat; return false; }
    static bool Hour(ref float __result) { __result = _night == 1 ? 23f : 12f; return false; }
    static bool Lead(PartyBase __instance, ref Hero __result) { Leaders.TryGetValue(__instance, out __result); return false; }
    static bool Cloth(Hero __instance, ref Banner __result) { Cloths.TryGetValue(__instance, out __result); return false; }
    static bool Mine(ref PartyBase __result) { __result = Parties[_me]; return false; }
    static bool MyHero(ref Hero __result) { __result = Leaders[Parties[_me]]; return false; }
    static IFaction _faction;
    static bool Faction(ref IFaction __result) { __result = _faction; return false; }
    static bool Bearer(Predicate<CharacterObject> predicate, ref CharacterObject __result) { __result = Troops.Values.FirstOrDefault(t => predicate(t)); return false; }
    static bool MyTeam(ref Team __result) { __result = _attackers; return false; }
    static bool Modules(ref List<ModuleInfo> __result) { __result = _active.Select(id => { var m = new ModuleInfo(); Set(m, "Id", id); Set(m, "Name", id); return m; }).ToList(); return false; }
    static string _home;
    static bool Home(ref string __result) { __result = _home; return false; }
    static bool ModuleFolder(string moduleId, ref string __result) { __result = Boot.Value("RYB_MODULE") + "/"; return false; }

    /// <summary>The weapon in a slot, and what it looks like: the game asks the same handler for its looks.</summary>
    static bool Equip(Agent __instance, EquipmentIndex slotIndex, ref MissionWeapon weapon)
    {
        __instance.Equipment[slotIndex] = weapon;
        Show(__instance, slotIndex);
        return false;
    }

    static void Show(Agent a, EquipmentIndex slot)
    {
        _looked = null;
        MissionWeapon weapon = a.Equipment[slot];
        if (!weapon.IsEmpty) { var data = new WeaponData(); MissionWeapon.OnGetWeaponDataHandler(ref data, weapon, false, weapon.Banner, true); }
        Bodies[a].Shown[(int)slot] = _looked;
    }
    static string _looked;
    static void Looks(ref WeaponData data, MissionWeapon weapon, bool female, Banner banner, bool batched) => _looked = weapon.Item?.StringId;

    static bool Unequip(Agent __instance, EquipmentIndex slotIndex)
    {
        __instance.Equipment[slotIndex] = MissionWeapon.Invalid;
        Body b = Bodies[__instance];
        b.Shown[(int)slotIndex] = null;
        if (b.Main == slotIndex) b.Main = EquipmentIndex.None;
        if (b.Off == slotIndex) b.Off = EquipmentIndex.None;
        return false;
    }

    static bool InOffHand(MissionWeapon w) => w.Item.ItemType == ItemObject.ItemTypeEnum.Shield || w.Item.ItemType == ItemObject.ItemTypeEnum.Banner;

    static bool Wield(Agent __instance, EquipmentIndex slotIndex)
    {
        MissionWeapon weapon = __instance.Equipment[slotIndex];
        if (weapon.IsEmpty) return false;
        if (InOffHand(weapon)) Bodies[__instance].Off = slotIndex; else Bodies[__instance].Main = slotIndex;
        return false;
    }

    static bool WieldCopy(Agent __instance, Agent.HandIndex handIndex, EquipmentIndex equipmentIndex)
    {
        if (handIndex == Agent.HandIndex.MainHand) Bodies[__instance].Main = equipmentIndex; else Bodies[__instance].Off = equipmentIndex;
        return false;
    }

    static bool Drop(Agent __instance, EquipmentIndex itemIndex) { Bodies[__instance].Drops++; Unequip(__instance, itemIndex); return false; }

    /// <summary>What Mission.SpawnAgent does, without the engine: the agent, his weapons, and every behavior told that he is built.</summary>
    static bool SpawnAgent(Mission __instance, AgentBuildData agentBuildData, ref Agent __result)
    {
        _spawned++;
        Agent a = Raw<Agent>();
        Bodies[a] = new Body { Controller = agentBuildData.AgentController, Formation = agentBuildData.AgentFormation };
        Set(a, "Index", ++_index * 3 + _me[0]);   // every PC numbers its agents differently
        Set(a, "_health", 100f); Set(a, "HealthLimit", 100f); Set(a, "BaseHealthLimit", 100f);
        Set(a, "Mission", __instance); Set(a, "_components", new MBList<AgentComponent>());
        Set(a, "_character", agentBuildData.AgentCharacter); Set(a, "Team", agentBuildData.AgentTeam);
        a.Origin = agentBuildData.AgentOrigin;
        Set(a, "SpawnEquipment", agentBuildData.AgentOverridenSpawnEquipment);
        Set(a, "Equipment", agentBuildData.AgentOverridenSpawnMissionEquipment ?? new MissionEquipment(agentBuildData.AgentOverridenSpawnEquipment, agentBuildData.AgentBanner));
        for (EquipmentIndex i = 0; i <= EquipmentIndex.ExtraWeaponSlot; i++) Show(a, i);
        ((IList)Get(__instance, "_allAgents")).Add(a); ((IList)Get(__instance, "_activeAgents")).Add(a);
        foreach (MissionBehavior b in __instance.MissionBehaviors) b.OnAgentBuild(a, agentBuildData.AgentBanner);
        __result = a;
        return false;
    }

    /// <summary>The engine applies a blow. If it kills, the mission's own code runs.</summary>
    static bool Blow(Agent __instance, Blow blow)
    {
        _hits++;
        Set(__instance, "_health", __instance.Health - blow.InflictedDamage);
        if (__instance.Health <= 0) Kill(__instance, BattleSpawnGate.TryGetReplicatedDeathState(__instance, out AgentState told) ? told : AgentState.Killed);
        return false;
    }

    static void Kill(Agent a, AgentState how) =>
        typeof(Mission).GetMethod("OnAgentRemoved", Any).Invoke(_mission, new object[] { a, null, how, new KillingBlow(new Blow(-1), Vec3.Zero, Vec3.Zero, -1, 0) });

    /// <summary>Everything else the game asks its engine gets "nothing" or 0 as an answer.</summary>
    static void Silence(Type holder)
    {
        foreach (FieldInfo f in holder.GetFields(Any).Where(f => f.FieldType.IsInterface))
        {
            object fake = DispatchProxy.Create(f.FieldType, typeof(Fake));
            typeof(Fake).GetField("_answer", Any).SetValue(fake, (Func<MethodInfo, object[], object>)((_, __) => null));
            f.SetValue(null, fake);
        }
    }

    static void Engine()
    {
        Silence(typeof(NativeObject).Assembly.GetType("TaleWorlds.DotNet.LibraryApplicationInterface", true));
        Silence(typeof(Scene).Assembly.GetType("TaleWorlds.Engine.EngineApplicationInterface", true));
        Silence(typeof(Mission).Assembly.GetType("TaleWorlds.MountAndBlade.MBAPI", true));
        Type a = typeof(Agent), m = typeof(Mission);
        Patch(G(a, "State"), nameof(State)); Patch(S(a, "State"), nameof(StateSet)); Patch(a.GetMethod("GetAgentFlags"), nameof(Flags));
        Patch(G(a, "Controller"), nameof(Controls)); Patch(S(a, "Controller"), nameof(ControlsSet)); Patch(G(a, "Formation"), nameof(FormationOf)); Patch(S(a, "Formation"), nameof(FormationSet));
        Patch(G(a, "MountAgent"), nameof(Null)); Patch(G(a, "RiderAgent"), nameof(Null)); Patch(G(a, "Position"), nameof(Ground));
        Patch(a.GetMethod("GetPrimaryWieldedItemIndex"), nameof(MainHand)); Patch(a.GetMethod("GetOffhandWieldedItemIndex"), nameof(OffHand));
        Patch(a.GetMethod("EquipWeaponWithNewEntity"), nameof(Equip)); Patch(a.GetMethod("RemoveEquippedWeapon"), nameof(Unequip));
        Patch(a.GetMethod("TryToWieldWeaponInSlot"), nameof(Wield)); Patch(a.GetMethod("SetWieldedItemIndexAsClient"), nameof(WieldCopy));
        Patch(a.GetMethod("DropItem"), nameof(Drop)); Patch(a.GetMethod("RegisterBlow"), nameof(Blow)); Patch(a.GetMethod("OnRemove", Any, null, Type.EmptyTypes, null), nameof(Skip));
        Patch(a.GetMethod("SetWatchState"), nameof(Skip)); Patch(a.GetMethod("GetMovementDirection"), nameof(Skip)); Patch(a.GetMethod("SetIsAIPaused"), nameof(Skip));
        Patch(m.GetMethod("SpawnAgent"), nameof(SpawnAgent)); Patch(G(m, "CombatType"), nameof(Battles)); Patch(G(m, "PlayerTeam"), nameof(MyTeam)); Patch(typeof(Scene).GetProperty("TimeOfDay").GetGetMethod(), nameof(Hour));
        Patch(typeof(Team).GetMethod("DeactivateAgent", Any), nameof(Skip)); Patch(typeof(Formation).GetMethod("SwitchUnitLocations", Any), nameof(Skip));
        Patch(G(typeof(DefaultBattleMissionAgentSpawnLogic), "MaxNumberOfAgentsForMission"), nameof(Most));
        Patch(typeof(PartyBase).GetProperty("LeaderHero").GetGetMethod(), nameof(Lead)); Patch(G(typeof(PartyBase), "MainParty"), nameof(Mine)); Patch(G(typeof(PartyBase), "MapFaction"), nameof(Faction));
        Patch(G(typeof(Hero), "ClanBanner"), nameof(Cloth)); Patch(G(typeof(Hero), "MainHero"), nameof(MyHero));
        Patch(typeof(CharacterObject).GetMethod("FindFirst"), nameof(Bearer)); Patch(typeof(CharacterObject).GetMethod("Find"), nameof(Found));
        Patch(typeof(TaleWorlds.Core.FaceGen).GetMethod("GetBaseMonsterFromRace"), nameof(Null));
        Type traits = typeof(CoopAgentOrigin).Assembly == null ? null : typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.AgentOrigins.AgentOriginUtilities") ?? AppDomain.CurrentDomain.GetAssemblies().SelectMany(x => x.GetName().Name.StartsWith("TaleWorlds") ? x.GetTypes() : Type.EmptyTypes).First(t => t.Name == "AgentOriginUtilities");
        Patch(traits.GetMethod("GetDefaultTroopTraits", Any), nameof(Skip));
        Patch(typeof(ModuleHelper).GetMethod("GetActiveModules"), nameof(Modules)); Patch(typeof(ModuleHelper).GetMethod("GetModuleFullPath"), nameof(ModuleFolder));
        Patch(G(typeof(BasePath), "Name"), nameof(Home));
        // A soldier without a party, such as the mod's extra ones, gets any party of his side. The made-up map event has none, so it is named here.
        Patch(typeof(PuppetSpawner).GetMethod("ResolveFallbackParty", Any), nameof(AnyParty));
        MissionWeapon.OnGetWeaponDataHandler = Looks;
    }

    static bool AnyParty(BattleSideEnum side, ref PartyBase __result) { __result = Parties[side == BattleSideEnum.Attacker ? "anna" : "lord"]; return false; }

    // ----- The world: the same on every PC -----

    static ItemObject Item(string id, ItemObject.ItemTypeEnum type, WeaponClass kind, int swing = 30, DamageTypes damage = DamageTypes.Cut)
    {
        var item = new ItemObject(id);
        var weapon = new WeaponComponent(item);
        var usage = new WeaponComponentData(item, kind, WeaponFlags.MeleeWeapon);
        Set(usage, "SwingDamage", swing); Set(usage, "SwingDamageType", damage);
        weapon.AddWeapon(usage, null);
        Set(item, "ItemComponent", weapon);
        item.Type = type;
        return MBObjectManager.Instance.RegisterObject(item);
    }

    static void World()
    {
        Game game = Raw<Game>();
        Set(game, "RandomGenerator", new MBFastRandom((uint)(_me[0] * 7919 + _me.Length)));   // every PC has its own luck
        Set(game, "_nextUniqueTroopSeed", 1000000);
        typeof(Game).GetField("_current", Any).SetValue(null, game);
        MBObjectManager.Init();
        MBObjectManager.Instance.RegisterType<ItemObject>("Item", "Items", 4u);
        Item("vlandia_sword_1_t2", ItemObject.ItemTypeEnum.OneHandedWeapon, WeaponClass.OneHandedSword);
        Item("sword", ItemObject.ItemTypeEnum.OneHandedWeapon, WeaponClass.OneHandedSword);
        Item("shield", ItemObject.ItemTypeEnum.Shield, WeaponClass.LargeShield);
        Item("spear", ItemObject.ItemTypeEnum.Polearm, WeaponClass.OneHandedPolearm, 0, DamageTypes.Blunt);
        Item("glaive", ItemObject.ItemTypeEnum.Polearm, WeaponClass.TwoHandedPolearm, 90, DamageTypes.Cut);
        Item("bow", ItemObject.ItemTypeEnum.Bow, WeaponClass.Bow);
        Item("arrows", ItemObject.ItemTypeEnum.Arrows, WeaponClass.Arrow);
        foreach (string torch in "abc".Select(c => "RYT_malfoy_torch_" + c)) Item(torch, ItemObject.ItemTypeEnum.Banner, WeaponClass.Banner);
        // The mod's own items, from its data files
        foreach (string file in Directory.GetFiles(Path.Combine(Boot.Value("RYB_MODULE"), "ModuleData", "RYBBannerData"), "*.xml"))
            foreach (XElement x in XDocument.Load(file).Root.Elements("Item"))
                Item(x.Attribute("id").Value, Enum.Parse<ItemObject.ItemTypeEnum>(x.Attribute("Type").Value), Enum.Parse<WeaponClass>(x.Descendants().First(d => d.Attribute("weapon_class") != null).Attribute("weapon_class").Value));

        Troop("footman", "empire", 0, 16, "sword", "shield", "-", "-");
        Troop("spearman", "vlandia", 0, 16, "-", "spear", "shield", "-");
        Troop("glaiveman", "sturgia", 0, 16, "glaive", "-", "-", "-");
        Troop("archer", "battania", 1, 16, "bow", "arrows", "sword", "-");
        Troop("rider", "khuzait", 2, 21, "spear", "shield", "sword", "-");
        Troop("horsearcher", "khuzait", 3, 21, "bow", "arrows", "sword", "-");
        Troop("other", "aserai", 5, 16, "sword", "-", "-", "-");
        Troop("recruit", "empire", 0, 1, "sword", "-", "-", "-");
        Set(Troop("villager", "empire", 0, 16, "sword", "-", "-", "-"), "IsSoldier", false);
        Troop("ryb_banner_bearer", "neutral_culture", 0, 1, "-", "-", "-", "-");
        Troop("ryt_torch_bearer", "neutral_culture", 0, 1, "-", "-", "-", "-");
        Set(Troop("captain", "empire", 0, 30, "sword", "shield", "-", "-"), "_heroObject", Raw<Hero>());
        _faction = Fake.Of<IFaction>((m, _) => m.Name == "get_Banner" ? new Banner("2.2.2.1528.1528.764.764.1.0.0") : null);
        int n = 0;
        foreach (string party in new[] { "anna", "ben", "cleo", "lord", "kinglord", "bandits" }) Party(party, ++n);
        _attackers = NewTeam(BattleSideEnum.Attacker); _defenders = NewTeam(BattleSideEnum.Defender);
    }

    static Team NewTeam(BattleSideEnum side) { Team t = Raw<Team>(); Set(t, "Side", side); return t; }

    static readonly Dictionary<string, Equipment> Gear = new();

    static CharacterObject Troop(string id, string culture, int group, int level, params string[] weapons)
    {
        CharacterObject t = Raw<CharacterObject>();
        t.StringId = id;
        CultureObject c = Raw<CultureObject>(); c.StringId = culture;
        Set(t, "_culture", c); Set(t, "DefaultFormationGroup", group); Set(t, "Level", level); Set(t, "IsSoldier", true);
        var gear = new Equipment();
        for (int i = 0; i < 4; i++) if (weapons[i] != "-") gear[i] = new EquipmentElement(MBObjectManager.Instance.GetObject<ItemObject>(weapons[i]));
        Gear[id] = gear;
        return Troops[id] = t;
    }

    static void Party(string name, int n)
    {
        PartyBase p = Parties[name] = Raw<PartyBase>();
        MapEventParty e = Raw<MapEventParty>();
        Set(e, "Party", p);
        EventParties["event_" + name] = e;
        if (name == "bandits") return;
        Hero h = Leaders[p] = Raw<Hero>();
        Cloths[h] = new Banner(n + ".10.10.1528.1528.764.764.1.0.0");
        CharacterObject c = Raw<CharacterObject>(); c.StringId = name + "_hero"; Set(c, "_heroObject", h); Set(h, "_characterObject", c);
        Troops[c.StringId] = c; Gear[c.StringId] = Gear["captain"];
        Set(c, "_culture", Get(Troops["footman"], "_culture")); Set(c, "Level", 20);
        if (name != "kinglord") return;
        Clan clan = Raw<Clan>(); Kingdom kingdom = Raw<Kingdom>();
        Set(kingdom, "Culture", Get(Troops["glaiveman"], "_culture")); Set(clan, "_kingdom", kingdom); Set(h, "_clan", clan);
    }

    // ----- Coop -----

    static IObjectManager Names() => Fake.Of<IObjectManager>((m, x) =>
    {
        if (m.Name.StartsWith("TryGetId"))
        {
            string id = x[0] is MBObjectBase o ? x[0].GetType().Name + "_" + o.StringId : EventParties.FirstOrDefault(p => ReferenceEquals(p.Value, x[0])).Key;
            if (id != null && Unknown.Any(u => id.Contains(u))) id = null;
            x[1] = id;
            return id != null;
        }
        if (m.Name.StartsWith("TryGetObject") && x[0] is string key)
        {
            Type t = m.GetGenericArguments()[0];
            x[1] = t == typeof(MapEventParty) ? EventParties.GetValueOrDefault(key) : t == typeof(CharacterObject) ? Troops.GetValueOrDefault(key.Substring(key.IndexOf('_') + 1)) : t == typeof(ItemObject) ? MBObjectManager.Instance.GetObject<ItemObject>(key.Substring(key.IndexOf('_') + 1)) : null;
            return x[1] != null;
        }
        return null;
    });

    class NoBlood : ICombatHitPresentationHandler
    {
        public void BroadcastAcceptedMeleeBlood(Agent a, Agent b, in Blow c, in AttackCollisionData d) { }
        public void PresentRoutedMeleeBlood(Agent a, Agent b, in Blow c, in AttackCollisionData d, string e) { }
        public void Dispose() { }
    }

    static void CoopStarts()
    {
        Activator.CreateInstance(typeof(BattleSpawnGate).Assembly.GetType("GameInterface.Surrogates.SurrogateCollection", true), true);
        // Coop looks through all its DLLs for message types. One of the game's view DLLs is missing for that here, so they are named.
        Patch(typeof(SerializableTypeMapper).GetMethod("CollectProtoContracts", Any), nameof(Skip));
        var types = new SerializableTypeMapper();
        types.AddTypes(new[] { typeof(NetworkApplyBattleDamage), typeof(NetworkBattleAgentDied), typeof(NetworkSpawnBattleAgents) });
        _serializer = new ProtoBufSerializer(types);
        IControllerIdProvider ids = Fake.Of<IControllerIdProvider>((m, _) => m.Name == "get_ControllerId" ? _me : null);
        _registry = new NetworkAgentRegistry(ids);
        IObjectManager names = Names();
        IBattleNetwork network = Fake.Of<IBattleNetwork>((m, x) =>
        {
            if (m.Name == "SendAll" && x.Length == 1) Say("MSG all " + x[0].GetType().Name + " " + Convert.ToBase64String(_serializer.Serialize(x[0])));
            if (m.Name == "Send" && x.Length == 2) Say("MSG " + x[0] + " " + x[1].GetType().Name + " " + Convert.ToBase64String(_serializer.Serialize(x[1])));
            return null;
        });
        var builder = new ContainerBuilder();
        builder.RegisterInstance(_registry).As<INetworkAgentRegistry>(); builder.RegisterInstance(ids).As<IControllerIdProvider>(); builder.RegisterInstance(names).As<IObjectManager>();
        ContainerProvider.SetContainer(builder.Build());
        IMissileHandler missiles = Fake.Of<IMissileHandler>((_, __) => null);
        ICombatHitPresentationHandler blood = new NoBlood();
        ICoopMissionComponent component = Fake.Of<ICoopMissionComponent>((m, _) => m.Name == "get_AgentRegistry" ? _registry : m.Name == "get_MissileHandler" ? missiles : m.Name == "get_CombatHitPresentationHandler" ? blood : null);
        IBattleSession session = Fake.Of<IBattleSession>((m, x) => m.Name switch { "get_OwnControllerId" => _me, "get_InstanceId" => "battle", "get_HasInstance" => true, "get_HostControllerId" => "anna", "get_IsLocalHost" => _host, "IsOwn" => (string)x[0] == _me, "IsHostController" => (string)x[0] == "anna", _ => null });
        IBattleDeploymentCoordinator deployment = Fake.Of<IBattleDeploymentCoordinator>((m, x) => m.Name switch { "ShouldWithhold" => (bool)x[0] && !_committed, "get_IsCommitted" => _committed, _ => null });
        IBattleTeamResolver teams = Fake.Of<IBattleTeamResolver>((_, x) => (BattleSideEnum)x[0] == BattleSideEnum.Attacker ? _attackers : _defenders);
        var casualties = new CasualtyAttributionMap();
        IPuppetMountStateRepairer mounts = Fake.Of<IPuppetMountStateRepairer>((_, __) => null);
        var weapons = new MissionWeaponDataMapper(names);
        var codec = new BattleAgentSpawnBatchCodec();
        _replicator = new OwnedAgentReplicator(network, MessageBroker.Instance, names, component, session, casualties, deployment, codec, weapons);
        _puppets = new PuppetSpawner(MessageBroker.Instance, names, Fake.Of<IPlayerManager>((_, __) => false), component, session, casualties, deployment, Fake.Of<IAgentFormationAssigner>((_, x) => { Bodies[(Agent)x[0]].Formation = Raw<Formation>(); return null; }), new BattleAgentBudget(), weapons, null, codec, null, teams);
        _router = new BattleDamageRouter(network, MessageBroker.Instance, component, session, new GuardedHitWindow(MessageBroker.Instance), Fake.Of<IAgentNativeMountState>((_, __) => false), mounts, new BattleDamageDataMapper());
        _applier = new PuppetDeathApplier(MessageBroker.Instance, component, casualties, mounts);
        _coopSide = new CoopSide { Reporter = new AgentDeathReporter(network, Fake.Of<Common.Network.INetwork>((_, __) => null), MessageBroker.Instance, component, session, casualties) };
        H.CreateClassProcessor(typeof(BattleSpawnGate).Assembly.GetType("GameInterface.Services.MapEvents.Patches.BattleAgentSpawnedPatch", true)).Patch();
        H.CreateClassProcessor(typeof(BattleDamageRouter).Assembly.GetType("Missions.Agents.Patches.AgentDropPatch", true)).Patch();
        MessageBroker.Instance.Subscribe<WeaponDropped>(Dropped);
    }

    static void Dropped(MessagePayload<WeaponDropped> payload) => _announced++;

    static void Start(HashSet<string> how)
    {
        _host = _me == "anna";
        _coop = !how.Contains("single");
        _home = Path.Combine(Path.GetTempPath(), "ryb-home-" + Environment.ProcessId) + "/";
        Directory.CreateDirectory(Path.Combine(_home, "Modules", "RaiseYourBanner"));
        File.Copy(Path.Combine(Boot.Value("RYB_MODULE"), "config.xml"), Path.Combine(_home, "Modules", "RaiseYourBanner", "config.xml"), true);
        if (how.Contains("torch")) { _active.Add("RaiseYourTorch"); _night = 1; }
        Engine();
        World();
        _mod = Assembly.LoadFrom(Path.Combine(Boot.Value("RYB_MODULE"), "bin", "Win64_Shipping_Client", "Raise your Banner.dll"));
        _rybMain = (MBSubModuleBase)Activator.CreateInstance(_mod.GetType("Raise_your_Banner.Main", true));
        typeof(MBSubModuleBase).GetMethod("OnSubModuleLoad", Any).Invoke(_rybMain, null);
        Directory.Delete(_home, true);
        if (how.Contains("patched"))
        {
            _submodule = new RaiseYourBannerCoopCompat.SubModule();
            foreach (string step in new[] { "OnSubModuleLoad", "OnBeforeInitialModuleScreenSetAsRoot" }) typeof(MBSubModuleBase).GetMethod(step, Any).Invoke(_submodule, null);
        }
        CoopStarts();
    }

    static void SetSetting(string name, string value)
    {
        object config = _mod.GetType("Raise_your_Banner.XMLConfig").GetProperty("Instance").GetValue(null);
        PropertyInfo p = config.GetType().GetProperty(name);
        p.SetValue(config, Convert.ChangeType(value, p.PropertyType, CultureInfo.InvariantCulture));
    }

    static bool Ours(MissionBehavior b) => b.GetType().Assembly == _mod || b.GetType().Namespace == "RaiseYourBannerCoopCompat";

    /// <summary>A battle opens: Coop's entries first, then every module adds its own.</summary>
    static void OpenBattle(HashSet<string> how)
    {
        bool siege = how.Contains("siege");
        _committed = false;
        Bodies.Clear();
        _registry.Clear();
        _mission = Raw<Mission>();
        Set(_mission, "MissionBehaviors", new List<MissionBehavior>()); Set(_mission, "MissionLogics", new List<MissionLogic>()); Set(_mission, "_otherMissionBehaviors", new List<MissionBehavior>());
        foreach (string list in new[] { "_allAgents", "_activeAgents" }) { ConstructorInfo make = Field(typeof(Mission), list).FieldType.GetConstructors(Any).First(x => !x.IsStatic); Set(_mission, list, make.Invoke(make.GetParameters().Select(x => x.ParameterType == typeof(int) ? (object)64 : x.ParameterType.IsValueType ? Activator.CreateInstance(x.ParameterType) : null).ToArray())); }
        Set(_mission, "_removedAgentCountPerSide", new int[2]);
        Set(_mission, "Scene", Raw<Scene>());
        Set(_mission, "Teams", Raw(typeof(Mission).GetProperty("Teams").PropertyType));
        Patch0(typeof(Mission).GetProperty("DefenderTeam").GetGetMethod(), nameof(Defender));
        typeof(Mission).GetProperty("Current").GetSetMethod(true).Invoke(null, new object[] { _mission });
        Type deployment = !_coop ? (siege ? typeof(SiegeDeploymentMissionController) : typeof(BattleDeploymentMissionController)) : siege ? typeof(CoopSiegeDeploymentMissionController) : typeof(CoopBattleDeploymentMissionController);
        if (!how.Contains("nodeployment")) { object d = Raw(deployment); Set(d, "TeamSetupOver", true); _mission.AddMissionBehavior((MissionBehavior)d); }
        if (how.Contains("custom")) _mission.AddMissionBehavior((MissionBehavior)Raw(typeof(CustomBattleAgentLogic)));
        if (_coop) { BattleSpawnGate.BeginBattle("battle"); _mission.AddMissionBehavior(_coopSide); }
        MBSubModuleBase[] modules = how.Contains("wrongorder") ? new[] { _submodule, _rybMain } : new[] { _rybMain, _submodule };
        foreach (MBSubModuleBase m in modules) m?.OnMissionBehaviorInitialize(_mission);
        foreach (MissionBehavior b in _mission.MissionBehaviors.Where(Ours)) b.EarlyStart();
        foreach (MissionBehavior b in _mission.MissionBehaviors.Where(Ours)) b.AfterStart();
        Tick();
    }

    static readonly HashSet<MethodBase> Done = new();
    static void Patch0(MethodBase method, string with) { if (Done.Add(method)) Patch(method, with); }
    static bool Defender(ref Team __result) { __result = _defenders; return false; }

    static void Tick()
    {
        for (int i = _mission.MissionBehaviors.Count - 1; i >= 0; i--) if (i < _mission.MissionBehaviors.Count && Ours(_mission.MissionBehaviors[i])) _mission.MissionBehaviors[i].OnPreMissionTick(0.1f);
        for (int i = _mission.MissionBehaviors.Count - 1; i >= 0; i--) if (i < _mission.MissionBehaviors.Count && Ours(_mission.MissionBehaviors[i])) _mission.MissionBehaviors[i].OnMissionTick(0.1f);
        _router.Tick(0.05f);
        _applier.DrainPendingDeaths();
    }

    /// <summary>The player has pressed Start Battle.</summary>
    static void Deployed()
    {
        foreach (MissionBehavior b in _mission.MissionBehaviors.Where(Ours).ToList()) { b.OnDeploymentFinished(); b.OnMissionModeChange(MissionMode.Deployment, false); }
        Tick();
    }

    /// <summary>The game fields a soldier that this PC runs, as Mission.SpawnTroop does it: built first, then his usual weapons in his hands.</summary>
    static void Spawn(int seed, string troop, string side, string party)
    {
        CharacterObject character = Troops[troop];
        IAgentOriginBase origin = new CoopAgentOrigin(character, Parties[party], -1, null, new UniqueTroopDescriptor(seed), "event_" + party);
        if (!_coop) origin = new TaleWorlds.CampaignSystem.AgentOrigins.PartyAgentOrigin(Parties[party], character, -1, new UniqueTroopDescriptor(seed));
        var data = new AgentBuildData(origin);
        data.Team(side == "attacker" ? _attackers : _defenders); data.Banner(origin.Banner); data.Equipment(Gear[troop]); data.Formation(Raw<Formation>());
        Agent a = _mission.SpawnAgent(data);
        Body b = Bodies[a];
        EquipmentIndex shield = EquipmentIndex.None, main = EquipmentIndex.None;
        for (EquipmentIndex i = 0; i < EquipmentIndex.ExtraWeaponSlot; i++)
        {
            ItemObject item = a.SpawnEquipment[i].Item;
            if (item == null) continue;
            if (item.ItemType == ItemObject.ItemTypeEnum.Shield) shield = i; else if (main == EquipmentIndex.None) main = i;
        }
        if (shield != EquipmentIndex.None) Wield(a, shield);
        if (main != EquipmentIndex.None) Wield(a, main);
        if (b.Main == EquipmentIndex.None) for (EquipmentIndex i = 0; i < EquipmentIndex.ExtraWeaponSlot; i++) if (!a.Equipment[i].IsEmpty && !InOffHand(a.Equipment[i])) { b.Main = i; break; }
    }

    static void Receive(byte[] data)
    {
        object message = _serializer.Deserialize(data);
        typeof(MessageBroker).GetMethod("Publish").MakeGenericMethod(message.GetType()).Invoke(MessageBroker.Instance, new[] { null, message });
    }

    // ----- What Coop sends with every move: what is in his hands. The other PC makes the move only if its copy has the same. -----

    static void Acts()
    {
        foreach (CoopAgentInfo info in _registry.GetAgents(_me))
        {
            if (!info.Agent.IsActive()) continue;
            using var stream = new MemoryStream();
            ProtoBuf.Serializer.Serialize(stream, new AgentEquipmentData(info.Agent));
            Say("ACT " + info.AgentId + " " + Convert.ToBase64String(stream.ToArray()));
        }
    }

    static void Act(Guid id, byte[] data)
    {
        var equipment = ProtoBuf.Serializer.Deserialize<AgentEquipmentData>(new MemoryStream(data));
        Say("OUT " + ((bool)typeof(AgentEquipmentData).GetMethod("TryApplyForAction", Any).Invoke(equipment, new object[] { By(id) }) ? "moves" : "stuck"));
    }

    /// <summary>A soldier of this PC hits the copy of another PC's soldier. "ghost": he is one Coop doesn't know.</summary>
    static void GhostHit(Guid victim, string who)
    {
        Agent by = _mission.AllAgents.First(a => Bodies[a].Controller == AgentControllerType.AI && a.Team == _attackers && _registry.TryGetAgentInfo(a, out _) == (who != "ghost"));
        MessageBroker.Instance.Publish(null, new BattlePuppetHit(By(victim), by, new Blow(by.Index) { InflictedDamage = 40, VictimBodyPart = BoneBodyPartType.Chest }, default));
        for (int i = 0; i < 4; i++) _router.Tick(0.05f);
    }

    /// <summary>A player left and this PC takes over his soldiers: what Coop's migrator does to each of them.</summary>
    static void Adopt(string from)
    {
        foreach (CoopAgentInfo info in _registry.GetAgents(from).ToList())
        {
            if (!_registry.TryTransferAuthority(_me, info.AgentId)) throw new InvalidOperationException("no transfer");
            if (info.Agent.IsActive()) info.Agent.Controller = AgentControllerType.AI;
        }
    }
}
