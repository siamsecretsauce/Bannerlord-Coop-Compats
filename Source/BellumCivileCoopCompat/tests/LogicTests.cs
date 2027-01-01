using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.Core;
using TaleWorlds.Library;

/// <summary>What was changed for Bellum 1.5.10, with Bellum's own factions and both machines.</summary>
static class LogicTests
{
    static readonly List<string> Gold = new();
    public static bool Pay(Hero giverHero, Hero recipientHero, int amount) { Gold.Add(giverHero.StringId + ">" + recipientHero.StringId + " " + amount); return false; }
    public static bool Quiet() => false;

    static Type FactionType => Tests.T("BellumCivile.FactionObject");
    static IList Factions => (IList)World.Get(Two.Behaviours["FactionManagerBehavior"], "_activeFactions");
    static object Plot(Clan leader, params Clan[] others)
    {
        Factions.Clear();
        ((IDictionary)World.Get(Two.Behaviours["FactionManagerBehavior"], "_pacifiedClans")).Clear();
        var faction = Activator.CreateInstance(FactionType, "The Plot", Two.Realm, leader, Enum.Parse(Tests.T("BellumCivile.FactionType"), "Independence"));
        foreach (var clan in others) Members(faction).Add(clan);
        Factions.Add(faction);
        return faction;
    }
    static List<Clan> Members(object faction) => (List<Clan>)FactionType.GetProperty("Members").GetValue(faction);
    static object Meeting(object faction, Hero lord, Hero player, bool recruit) => Activator.CreateInstance(Tests.T("BellumCivile.Behaviors.FactionNegotiation"), Tests.Any, null, new[] { faction, lord, player, recruit }, null);
    static bool Agree(object meeting, bool paid) => (bool)Tests.Call(meeting, "TryAgree", paid);

    public static void Run(string[] _)
    {
        Two.Start("FactionManagerBehavior", "RebellionSummaryBehavior", "CourtAgendaBehavior");
        var tests = new Harmony("tests");
        tests.Patch(AccessTools.Method(typeof(GiveGoldAction), "ApplyBetweenCharacters"), prefix: new HarmonyMethod(typeof(LogicTests), nameof(Pay)));
        // Bellum's chat lines about a faction need the whole game's texts.
        foreach (var name in new[] { "ShowClanJoinedFaction", "ShowClanLeftFaction", "ShowFactionDisbanded" })
            foreach (var method in AccessTools.GetDeclaredMethods(Tests.T("BellumCivile.NotificationHelper")).Where(m => m.Name == name)) tests.Patch(method, prefix: new HarmonyMethod(typeof(LogicTests), nameof(Quiet)));
        tests.Patch(AccessTools.DeclaredMethod(Tests.Mod("StateMirror"), "SendTo"), prefix: new HarmonyMethod(typeof(LogicTests), nameof(Quiet)));

        Console.WriteLine("  A lord is persuaded to join Anna's plot");
        var plot = Plot(Two.Anna.Clan);
        Two.On(World.Pc);
        bool said = Agree(Meeting(plot, Two.Lord, Two.Anna, true), paid: false);
        Tests.Check("the conversation goes on as agreed", said, string.Join(" | ", Tests.Logged.Skip(Tests.Logged.Count - 2)));
        Tests.Check("nothing changes on the PC", Members(plot).Count == 1 && World.Pc.Outbox.Count == 1);
        Two.Exchange();
        Tests.Check("on the server the house joins", Members(plot).Contains(Two.Lord.Clan), Tests.Logged.Last());
        Tests.Check("no gold moves", Gold.Count == 0);

        Console.WriteLine("  The plot is gone when the request arrives");
        plot = Plot(Two.Anna.Clan);
        Two.On(World.Pc);
        Agree(Meeting(plot, Two.Lord, Two.Anna, true), paid: false);
        Factions.Clear();
        Two.Told.Clear();
        Two.Exchange();
        Tests.Check("the server refuses, and Anna is told", Members(plot).Count == 1 && Two.Told.Count == 1, string.Join(" | ", Two.Told) + " " + Tests.Logged.Last());

        Console.WriteLine("  The same with gold on the table");
        plot = Plot(Two.Anna.Clan);
        Two.On(World.Pc);
        Two.Send("bribe", Two.Lord.StringId, "30000", "", "join");
        Two.Exchange();
        Tests.Check("the house joins and is paid", Members(plot).Contains(Two.Lord.Clan) && Gold.SequenceEqual(new[] { "anna>lord 30000" }), string.Join(", ", Gold) + " " + Tests.Logged.Last());
        Gold.Clear();
        plot = Plot(Two.Anna.Clan);
        ((IDictionary)World.Get(Two.Behaviours["FactionManagerBehavior"], "_pacifiedClans"))[Two.Lord.Clan] = CampaignTime.DaysFromNow(20);
        Two.On(World.Pc);
        Two.Send("bribe", Two.Lord.StringId, "30000", "", "join");
        Two.Exchange();
        Tests.Check("a house that may not join again yet takes no gold", Members(plot).Count == 1 && Gold.Count == 0, string.Join(", ", Gold) + " " + Tests.Logged.Last());

        Console.WriteLine("  Anna rules the realm");
        World.Set(Two.Realm, "_rulingClan", Two.Anna.Clan);
        plot = Plot(Two.Crown.Clan, Two.Lord.Clan);
        Two.On(World.Pc);
        Agree(Meeting(plot, Two.Lord, Two.Anna, false), paid: false);
        Two.Exchange();
        Tests.Check("a member she persuades leaves the plot", !Members(plot).Contains(Two.Lord.Clan) && Factions.Count == 1, Tests.Logged.Last());
        Two.On(World.Pc);
        Agree(Meeting(plot, Two.Crown, Two.Anna, false), paid: false);
        Two.Exchange();
        Tests.Check("its leader ends it", Factions.Count == 0, Tests.Logged.Last());
        World.Set(Two.Realm, "_rulingClan", Two.Crown.Clan);

        Console.WriteLine("  Someone else's plot");
        plot = Plot(Two.Bert.Clan);
        Two.On(World.Pc);
        Two.Send("bribe", Two.Lord.StringId, "0", "", "join", "persuaded");
        Two.Exchange();
        Tests.Check("Anna can't recruit for Bert", Members(plot).Count == 1);

        Console.WriteLine("  Alone");
        Two.On(null);
        plot = Plot(Two.Anna.Clan);
        World.Set(Game.Current, "PlayerTroop", Two.Anna.CharacterObject); World.Set(World.Realm, "PlayerDefaultFaction", Two.Anna.Clan); World.Set(World.Realm, "MainParty", Two.Anna.PartyBelongedTo);
        Tests.Check("Bellum does it itself", Agree(Meeting(plot, Two.Lord, Two.Anna, true), paid: false) && Members(plot).Contains(Two.Lord.Clan));

        Offers(tests);
        Deadline();
    }

