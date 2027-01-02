using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Common;
using Common.Messaging;
using CoopReinforcements;
using GameInterface.Services.MapEvents;
using GameInterface.Services.MapEvents.Messages;
using GameInterface.Services.MapEvents.Messages.Start;
using GameInterface.Services.Players.Data;
using HarmonyLib;
using LiteNetLib;
using Missions.Messages;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using static World;

static class Tests
{
    static int _count, _failed;
    static void Ok(bool good, string what) { _count++; if (!good) _failed++; Console.WriteLine((good ? "  ok    " : "  FAIL  ") + what); }

    static void Part(string name, Action test)
    {
        Console.WriteLine(name);
        try { test(); }
        catch (Exception e) { _count++; _failed++; Console.WriteLine("  FAIL  stopped by " + (e is TargetInvocationException ? e.InnerException : e)); }
    }

    static Kingdom _north, _south, _far;
    static MobileParty _anna, _enemy;
    static Settlement _town;
    static CharacterObject _man;
    static MapEvent _battle;
    static NetPeer _peer;
    static double _seconds = 1000, _dice;
    static int _battles;
    static readonly Ears Heard = new();
    static readonly Dictionary<MobileParty, float> Roads = new();
    static readonly List<MobileParty> Left = new();

    class Ears
    {
        public readonly List<(MapEvent Battle, List<MapEventParty> Parties)> Added = new();
        public void Hear(MessagePayload<MapEventInvolvedPartiesAdded> p) => Added.Add((p.What.MapEvent, p.What.AddedParties.ToList()));
    }

    // ---- what the engine or a whole campaign would do

    static int _kind;
    public static bool Kind(ref MapEvent.BattleTypes __result) { __result = (MapEvent.BattleTypes)_kind; return false; }
    public static bool Named(MobileParty __instance, ref TextObject __result) { __result = new TextObject(__instance.LeaderHero.StringId); return false; }
    public static bool Skip() => false;
    public static bool War(IFaction __0, IFaction __1, ref bool __result) { __result = __0 == _north && __1 == _south || __0 == _south && __1 == _north; return false; }
    public static bool Speed(ref float __result) { __result = 5; return false; }
    public static bool Leave(MobileParty mobileParty) { Left.Add(mobileParty); Place(mobileParty.LeaderHero, null); return false; }
    public static bool No(ref bool __result) => __result = false;

    static void Stub(Type type, string method, string with) => new Harmony("engine").Patch(AccessTools.Method(type, method) ?? throw new Exception("no " + method), new HarmonyMethod(typeof(Tests), with));

    static MobileParty Lord(string id, Kingdom kingdom, float away, int men, float road = -2)
    {
        MobileParty party = MakeParty(MakeHero(id, MakeClan(id, kingdom, 100), 100));
        party.MemberRoster.AddToCounts(_man, men - 1);
        World.Set(party, "_position", new CampaignVec2(new Vec2(away, 0), true));
        World.Set(party, "IsLordParty", true);
        World.Set(party, "Ai", World.New<MobilePartyAi>());
        Registry["PartyBase_" + id] = party.Party;
        Roads[party] = road == -2 ? away : road;
        return party;
    }

