// One player's PC, as a process of its own. Real: Cleave Dismemberment with its rules and geometry, the game's blow handling
// (Agent.RegisterBlow, Mission.OnAgentHit), Coop's interception of blows, damage router, death reporter, death applier, agent registry,
// message broker and serializer, Harmony, and this module started by its own loader. Made up: the engine behind the game's classes
// (positions, skeletons, sounds), the socket, and the making of meshes: a cut is looked at just before the mod would make it.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Autofac;
using Common;
using Common.Messaging;
using Common.Serialization;
using GameInterface;
using GameInterface.Services.Entity;
using GameInterface.Services.MapEvents;
using HarmonyLib;
using LiteNetLib;
using Missions;
using Missions.Agents;
using Missions.Agents.Handlers;
using Missions.Battles;
using Missions.Missiles.Handlers;
using Missions.Services.Network;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.DotNet;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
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

class Man
{
    public string Name; public Guid Id; public string Owner; public Vec3 At; public float Yaw; public AgentState State = AgentState.Active;
    public Agent Agent; public AgentControllerType Controller; public MBAgentVisuals Visuals; public Skeleton Bones; public GameEntity Entity; public readonly List<string> Done = new();
}

/// <summary>Where Coop's own battle behavior hears of a death.</summary>
class CoopSide : MissionBehavior
{
    public IAgentDeathReporter Reporter;
    public override MissionBehaviorType BehaviorType => MissionBehaviorType.Other;
    public override void OnAgentRemoved(Agent a, Agent b, AgentState s, KillingBlow k) => Reporter.OnAgentRemoved(a, b, s, k);
}

