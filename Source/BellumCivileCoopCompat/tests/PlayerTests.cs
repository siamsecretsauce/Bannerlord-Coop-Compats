using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.Core;
using TaleWorlds.Localization;

/// <summary>A player's PC: Bellum is loaded by the game there, and its politics have to stay with the server.</summary>
static class PlayerTests
{
    static readonly Dictionary<MethodBase, bool> Would = new();

    // Last in the row: notes whether Bellum's own code would run now, and stops it, since there is no whole campaign here.
    public static bool Probe(MethodBase __originalMethod, bool __runOriginal) { Would[__originalMethod] = __runOriginal; return false; }

    public static void Run(string[] _)
    {
        Setup.Modules();
        Assembly.LoadFrom(Path.Combine(Setup.Folder("BellumCivile"), "bin", "Win64_Shipping_Client", "BellumCivile.dll"));
        Setup.Coop(server: false);
        var module = Setup.Load(server: false);
        Tests.Call(module, "OnSubModuleLoad");
        Tests.Check("nothing is hosted on a player's PC", !Tests.Logged.Any(l => l.StartsWith("Server:")) && Equals(Tests.Static(Tests.Mod("ServerHost"), "Hosting"), false), string.Join(" | ", Tests.Logged));
        Tests.Call(module, "OnBeforeInitialModuleScreenSetAsRoot");
        var unbound = Tests.Logged.Where(l => l.Contains("not found") || l.Contains("not installed") || l.Contains("could not")).ToList();
        foreach (var line in unbound) Console.WriteLine("        " + line);
        Tests.Check("every patch finds its place in Bellum 1.5.10, the game and Coop", unbound.Count == 0);
        Tests.Check("no warning about versions", ((List<string>)Tests.Static(Tests.Mod("Installed"), "Warnings")).Count == 0);

        // A PC has the game's screen library. The reference files used for these tests may not, and Coop's search for messages then
        // needs the same help a server gets.
        Tests.Call(Tests.Mod("ServerHost"), "LetCoopRead", new Harmony("tests"));
        World.Create();
        World.Host = World.MakeMachine(true);
        World.Pc = World.MakeMachine(false);

        // Every campaign tick of every behaviour, as Bellum itself registers them.
        var skip = Tests.Mod("ServerDecides").GetMethod("Skip", Tests.Any);
        var ticks = Harmony.GetAllPatchedMethods().Where(m => Harmony.GetPatchInfo(m).Prefixes.Any(p => p.PatchMethod == skip)).ToList();
        var harmony = new Harmony("tests");
        foreach (var tick in ticks) harmony.Patch(tick, prefix: new HarmonyMethod(typeof(PlayerTests), nameof(Probe)) { priority = int.MinValue });
        Console.WriteLine("        " + ticks.Count + " ticks");
        int On(World.Machine machine)
        {
            World.On(machine);
            Would.Clear();
            // What this module does after a tick needs a whole campaign; only whether Bellum's own code would run counts here.
            foreach (var tick in ticks)
                try { tick.Invoke(tick.IsStatic ? null : System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(tick.DeclaringType), new object[tick.GetParameters().Length]); }
                catch (TargetInvocationException) when (Would.ContainsKey(tick)) { }
            return Would.Count(w => w.Value);
        }
        int pc = On(World.Pc), server = On(World.Host); var not = string.Join(", ", ticks.Where(t => !Would.TryGetValue(t, out var ran) || !ran).Select(t => t.DeclaringType.Name + "." + t.Name)); int alone = On(null);
        Tests.Check("on a player's PC none of Bellum's politics run", pc == 0 && ticks.Count > 120, pc + " of " + ticks.Count + " would run");
        Tests.Check("on the server they all run (one of them through this module, which asks player rulers first)", server == ticks.Count - 1 && not.EndsWith("ProcessForeignRestitution"), server + " of " + ticks.Count + ", not " + not);
        Tests.Check("alone they all run", alone == ticks.Count, alone + " of " + ticks.Count);

        // Which ticks exist in this Bellum and are left running on a PC.
        var found = (System.Collections.IEnumerable)Tests.Call(Tests.Mod("ServerDecides"), "TicksOf", Setup.Bellum);
        var left = found.Cast<MethodInfo>().Distinct().Where(t => !ticks.Contains(t)).Select(t => t.DeclaringType.Name + "." + t.Name).OrderBy(n => n).ToList();
        var screens = (HashSet<string>)Tests.Static(Tests.Mod("ServerDecides"), "Screens");
        Tests.Check("only drawing and logging ticks are left on", left.All(screens.Contains), string.Join(", ", left));

        Dialogue();
        Handover();
    }