    static MapEvent Fight(MobileParty defender, MobileParty attacker)
    {
        var battle = World.New<MapEvent>();
        string id = "battle" + ++_battles;
        battle.StringId = id;
        _kind = (int)MapEvent.BattleTypes.FieldBattle;
        World.Set(battle, "Position", new CampaignVec2(Vec2.Zero, true));
        var sides = new MapEventSide[2];
        World.Set(battle, "_sides", sides);
        World.Set(battle, "Component", World.New(typeof(MapEvent).Assembly.GetType("TaleWorlds.CampaignSystem.MapEvents.FieldBattleEventComponent")));
        World.Set(World.Get(battle, "Component"), "MapEvent", battle);
        int i = 0;
        foreach (MobileParty party in new[] { defender, attacker })
        {
            var side = (MapEventSide)Activator.CreateInstance(typeof(MapEventSide), Any, null, new object[] { battle, (BattleSideEnum)i, party.Party }, null);
            World.Set(side, "_nearbyPartiesAddedToPlayerMapEvent", new MBList<MobileParty>());
            sides[i++] = side;
            World.Set(party.Party, "_mapEventSide", side);
            ((MBList<MapEventParty>)World.Get(side, "_battleParties")).Add((MapEventParty)Activator.CreateInstance(typeof(MapEventParty), Any, null, new object[] { party.Party }, null));
        }
        foreach (MapEventSide side in sides) foreach (MapEventParty p in side.Parties) p.Update();
        Registry["MapEvent_" + id] = battle;
        ((MBList<MapEvent>)World.Get(Realm.MapEventManager, "_mapEvents")).Add(battle);
        return battle;
    }

    static string Id(MapEvent battle) => "MapEvent_" + battle.StringId;
    static void Hosted(MapEvent battle) => Hosts.Set(Id(battle), new BattleHostAssignment("anna", new string[0], 1));

    static void Pass(double seconds) { for (double t = 0; t < seconds; t++) { _seconds++; Battles.Tick(); } }

    static void Fresh()
    {
        foreach (MobileParty party in Parties.ToList()) { World.Set(party.Party, "_mapEventSide", null); if (party != _anna && party != _enemy) Parties.Remove(party); }
        ((MBList<MapEvent>)World.Get(Realm.MapEventManager, "_mapEvents")).Clear();
        Heard.Added.Clear(); Texts.Clear(); Left.Clear(); _dice = 0;
        _battle = Fight(_anna, _enemy);
        Battles.Tick();
    }

    static bool In(MobileParty party, BattleSideEnum side) => party.MapEvent == _battle && _battle.GetMapEventSide(side).Parties.Any(p => p.Party == party.Party);

    static void Kill(MobileParty party, int men)
    {
        FlattenedTroopRoster troops = _battle.DefenderSide.Parties.Concat(_battle.AttackerSide.Parties).First(p => p.Party == party.Party).Troops;
        foreach (FlattenedTroopRosterElement man in troops.Where(t => !t.IsKilled).Take(men).ToList()) troops.OnTroopKilled(man.Descriptor);
    }

    public static int Run(bool withoutModule)
    {
        Part("setting up", Setup);
        if (_failed > 0) return 1;
        Part("without this module", Without);
        Part("who comes, and when", Comes);
        Part("who doesn't", Stays);
        Part("battles", Kinds);
        Part("the end of a battle", Ends);
        Part("the log", TheLog);
        Part("settings", Options);
        Console.WriteLine(_failed == 0 ? "all " + _count + " passed" : _failed + " of " + _count + " FAILED");
        return _failed;
    }

