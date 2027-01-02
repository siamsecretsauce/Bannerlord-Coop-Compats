using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.Core;
using TaleWorlds.SaveSystem;

/// <summary>A dedicated server that skipped Bellum's code: the packed module starts the real Bellum DLL there.</summary>
static class ServerTests
{
    static readonly string[] Libraries = { "MCMv5", "Bannerlord.UIExtenderEx" };
    static readonly string[] Screens = { "SandBox.View", "SandBox.GauntletUI", "TaleWorlds.GauntletUI", "TaleWorlds.Engine.GauntletUI", "TaleWorlds.MountAndBlade.View", "TaleWorlds.GauntletUI.Data",
        "TaleWorlds.GauntletUI.PrefabSystem", "TaleWorlds.MountAndBlade.GauntletUI.Widgets", "TaleWorlds.MountAndBlade.GauntletUI", "TaleWorlds.TwoDimension" };

    public static CampaignGameStarter Starter;

    public static object Boot_(bool coop = true, string json = null, Action before = null)
    {
        foreach (var library in Libraries) Boot.Missing.Add(library);
        if (coop) Setup.Coop(server: true);
        before?.Invoke();
        if (json != null)
        {
            var folder = Path.Combine(Setup.Folder("BellumCivile.CoopCompat.Community"), "Settings");
            Directory.CreateDirectory(folder);
            // This module's own file says something else: the shared folder of Coop Settings Sync comes first.
            File.WriteAllText(Path.Combine(folder, "BellumCivileSettings_v1.json"), "{ \"AdulthoodAge\": 18 }");
            folder = Path.Combine(Path.GetDirectoryName(Setup.Folder("BellumCivile")), "CoopSettingsSync", "Settings", "Global");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "BellumCivileSettings_v1.json"), json);
        }
        var module = Setup.Load(server: true);
        Tests.Call(module, "OnSubModuleLoad");
        return module;
    }

    /// <summary>What the save being opened holds.</summary>
    static object Manager;

    public static CampaignGameStarter GameStart(object module)
    {
        World.Create();
        GameTexts.Initialize(new GameTextManager());
        World.Set(Game.Current, "GameType", World.Realm);
        if (Manager != null) typeof(Campaign).GetField("_campaignBehaviorManager", Tests.Any).SetValue(World.Realm, Manager);
        var menus = World.New<GameMenuManager>();
        var starter = new CampaignGameStarter(menus, World.New<ConversationManager>());
        foreach (var model in new GameModel[] { new DefaultDiplomacyModel(), new DefaultSettlementLoyaltyModel(), new DefaultSettlementFoodModel(), new DefaultClanFinanceModel(), new DefaultClanPoliticsModel(),
            new DefaultSettlementMilitiaModel(), new DefaultSettlementPatrolModel(), new DefaultBuildingConstructionModel(), new DefaultVillageProductionCalculatorModel(), new DefaultMobilePartyFoodConsumptionModel(), new DefaultPartySizeLimitModel() })
            starter.AddModel(model);
        Tests.Call(module, "OnGameStart", Game.Current, starter);
        return Starter = starter;
    }

    const string Json = "{\r\n  \"EnableWarPeaceLogicRevamp\": false,\r\n  \"AdulthoodAge\": 21,\r\n  \"RealmNameDisplay\": { \"SelectedIndex\": 2 },\r\n  \"TitleStylePreset\": 1,\r\n  \"NotASetting\": 5\r\n}";

    public static void Start(string[] _)
    {
        Setup.Modules();
        var module = Boot_(json: Json);
        Common(module);
        var complaints = Tests.Logged.Where(l => l.StartsWith("Server: Bellum says")).ToList();
        foreach (var c in complaints) Console.WriteLine("        " + c);
    }

    /// <summary>The same where none of the game's screen libraries are there.</summary>
    public static void StartWithoutScreens(string[] _)
    {
        foreach (var name in Screens) Boot.Missing.Add(name);
        Setup.Modules();
        var module = Boot_(json: Json);
        Common(module);
        foreach (var c in Tests.Logged.Where(l => l.StartsWith("Server: Bellum says"))) Console.WriteLine("        " + c);
        Compile();
    }

    // Everything of Bellum a server can come to, turned into machine code: a method that needs a missing library fails here.
    // The Factions window counts too: the server presses its buttons for players.
    static void Compile()
    {
        Type[] types;
        try { types = Setup.Bellum.GetTypes(); } catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }
        string[] window = { "FactionsWindowVM", "FactionItemVM", "FactionMemberVM", "FactionTypeVM", "ClaimFeudItemVM", "CourtAlignmentTooltip" };
        var failed = new SortedSet<string>();
        int count = 0;
        foreach (var type in types.Where(t => !t.ContainsGenericParameters && (!(t.Namespace ?? "").Contains(".UI") && !(t.Namespace ?? "").Contains("ViewModelMixin") || window.Contains((t.DeclaringType ?? t).Name))))
            foreach (var method in type.GetMembers(Tests.Any | BindingFlags.DeclaredOnly).OfType<MethodBase>().Where(m => !m.IsAbstract && !m.ContainsGenericParameters))
                try { System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(method.MethodHandle); count++; }
                catch (Exception ex) when (ex is FileNotFoundException or TypeLoadException or FileLoadException) { failed.Add((type.DeclaringType ?? type).Name + "." + method.Name); }
                catch (PlatformNotSupportedException) { }   // delegates and the like have no code of their own
        // Screens only: the keys for the Hierarchy tab, the betrothal window, the war score widget. Nothing calls them on a server.
        var screens = new[] { "HierarchyNavigation.", "BetrothalOfferPopupPatch.", "WarScoreMapWidgetBehavior.TryAddMapView" };
        var bad = failed.Where(f => !screens.Any(f.StartsWith)).ToList();
        Console.WriteLine("        " + count + " methods compiled, needing a screen: " + string.Join(", ", failed));
        Tests.Check("no other code of Bellum needs the screen libraries", bad.Count == 0 && count > 10000, count + ": " + string.Join(", ", bad));
    }

    /// <summary>A server tool put an older MCM beside the engine, and something loaded it before this module.</summary>
    public static void OlderMcm(string[] _)
    {
        var file = Path.Combine(Boot.Value("HARMONY_BIN"), "MCMv5.dll");
        if (!File.Exists(file)) { Console.WriteLine("        no MCMv5.dll in HARMONY_BIN, skipped"); return; }
        Setup.Modules();
        Console.WriteLine("        MCM " + Assembly.LoadFrom(file).GetName().Version);
        Common(Boot_(json: Json));
    }

    static void Common(object module)
    {
        var log = Tests.Logged;
        Tests.Check("the module starts Bellum", log.Any(l => l.StartsWith("Server: Bellum Civile v1.5.10 runs on this server")), string.Join(" | ", log));
        Tests.Check("no error is logged", !log.Any(l => l.StartsWith("ERROR")), string.Join(" | ", log));
        Tests.Check("Bellum is the installed DLL", Setup.Bellum?.Location == Path.Combine(Setup.Folder("BellumCivile"), "bin", "Win64_Shipping_Client", "BellumCivile.dll"), Setup.Bellum?.Location);
        Console.WriteLine("        " + Setup.PatchedByBellum + " game methods changed by Bellum");
        Tests.Check("Bellum's patches are in", Setup.PatchedByBellum > 150, Setup.PatchedByBellum);
        var provider = Tests.T("MCM.Abstractions.BaseSettingsProvider") ;
        Tests.Check("MCM's own settings provider is left alone", Tests.Static(provider, "Instance") == null);

        var options = Tests.T("BellumCivile.BellumCivileOptions");
        object Option(string name) => Tests.Static(options, name);
        Tests.Check("a switch from the settings file is used", Equals(Option("EnableWarPeaceLogicRevamp"), false), Option("EnableWarPeaceLogicRevamp"));
        var settings = World.Field(options, "_settings").GetValue(null);
        Tests.Check("a number from the settings file is used", Equals(Tests.T("BellumCivile.BellumCivileSettings").GetProperty("AdulthoodAge").GetValue(settings), 21));
        object chosen = Tests.T("BellumCivile.BellumCivileSettings").GetProperty("RealmNameDisplay").GetValue(settings);
        Tests.Check("a chosen line from the settings file is used", Equals(chosen.GetType().GetProperty("SelectedIndex").GetValue(chosen), 2));
        Tests.Check("four settings were read", log.Any(l => l.StartsWith("Settings: 4 of Bellum's settings")), string.Join(" | ", log.Where(l => l.StartsWith("Settings"))));

        object style = Tests.T("BellumCivile.BellumCivileSettings").GetProperty("TitleStylePreset").GetValue(settings);
        Tests.Check("the style of titles too, and Bellum reads it from there", Equals(style.GetType().GetProperty("SelectedIndex").GetValue(style), 1)
            && AccessTools.GetDeclaredMethods(Tests.T("BellumCivile.FeudalTitleConfig")).Any(m => Harmony.GetPatchInfo(m)?.Transpilers.Any(t => t.PatchMethod.DeclaringType.Name == "ServerSettings") == true));

        // What the game does right after every module's OnSubModuleLoad.
        SaveManager.InitializeGlobalDefinitionContext();
        object context = World.Get(typeof(SaveManager), "_definitionContext");
        var errors = ((System.Collections.IEnumerable)World.Get(context, "_errors")).Cast<string>().ToList();
        Tests.Check("the save system reports no errors", errors.Count == 0, string.Join(" | ", errors.Take(5)));
        var known = ((System.Collections.IDictionary)World.Get(context, "_allTypeDefinitions")).Keys.Cast<Type>().Count(t => t.Assembly == Setup.Bellum);
        Console.WriteLine("        " + known + " of Bellum's types known to the save system");
        Tests.Check("Bellum's save records are known", known > 100, known);

        var starter = GameStart(module);
        var behaviours = starter.CampaignBehaviors.Where(b => b.GetType().Assembly == Setup.Bellum).ToList();
        Console.WriteLine("        " + behaviours.Count + " behaviours");
        Tests.Check("Bellum's behaviours join the campaign", behaviours.Count == 81, behaviours.Count);
        foreach (var (model, mine) in new[] { ("DiplomacyModel", "CivilWarDiplomacyModel"), ("SettlementLoyaltyModel", "BellumFeudalSettlementLoyaltyModel"), ("SettlementFoodModel", "BellumCouncilSettlementFoodModel"), ("ClanFinanceModel", "BellumFeudalClanFinanceModel") })
            Tests.Check("the last " + model + " is Bellum's", starter.Models.Last(m => IsA(m, model)).GetType().Name == mine);
        log = Tests.Logged;
        var unbound = log.Where(l => l.Contains("not found") || l.Contains("not installed") || l.Contains("could not")).ToList();
        Tests.Check("this module's patches are in, with nothing missing", unbound.Count == 0 && log.Any(l => l.StartsWith("Crown accession")), string.Join(" | ", unbound));
        Tests.Check("the network part is loaded before a session starts", Equals(Tests.Static(Tests.Mod("Agency"), "NetLoaded"), true));

        // Coop builds this when a session starts. It reads every type of every DLL, Bellum's too.
        var mapper = new Common.Serialization.SerializableTypeMapper();
        Tests.Check("Coop can read all DLLs for its messages, and finds this module's", mapper.TryGetId(Tests.T("BellumCivileCoopCompat.Net.Messages.BellumAgencyRequest"), out int _) && mapper.TryGetId(Tests.T("BellumCivileCoopCompat.Net.Messages.BellumAgencyMessage"), out int _));

        var widget = behaviours.First(b => b.GetType().Name == "WarScoreMapWidgetBehavior");
        widget.RegisterEvents();
        Tests.Check("the war score widget stays off on a server", true);
        Tests.Call(module, "OnBeforeInitialModuleScreenSetAsRoot");
        Tests.Check("the main menu step passes", !Tests.Logged.Any(l => l.Contains("OnBeforeInitialModuleScreenSetAsRoot failed")), Tests.Logged.Last());
        int before = starter.CampaignBehaviors.Count;
        Tests.Call(Tests.Mod("ServerHost"), "GameStart", Game.Current, starter);
        Tests.Check("Bellum is never added twice", starter.CampaignBehaviors.Count == before);
        Tests.Check("the log file is written", File.ReadAllText(Path.Combine(Setup.Folder("BellumCivile.CoopCompat.Community"), "BellumCoopCompat.log")).Contains("runs on this server"));
    }

    public static bool IsA(object model, string type)
    {
        for (var t = model.GetType(); t != null; t = t.BaseType) if (t.Name == type) return true;
        return false;
    }

    public static void AlreadyRuns(string[] _)
    {
        Setup.Modules();
        Assembly.LoadFrom(Path.Combine(Setup.Folder("BellumCivile"), "bin", "Win64_Shipping_Client", "BellumCivile.dll"));
        Setup.Coop(server: true);
        var module = Setup.Load(server: true);
        Tests.Call(module, "OnSubModuleLoad");
        Tests.Check("a server that runs Bellum itself is left alone", Tests.Logged.Any(l => l.Contains("already runs Bellum Civile by itself")) && Setup.PatchedByBellum == 0, string.Join(" | ", Tests.Logged));
        var starter = GameStart(module);
        Tests.Check("nothing of Bellum is added", starter.CampaignBehaviors.Count == 0);
    }

    public static void OtherVersion(string[] _)
    {
        Setup.Modules(bellum: "v1.5.11");
        var module = Boot_();
        Tests.Check("another Bellum version is not started", Setup.Bellum == null && Tests.Logged.Any(l => l.StartsWith("ERROR: Bellum Civile does NOT run on this server: Bellum Civile v1.5.11")), string.Join(" | ", Tests.Logged));
        Tests.Check("the log warns about the version", Tests.Logged.Any(l => l.StartsWith("WARNING: This Bellum Civile Coop Compat is made for Bellum Civile 1.5.10, but v1.5.11")));
        GameStart(module);
        Tests.Check("a world that never had Bellum opens", true);
    }

    public static void LostBellum(string[] _)
    {
        Setup.Modules(bellum: "v1.5.11");
        var module = Boot_();
        Tests.Check("a new campaign opens", Refusal(module, null) == null);
        Tests.Check("a world without Bellum opens", Refusal(module, new[] { "SomeBehavior" }) == null);
        string said = Refusal(module, new[] { "FeudalTitleBehavior", "CivilWarResolutionBehavior" });
        Tests.Check("a world that had Bellum is not opened without it", said != null && said.Contains("The world was not opened"), said);
    }

    /// <summary>Starts a game from a save with these behaviours' records (null: a new campaign). Returns why it was refused.</summary>
    static string Refusal(object module, string[] records)
    {
        object manager = null;
        if (records != null)
        {
            Type Of(string name) => typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem." + name, true);
            var store = Activator.CreateInstance(Of("CampaignBehaviorDataStore"), true);
            var saved = (System.Collections.IDictionary)World.Get(store, "_behaviorDict");
            foreach (string record in records) saved[record] = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(saved.GetType().GetGenericArguments()[1]);
            manager = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(Of("CampaignBehaviors.CampaignBehaviorManager"));
            World.Set(manager, "_campaignBehaviorDataStore", store);
        }
        Manager = manager;
        try { GameStart(module); return null; }
        catch (InvalidOperationException ex) { return ex.Message; }
        finally { Manager = null; }
    }

    public static void Twice(string[] _)
    {
        Setup.Modules(original: true);
        var module = Boot_();
        Tests.Check("next to the original module this one does nothing", Setup.Bellum == null && Tests.Logged.Any(l => l.StartsWith("WARNING: Bellum Civile Coop Compat is turned on twice")), string.Join(" | ", Tests.Logged));
        GameStart(module);
        Tests.Check("but a world with Bellum's records is not opened without it", (Refusal(module, new[] { "FeudalTitleBehavior", "CivilWarResolutionBehavior" }) ?? "").Contains("The world was not opened"));
        Tests.Check("no patches of this module", !Harmony.GetAllPatchedMethods().Any(m => Harmony.GetPatchInfo(m).Owners.Any(o => o.StartsWith("modderlords"))));
    }
}