static class Pc
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    public static readonly Dictionary<string, Man> Men = new();
    static readonly Dictionary<object, Man> Of = new(ReferenceEqualityComparer.Instance);
    static readonly Harmony H = new("test.engine");
    static string _me;
    static Vec3 _camera;
    static Mission _mission;
    static MissionBehavior _cleave;
    static Type _cleaveType;
    static Assembly _mod;
    static IBattleDamageRouter _router;
    static ProtoBufSerializer _serializer;
    static NetworkAgentRegistry _registry;
    static readonly Dictionary<string, NetPeer> Peers = new();
    static readonly List<string> Struck = new();
    static TextWriter _out;

    static void Say(string line) { _out.WriteLine("#" + line); _out.Flush(); }
    static object Get(object of, string field) => Field(of.GetType(), field).GetValue(of);
    static void Set(object of, string field, object value) => Field(of.GetType(), field).SetValue(of, value);
    static FieldInfo Field(Type type, string name)
    {
        for (Type t = type; t != null; t = t.BaseType) { FieldInfo f = t.GetField(name, Any | BindingFlags.DeclaredOnly) ?? t.GetField("<" + name + ">k__BackingField", Any | BindingFlags.DeclaredOnly); if (f != null) return f; }
        throw new MissingFieldException(type.Name, name);
    }
    static ulong _pointer = 1000;
    static T Raw<T>()
    {
        var o = RuntimeHelpers.GetUninitializedObject(typeof(T));
        GC.SuppressFinalize(o);
        if (o is NativeObject) Set(o, "Pointer", new UIntPtr(++_pointer));
        return (T)o;
    }

    public static void Run(string name)
    {
        _out = Console.Out;
        Console.SetOut(Console.Error);
        _me = name;
        GameThread.Instance.MarkGameThread();
        for (string line; (line = Console.In.ReadLine()) != null;)
        {
            try { Do(line.Split(' ')); }
            catch (Exception e) { Say("ERR " + line.Split(' ')[0] + ": " + e.GetBaseException().ToString().Replace("\r", "").Replace("\n", " | ")); }
            Say("END");
        }
    }

    static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    static void Do(string[] c)
    {
        switch (c[0])
        {
            case "start": Start(c[1] == "patched", c.Skip(2).ToArray()); break;
            case "man": Add(c[1], Guid.Parse(c[2]), c[3], new Vec3(F(c[4]), F(c[5])), F(c[6]), c.Length > 7 && c[7] == "hero"); break;
            case "camera": _camera = new Vec3(F(c[1]), F(c[2]), 1.7f); break;
            case "config": { object config = Get(_cleave, "_config"); FieldInfo f = Field(config.GetType(), c[1]); f.SetValue(config, Convert.ChangeType(c[2], f.FieldType, CultureInfo.InvariantCulture)); break; }
            case "told": { object config = Get(_cleave, "_config"); Say("OUT " + Convert.ToString(Get(config, c[1]), CultureInfo.InvariantCulture)); break; }
            case "setting": Module("Settings").GetField(c[1], Any).SetValue(null, bool.Parse(c[2])); break;
            case "tick": Tick(F(c[1])); break;
            case "clock": { Type m = Module("Mirror"); if (m != null) Field(m, "ClockOffset").SetValue(null, (long)Field(m, "ClockOffset").GetValue(null) + long.Parse(c[1])); break; }
            case "strike": Strike(Men[c[1]], Men[c[2]], c[3], int.Parse(c[4])); break;
            case "weapon": Set(Men[c[1]].Agent.Equipment[0].Item.PrimaryWeapon, "WeaponClass", Enum.Parse<WeaponClass>(c[2])); break;
            case "recv": Receive(c[1] == "relay" ? Peers["server"] : Peers[c[1]], Convert.FromBase64String(c[2])); break;
            case "jobs": Jobs(); break;
            case "clear": foreach (string f in new[] { "_jobs", "_crushJobs", "_splitJobs", "_woundJobs", "_dentJobs" }) { object l = Get(_cleave, f); l.GetType().GetMethod("Clear").Invoke(l, null); } Set(_cleave, "_job", null); Struck.Clear(); break;
            case "deaths": Say("OUT " + string.Join(",", Struck)); break;
            case "done": Say("OUT " + string.Join(",", Men[c[1]].Done)); break;
            case "state": Say("OUT " + Men[c[1]].State + " " + Men[c[1]].Agent.Health); break;
            case "aftermath": _cleaveType.GetMethod("Aftermath", Any).Invoke(_cleave, new[] { Men[c[1]].Agent, Limb(c[2].Replace('_', ' ')) }); break;
            case "losehand":
                {
                    Type lost = _mod.GetType("DismembermentTest.LostHand");
                    object made = lost.GetMethods(Any).Single(m => m.Name == "Lose" && m.GetParameters().Length == 5).Invoke(null, new object[] { Men[c[1]].Agent, Limb("right arm"), Enum.ToObject(lost.GetNestedType("AmputeeMode", Any), 2), null, true });
                    Say("OUT " + (made == null ? "nothing" : "lost"));
                    break;
                }
            case "end": _cleaveType.GetMethod("OnEndMissionInternal", Any); Module("Mirror")?.GetMethod("Ended", Any).Invoke(null, new object[] { _cleave }); break;
            case "raw": Raw(c); break;
            default: throw new ArgumentException(c[0]);
        }
    }

    static object Limb(string name) => _mod.GetType("DismembermentTest.Limb").GetMethod("Named", Any).Invoke(null, new object[] { name });
    static Type Module(string name) => AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "DismembermentCoopCompat.Core")?.GetType("DismembermentCoopCompat." + name, true);

    // ----- The engine -----

    static void Patch(MethodBase method, string with) => H.Patch(method ?? throw new MissingMethodException(with), new HarmonyMethod(typeof(Pc).GetMethod(with, Any)));
    static MethodInfo G(Type t, string property) => t.GetProperty(property, Any).GetGetMethod(true);
    static bool State(Agent __instance, ref AgentState __result) { __result = Of[__instance].State; return false; }
    static bool Position(Agent __instance, ref Vec3 __result) { __result = Of[__instance].At; return false; }
    static bool Flags(ref AgentFlag __result) { __result = AgentFlag.IsHumanoid | AgentFlag.CanAttack; return false; }
    static bool Controls(Agent __instance, ref AgentControllerType __result) { __result = Of[__instance].Controller; return false; }
    static bool Visuals(Agent __instance, ref MBAgentVisuals __result) { __result = Of[__instance].Visuals; return false; }
    static bool FrameOf(Agent __instance, ref MatrixFrame __result) { __result = Frame(Of[__instance]); return false; }
    static bool Null(ref object __result) { __result = null; return false; }
    static bool Zero(ref Vec3 __result) { __result = Vec3.Zero; return false; }
    static bool One(ref float __result) { __result = 1f; return false; }
    static bool Bare(ref float __result) { __result = 0f; return false; }
    static bool Yes(ref bool __result) { __result = true; return false; }
    static bool No(ref bool __result) { __result = false; return false; }
    static bool Skip() => false;
    static bool Find(int agentId, ref Agent __result) { __result = Men.Values.FirstOrDefault(m => m.Agent.Index == agentId)?.Agent; return false; }
    static bool Hundred(ref int __result) { __result = 100; return false; }
    static bool Camera(ref Vec3 __result) { __result = _camera; return false; }
    static bool Bones(MBAgentVisuals __instance, ref Skeleton __result) { __result = Of[__instance].Bones; return false; }
    static bool EntityOf(MBAgentVisuals __instance, ref GameEntity __result) { __result = Of[__instance].Entity; return false; }
    static bool VisualFrame(MBAgentVisuals __instance, ref MatrixFrame __result) { __result = Frame(Of[__instance]); return false; }
    static bool EntityFrame(GameEntity __instance, ref MatrixFrame __result) { __result = Frame(Of[__instance]); return false; }
    static bool RealBone(HumanBone __0, ref sbyte __result) { __result = (sbyte)__0; return false; }
    static bool BoneCount(ref sbyte __result) { __result = 28; return false; }
    static bool ParentBone(sbyte __0, ref sbyte __result) { __result = Parents[__0]; return false; }
    static bool BoneFrame(sbyte __0, ref MatrixFrame __result) { __result = Rest(__0); return false; }
    static bool BoneName(ref string __result) { __result = "human_skeleton"; return false; }
    static bool Race(ref int __result) { __result = 0; return false; }
    static bool Death(Agent man, object kind, char from, ref bool __result) { Struck.Add(Of[man].Name + ":" + kind); __result = true; return false; }
    static bool Drop(Agent __instance) { Of[__instance].Done.Add("drop"); return false; }
    static bool Wield(ref EquipmentIndex __result) { __result = EquipmentIndex.Weapon0; return false; }
    static bool Unequip(Agent __instance) { Of[__instance].Done.Add("unequip"); return false; }
    static bool FlagsSet(Agent __instance) { Of[__instance].Done.Add("flags"); return false; }

    /// <summary>What the engine does with Agent.Die: the man is down and every behavior of the mission is told.</summary>
    static bool Die(Agent __instance, Blow b)
    {
        Man man = Of[__instance];
        __instance.Health = 0f;
        AgentState state = AgentState.Killed;
        if (BattleSpawnGate.TryGetReplicatedDeathState(__instance, out AgentState told)) state = told;
        Agent by = Men.Values.FirstOrDefault(m => m.Agent.Index == b.OwnerId)?.Agent;
        var killing = new KillingBlow(b, Vec3.Zero, Vec3.Zero, -1, 0);
        man.State = state;
        foreach (MissionBehavior behavior in _mission.MissionBehaviors) behavior.OnAgentRemoved(__instance, by, state, killing);
        return false;
    }

    static readonly sbyte[] Parents = new sbyte[28];
    static readonly Vec3[] Joint = new Vec3[28];

    static void MakeSkeleton()
    {
        void B(HumanBone bone, HumanBone parent, float x, float y, float z) { Parents[(int)bone] = (sbyte)parent; Joint[(int)bone] = new Vec3(x, y, z); }
        B(HumanBone.Abdomen, HumanBone.Invalid, 0, 0, 1.00f);
        B(HumanBone.Spine1, HumanBone.Abdomen, 0, 0, 1.10f); B(HumanBone.Spine2, HumanBone.Spine1, 0, 0, 1.20f); B(HumanBone.Thorax, HumanBone.Spine2, 0, 0, 1.32f);
        B(HumanBone.Neck, HumanBone.Thorax, 0, 0, 1.48f); B(HumanBone.Head, HumanBone.Neck, 0, 0, 1.573f);
        foreach (int s in new[] { -1, 1 })
        {
            bool l = s < 0;
            B(l ? HumanBone.ThighL : HumanBone.ThighR, HumanBone.Abdomen, s * 0.10f, 0, 0.94f); B(l ? HumanBone.CalfL : HumanBone.CalfR, l ? HumanBone.ThighL : HumanBone.ThighR, s * 0.11f, 0.01f, 0.52f);
            B(l ? HumanBone.FootL : HumanBone.FootR, l ? HumanBone.CalfL : HumanBone.CalfR, s * 0.11f, 0, 0.09f); B(l ? HumanBone.ToeL : HumanBone.ToeR, l ? HumanBone.FootL : HumanBone.FootR, s * 0.11f, 0.14f, 0.02f);
            B(l ? HumanBone.ShoulderL : HumanBone.ShoulderR, HumanBone.Thorax, s * 0.05f, 0, 1.44f); B(l ? HumanBone.UpperarmL : HumanBone.UpperarmR, l ? HumanBone.ShoulderL : HumanBone.ShoulderR, s * 0.18f, 0, 1.43f);
            B(l ? HumanBone.UpperarmTwist1L : HumanBone.UpperarmTwist1R, l ? HumanBone.UpperarmL : HumanBone.UpperarmR, s * 0.30f, 0, 1.43f); B(l ? HumanBone.ForearmL : HumanBone.ForearmR, l ? HumanBone.UpperarmL : HumanBone.UpperarmR, s * 0.46f, 0, 1.43f);
            B(l ? HumanBone.Forearm1L : HumanBone.Forearm1R, l ? HumanBone.ForearmL : HumanBone.ForearmR, s * 0.58f, 0, 1.43f); B(l ? HumanBone.HandL : HumanBone.HandR, l ? HumanBone.ForearmL : HumanBone.ForearmR, s * 0.72f, 0, 1.43f);
            B(l ? HumanBone.ItemL : HumanBone.ItemR, l ? HumanBone.HandL : HumanBone.HandR, s * 0.80f, 0, 1.43f);
        }
    }

    static MatrixFrame Rest(sbyte bone) { MatrixFrame f = MatrixFrame.Identity; f.origin = Joint[bone]; return f; }
    static MatrixFrame Frame(Man man) { MatrixFrame f = MatrixFrame.Identity; f.rotation.RotateAboutUp(man.Yaw); f.origin = man.At; return f; }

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
        MakeSkeleton();
        Silence(typeof(NativeObject).Assembly.GetType("TaleWorlds.DotNet.LibraryApplicationInterface", true));
        Silence(typeof(Scene).Assembly.GetType("TaleWorlds.Engine.EngineApplicationInterface", true));
        Silence(typeof(Mission).Assembly.GetType("TaleWorlds.MountAndBlade.MBAPI", true));
        Type a = typeof(Agent), v = typeof(MBAgentVisuals), s = typeof(Skeleton);
        Patch(G(a, "State"), nameof(State)); Patch(G(a, "Position"), nameof(Position)); Patch(a.GetMethod("GetAgentFlags"), nameof(Flags)); Patch(G(a, "Controller"), nameof(Controls));
        Patch(G(a, "AgentVisuals"), nameof(Visuals)); Patch(G(a, "MountAgent"), nameof(Null)); Patch(G(a, "RiderAgent"), nameof(Null)); Patch(G(a, "Formation"), nameof(Null)); Patch(G(a, "Frame"), nameof(FrameOf));
        Patch(G(a, "LookDirection"), nameof(Zero)); Patch(G(a, "Velocity"), nameof(Zero)); Patch(a.GetMethod("IsFadingOut"), nameof(No)); Patch(a.GetMethod("HandleBlowAux", Any), nameof(Skip)); Patch(a.GetMethod("Die"), nameof(Die));
        Patch(a.GetMethod("IsInWater"), nameof(No)); Patch(a.GetMethod("IsOnLand"), nameof(Yes)); Patch(a.GetMethod("GetCurrentAnimationFlag"), nameof(NoFlags)); Patch(a.GetMethod("CheckToDropFlaggedItem", Any), nameof(Skip));
        Patch(a.GetMethod("GetBaseArmorEffectivenessForBodyPart"), nameof(Bare)); Patch(a.GetMethod("DropItem"), nameof(Drop)); Patch(a.GetMethod("GetPrimaryWieldedItemIndex"), nameof(Wield)); Patch(a.GetMethod("GetOffhandWieldedItemIndex"), nameof(Wield));
        Patch(a.GetMethod("RemoveEquippedWeapon"), nameof(Unequip)); Patch(a.GetMethod("SetAgentFlags"), nameof(FlagsSet)); Patch(G(a, "IsUsingGameObject"), nameof(No));
        Patch(typeof(Mission).GetMethod("FindAgentWithIndex"), nameof(Find)); Patch(G(typeof(Mission), "PlayerTeam"), nameof(Null)); Patch(G(typeof(Mission), "DamageToPlayerMultiplier"), nameof(One));
        Patch(G(typeof(WeaponComponentData), "RelevantSkill"), nameof(Null)); Patch(G(typeof(DefaultSkills), "Athletics"), nameof(Null)); Patch(typeof(CharacterObject).GetMethod("GetSkillValue"), nameof(Hundred));
        Patch(G(typeof(Scene), "LastFinalRenderCameraPosition"), nameof(Camera));
        Patch(v.GetMethod("IsValid"), nameof(Yes)); Patch(v.GetMethod("GetSkeleton"), nameof(Bones)); Patch(v.GetMethod("GetEntity"), nameof(EntityOf)); Patch(v.GetMethod("GetGlobalFrame"), nameof(VisualFrame)); Patch(v.GetMethod("GetRealBoneIndex"), nameof(RealBone));
        Patch(typeof(GameEntity).GetMethod("GetGlobalFrame"), nameof(EntityFrame));
        Patch(s.GetMethod("GetBoneCount"), nameof(BoneCount)); Patch(s.GetMethod("GetParentBoneIndex"), nameof(ParentBone)); Patch(s.GetMethod("GetName"), nameof(BoneName)); Patch(s.GetMethod("GetBoneName"), nameof(BoneName));
        Patch(s.GetMethods(Any).Single(m => m.Name == "GetBoneEntitialFrame" && m.GetParameters().Length == 1 && m.ReturnType == typeof(MatrixFrame)), nameof(BoneFrame)); Patch(s.GetMethod("GetBoneEntitialRestFrame", new[] { typeof(sbyte) }), nameof(BoneFrame));
        Patch(typeof(TaleWorlds.Core.FaceGen).GetMethod("GetRaceOrDefault"), nameof(Race));
    }

    static bool NoFlags(ref AnimFlags __result) { __result = 0; return false; }

    // ----- The PC -----

    static void Start(bool patched, string[] players)
    {
        Engine();
        string cleave = Path.Combine(Boot.Value("CLEAVE_BIN"), "CleaveDismemberment.dll");
        _mod = Assembly.LoadFrom(cleave);
        _cleaveType = _mod.GetType("CleaveDismemberment.Cleave", true);
        foreach (string slow in new[] { "Work", "ReadAhead", "TickParts", "TickWatch", "TickFarCull", "TickCorpses", "TickFaces", "TickRecheckLods", "HurryHalf", "HurryMine", "Heavy" }) Patch(_cleaveType.GetMethod(slow, Any), nameof(Skip));
        foreach (string never in new[] { "TickSplit", "StepCrush", "TickWound", "TickDent", "AtAnEdge" }) Patch(_cleaveType.GetMethod(never, Any), nameof(No));
        Patch(_cleaveType.GetMethod("Upright", Any), nameof(Yes));
        Type gore = _mod.GetType("DismembermentTest.Gore"), moves = _mod.GetType("DismembermentTest.Moves");
        Patch(gore.GetMethod("Tick", Any), nameof(Skip)); Patch(gore.GetMethod("DetailTo", Any), nameof(Skip));
        foreach (string t in new[] { "Wound", "Dents", "Crush", "Mouth", "Deck", "Later" }) foreach (MethodInfo m in _mod.GetType("DismembermentTest." + t).GetMethods(Any | BindingFlags.DeclaredOnly).Where(m => (m.Name == "Tick" || m.Name == "NewFrame") && m.ReturnType == typeof(void))) Patch(m, nameof(Skip));
        Patch(moves.GetMethod("Struck", Any), nameof(Death)); Patch(moves.GetMethod("LetGo", Any), nameof(Skip)); Patch(moves.GetMethod("Ends", Any), nameof(No)); Patch(moves.GetMethod("Tick", Any), nameof(Skip)); Patch(moves.GetMethod("Halved", Any), nameof(No)); Patch(moves.GetMethod("Give", Any), nameof(No));

        // The module itself, by its own loader in the game's order: the main menu first, Coop's patches when the player joins, then the battle
        MBSubModuleBase submodule = null;
        if (patched)
        {
            submodule = (MBSubModuleBase)Activator.CreateInstance(Assembly.LoadFrom(Boot.Value("MODULE_DLL")).GetType("DismembermentCoopCompat.SubModule", true));
            submodule.GetType().GetMethod("OnSubModuleLoad", Any).Invoke(submodule, null);
            submodule.GetType().GetMethod("OnBeforeInitialModuleScreenSetAsRoot", Any).Invoke(submodule, null);
            submodule.OnMissionBehaviorInitialize(null);
            Say("OUT early " + Hooks());
        }

        // Coop
        new GameInterface.Surrogates.SurrogateCollection();
        // Coop looks through all its DLLs for message types. Here some of the game's view DLLs are missing for that, so they are named.
        var types = new SerializableTypeMapper();
        types.AddTypes(new[] { typeof(Missions.Messages.NetworkApplyBattleDamage), typeof(Missions.Messages.NetworkBattleAgentDied) });
        _serializer = new ProtoBufSerializer(types);
        IControllerIdProvider ids = Fake.Of<IControllerIdProvider>((m, _) => m.Name == "get_ControllerId" ? _me : null);
        _registry = new NetworkAgentRegistry(ids);
        foreach (string p in players.Append("server")) Peers[p] = Raw<NetPeer>();
        IMissionContext context = Fake.Of<IMissionContext>((m, x) =>
        {
            if (m.Name == "get_ControllersInMission") return players.Where(p => p != _me).ToArray();
            if (m.Name != "TryGetPeer") return null;
            bool known = Peers.TryGetValue((string)x[0], out NetPeer peer) && (string)x[0] != "server" && !Relayed.Contains((string)x[0]);
            x[1] = known ? peer : null;
            return known;
        });
        IBattleNetwork network = Fake.Of<IBattleNetwork>((m, x) => { if (m.Name == "SendAll" && x.Length == 1) Say("MSG " + x[0].GetType().Name + " " + Convert.ToBase64String(_serializer.Serialize(x[0]))); return null; });
        var builder = new ContainerBuilder();
        builder.RegisterInstance(types).As<ISerializableTypeMapper>(); builder.RegisterInstance(_registry).As<INetworkAgentRegistry>(); builder.RegisterInstance(ids).As<IControllerIdProvider>(); builder.RegisterInstance(context).As<IMissionContext>(); builder.RegisterInstance(network).As<IBattleNetwork>();
        ContainerProvider.SetContainer(builder.Build());
        IMissileHandler missiles = Fake.Of<IMissileHandler>((_, __) => null);
        ICombatHitPresentationHandler blood = new NoBlood();
        ICoopMissionComponent component = Fake.Of<ICoopMissionComponent>((m, _) => m.Name == "get_AgentRegistry" ? _registry : m.Name == "get_MissileHandler" ? missiles : m.Name == "get_CombatHitPresentationHandler" ? blood : null);
        IBattleSession session = Fake.Of<IBattleSession>((m, _) => m.Name == "get_OwnControllerId" ? _me : m.ReturnType == typeof(bool) ? true : null);
        var relay = Fake.Of<Common.Network.INetwork>((_, __) => null);
        var casualties = new CasualtyAttributionMap();
        IPuppetMountStateRepairer mounts = Fake.Of<IPuppetMountStateRepairer>((_, __) => null);
        _router = new BattleDamageRouter(network, MessageBroker.Instance, component, session, new GuardedHitWindow(MessageBroker.Instance), Fake.Of<IAgentNativeMountState>((_, __) => false), mounts, new BattleDamageDataMapper());
        _applier = new PuppetDeathApplier(MessageBroker.Instance, component, casualties, mounts);
        var coop = new CoopSide { Reporter = new AgentDeathReporter(network, relay, MessageBroker.Instance, component, session, casualties) };
        H.CreateClassProcessor(typeof(BattleSpawnGate).Assembly.GetType("GameInterface.Services.MapEvents.Patches.BattleBlowInterceptPatch", true)).Patch();
        H.CreateClassProcessor(typeof(BattleDamageRouter).Assembly.GetType("Missions.Agents.Patches.AgentDropPatch", true)).Patch();

        // The battle
        _mission = Raw<Mission>();
        Set(_mission, "MissionBehaviors", new List<MissionBehavior>());
        foreach (string list in new[] { "_allAgents", "_activeAgents" }) { ConstructorInfo make = Field(typeof(Mission), list).FieldType.GetConstructors(Any).First(x => !x.IsStatic); Set(_mission, list, make.Invoke(make.GetParameters().Select(x => x.ParameterType == typeof(int) ? (object)64 : x.ParameterType.IsValueType ? Activator.CreateInstance(x.ParameterType) : null).ToArray())); }
        Set(_mission, "_missilesList", Activator.CreateInstance(Field(typeof(Mission), "_missilesList").FieldType, true));
        Set(_mission, "_missilesDictionary", Activator.CreateInstance(Field(typeof(Mission), "_missilesDictionary").FieldType, true));
        Set(_mission, "Scene", Raw<Scene>());
        typeof(Mission).GetProperty("Current").GetSetMethod(true).Invoke(null, new object[] { _mission });
        _cleave = (MissionBehavior)Activator.CreateInstance(_cleaveType, true);
        foreach (MissionBehavior b in new[] { coop, _cleave }) { _mission.MissionBehaviors.Add(b); typeof(MissionBehavior).GetProperty("Mission").GetSetMethod(true).Invoke(b, new object[] { _mission }); }
        Set(_cleave, "_ready", true);
        BattleSpawnGate.BeginBattle("battle");
        if (submodule != null) { submodule.OnMissionBehaviorInitialize(_mission); Say("OUT hooks " + Hooks()); }
    }

    static int Hooks() => Harmony.GetAllPatchedMethods().Count(m => Harmony.GetPatchInfo(m).Owners.Contains("siamsecretsauce.DismembermentCoopCompat"));

    public static readonly HashSet<string> Relayed = new();
    static IPuppetDeathApplier _applier;

    class NoBlood : ICombatHitPresentationHandler
    {
        public void BroadcastAcceptedMeleeBlood(Agent a, Agent b, in Blow c, in AttackCollisionData d) { }
        public void PresentRoutedMeleeBlood(Agent a, Agent b, in Blow c, in AttackCollisionData d, string e) { }
        public void Dispose() { }
    }

    static int _index;

    static void Add(string name, Guid id, string owner, Vec3 at, float yaw, bool hero)
    {
        var man = new Man { Name = name, Id = id, Owner = owner, At = at, Yaw = yaw, Agent = Raw<Agent>(), Visuals = Raw<MBAgentVisuals>(), Bones = Raw<Skeleton>(), Entity = Raw<GameEntity>() };
        bool mine = owner == _me;
        man.Controller = !mine ? AgentControllerType.None : hero ? AgentControllerType.Player : AgentControllerType.AI;
        Set(man.Agent, "Index", ++_index * 3 + _me[0]);   // every PC numbers its agents differently
        Set(man.Agent, "_health", 100f); Set(man.Agent, "HealthLimit", 100f); Set(man.Agent, "BaseHealthLimit", 100f);
        Set(man.Agent, "Mission", _mission); Set(man.Agent, "_components", new MBList<AgentComponent>());
        { object last = Get(man.Agent, "_lastHitInfo"); last.GetType().GetMethod("Initialize").Invoke(last, null); Set(man.Agent, "_lastHitInfo", last); }
        Set(man.Agent, "SpawnEquipment", new Equipment()); Set(man.Agent, "Monster", Raw<Monster>());
        var equipment = new MissionEquipment();
        ((MissionWeapon[])Get(equipment, "_weaponSlots"))[0] = Sword();
        Set(man.Agent, "Equipment", equipment);
        CharacterObject character = Raw<CharacterObject>();
        if (hero)
        {
            Hero h = Raw<Hero>();
            Set(character, "_heroObject", h);
            object marks = typeof(GameInterface.Services.Players.PlayerManager).GetField("PlayerObjects", Any).GetValue(null);
            Type info = marks.GetType().GetGenericArguments()[1];
            marks.GetType().GetMethod("Add").Invoke(marks, new object[] { h, RuntimeHelpers.GetUninitializedObject(info) });
            if (mine) Set(_mission, "_mainAgent", man.Agent);
        }
        Set(man.Agent, "_character", character);
        foreach (object o in new object[] { man.Agent, man.Visuals, man.Bones, man.Entity }) Of[o] = man;
        Men[name] = man;
        if (!_registry.TryRegisterAgent(owner, id, man.Agent)) throw new InvalidOperationException("not registered");
    }

    static WeaponComponentData Usage(ItemObject item, WeaponClass kind, string property = "SwingDamageType")
    {
        var usage = new WeaponComponentData(item, kind, WeaponFlags.MeleeWeapon);
        Set(usage, "SwingSpeed", 95);
        return usage;
    }

    static MissionWeapon Sword()
    {
        var item = new ItemObject("sword");
        var weapon = new WeaponComponent(item);
        weapon.AddWeapon(Usage(item, WeaponClass.OneHandedSword), null);
        Set(item, "ItemComponent", weapon); Set(item, "Weight", 1.4f);
        return new MissionWeapon(item, null, null);
    }

    static (sbyte Bone, BoneBodyPartType Part, Vec3 At, Vec3 Swing, Vec3 Up) Place(string where) => where switch
    {
        // on the body, x to his right, y forward: the blade's line stands across the limb
        "forearm" => ((sbyte)HumanBone.ForearmL, BoneBodyPartType.ArmLeft, new Vec3(-0.60f, 0.03f, 1.45f), new Vec3(0.1f, -0.2f, -1f), new Vec3(0f, 1f, 0f)),
        "thigh" => ((sbyte)HumanBone.ThighR, BoneBodyPartType.Legs, new Vec3(0.15f, 0.05f, 0.75f), new Vec3(-1f, 0f, -0.15f), new Vec3(0f, 1f, 0f)),
        "head" => ((sbyte)HumanBone.Head, BoneBodyPartType.Head, new Vec3(0.07f, 0.02f, 1.68f), new Vec3(-1f, 0f, 0.1f), new Vec3(0f, 1f, 0f)),
        "belly" => ((sbyte)HumanBone.Abdomen, BoneBodyPartType.Abdomen, new Vec3(0.05f, 0.12f, 1.08f), new Vec3(-1f, -0.1f, 0f), new Vec3(0f, 1f, 0f)),
        _ => throw new ArgumentException(where)
    };

    /// <summary>A sword blow, or with "mace:" or "axe:" before the place a mace or a thrown axe.</summary>
    static void Strike(Man by, Man victim, string where, int damage)
    {
        string with = where.Contains(':') ? where.Split(':')[0] : "sword";
        var (bone, part, at, swing, up) = Place(where.Split(':').Last());
        MatrixFrame frame = Frame(victim);
        ItemObject item = by.Agent.Equipment[0].Item;
        bool missile = with == "axe";
        DamageTypes type = with == "mace" ? DamageTypes.Blunt : DamageTypes.Cut;
        var blow = new Blow(by.Agent.Index) { InflictedDamage = damage, BoneIndex = bone, VictimBodyPart = part, StrikeType = StrikeType.Swing, DamageType = type, BlowFlag = BlowFlags.NoSound, BaseMagnitude = 100f,
            GlobalPosition = frame.TransformToParent(in at), SwingDirection = frame.rotation.TransformToParent(swing.NormalizedCopy()), Direction = frame.rotation.TransformToParent(swing.NormalizedCopy()) };
        blow.WeaponRecord.FillAsMeleeBlow(item, item.PrimaryWeapon, 0, -1);
        if (missile)
        {
            var axe = new ItemObject("axe");
            var weapon = new WeaponComponent(axe);
            weapon.AddWeapon(Usage(axe, WeaponClass.ThrowingAxe), null);
            Set(axe, "ItemComponent", weapon); Set(axe, "Weight", 0.8f);
            Mission.Missile flying = Raw<Mission.Missile>();
            Set(flying, "Weapon", new MissionWeapon(axe, null, null)); Set(flying, "Index", 7);
            ((IDictionary)Get(_mission, "_missilesDictionary"))[7] = flying;
            blow.WeaponRecord.FillAsMissileBlow(axe, axe.PrimaryWeapon, 7, -1, at, at, frame.rotation.TransformToParent(new Vec3(-20f, 3f, 0f)));
        }
        AttackCollisionData hit = AttackCollisionData.GetAttackCollisionDataForDebugPurpose(false, false, false, true, false, missile, false, false, false, false, false, false, CombatCollisionResult.StrikeAgent,
            missile ? 7 : 0, (int)StrikeType.Swing, (int)type, bone, part, -1, Agent.UsageDirection.AttackLeft, -1, CombatHitResultFlags.NormalHit, 0.4f, 0.8f, 0f, 0f, 0f, 0f, 0f, 0f,
            frame.rotation.TransformToParent(in up), Vec3.Zero, blow.GlobalPosition, Vec3.Zero, Vec3.Zero, Vec3.Zero, Vec3.Up);
        victim.Agent.RegisterBlow(blow, in hit);
    }

    static void Tick(float seconds)
    {
        for (float done = 0; done < seconds - 0.001f; done += 0.05f)
        {
            Set(_mission, "_cachedMissionTime", _mission.CurrentTime + 0.05f);
            _router.Tick(0.05f);
            _applier.DrainPendingDeaths();
            _cleave.OnMissionTick(0.05f);
        }
        if (!(bool)Get(Get(_cleave, "_config"), "Enabled")) Say("ERR the mod switched itself off, see its log");
    }

    static void Receive(NetPeer from, byte[] data)
    {
        object message = _serializer.Deserialize(data);
        typeof(MessageBroker).GetMethod("Publish").MakeGenericMethod(message.GetType()).Invoke(MessageBroker.Instance, new[] { from, message });
    }

    /// <summary>A message with the given fields, made by hand: "raw Kind man living base64".</summary>
    static void Raw(string[] c)
    {
        Type t = Module("Net.DccInjury");
        object m = Activator.CreateInstance(t);
        void P(string n, object x) => t.GetProperty(n).SetValue(m, x);
        P("Protocol", 1); P("Kind", int.Parse(c[1])); P("Man", Men[c[2]].Id.ToByteArray()); P("Living", bool.Parse(c[3])); P("Data", Convert.FromBase64String(c[4]));
        Say("OUT " + Convert.ToBase64String(_serializer.Serialize(m)));
    }

    // ----- What the mod is about to do to whom -----

    static string N(object o) => o is Vec3 v ? N(v.x) + "/" + N(v.y) + "/" + N(v.z) : o is float f ? f.ToString("0.0000", CultureInfo.InvariantCulture) : Convert.ToString(o, CultureInfo.InvariantCulture);
    static string Part(object of, params string[] fields) => string.Join(" ", fields.Select(f => f + "=" + N(Get(of, f))));
    static string Name(object agent) => agent == null ? "nobody" : Of[agent].Name;

    static void Jobs()
    {
        var limbs = new List<object>();
        object now = Get(_cleave, "_job");
        if (now != null) limbs.Add(now);
        limbs.AddRange(((IEnumerable)Get(_cleave, "_jobs")).Cast<object>());
        foreach (object job in limbs)
        {
            object blow = Get(job, "Blow"), cut = Get(blow, "Cut");
            Say("JOB Cut " + Name(Get(Get(blow, "Body"), "Agent")) + " by " + Name(Get(blow, "Attacker")) + " living " + Get(blow, "Living") + " : " + Get(Get(cut, "Limb"), "Name") + " " + Part(cut, "At", "Tilt", "Way", "Point", "Normal") + " gone=" + string.Concat(((bool[])Get(cut, "Gone")).Select(g => g ? "1" : "0")) + " " + Part(blow, "Throw", "Part", "BloodIntensity"));
        }
        foreach (object job in (IEnumerable)Get(_cleave, "_crushJobs")) Say("JOB Crush " + Name(Get(Get(job, "Body"), "Agent")) + " by " + Name(Get(job, "By")) + " living False : " + Part(job, "At", "Way", "Throw", "Lies", "Force") + " " + Part(Get(job, "Smash"), "Kind", "Weight", "Skill", "RelDamage"));
        foreach (object job in (IEnumerable)Get(_cleave, "_splitJobs")) Say("JOB Split " + Name(Get(job, "Man")) + " by " + Name(Get(Get(job, "Blow"), "Attacker")) + " living False : " + Part(Get(job, "Order"), "What", "Chest", "Force", "At", "Swing", "Blade"));
        foreach (object job in (IEnumerable)Get(_cleave, "_woundJobs")) Say("JOB Wound " + Name(Get(job, "Man")) + " by " + Name(Get(job, "By")) + " living True : bone=" + Get(job, "Bone") + " " + Part(Get(job, "Order"), "Place", "At", "Way", "Blade", "From", "To", "Force", "With", "Stab", "Wide"));
        foreach (object job in (IEnumerable)Get(_cleave, "_dentJobs")) Say("JOB Dent " + Name(Get(job, "Man")) + " by " + Name(Get(job, "By")) + " living True : bone=" + Get(job, "Bone") + " " + Part(Get(job, "Order"), "Place", "At", "Way", "Lies", "Force", "With", "Soft"));
    }
}