    static void Setup()
    {
        AccessTools.Method(typeof(GameThread), "Initialize")?.Invoke(GameThread.Instance, null);
        World.Set(GameThread.Instance, "m_GameLoopThreadId", Environment.CurrentManagedThreadId);
        Create();
        World.Set(Realm, "MapEventManager", World.New<MapEventManager>());
        World.Set(Realm.MapEventManager, "_mapEvents", new MBList<MapEvent>());

        // Coop's own rules for joining, from its shipped DLL.
        var coop = new Harmony("coop");
        foreach (string patches in new[] { "GameInterface.Services.MapEventSides.Patches.MapEventSidePatches", "GameInterface.Services.MapEvents.Patches.MapEventPatches", "GameInterface.Services.MapEvents.Patches.InteractionPatches" })
            foreach (string method in new[] { "Prefix_AddPartyInternal:MapEventSide.AddPartyInternal", "TranspilerBattlePartiesAdd:MapEventSide.AddPartyInternal:t", "Postfix_AddInvolvedPartyInternal:MapEvent.AddInvolvedPartyInternal:p", "Prefix_CanPartyJoinBattle:MapEvent.CanPartyJoinBattle", "Postfix_CanPartyJoinBattle:MapEvent.CanPartyJoinBattle:p" })
            {
                string[] parts = method.Split(':', '.');
                MethodInfo mine = AccessTools.Method(AccessTools.TypeByName(patches), parts[0]);
                if (mine == null) continue;
                MethodInfo game = AccessTools.Method(parts[1] == "MapEvent" ? typeof(MapEvent) : typeof(MapEventSide), parts[2]);
                string kind = parts.Length > 3 ? parts[3] : "";
                coop.Patch(game, kind == "" ? new HarmonyMethod(mine) : null, kind == "p" ? new HarmonyMethod(mine) : null, kind == "t" ? new HarmonyMethod(mine) : null);
            }
        Ok(coop.GetPatchedMethods().Count() == 3, "Coop's rules for joining are in");

        Stub(typeof(FactionManager), "IsAtWarAgainstFaction", nameof(War));
        new Harmony("engine").Patch(AccessTools.PropertyGetter(typeof(MobileParty), "Speed"), new HarmonyMethod(typeof(Tests), nameof(Speed)));
        new Harmony("engine").Patch(AccessTools.PropertyGetter(typeof(Hero), "IsWounded"), new HarmonyMethod(typeof(Tests), nameof(No)));
        new Harmony("engine").Patch(AccessTools.PropertyGetter(typeof(PartyBase), "IsVisible"), new HarmonyMethod(typeof(Tests), nameof(No)));
        new Harmony("engine").Patch(AccessTools.PropertyGetter(typeof(MapEvent), "EventType"), new HarmonyMethod(typeof(Tests), nameof(Kind)));
        Stub(typeof(PartyBase), "SetVisualAsDirty", nameof(Skip));
        Stub(typeof(MapEvent), "RecalculateRenownAndInfluenceValuesOnPartyInvolved", nameof(Skip));
        Stub(typeof(MapEvent), "ResetUnsuitablePartiesThatWereTargetingThisMapEvent", nameof(Skip));
        Stub(AccessTools.TypeByName("TaleWorlds.CampaignSystem.MapEvents.FieldBattleEventComponent"), "SetPartyBaseEventLocalPosition", nameof(Skip));
        Stub(typeof(LeaveSettlementAction), "ApplyForParty", nameof(Leave));

        _north = MakeKingdom("north"); _south = MakeKingdom("south"); _far = MakeKingdom("far");
        _town = MakeTown("town_ES1", _north, 5000);
        _man = MakeTroop("recruit");
        _anna = Lord("Player1", _north, 0, 50);
        _enemy = Lord("enemy", _south, 0, 50);

        Host = MakeMachine(true);
        On(Host);
        var player = new Player("anna", "Hero_Player1", "MobileParty_party_Player1", "Clan_Player1", "");
        if (!Host.Players.AddPlayer(player)) throw new Exception("player not accepted");
        _peer = MakePeer(player);
        // As on a server: there is a main party, but it is nobody's.
        MobileParty nobody = Lord("nobody", _far, 999, 1);
        Parties.Remove(nobody);
        World.Set(Realm, "MainParty", nobody);
        new Harmony("engine").Patch(AccessTools.PropertyGetter(typeof(MobileParty), "Name"), new HarmonyMethod(typeof(Tests), nameof(Named)));
        MessageBroker.Instance.Subscribe<MapEventInvolvedPartiesAdded>(Heard.Hear);

        Battles.Seconds = () => _seconds;
        Battles.Dice = () => _dice;
        Battles.Way = (party, to, most) => Roads[party];
        string missing = CoopReinforcements.Coop.Find();
        Ok(missing == null, "everything this module needs is in this Coop version" + (missing == null ? "" : ": no " + missing));
    }

    static void Without()
    {
        Fresh();
        MobileParty friend = Lord("friend", _north, 10, 30);
        Ok(!_battle.CanPartyJoinBattle(friend.Party, BattleSideEnum.Defender), "the fault: once Coop's join window is over, a friend may not join");
        friend.MapEventSide = _battle.DefenderSide;
        Ok(!_battle.DefenderSide.Parties.Any(p => p.Party == friend.Party) && Heard.Added.Count == 0, "and is turned away when he tries");
    }

