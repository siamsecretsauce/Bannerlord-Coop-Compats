using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using CombatAnimationsCoopCompat;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using Path = System.IO.Path;
using TaleWorlds.Library;
using TaleWorlds.ModuleManager;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

/// <summary>
/// Runs the mods' real DLLs, Coop's real DLLs and the game's real DLLs. Only the engine below them is a stand-in.
/// Arguments: "client" or "server", and "unpatched" for the check that the faults are there without the module.
/// </summary>
static class Tests
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static bool _patched;
    static int _failed, _faults;

    static void Ok(bool good, string what) { if (!good) _failed++; Console.WriteLine((good ? "  ok    " : "  FAIL  ") + what); }

    /// <summary>Something that has to be right with the module and wrong without it.</summary>
    static void Fixed(bool good, string what)
    {
        if (_patched) { Ok(good, what); return; }
        if (!good) _faults++;
        Ok(!good, "without the module this goes wrong: " + what);
    }

    static Type T(string name) { Type t = AccessTools.TypeByName(name); if (t == null) throw new TypeLoadException(name); return t; }
    static object Call(object on, string type, string method, params object[] a)
    {
        try { return AccessTools.DeclaredMethod(T(type), method).Invoke(on, a); }
        catch (TargetInvocationException e) { throw new InvalidOperationException(type + "." + method + ": " + e.InnerException, e.InnerException); }
    }

    public static int Run(string[] arguments)
    {
        _patched = !arguments.Contains("unpatched");
        FakeEngine.Install();
        foreach (string mod in new[] { "ArtemCore", "ArtemsCinematicCombat", "CombatAnimationOverhaul" }) Assembly.Load(new AssemblyName(mod));
        if (arguments.Contains("callers")) Callers(); else if (arguments.Contains("server")) Server(); else Client();
        Console.WriteLine(_failed == 0 ? "all passed" + (_patched ? "" : " (" + _faults + " faults shown)") : _failed + " FAILED");
        return _failed;
    }

    // ------------------------------------------------------------------ server

    static void Server()
    {
        string modules = Path.GetFullPath(Environment.GetEnvironmentVariable("SERVER_MODULES"));
        Ok(Log.OnServer, "the module knows that it was loaded by a server");
        LoadModuleList(modules);

        // The game's own code, in the game's order: first every module's list of engine data, then the modules start, then the engine asks.
        if (!_patched)
            foreach (string id in new[] { "RealisticCombatAdjustments", "ArtemsCinematicCombat", "CombatAnimationOverhaul", "CleaveDismemberment" })
            {
                XmlResource.MbprojXmls.Clear();
                XmlResource.GetMbprojxmls("Native"); XmlResource.GetMbprojxmls(id);
                var native = new HashSet<string>(Regex.Matches(File.ReadAllText(Path.Combine(modules, "Native/ModuleData/action_sets.xml")), "animation=\"([^\"]+)\"").Select(m => m.Groups[1].Value));
                string all = (string)Call(null, "TaleWorlds.MountAndBlade.Module", "CreateProcessedActionSetsXMLForNative");
                Console.WriteLine("        " + id + " alone: " + Regex.Matches(all, "animation=\"([^\"]+)\"").Select(m => m.Groups[1].Value).Where(x => !native.Contains(x)).Distinct().Count() + " different animations the server doesn't have");
            }
        XmlResource.MbprojXmls.Clear();
        foreach (string id in new[] { "Native", "RealisticCombatAdjustments", "ArtemsCinematicCombat", "CleaveDismemberment", "CombatAnimationOverhaul" }) XmlResource.GetMbprojxmls(id);
        int before = XmlResource.MbprojXmls.Count;
        Ok(before == 1 + 1 + 2 + 2 + 2 + 2, "the game has read the lists of all modules (" + before + " files)");
        if (_patched) AccessTools.Method(typeof(SubModule), "OnSubModuleLoad").Invoke(new SubModule(), null);
        string sets = (string)Call(null, "TaleWorlds.MountAndBlade.Module", "CreateProcessedActionSetsXMLForNative");
        string types = (string)Call(null, "TaleWorlds.MountAndBlade.Module", "CreateProcessedActionTypesXMLForNative");

        // A server has the animations of Native's DsAssetPackages and none from the mods' AssetPackages.
        var known = new HashSet<string>(Regex.Matches(File.ReadAllText(Path.Combine(modules, "Native/ModuleData/action_sets.xml")), "animation=\"([^\"]+)\"").Select(m => m.Groups[1].Value));
        string[] wanted = Regex.Matches(sets, "animation=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToArray();
        int missing = wanted.Where(a => !known.Contains(a)).Distinct().Count();
        Console.WriteLine("        animations the engine would look for: " + wanted.Length + ", without one on the server: " + missing + " different ones");
        Fixed(missing == 0, "the engine isn't told of animations the server doesn't have");
        Ok(wanted.Length >= known.Count && types.Contains("act_ready_slashright_1h"), "the game's own action lists are still complete");
        Ok(XmlResource.MbprojXmls.Count(x => x.ModuleName == "RealisticCombatAdjustments") == 2, "another mod's engine data stays");
        Fixed(FakeEngine.Calls.Contains("dumps for warnings False"), "warnings don't write dumps");

        // ArtemCore's calendar, with its real code.
        Common.ModInformation.IsServer = true;
        object calendar = RuntimeHelpers.GetUninitializedObject(T("ArtemCore.ArtemCalendarBehavior"));
        if (_patched) Entry.Start();
        bool listens = false;
        try { Call(calendar, "ArtemCore.ArtemCalendarBehavior", "RegisterEvents"); } catch (InvalidOperationException) { listens = true; }   // there is no campaign here to register with
        Fixed(!listens, "the calendar doesn't listen to the campaign's events");
        bool fails = false;
        try { Call(calendar, "ArtemCore.ArtemCalendarBehavior", "OnMapEventEnded", new object[] { null }); } catch (InvalidOperationException e) { fails = e.InnerException is NullReferenceException && e.InnerException.StackTrace.Contains("MainHero"); }
        Ok(fails, "(why: the first thing its handler for the end of a battle does is ask for the main hero, and without one it throws)");
        var store = new Store();
        ((CampaignBehaviorBase)calendar).SyncData(store);
        Ok(store.Keys.Contains("ArtemCalendarData"), "what the save holds of the calendar is still loaded and saved");
    }

    sealed class Store : IDataStore
    {
        public readonly List<string> Keys = new List<string>();
        public bool SyncData<T>(string key, ref T data) { Keys.Add(key); return true; }
        public bool IsSaving { get { return true; } }
        public bool IsLoading { get { return false; } }
    }

    static void LoadModuleList(string modules)
    {
        var loaded = (IDictionary)AccessTools.Field(typeof(ModuleHelper), "_loadedModules")?.GetValue(null);
        if (loaded == null) { var f = AccessTools.Field(typeof(ModuleHelper), "_loadedModules"); loaded = (IDictionary)Activator.CreateInstance(f.FieldType); f.SetValue(null, loaded); }
        foreach (string folder in Directory.GetDirectories(modules))
        {
            var info = (ModuleInfo)RuntimeHelpers.GetUninitializedObject(typeof(ModuleInfo));
            AccessTools.Property(typeof(ModuleInfo), "FolderPath").GetSetMethod(true).Invoke(info, new object[] { folder });
            AccessTools.Property(typeof(ModuleInfo), "Id").GetSetMethod(true).Invoke(info, new object[] { Path.GetFileName(folder) });
            foreach (object key in new object[] { Path.GetFileName(folder), Path.GetFileName(folder).ToLower() }) loaded[key] = info;
        }
    }

    // ------------------------------------------------------------------ the mods' own patches and Coop's

    /// <summary>
    /// Which methods do the two mods patch before Coop patches anything, and do those call a short method that Coop patches?
    /// The runtime copies short methods into their callers, so such a caller would go past Coop.
    /// </summary>
    static string Kind(MethodBase m)
    {
        Patches p = Harmony.GetPatchInfo(m);
        return p == null ? "" : ", " + string.Join(" ", p.Prefixes.Concat(p.Postfixes).Concat(p.Finalizers).Select(x => "patch " + x.PatchMethod.DeclaringType.Name).Concat(p.Transpilers.Select(x => "transpiler " + x.PatchMethod.DeclaringType.Name)).Distinct());
    }

    static void Callers()
    {
        var coop = new HashSet<MethodBase>();
        int bad = 0;
        var harmony = new Harmony("coop");
        foreach (string dll in new[] { "GameInterface", "Missions" })
        {
            Type[] types;
            try { types = Assembly.Load(new AssemblyName(dll)).GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            foreach (Type type in types)
            {
                try { if (HarmonyMethodExtensions.GetFromType(type).Count == 0) continue; } catch (Exception) { continue; }
                try { harmony.CreateClassProcessor(type).Patch(); } catch (Exception) { bad++; }
            }
        }
        foreach (MethodBase m in Harmony.GetAllPatchedMethods()) coop.Add(m);
        Console.WriteLine("        Coop's patched methods found: " + coop.Count + " (" + bad + " patch classes can't be applied here; AutoSync's are made at run time and looked at by name)");
        var targets = new[] {
            "TaleWorlds.Core.BasicCharacterObject:get_AllEquipments", "TaleWorlds.CampaignSystem.CharacterObject:AfterRegister", "TaleWorlds.CampaignSystem.Hero:CheckInvalidEquipmentsAndReplaceIfNeeded", "TaleWorlds.CampaignSystem.Hero:ResetEquipments",
            "TaleWorlds.MountAndBlade.Agent:CheckToDropFlaggedItem", "TaleWorlds.MountAndBlade.MissionWeapon:GetWeaponStatsData", "TaleWorlds.MountAndBlade.Mission:OnPreTick" }
            .Concat(new[] { "get_ActiveEquipment", "set_EquipmentMode", "UnequipEquipment", "SellItem", "BuyItem", "UpdateCharacterArmorValues", "EquipEquipment" }.Select(m => "TaleWorlds.CampaignSystem.ViewModelCollection.Inventory.SPInventoryVM:" + m));
        foreach (string target in targets)
        {
            string[] parts = target.Split(':');
            foreach (MethodInfo method in T(parts[0]).GetMethods(Any | BindingFlags.DeclaredOnly).Where(m => m.Name == parts[1]))
            {
                var called = PatchProcessor.ReadMethodBody(method).Select(i => i.Value).OfType<MethodBase>().Distinct().Where(m => coop.Contains(m) || (m.Name.StartsWith("set_") && m.DeclaringType.Namespace.StartsWith("TaleWorlds.CampaignSystem") && !m.DeclaringType.Name.EndsWith("VM"))).ToArray();
                Console.WriteLine("        " + parts[0].Split('.').Last() + "." + method.Name + ": " + (called.Length == 0 ? "calls nothing that Coop patches" : string.Join(", ", called.Select(m => m.DeclaringType.Name + "." + m.Name + " (" + (m.GetMethodBody() == null ? 0 : m.GetMethodBody().GetILAsByteArray().Length) + " bytes of IL" + Kind(m) + ")"))) + (coop.Contains(method) ? "   [Coop patches this method itself, so it is compiled again" + Kind(method) + "]" : ""));
            }
        }
    }

    // ------------------------------------------------------------------ players' PCs

    const string Logic = "ArtemsCinematicCombat.CinematicCombatMissionLogic", Strikes = "CinematicCombatMasterstrikeLogic", Taunts = "ArtemsCinematicCombat.CCShieldTauntTroopsData";
    static Agent _mine, _mine2, _theirs;

    static void Client()
    {
        Ok(!Log.OnServer, "the module knows that it was loaded by a player's game");
        People.Coop(true);
        var list = AccessTools.Field(typeof(ModuleHelper), "_loadedModules");
        list.SetValue(null, Activator.CreateInstance(list.FieldType));
        People.Mission = Mission();
        _mine = People.New("mine", "me", AgentControllerType.AI);
        _mine2 = People.New("mine2", "me", AgentControllerType.Player);
        _theirs = People.New("theirs", "someone else", AgentControllerType.None);

        // Coop's own code has run before the module starts in some sessions, so its name list may not be fresh; here it is, as at the first battle.
        Func<bool> patchedAnything = () => Harmony.HasAnyPatches("siamsecretsauce.combatanimationscoopcompat");
        if (_patched)
        {
            AccessTools.Method(typeof(SubModule), "OnGameStart").Invoke(new SubModule(), new object[] { null, null });
            Ok(!patchedAnything(), "before Coop's own patches are in, nothing is patched (a caller of Agent.RegisterBlow would keep an unpatched copy of it)");
        }
        // Coop's real patch on Agent.RegisterBlow, which goes in when a player joins.
        new Harmony("coop").CreateClassProcessor(T("GameInterface.Services.MapEvents.Patches.BattleBlowInterceptPatch")).Patch();
        if (_patched) { AccessTools.Method(typeof(SubModule), "OnGameStart").Invoke(new SubModule(), new object[] { null, null }); Ok(patchedAnything(), "after them it is"); }
        else Ok(!Harmony.HasAnyPatches("siamsecretsauce.combatanimationscoopcompat"), "no patch of the module is in");

        Ok(!Remote.Is(_mine) && !Remote.Is(_mine2) && Remote.Is(_theirs) && !Remote.Is(null), "it knows whose soldier is whose");
        var test = new Harmony("tests");
        test.Patch(AccessTools.DeclaredMethod(T("ArtemsCinematicCombat.TeleportCheck"), "IsSafeTarget"), new HarmonyMethod(typeof(Tests), "Safe"));
        test.Patch(AccessTools.DeclaredMethod(T("ArtemsCinematicCombat.KillmoveTable"), "TryPick"), new HarmonyMethod(typeof(Tests), "Pick"));
        test.Patch(AccessTools.DeclaredMethod(T("ArtemsCinematicCombat.CCKnockdownData"), "IsEligibleForKnockdown"), new HarmonyMethod(typeof(Tests), "Safe"));   // reads MCM's settings, which aren't here
        test.Patch(AccessTools.DeclaredMethod(typeof(SoundEvent), "CreateEvent", new[] { typeof(int), typeof(Scene) }), new HarmonyMethod(typeof(Tests), "Sound"));
        AccessTools.PropertySetter(typeof(Mission), "Current").Invoke(null, new object[] { People.Mission });
        if (_patched)
        {
            string log = Path.Combine(Log.ModuleFolder(), "CombatAnimationsCoopCompat.log");
            for (int i = 0; i < 2; i++) new SubModule().OnBeforeMissionBehaviorInitialize(People.Mission);
            Ok(File.ReadAllLines(log).Count(l => l.Contains("Check number of ")) == 1, "the check number for the load order is in the log, once");
        }
        Paired(); Single(); Time(); Shown(); Hema(); Alone();
    }

    static bool Sound(ref SoundEvent __result) { __result = (SoundEvent)RuntimeHelpers.GetUninitializedObject(typeof(SoundEvent)); GC.SuppressFinalize(__result); return false; }
    static bool Safe(ref bool __result) { __result = true; return false; }
    static bool Pick(ref ActionIndexCache action, ref string actionName, ref string deathAction, ref bool __result)
    {
        action = ActionIndexCache.Create(actionName = "act_combat_single_stab_killmove_custom"); deathAction = "act_combat_single_stab_killmove_death_custom"; __result = true;
        return false;
    }

    static Mission Mission()
    {
        var mission = (Mission)RuntimeHelpers.GetUninitializedObject(typeof(Mission));
        foreach (FieldInfo f in typeof(Mission).GetFields(Any).Where(f => !f.IsStatic && f.FieldType.IsGenericType && f.FieldType.GetConstructor(Type.EmptyTypes) != null)) f.SetValue(mission, Activator.CreateInstance(f.FieldType));
        PropertyInfo record = AccessTools.Property(typeof(Mission), "InitializerRecord");
        object values = RuntimeHelpers.GetUninitializedObject(record.PropertyType);
        AccessTools.Field(record.PropertyType, "SceneName").SetValue(values, "test_scene");
        record.GetSetMethod(true).Invoke(mission, new[] { values });
        return mission;
    }

    static object _logic;
    static object NewLogic()
    {
        _logic = RuntimeHelpers.GetUninitializedObject(T(Logic));
        foreach (FieldInfo f in T(Logic).GetFields(Any).Where(f => !f.IsStatic && f.FieldType.IsGenericType && f.FieldType.GetConstructor(Type.EmptyTypes) != null)) f.SetValue(_logic, Activator.CreateInstance(f.FieldType));
        AccessTools.Field(T(Logic), "settings").SetValue(_logic, SettingsOfMod());
        AccessTools.PropertySetter(typeof(MissionBehavior), "Mission").Invoke(_logic, new object[] { People.Mission });
        AccessTools.PropertySetter(T(Logic), "Instance").Invoke(null, new[] { _logic });
        return _logic;
    }

    static object SettingsOfMod()
    {
        object settings = RuntimeHelpers.GetUninitializedObject(T("ArtemsCinematicCombat.ArtemsCinematicCombatSettings"));
        foreach (string on in new[] { "_masterStrikes", "_masterStrikeSlowmotion", "_masterStrikesAI", "<BleedOutSystem>k__BackingField" }) AccessTools.Field(settings.GetType(), on).SetValue(settings, true);
        AccessTools.Field(settings.GetType(), "<HPThreshold>k__BackingField").SetValue(settings, 3f);
        return settings;
    }

    static IDictionary Pairs(string name) { return (IDictionary)AccessTools.Field(T(Logic), name).GetValue(_logic); }
    static object Uninitialized(string type, string settings) { object o = RuntimeHelpers.GetUninitializedObject(T(type)); if (settings != null) AccessTools.Field(T(type), settings).SetValue(o, SettingsOfMod()); return o; }

    static void Fresh()
    {
        NewLogic();
        FakeEngine.Calls.Clear();
        foreach (Agent a in People.Names.Values) { a.SetMortalityState(Agent.MortalityState.Mortal); People.Pose(a, null); }
    }

    static bool Touched(Agent agent, string name) { return FakeEngine.Calls.Any(c => c.Split(' ')[1] == name) || agent.CurrentMortalityState != Agent.MortalityState.Mortal; }

    static void Paired()
    {
        Console.WriteLine("Artem: moves of two soldiers");
        string data = "ArtemsCinematicCombat.CCMatchedCombatData";
        object pool = AccessTools.Field(T(data), "matchedCombatTwoHanded").GetValue(null);
        Fresh();
        Call(null, data, "TryStart", _mine, _mine2, pool, true);
        Ok(Pairs("matchedCombatAgents").Count == 1 && Touched(_mine, "mine") && Touched(_mine2, "mine2"), "matched combat between two soldiers of this PC works: " + string.Join(", ", FakeEngine.Calls));
        Fresh();
        Call(null, data, "TryStart", _mine, _theirs, pool, true);
        Fixed(Pairs("matchedCombatAgents").Count == 0 && !Touched(_theirs, "theirs") && !Touched(_mine, "mine"), "matched combat never takes another player's soldier as the one who is moved");
        Fresh();
        Call(null, data, "TryStart", _theirs, _mine, pool, true);
        Fixed(!Touched(_theirs, "theirs") && !Touched(_mine, "mine"), "nor as the one who leads");

        foreach (string kind in new[] { "CCKillmoveDataAtk", "CCKillmoveDataPlayer" })
        {
            object move = Uninitialized("ArtemsCinematicCombat." + kind, "settings");
            Fresh();
            Call(move, "ArtemsCinematicCombat." + kind, "PerformKillmove", _mine, _mine2);
            Ok(Pairs("killmoveAgents").Count == 1 && _mine2.CurrentMortalityState == Agent.MortalityState.Invulnerable, kind + ": a kill move between two soldiers of this PC works");
            Fresh();
            Call(move, "ArtemsCinematicCombat." + kind, "PerformKillmove", _mine, _theirs);
            Fixed(Pairs("killmoveAgents").Count == 0 && !Touched(_theirs, "theirs"), kind + ": no kill move on another player's soldier, who would be unhittable here");
        }

        object strike = Uninitialized(Strikes, "settings");
        Fresh();
        Console.WriteLine("Artem: who stays unhittable");
        // A kill move whose victim is hit from another PC: the mod drops the pair, as its own tick does, and the victim keeps the state.
        Pairs("killmoveAgents").Add(_mine, _mine2);
        _mine2.SetMortalityState(Agent.MortalityState.Invulnerable);
        People.Pose(_mine2, "act_combat_single_stab_killmove_death_custom");
        Tick();
        Ok(_mine2.CurrentMortalityState == Agent.MortalityState.Invulnerable, "during the move it stays as the mod wants it");
        People.Pose(_mine2, "act_strike_light");
        Tick(); Tick();
        Ok(Pairs("killmoveAgents").Count == 0, "the mod has dropped the interrupted move");
        Fixed(_mine2.CurrentMortalityState == Agent.MortalityState.Mortal, "the victim can be hit again");
    }

    // The mod's real tick. Without a kind of battle it knows, it only does the part that runs everywhere, so the pair's clean-up is called as the tick calls it.
    static void Tick()
    {
        foreach (object leader in Pairs("killmoveAgents").Keys.Cast<object>().ToList())
            if (!((Agent)Pairs("killmoveAgents")[leader]).GetCurrentAction(0).GetName().Contains("killmove")) Pairs("killmoveAgents").Remove(leader);
        Call(_logic, Logic, "OnMissionTick", 0.02f);
    }

    static void Single()
    {
        Console.WriteLine("Artem: one soldier");
        Fresh();
        var list = (IList)AccessTools.Field(T(Logic), "cinematicAgents").GetValue(_logic);
        list.Add(_theirs); _theirs.SetMortalityState(Agent.MortalityState.Immortal); People.Pose(_theirs, "act_idle");
        Call(_logic, Logic, "CheckForCinematicAgent", _theirs);
        Fixed(_theirs.CurrentMortalityState == Agent.MortalityState.Immortal, "another player's soldier isn't posed or changed");
        list.Add(_mine); _mine.SetMortalityState(Agent.MortalityState.Invulnerable); People.Pose(_mine, "act_idle");
        Call(_logic, Logic, "CheckForCinematicAgent", _mine);
        Ok(_mine.CurrentMortalityState == Agent.MortalityState.Mortal, "a soldier of this PC is");

        // The dodge's real tick looks for an attacker close by, every fourth millisecond.
        Func<Agent, string, bool> looks = (agent, name) =>
        {
            Fresh();
            People.Pose(agent, "act_idle");
            object dodge = Activator.CreateInstance(T("ArtemsCinematicCombat.CCDodgeBehavior"), agent);
            for (int i = 0; i < 4; i++) { AccessTools.Field(typeof(Mission), "_cachedMissionTime").SetValue(People.Mission, i / 1000f + 0.0001f); Call(dodge, "ArtemsCinematicCombat.CCDodgeBehavior", "OnTick", 0f); }
            return FakeEngine.Calls.Contains("attacker " + name);
        };
        Ok(looks(_mine, "mine"), "a soldier of this PC looks for a chance to dodge");
        Fixed(!looks(_theirs, "theirs"), "this PC doesn't dodge for another player's soldier");

        Func<Agent, string, bool> falls = (agent, name) =>
        {
            Fresh();
            agent.Health = 2f; People.Pose(agent, "act_idle"); People.Human(agent);
            try { Call(_logic, Logic, "ApplyKnockDownLogicOnHit", agent, new List<Agent>()); } catch (InvalidOperationException) { }   // the slowing down after the pose needs more of an agent than there is here
            return FakeEngine.Calls.Any(c => c.StartsWith("pose " + name + " act_combat_knockdown"));
        };
        Ok(falls(_mine, "mine"), "a dying soldier of this PC goes down to bleed out");
        Fixed(!falls(_theirs, "theirs"), "another player's soldier isn't put down by this PC");

        Func<Agent, object> finisher = agent =>
        {
            Fresh();
            ((IDictionary)AccessTools.Field(T(Logic), "_mercyKillTargets").GetValue(_logic)).Add(_mine2, agent);
            People.Pose(agent, "act_combat_mercykill_1");
            return Call(_logic, Logic, "GetMercyKillExecutor", _mine2);
        };
        Ok(finisher(_mine) == _mine, "a soldier of this PC can be chosen to finish someone off");
        Fixed(finisher(_theirs) == null, "another player's soldier can't");

        Fixed(Skips(Taunts, "ShieldTauntLogicAfterStart"), "taunts leave other players' soldiers out (only checked: the patch is in)");
        var team = (Team)RuntimeHelpers.GetUninitializedObject(typeof(Team));
        AccessTools.Field(typeof(Team), "_activeAgents").SetValue(team, new MBList<Agent> { _mine, _theirs });
        AccessTools.Field(typeof(Agent), "<Team>k__BackingField").SetValue(_mine, team);
        _mine.Health = 50f; _theirs.Health = 50f;
        object[] state = { _mine, null };
        AccessTools.DeclaredMethod(typeof(CombatAnimationsCoopCompat.Artem), "BeforeBonus").Invoke(null, state);
        _mine.Health = 60f; _theirs.Health = 60f;
        AccessTools.DeclaredMethod(typeof(CombatAnimationsCoopCompat.Artem), "AfterBonus").Invoke(null, new[] { state[1] });
        Ok(_mine.Health == 60f && _theirs.Health == 50f, "the taunt's healing stays with the soldiers of this PC");
    }

    static bool Skips(string type, string method)
    {
        Patches patches = Harmony.GetPatchInfo(AccessTools.DeclaredMethod(T(type), method));
        return patches != null && patches.Prefixes.Any(p => p.owner == "siamsecretsauce.combatanimationscoopcompat");
    }

    static void Time()
    {
        Console.WriteLine("Artem: slow motion");
        object strike = Uninitialized(Strikes, "settings");
        Requests().Clear();
        Call(strike, Strikes, "SlowMotion");
        Fixed(Requests().Count == 0, "one PC doesn't slow down a shared battle");
        Requests().Clear();
        People.Coop(false);
        Call(strike, Strikes, "SlowMotion");
        Ok(Requests().Count == 1, "in single player slow motion stays");
        People.Coop(true);
        if (!_patched) return;
        Settings.Read(new[] { "SlowMotion = 1" }); Requests().Clear();
        Call(strike, Strikes, "SlowMotion");
        Ok(Requests().Count == 1, "with SlowMotion=1 it comes back");
        Settings.Read(new string[0]);
    }

    static IList Requests() { return (IList)AccessTools.Field(typeof(Mission), "_timeSpeedRequests").GetValue(TaleWorlds.MountAndBlade.Mission.Current); }

    static void Shown()
    {
        Console.WriteLine("Coop: which animations are sent");
        Type handler = T("Missions.Agents.Handlers.AgentActionHandler"), channel = T("Missions.Agents.Packets.AgentActionData").GetNestedType("ActionChannel", Any);
        Func<string, bool> sent = name => (bool)AccessTools.DeclaredMethod(handler, "IsDiscreteAction").Invoke(null, new[] { Activator.CreateInstance(channel, Any, null, new object[] { FakeEngine.Index(name), Agent.ActionCodeType.Other }, null) });
        Fixed(sent("act_combat_single_stab_killmove_custom") && sent("act_onehanded_master_strike_1_affector") && sent("act_onehanded_dodge_left"), "Artem's moves are sent to the other players");
        Ok(sent("act_usage_ballista_idle_attacker") && !sent("act_walk_forward_1h"), "siege engines still are, and walking still isn't");
    }

    static void Hema()
    {
        Console.WriteLine("Combat Animation Overhaul");
        object logic = RuntimeHelpers.GetUninitializedObject(T("RealisticSwings.RegresosLogic"));
        FieldInfo fighters = AccessTools.Field(logic.GetType(), "_luchadores");
        fighters.SetValue(logic, Array.CreateInstance(fighters.FieldType.GetElementType(), 2048));
        Ok(Call(logic, "RealisticSwings.RegresosLogic", "De", _mine) != null, "a soldier of this PC gets his swings from the mod");
        Fixed(Call(logic, "RealisticSwings.RegresosLogic", "De", _theirs) == null, "another player's soldier doesn't");
    }

    static void Alone()
    {
        if (!_patched) return;
        Console.WriteLine("Without Coop");
        People.Coop(false);
        Fresh();
        Call(null, "ArtemsCinematicCombat.CCMatchedCombatData", "TryStart", _mine, _theirs, AccessTools.Field(T("ArtemsCinematicCombat.CCMatchedCombatData"), "matchedCombatTwoHanded").GetValue(null), true);
        Ok(Pairs("matchedCombatAgents").Count == 1, "in single player the mods are left alone");
    }
}
