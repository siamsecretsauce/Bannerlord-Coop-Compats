using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;
using TaleWorlds.SaveSystem;
using TaleWorlds.SaveSystem.Load;

/// <summary>The game's own save system, writing and reading the part of a campaign that holds what behaviours save.</summary>
static class SaveTests
{
    static string File_ => Path.Combine(Path.GetTempPath(), "bellum-coop-tests-save.bin");

    static byte[] Write(object store)
    {
        var driver = new InMemDriver();
        var output = SaveManager.Save(store, new MetaData(), "test", driver);
        for (int i = 0; i < 500 && !output.IsContinuing && output.Result.ToString() != "Success"; i++) System.Threading.Thread.Sleep(10);
        Tests.Check("the game writes the save", output.Successful, string.Join(" | ", (output.Errors ?? new TaleWorlds.SaveSystem.Save.SaveError[0]).Take(5).Select(e => e.Message)) + " " + output.Result);
        return (byte[])World.Get(driver, "_data");
    }

    static object Read(byte[] data)
    {
        var driver = new InMemDriver();
        World.Set(driver, "_data", data);
        LoadResult result = SaveManager.Load("test", driver);
        Tests.Check("the game reads the save", result.Successful, string.Join(" | ", (result.Errors ?? new LoadError[0]).Take(5).Select(e => e.Message)));
        if (!result.Successful) return null;
        return result.Root;
    }

    static object NewStore() => Activator.CreateInstance(typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.CampaignBehaviorDataStore", true), true);

    static void Parallel() => TWParallel.InitializeAndSetImplementation((IParallelDriver)Activator.CreateInstance(typeof(TWParallel).Assembly.GetTypes().First(t => typeof(IParallelDriver).IsAssignableFrom(t) && t.IsClass && !t.IsAbstract), true));

    static List<CampaignBehaviorBase> Bellums(CampaignGameStarter starter) => starter.CampaignBehaviors.Where(b => b.GetType().Assembly == Setup.Bellum).ToList();

    static (object Module, List<CampaignBehaviorBase> Behaviours) Server()
    {
        Parallel();
        Setup.Modules();
        var module = ServerTests.Boot_();
        SaveManager.InitializeGlobalDefinitionContext();
        var starter = ServerTests.GameStart(module);
        World.Set(World.Realm, "CampaignObjectManager", World.Lists(World.New<CampaignObjectManager>()));
        World.Use(starter.CampaignBehaviors);
        World.Host = World.MakeMachine(true);
        World.On(World.Host);
        return (module, Bellums(starter));
    }

    static void Each(List<CampaignBehaviorBase> behaviours, string what, Action<CampaignBehaviorBase> action)
    {
        var failed = new List<string>();
        foreach (var behaviour in behaviours)
            try { action(behaviour); }
            catch (Exception ex) { failed.Add(behaviour.GetType().Name + ": " + ex.GetType().Name + " " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
        Tests.Check(what + " (" + behaviours.Count + " behaviours)", failed.Count == 0, string.Join(" | ", failed));
    }

    public static void Write(string[] _)
    {
        var (module, behaviours) = Server();
        CampaignBehaviorBase Of(List<CampaignBehaviorBase> from, string name) => from.Single(b => b.GetType().Name == name);

        // State of several kinds: titles, a plot with a clan of the game in it, the branches new in 1.5.10.
        var titles = Of(behaviours, "FeudalTitleBehavior");
        var record = Tests.T("BellumCivile.FeudalTitleRecord");
        var title = Activator.CreateInstance(record, "title_test", "Test", Enum.ToObject(Tests.T("BellumCivile.FeudalTitleType"), 2), "clan_empire_north_1", "Created_7", "", "", "empire", 1f, 1f, true, "");
        ((IDictionary)World.Get(titles, "_titlesById"))["title_test"] = title;
        var branches = (IDictionary)World.Get(Of(behaviours, "PartitionSuccessionBehavior"), "_cadetDynasties");
        branches["Created_3"] = "clan_empire_north_1";
        var appeal = RuntimeHelpers.GetUninitializedObject(Tests.T("BellumCivile.CourtAppealRecord"));
        World.Set(appeal, "Paid", true);
        ((IList)World.Get(Of(behaviours, "IdeologyBehavior"), "_courtAppeals")).Add(appeal);
        var known = Tests.Mod("RealmIds").GetMethod("Remember", Tests.Any);
        known.Invoke(null, new object[] { "Created_9", "empire_rebels_1" });

        var store = NewStore();
        Each(behaviours, "every behaviour hands over its state", b => Tests.Call(store, "SaveBehaviorData", b));
        var data = Write(store);
        Console.WriteLine("        " + data.Length + " bytes");
        File.WriteAllBytes(File_, data);

        ((IDictionary)World.Get(Tests.Mod("RealmIds"), "Asked")).Clear();
        var loaded = Read(data);
        var fresh = behaviours.Select(b => (CampaignBehaviorBase)Activator.CreateInstance(b.GetType(), true)).ToList();
        Each(fresh, "every behaviour takes it back", b => Tests.Call(loaded, "LoadBehaviorData", b));
        var back = ((IDictionary)World.Get(Of(fresh, "FeudalTitleBehavior"), "_titlesById"))["title_test"];
        Tests.Check("a title comes back as it was", back != null && Equals(World.Get(back, "_deFactoHolderClanId"), "Created_7") && Equals(World.Get(back, "_deJureHolderClanId"), "clan_empire_north_1"));
        Tests.Check("a cadet branch comes back (new in 1.5.10)", Equals(((IDictionary)World.Get(Of(fresh, "PartitionSuccessionBehavior"), "_cadetDynasties"))["Created_3"], "clan_empire_north_1"));
        var appeals = (IList)World.Get(Of(fresh, "IdeologyBehavior"), "_courtAppeals");
        Tests.Check("a court appeal comes back (new in 1.5.10)", appeals.Count == 1 && Equals(World.Get(appeals[0], "Paid"), true));
        Tests.Check("this module's own list of realm ids comes back", Equals(Tests.Mod("RealmIds").GetMethod("Of", Tests.Any).Invoke(null, new object[] { "Created_9" }), "empire_rebels_1"));
    }

    /// <summary>The same save on a server or PC that has no Bellum any more.</summary>
    public static void ReadWithoutBellum(string[] _)
    {
        if (!File.Exists(File_)) { Tests.Check("run the group save first", false); return; }
        Parallel();
        Setup.Coop(server: true);
        foreach (var name in new[] { "TaleWorlds.Core", "TaleWorlds.Library", "TaleWorlds.Localization", "TaleWorlds.ObjectSystem", "TaleWorlds.CampaignSystem" }) Assembly.Load(name);
        SaveManager.InitializeGlobalDefinitionContext();
        Tests.Check("Bellum is not here", Setup.Bellum == null);
        var loaded = Read(File.ReadAllBytes(File_));
        if (loaded == null) return;
        var kept = (IDictionary)World.Get(loaded, "_behaviorDict");
        Console.WriteLine("        " + kept.Count + " entries of behaviours are still in the data");
        var again = Write(loaded);
        Console.WriteLine("        saved again without Bellum: " + again.Length + " bytes, before " + new FileInfo(File_).Length);
    }

    /// <summary>A world that was saved before the server ran Bellum: nothing of Bellum in it.</summary>
    public static void OldWorld(string[] _)
    {
        var (module, behaviours) = Server();
        var data = Write(NewStore());
        var loaded = Read(data);
        Each(behaviours, "every behaviour starts from a world without Bellum's data", b => Tests.Call(loaded, "LoadBehaviorData", b));
    }
}