    static void Comes()
    {
        Fresh();
        MobileParty friend = Lord("friend", _north, 10, 30), foe = Lord("foe", _south, 20, 40), neutral = Lord("neutral", _far, 5, 30);
        Pass(300);
        Ok(_battle.DefenderSide.Parties.Count == 1, "nobody sets out while the battle isn't being fought yet");
        Hosted(_battle);
        Pass(90);
        Ok(!In(friend, BattleSideEnum.Defender), "a friend 10 away isn't there after 90 seconds");
        Pass(30);
        Ok(In(friend, BattleSideEnum.Defender), "but after two minutes");
        Ok(Heard.Added.Count == 1 && Heard.Added[0].Parties.Any(p => p.Party == friend.Party), "Coop is told, which sends his soldiers to the battle");
        Ok(((MBList<MobileParty>)World.Get(_battle.DefenderSide, "_nearbyPartiesAddedToPlayerMapEvent")).Contains(friend), "and sends him home if the last player leaves");
        Ok(Texts.Count == 1 && Texts[0].To == _peer && Texts[0].Text.Contains("friend arrives with 30 men to help the defenders"), "the player reads: " + Texts.FirstOrDefault().Text);
        Ok(!In(foe, BattleSideEnum.Attacker), "the enemy is twice as far away");
        Pass(100);
        Ok(In(foe, BattleSideEnum.Attacker) && !In(foe, BattleSideEnum.Defender), "and comes later, on the other side");
        Ok(neutral.MapEvent == null, "a neutral lord stays out");
        Ok(!_battle.CanPartyJoinBattle(Lord("late", _north, 5, 10).Party, BattleSideEnum.Defender), "afterwards Coop's join window is as it was");
        MobileParty second = Lord("second", _north, 2, 20);
        Pass(130);
        Ok(In(second, BattleSideEnum.Defender), "someone who comes near during the battle joins too");

        Fresh(); Hosted(_battle);
        MobileParty leader = Lord("marshal", _north, 10, 30), follower = Lord("follower", _north, 10, 25);
        var army = World.New<Army>();
        World.Set(army, "_parties", new MBList<MobileParty> { leader, follower });
        World.Set(army, "LeaderParty", leader);
        World.Set(leader, "_army", army); World.Set(follower, "_army", army);
        World.Set(follower, "_attachedTo", leader);
        ((MBList<MobileParty>)World.Get(leader, "_attachedParties")).Add(follower);
        Pass(200);
        Ok(In(leader, BattleSideEnum.Defender) && In(follower, BattleSideEnum.Defender), "an army comes as a whole");
        Ok(Texts.Count == 1 && Texts[0].Text.Contains("55 men"), "and counts as one");

        Fresh(); Hosted(_battle);
        MobileParty resting = Lord("resting", _north, 10, 30);
        Place(resting.LeaderHero, _town);
        Pass(200);
        Ok(In(resting, BattleSideEnum.Defender) && Left.Contains(resting), "a lord in a town leaves it first");
    }