    static readonly List<string> Shown = new();
    public static bool Show(object __0) { Shown.Add(((Clan)World.Get(__0, "Recipient")).StringId); return false; }
    public static bool Valid(object __0, ref bool __result) { __result = World.Get(__0, "Recipient") == Clan.PlayerClan; return false; }

    // Rewards Bellum offers after a civil war: each player sees their own, and the others' stay.
    static void Offers(Harmony tests)
    {
        Console.WriteLine("  Offers of a title to two players");
        var court = Two.Behaviours["CourtAgendaBehavior"];
        tests.Patch(AccessTools.DeclaredMethod(court.GetType(), "ShowTitleOffer"), prefix: new HarmonyMethod(typeof(LogicTests), nameof(Show)));
        tests.Patch(AccessTools.DeclaredMethod(court.GetType(), "ValidTribunalOffer"), prefix: new HarmonyMethod(typeof(LogicTests), nameof(Valid)));
        var list = (IList)World.Get(court, "_tribunalOffers");
        foreach (var hero in new[] { Two.Bert, Two.Anna })
        {
            var offer = Activator.CreateInstance(Tests.T("BellumCivile.CourtTitleGrantRecord"), true);
            World.Set(offer, "Recipient", hero.Clan);
            list.Add(offer);
        }
        Two.On(World.Host);
        bool Ask() => (bool)Tests.Call(court, "ProcessTribunalRewardInquiry");
        Tests.Check("the server's own placeholder is asked nothing", !Ask() && list.Count == 2 && Shown.Count == 0);
        bool asked = false;
        var run = Tests.Mod("AsPlayer").GetMethod("Run", Tests.Any);
        run.Invoke(null, new object[] { Two.Anna, (Action)(() => asked = Ask()) });
        Tests.Check("Anna sees hers, and Bert's isn't lost", asked && Shown.SequenceEqual(new[] { Two.Anna.Clan.StringId }) && list.Count == 2, string.Join(",", Shown) + " " + list.Count);
        run.Invoke(null, new object[] { Two.Bert, (Action)(() => asked = Ask()) });
        Tests.Check("then Bert sees his", asked && Shown.Last() == Two.Bert.Clan.StringId && list.Count == 2);
        list.Clear();
    }

    // Coop's own vote manager reaches the end of a round.
    static void Deadline()
    {
        Console.WriteLine("  A treaty vote runs out");
        var target = AccessTools.DeclaredMethod(Tests.T("GameInterface.Services.Kingdoms.KingdomDecisionVoteManager"), "ApplyMissingAbstentions");
        Tests.Check("the module listens to Coop's deadline", Harmony.GetPatchInfo(target)?.Postfixes.Any(p => p.PatchMethod.DeclaringType.Name == "VoteDeadline") == true);
        Two.On(World.Host);
        Two.Told.Clear();
        var tell = (Action<Kingdom, string>)Tests.Static(Tests.Mod("Hooks"), "TellRealm");
        tell(Two.Realm, "The war goes on.");
        World.Deliver(World.Host, World.Pc, Two.ServerPeer, to => to == Two.AnnaPeer);
        Two.On(World.Pc);
        Tests.Call(Tests.Mod("Agency"), "Tick");
        Tests.Check("the realm's players are told about a treaty", Two.Told.SequenceEqual(new[] { "The war goes on." }), string.Join(" | ", Two.Told));
    }
}