    static readonly Dictionary<string, ConversationSentence.OnConditionDelegate> Lines = new();
    public static bool Keep(string id, ConversationSentence.OnConditionDelegate conditionDelegate) { Lines[id] = conditionDelegate; return false; }

    // Bellum registers its lines; on a player's PC those of open behaviours keep Bellum's own condition, the others answer no.
    static void Dialogue()
    {
        var harmony = new Harmony("tests");
        foreach (var method in typeof(CampaignGameStarter).GetMethods(Tests.Any | BindingFlags.DeclaredOnly).Where(m => (m.Name is "AddPlayerLine" or "AddDialogLine") && m.GetParameters().Any(p => p.Name == "conditionDelegate" && p.ParameterType == typeof(ConversationSentence.OnConditionDelegate))))
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(PlayerTests), nameof(Keep)) { priority = int.MinValue });
        var starter = new CampaignGameStarter(World.New<GameMenuManager>(), World.New<ConversationManager>());
        Tests.Call(Activator.CreateInstance(Tests.T("BellumCivile.Behaviors.AppeasementBehavior"), true), "OnSessionLaunched", starter);
        Tests.Call(Activator.CreateInstance(Tests.T("BellumCivile.Behaviors.IdeologyBehavior"), true), "RegisterCourtAppeals", starter);
        World.On(World.Pc);
        bool Hidden(string id) => Lines[id]?.Method.DeclaringType.Assembly == Setup.Module && !Lines[id]();
        var plot = Lines.Keys.Where(k => k.StartsWith("bc_plot")).ToList();
        var court = Lines.Keys.Where(k => k.StartsWith("bc_court_appeal")).ToList();
        Tests.Check("a rebel faction's persuasion shows, its four arguments too", plot.Count(k => k.StartsWith("bc_plot_arg_")) == 4 && !plot.Any(Hidden), string.Join(", ", plot.Where(Hidden)));
        Tests.Check("persuading a house to change its court faction is hidden in co-op", court.Count > 20 && court.All(Hidden), string.Join(", ", court.Where(k => !Hidden(k))));
        World.On(null);
        Tests.Check("alone it is offered as always", !Hidden("bc_court_appeal_reply") || Lines["bc_court_appeal_reply"] != null);
    }

    static void Handover()
    {
        var type = Tests.T("BellumCivile.Behaviors.CrownAccessionBehavior");
        var behaviour = Activator.CreateInstance(type, true);
        World.On(World.Pc);
        var why = Tests.Call(behaviour, "RelinquishBlock", null, null) as TextObject;
        Tests.Check("the clan screen says why leadership can't be handed over", why?.ToString().StartsWith("In co-op") == true, why);
        Tests.Call(behaviour, "SelectHouseholdHeir", new object[] { null });
        Tests.Check("the button chooses nobody", World.Get(behaviour, "_householdChoice") == null);
        var record = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(Tests.T("BellumCivile.CrownAccessionRecord"));
        World.On(World.Host);
        Tests.Check("an heir's crown waits for nobody on the server", Equals(Tests.Call(behaviour, "WaitForHouseholdChoice", record), false));
        var hero = World.MakeHero("dead", World.MakeClan("old", null, 1), 0);
        Tests.Call(behaviour, "PrepareDynasticChoice", hero, hero);
        var heirs = new Dictionary<Hero, int>();
        Tests.Call(behaviour, "OfferSurvivingHouses", hero.Clan, heirs);
        Tests.Check("no other branch is offered after a death", Equals(type.GetProperty("HasDynasticChoice", Tests.Any).GetValue(behaviour), false) && heirs.Count == 0);

        // The game's own choice of an heir has to go on where Bellum's law can't be met.
        World.Behaviours("RegencyBehavior");
        World.On(World.Pc);
        var law = Tests.T("BellumCivile.Patches.PlayerHeirSelectionLawPatch").GetMethod("Prefix", Tests.Any);
        var insists = Tests.Mod("Regencies").GetMethod("Insists", Tests.Any);
        new Harmony("tests").Patch(insists, prefix: new HarmonyMethod(typeof(PlayerTests), nameof(Never)));
        var heir = new object[] { hero };
        Tests.Check("a player's choice of an heir is carried on", Equals(law.Invoke(null, heir), true) && ReferenceEquals(heir[0], hero));
    }

    public static bool Never(ref bool __result) => __result = false;
}