    static void Stays()
    {
        void No(string what, Action<MobileParty> make, float away = 10, float road = -2)
        {
            Fresh(); Hosted(_battle);
            MobileParty party = Lord("x", _north, away, 30, road);
            make(party);
            Pass(400);
            Ok(!_battle.DefenderSide.Parties.Any(p => p.Party == party.Party), what);
        }
        No("too far away", p => { }, 51);
        No("near, but the way around the lake is long", p => { }, 10, 80);
        No("no way at all", p => { }, 10, -1);
        No("at sea", p => World.Set(p, "_isCurrentlyAtSea", true));
        No("used by a quest", p => World.Set(p, "_isCurrentlyUsedByAQuest", true));
        No("talking to another player", p => World.Set(p.Ai, "_isDisabled", true));
        No("without healthy soldiers", p => p.MemberRoster.Clear());
        No("a garrison", p => { World.Set(p, "IsLordParty", false); World.Set(p, "IsGarrison", true); });
        No("unlucky", p => _dice = 0.5);
        Fresh(); Hosted(_battle);
        _dice = 0.99;
        MobileParty brother = Lord("brother", _north, 5, 30);
        World.Set(brother, "_actualClan", _anna.ActualClan);
        Pass(200);
        Ok(In(brother, BattleSideEnum.Defender), "but the player's own clan always comes");

        Fresh(); Hosted(_battle);
        MobileParty fickle = Lord("fickle", _north, 10, 30);
        Pass(60);
        World.Set(fickle, "_actualClan", MakeClan("traitors", _far, 1));
        Pass(200);
        Ok(fickle.MapEvent == null, "who has changed sides on the way stays out");

        Fresh(); Hosted(_battle);
        for (int i = 0; i < 9; i++) Lord("many" + i, _north, 5 + i, 10);
        Pass(400);
        Ok(_battle.DefenderSide.Parties.Count == 6, "nine could come, five do");
    }

    static void Kinds()
    {
        void No(string what, Action make)
        {
            Fresh(); make(); Hosted(_battle);
            MobileParty friend = Lord("friend", _north, 5, 30);
            Pass(300);
            Ok(friend.MapEvent == null, what);
        }
        No("a siege is left alone", () => _kind = (int)MapEvent.BattleTypes.Siege);
        No("a battle at sea too", () => World.Set(_battle, "Position", new CampaignVec2(Vec2.Zero, false)));
        No("and a battle of a quest", () => World.Set(_enemy, "_isCurrentlyUsedByAQuest", true));
        World.Set(_enemy, "_isCurrentlyUsedByAQuest", false);
        Fresh();
        MobileParty a = Lord("a", _north, 5, 30), b = Lord("b", _south, 5, 30), c = Lord("c", _north, 5, 30);
        ((MBList<MapEvent>)World.Get(Realm.MapEventManager, "_mapEvents")).Clear();
        MapEvent others = Fight(a, b);
        Hosted(others);
        Pass(300);
        Ok(c.MapEvent == null, "a battle without players too");
    }

    static void Ends()
    {
        Fresh(); Hosted(_battle);
        MobileParty friend = Lord("friend", _north, 10, 30);
        Pass(60);
        MessageBroker.Instance.Publish(null, new BattleResolvedStateRecorded(Id(_battle), BattleState.DefenderVictory));
        Pass(200);
        Ok(friend.MapEvent == null, "once somebody has won, nobody arrives any more");

        Fresh(); Hosted(_battle);
        MobileParty foe = Lord("foe", _south, 10, 30);
        Pass(60);
        Kill(_enemy, 50);
        Pass(200);
        Ok(foe.MapEvent == null, "nobody joins a side that has no soldiers left, only to be captured");

        Fresh(); Hosted(_battle);
        foe = Lord("foe", _south, 10, 5);
        Pass(60);
        Kill(_enemy, 48);
        Pass(200);
        Ok(foe.MapEvent == null, "nor a hopeless one (7 against 50)");

        Fresh(); Hosted(_battle);
        foe = Lord("foe", _south, 10, 30);
        Pass(60);
        Kill(_enemy, 48);
        Pass(200);
        Ok(In(foe, BattleSideEnum.Attacker), "but if it can turn the battle (32 against 50)");

        Fresh(); Hosted(_battle);
        friend = Lord("friend", _north, 10, 30);
        Pass(60);
        Hosts.Remove(Id(_battle));
        Pass(200);
        Ok(friend.MapEvent == null, "nobody arrives when the last player has left");
    }

    static string LogFile => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(Environment.GetEnvironmentVariable("MODULE_DLL")))), "CoopReinforcements.log");
    static string LastLine(string with) => System.IO.File.ReadAllLines(LogFile).LastOrDefault(l => l.Contains(with)) ?? "";

    static void TheLog()
    {
        Fresh(); Hosted(_battle);
        MobileParty friend = Lord("friend", _north, 10, 30);
        friend.MemberRoster.AddToCounts(_man, 4, false, 4);
        Pass(200);
        Ok(In(friend, BattleSideEnum.Defender) && LastLine("has started").Contains("defenders (") && LastLine("has started").Contains("attackers ("), "who fights: " + LastLine("has started"));
        Ok(LastLine("friend of").Contains("joins the defenders with 30 men"), "who joins, and for whom he fights: " + LastLine("friend of"));
        Pass(30);
        Ok(!LastLine("after battle").Contains(_battle.StringId + ":"), "nothing about afterwards while the battle lasts");
        friend.MemberRoster.AddToCounts(_man, -5);
        friend.MemberRoster.AddToCounts(_man, 0, false, 3);
        World.Set(friend.Party, "_mapEventSide", null);
        ((MBList<MapEvent>)World.Get(Realm.MapEventManager, "_mapEvents")).Clear();
        Pass(3);
        string after = LastLine("after battle");
        Ok(after.Contains("friend came with 30 healthy, 4 wounded, 0 prisoners; now 22 healthy, 7 wounded, 0 prisoners"), "before and after: " + after);
        int lines = System.IO.File.ReadAllLines(LogFile).Length;
        Pass(30);
        Ok(System.IO.File.ReadAllLines(LogFile).Length == lines, "said once");

        Fresh(); Hosted(_battle);
        MobileParty lost = Lord("lost", _north, 10, 30);
        Pass(200);
        World.Set(lost.Party, "_mapEventSide", null);
        lost.IsActive = false;
        Pass(3);
        Ok(LastLine("after battle").Contains("lost came with 30 healthy") && LastLine("after battle").Contains("no longer exists"), "a party that was wiped out: " + LastLine("after battle"));

        // A new start of the server.
        Type log = typeof(CoopReinforcements.SubModule).Assembly.GetType("CoopReinforcements.Log");
        void Restart() { World.Set(log, "_started", false); AccessTools.Method(log, "Line").Invoke(null, new object[] { "hello again" }); }
        string before = System.IO.File.ReadAllText(LogFile);
        Restart();
        string now = System.IO.File.ReadAllText(LogFile);
        Ok(now.StartsWith(before) && now.Contains("---- server start") && now.TrimEnd().EndsWith("hello again"), "a restart keeps what was there");
        System.IO.File.AppendAllText(LogFile, new string('x', 1000001));
        Restart();
        Ok(new System.IO.FileInfo(LogFile).Length < 1000 && new System.IO.FileInfo(System.IO.Path.ChangeExtension(LogFile, ".old.log")).Length > 1000000, "a big one is put aside");
    }

    static void Options()
    {
        var said = new List<string>();
        Settings s = Settings.Read(new[] { "; text", "Distance = 12.5", "mostparties=3", "Bandits = 0", "SecondsPerHour = fast", "Nonsense = 1", "LeastShare = 400" }, said.Add);
        Ok(s.Distance == 12.5f && s.MostParties == 3 && !s.Bandits && s.Caravans && s.SecondsPerHour == 45 && s.LeastShare == 100, "numbers, limits and defaults");
        Ok(said.Count == 2, "what can't be used is reported");
        Settings file = Settings.Read(System.IO.File.ReadAllLines(Environment.GetEnvironmentVariable("SETTINGS_FILE")), said.Add);
        Ok(said.Count == 2 && file.ToString() == new Settings().ToString() && file.Bandits && file.Messages && file.FromSettlements && file.Villagers, "the file that comes with the module holds the defaults: " + file);
        Ok(Math.Abs(s.Delay(0, 5, 0) - 30) < 0.01 && Math.Abs(s.Delay(10, 5, 0.5) - 120) < 0.01 && s.Delay(10, 0, 0.5) > 400, "10 away at speed 5 takes two minutes");
    }
}
