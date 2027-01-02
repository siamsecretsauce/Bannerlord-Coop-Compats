using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Autofac;
using Common;
using Common.Messaging;
using Common.Network;
using GameInterface;
using GameInterface.Policies;
using GameInterface.Services.Education.Interfaces;
using GameInterface.Services.Education.Messages;
using GameInterface.Services.ObjectManager;
using GameInterface.Services.Players;
using GameInterface.Services.Players.Data;
using HarmonyLib;
using LiteNetLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.Core;
using TaleWorlds.Library;
using static World;

/// <summary>Stand-in for an interface whose real class needs a network or a running game.</summary>
class Fake : DispatchProxy
{
    Func<MethodInfo, object[], object> _answer;

    protected override object Invoke(MethodInfo method, object[] arguments)
    {
        object result = _answer(method, arguments);
        return result == null && method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : result;
    }

    public static T Of<T>(Func<MethodInfo, object[], object> answer) where T : class
    {
        T fake = DispatchProxy.Create<T, Fake>();
        ((Fake)(object)fake)._answer = answer;
        return fake;
    }
}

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

    sealed class Line
    {
        public int Number, Target;
        public string Name, Gains;
        public List<string> Chosen;
    }

    const string Me = "player-1", Other = "player-2";
    static int[] Ages = { 2, 5, 8, 11, 14, 16 };
    static readonly int[] Years = { 2, 5, 8, 11, 14, 16 };
    static Line[] _pc;
    static EducationCampaignBehaviorInterface _coop;
    static string _log;

    // ---- the server

    static PlayerManager _players;
    static readonly List<(int Age, string To)> Asked = new();
    static readonly List<object> Sent = new();
    static IContainer _container;
    static Hero _player;
    static Player _registration;

    class Ears { public void Hear(MessagePayload<SendEducationNotification> p) => Asked.Add((p.What.Age, p.What.ControllerId)); }
    static readonly Ears Listening = new();

    static void StartServer()
    {
        ModInformation.IsServer = true;
        var objects = Fake.Of<IObjectManager>((method, a) =>
        {
            if (method.Name.StartsWith("TryGetObject"))
            {
                string id = a[0] is uint handle ? Registry.Keys.ElementAt((int)handle) : method.GetGenericArguments()[0].Name + "_" + a[0];
                a[1] = Registry.TryGetValue(id, out var found) ? found : null;
                return a[1] != null;
            }
            return null;
        });
        _players = new PlayerManager(Serilog.Core.Logger.None, objects, null, MessageBroker.Instance);
        var network = Fake.Of<INetwork>((method, a) => { if (method.Name == "Send") Sent.Add(a[1]); return null; });
        NewService();
        var builder = new ContainerBuilder();
        builder.RegisterInstance(objects).As<IObjectManager>();
        builder.RegisterInstance(network).As<INetwork>();
        builder.RegisterInstance(Fake.Of<ISyncPolicy>((m, a) => true)).As<ISyncPolicy>();
        builder.RegisterInstance(_players).As<IPlayerManager>();
        builder.Register(c => _coop).As<IEducationCampaignBehaviorInterface>().ExternallyOwned();
        _container = builder.Build();
        ContainerProvider.SetContainer(_container);
        MessageBroker.Instance.Subscribe<SendEducationNotification>(Listening.Hear);

        _player = MakeHero("player", 4);
        var clan = New<Clan>();
        clan.StringId = "clan";
        Set(clan, "_leader", _player);
        Set(clan, "_heroesCache", new MBList<Hero>());
        Set(_player, "_clan", clan);
        Registry["Clan_clan"] = clan;
        _registration = new Player(Me, "player", "party", "clan", "player");
        if (!_players.AddPlayer(_registration)) throw new Exception("player not accepted");
        Connect();
    }

    static NetPeer _peer;
    static void Connect()
    {
        _peer = (NetPeer)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(NetPeer));
        Set(_peer, "_connectionState", ConnectionState.Connected);
        if (!_players.TrySetPeer(_registration, _peer)) throw new Exception("peer not accepted");
        _coop.SetPlayerInCampaign(Me);
    }

    static void Disconnect() { _players.ClearPeer(_peer); _coop.RemoveDisconnectedPlayers(); }

    static void NewService() => _coop = new EducationCampaignBehaviorInterface(_players, MessageBroker.Instance);

    static Dictionary<(Hero, int), string> Pending => (Dictionary<(Hero, int), string>)Get(_coop, "pendingNotifications");
    static Dictionary<Hero, short> Done => (Dictionary<Hero, short>)Get(Behavior, "_previousEducations");

    static bool Send(Hero child, int target, List<string> chosen, string sender = Me) => _coop.UpdateEducationStage(child, (short)target, chosen, sender);

    /// <summary>The server has asked this player about the stage, and these choices arrive.</summary>
    static bool AskAndSend(Hero child, int target, List<string> chosen)
    {
        Pending[(child, Ages[target])] = Me;
        return Send(child, target, chosen);
    }

    static string[] LogLines()
    {
        return File.Exists(_log) ? File.ReadAllLines(_log) : new string[0];
    }

    // Bellum Civile moves the milestones to these ages (CustomEducationAges) by replacing the result of the same method.
    static readonly int[] BellumAges = { 2, 5, 8, 10, 13, 15 };
    public static void OtherAge(object[] __args, ref int __result) { int state = Convert.ToInt32(__args[0]); if (state >= 0 && state < 6) __result = BellumAges[state]; }

    static void MoveAges(bool moved)
    {
        MethodInfo age = AccessTools.Method(typeof(EducationCampaignBehavior), "ChildStateToAge");
        if (moved) new Harmony("bellum").Patch(age, postfix: new HarmonyMethod(typeof(Tests), "OtherAge"));
        else new Harmony("bellum").Unpatch(age, HarmonyPatchType.Postfix, "bellum");
        Ages = moved ? BellumAges : Years;
    }

    /// <summary>All stages of some children under the ages that are set now: the PC's choices, and those of a PC with the other name.</summary>
    static (int Applied, int Sent, int Repaired) BothNames()
    {
        int applied = 0, sent = 0, lines = LogLines().Length;
        foreach (Line l in _pc)
            foreach (string name in NamesOf(l.Target))
            {
                Hero child = MakeChild(l.Number);
                object stage = PcStage(child, l.Target, name);
                List<string> chosen = name == l.Name ? new List<string>(l.Chosen) : Choose(stage, l.Number);
                sent++;
                if (AskAndSend(child, l.Target, chosen) && Has(child) == Gains(stage, chosen) && Done[child] == l.Target) applied++;
            }
        return (applied, sent, LogLines().Skip(lines).Count(x => x.Contains("repaired") || x.Contains("ERROR")));
    }

    /// <summary>The same rule as Coop's: every choice is offered by this stage.</summary>
    static bool Fits(object stage, List<string> chosen)
    {
        var before = new List<string>();
        foreach (string option in chosen) { if (!Offers(stage, before).Contains(option)) return false; before.Add(option); }
        return chosen.Count == Pages(stage);
    }

    static object Fresh(Hero child, int target) { Set(Behavior, "_activeStage", null); return Stage(child, target); }

    static object _submodule;
    static void StartModule(string dll)
    {
        // As the game does it.
        Type type = Assembly.LoadFrom(dll).GetType("CoopMilestoneFix.SubModule", true);
        _submodule = Activator.CreateInstance(type);
        type.GetMethod("OnSubModuleLoad", Any).Invoke(_submodule, null);
        type.GetMethod("OnBeforeInitialModuleScreenSetAsRoot", Any).Invoke(_submodule, null);
        type.GetMethod("OnGameStart", Any).Invoke(_submodule, new object[] { null, null });
    }

    public static int Run(string choices, string module)
    {
        string[] lines = File.ReadAllLines(choices);
        _pc = lines.Skip(1).Select(l => l.Split('|')).Select(p => new Line { Number = int.Parse(p[0]), Target = int.Parse(p[1]), Name = p[2], Chosen = p[3].Split(',').ToList(), Gains = p[4] }).ToArray();
        _log = Path.Combine(Path.GetDirectoryName(module), "..", "..", "CoopMilestoneFix.log");
        Console.WriteLine("server: .NET " + Environment.Version + "; PC: " + lines[0].Substring(2) + "; " + _pc.Length + " sets of choices");
        Create();
        PatchSeed();
        new PatchClassProcessor(new Harmony("coop"), typeof(ContainerProvider).Assembly.GetType("GameInterface.Services.Education.Patches.EducationCampaignBehaviorPatches", true)).Patch();
        StartServer();

        var alone = new Dictionary<string, string>();
        Part("Coop alone", () =>
        {
            string[] differ = _pc.Where(l => l.Name != Enum.ToObject(States, l.Target).ToString()).Select(l => l.Target + " " + l.Name + "/" + Enum.ToObject(States, l.Target)).Distinct().ToArray();
            Ok(string.Join(", ", differ) == "0 First/Year2, 5 Last/Year16", "the PC and the server give two stages different names: " + string.Join(", ", differ));
            var refused = new int[6];
            foreach (Line l in _pc) if (!AskAndSend(MakeChild(l.Number), l.Target, new List<string>(l.Chosen))) refused[l.Target]++;
            int each = _pc.Length / 6;
            string counts = string.Join(", ", refused.Select((r, i) => "stage " + Ages[i] + ": " + r));
            Ok(refused[0] > each / 2 && refused[5] > each / 2, "REPRODUCED: of " + each + " correct choices from the PC each, refused are " + counts);
            Ok(refused.Skip(1).Take(4).All(r => r == 0), "the four stages with one name are never refused");

            // Choices made on a PC that runs the same .NET as the server.
            bool all = true;
            for (int number = 0; number < each; number++)
                for (int target = 0; target < 6; target++)
                {
                    Hero child = MakeChild(number);
                    object stage = Fresh(child, target);
                    List<string> chosen = Choose(stage, number * 3 + target);
                    Set(Behavior, "_activeStage", null);
                    all &= AskAndSend(child, target, chosen);
                    alone[number + "|" + target] = string.Join(",", chosen) + "=" + Has(child);
                }
            Ok(all, "with the same .NET on both sides nothing is refused (" + alone.Count + ")");
        });

        Line bad = null;
        Part("the endless loop", () =>
        {
            var clan = (Clan)Registry["Clan_clan"];
            bad = _pc.First(l => l.Target == 0 && !AskAndSend(MakeChild(l.Number), 0, new List<string>(l.Chosen)));
            Hero child = MakeChild(bad.Number);
            Set(child, "_father", _player);
            Set(child, "_clan", clan);
            BornYearsAgo(child, 2.2f);
            ((MBList<Hero>)Get(clan, "_heroesCache")).Add(child);
            // The father is another hero here, so the PC's choices are made again with its name of the stage.
            List<string> chosen = Choose(PcStage(child, 0, "First"), 1);
            Pending.Clear();
            Asked.Clear();
            int refused = 0;
            for (int visit = 0; visit < 4; visit++)
            {
                _coop.OnDailyTick();
                _coop.OnDailyTick();
                if (!Send(child, 0, new List<string>(chosen))) refused++;
                _coop.OnDailyTick();
                Disconnect();
                Connect();
            }
            Ok(Asked.Count == 4 && Asked.All(a => a.Age == 2 && a.To == Me) && refused == 4, "REPRODUCED: Coop asks for the stage at 2 after each reconnect and refuses each time (" + Asked.Count + " asked, " + refused + " refused)");
            Ok(Has(child) == "" && !Done.ContainsKey(child), "the child never gets anything");

            StartModule(module);
            Asked.Clear();
            _coop.OnDailyTick();
            bool applied = Send(child, 0, new List<string>(chosen));
            Ok(applied && Asked.Count == 1 && Done[child] == 0, "with the module the same choices are applied and recorded");
            for (int day = 0; day < 3; day++) { _coop.OnDailyTick(); Disconnect(); Connect(); }
            Ok(Asked.Count == 1, "and Coop doesn't ask for this stage again");
            BornYearsAgo(child, 5.1f);
            _coop.OnDailyTick();
            Ok(Asked.Count == 2 && Asked[1].Age == 5, "at 5 it asks for the next one");
            ((MBList<Hero>)Get(clan, "_heroesCache")).Clear();
            Pending.Clear();
        });

        Part("the module", () =>
        {
            string first = LogLines().FirstOrDefault() ?? "";
            Ok(first.Contains("ready.") && first.Contains("stage 0 is called Year2 here") && first.Contains("First") && first.Contains("stage 5 is called Year16 here"), "its log says what this server calls the stages");
            Ok(Harmony.GetPatchInfo(AccessTools.Method(typeof(EducationCampaignBehaviorInterface), "UpdateEducationStage")).Prefixes.Count == 1, "it is started three times but patches once");

            int applied = 0, same = 0, recorded = 0;
            object random = Get(Game.Current, "RandomGenerator");
            string before = string.Join(",", new[] { "_x", "_y", "_z", "_w" }.Select(f => Get(random, f)));
            var children = new Dictionary<int, Hero>();
            foreach (Line l in _pc)
            {
                if (!children.TryGetValue(l.Number, out Hero child)) children[l.Number] = child = MakeChild(l.Number);
                string had = Has(child);
                if (AskAndSend(child, l.Target, new List<string>(l.Chosen))) applied++;
                if (Sorted(had + " " + l.Gains) == Has(child)) same++;
                if (Done.TryGetValue(child, out short done) && done == l.Target && !Pending.ContainsKey((child, Ages[l.Target]))) recorded++;
            }
            Ok(applied == _pc.Length, "all choices from the PC are applied: " + applied + " of " + _pc.Length);
            Ok(same == _pc.Length, "each child gets exactly what the PC showed: " + same);
            Ok(recorded == _pc.Length, "every stage is recorded: " + recorded);
            Ok(ReferenceEquals(random, Get(Game.Current, "RandomGenerator")) && before == string.Join(",", new[] { "_x", "_y", "_z", "_w" }.Select(f => Get(random, f))), "the game's random numbers are untouched");
            Ok(!LogLines().Any(l => l.Contains("repaired") || l.Contains("ERROR")), "nothing had to be repaired");

            int logged = LogLines().Length;
            bool equal = true;
            foreach (string key in alone.Keys)
            {
                int number = int.Parse(key.Split('|')[0]), target = int.Parse(key.Split('|')[1]);
                Hero child = MakeChild(number);
                List<string> chosen = alone[key].Split('=')[0].Split(',').ToList();
                Set(Behavior, "_activeStage", null);
                equal &= AskAndSend(child, target, chosen) && string.Join(",", chosen) + "=" + Has(child) == alone[key] && Done[child] == target;
            }
            Ok(equal && LogLines().Length == logged, "choices that Coop accepts itself: the same result as Coop alone, no log line (" + alone.Count + ")");
        });

        Part("repairs", () =>
        {
            // The PC still has other attributes for the mother than the server.
            int refusedByFit = 0, applied = 0, kept = 0, valid = 0;
            int lines0 = LogLines().Length;
            foreach (Line l in _pc.Where(l => l.Target == 0))
            {
                Hero child = MakeChild(l.Number);
                Mix(child.Mother, l.Number);
                Mix(child.Father, l.Number + 1);
                bool fits = Fits(PcStage(child, 0, "First"), l.Chosen) || Fits(PcStage(child, 0, "Year2"), l.Chosen);
                if (!fits) refusedByFit++;
                var sent = new List<string>(l.Chosen);
                if (!AskAndSend(child, 0, sent)) continue;
                applied++;
                if (sent.SequenceEqual(l.Chosen)) kept++;   // the list that came in isn't changed
                string[] own = { "First", "Year2" };
                if (own.Any(n => PathsOf(PcStage(child, 0, n)).Any(p => p[0] == l.Chosen[0] && p[1] == l.Chosen[1] && Gains(PcStage(child, 0, n), p) == Has(child)))) valid++;
            }
            int each = _pc.Length / 6;
            Ok(refusedByFit > 0 && applied == each, "other attributes on the PC: " + refusedByFit + " of " + each + " don't fit any more, all are applied");
            Ok(kept == each && valid == each, "the first two choices are the player's, the result is what the server's stage offers for them");
            string[] repairs = LogLines().Skip(lines0).Where(l => l.Contains("repaired to")).ToArray();
            Ok(repairs.Length == refusedByFit && repairs.All(r => r.Contains("Page 3: chosen 2;0;") && r.Contains("offered 2;0;") && r.Contains("Father: father_") && r.Contains("Mother: mother_") && r.Contains("vigor") && r.EndsWith("Applied.")), "each is explained once in the log: " + repairs.FirstOrDefault());

            // Another order of the game's list of attributes, as after loading another save.
            var order = Attributes.ToList();
            Attributes.Clear();
            foreach (CharacterAttribute a in order.Skip(2).Concat(order.Take(2)).Reverse()) Attributes.Add(a);
            lines0 = LogLines().Length;
            applied = _pc.Where(l => l.Target == 0).Count(l => { Hero child = MakeChild(l.Number); return AskAndSend(child, 0, new List<string>(l.Chosen)) && Has(child).Split(' ').Length == 4; });
            repairs = LogLines().Skip(lines0).Where(x => x.Contains("repaired to")).ToArray();
            Ok(applied == each && repairs.Length > 0, "another order of the attributes: " + repairs.Length + " of " + each + " don't fit any more, all are applied");
            Ok(repairs.Last().Contains("(" + Attributes[0].StringId + " "), "the log shows that order");
            Attributes.Clear();
            foreach (CharacterAttribute a in order) Attributes.Add(a);

            // The game still holds a stage that was built before the parents learned something.
            int stale = 0;
            foreach (Line l in _pc.Where(l => l.Target == 0))
            {
                Hero child = MakeChild(l.Number);
                int[] now = Attributes.Select(child.Mother.GetAttributeValue).ToArray();
                Mix(child.Mother, l.Number);
                Fresh(child, 0);
                for (int i = 0; i < 6; i++) ((PropertyOwner<CharacterAttribute>)Get(child.Mother, "_characterAttributes")).SetPropertyValue(Attributes[i], now[i]);
                if (AskAndSend(child, 0, new List<string>(l.Chosen)) && Has(child) == l.Gains) stale++;
            }
            Ok(stale == each, "an outdated stage in the server's memory isn't used: " + stale);
        });

        Part("wrong and hostile input", () =>
        {
            Line l = _pc.First(x => x.Target == 0);
            Hero child = MakeChild(l.Number);
            Done.Remove(child);
            int logged = LogLines().Length;
            Ok(!Send(child, 0, new List<string>(l.Chosen)), "not asked for: refused");
            Pending[(child, 2)] = Other;
            Ok(!Send(child, 0, new List<string>(l.Chosen)) && Pending[(child, 2)] == Other, "another player was asked: refused, and the other one can still answer");
            Ok(!Send(child, 0, new List<string>(l.Chosen), null), "no sender: refused");
            Pending[(child, 2)] = Me;
            Ok(!Send(child, 1, new List<string>(l.Chosen)), "another stage than the one asked for: refused");
            Ok(new[] { -1, 6, 7, 99, short.MinValue, short.MaxValue }.All(t => !Send(child, t, new List<string>(l.Chosen))), "stages that don't exist: refused");
            Ok(Has(child) == "" && !Done.ContainsKey(child) && LogLines().Length == logged, "none of these changed anything or used this module");
            Ok(Send(child, 0, new List<string>(l.Chosen)) && !Send(child, 0, new List<string>(l.Chosen)) && Has(child) == l.Gains, "the right answer counts once, a second one is refused");

            var nasty = new List<List<string>>
            {
                new(), new() { null, null, null }, new() { "" }, new() { ";;;", "a;b;c", "-1;-1;-1" }, new() { "99;99;99", "0;0;0", "0;0;0" }, new() { "0;0;0", "0;0;0", "0;0;0" },
                new() { "0;0;0", "1;0;0" }, new() { "0;0;0", "1;0;0", "2;0;0", "2;0;1" }, Enumerable.Repeat("0;0;0", 100000).ToList(), new() { new string('x', 1000000), "\n\r\0", "{0}" }, null
            };
            int good = 0, total = 0;
            foreach (List<string> input in nasty)
                for (int target = 0; target < 6; target++)
                {
                    total++;
                    Hero victim = MakeChild(total % 9);
                    bool done = AskAndSend(victim, target, input == null ? null : new List<string>(input));
                    string has = Has(victim);
                    bool real = NamesOf(target).Any(n => PathsOf(PcStage(victim, target, n)).Any(p => Gains(PcStage(victim, target, n), p) == has));
                    if (done && real && Done[victim] == target) good++;
                    else Console.WriteLine("        " + target + ": " + done + " " + real + " [" + (input == null ? "null" : string.Join(" ", input.Take(4).Select(x => x == null ? "null" : x.Length > 20 ? "..." : x))) + "] " + has);
                }
            Ok(good == total, "nonsense from the right player: the stage is completed with the server's own options, " + good + " of " + total);
            Ok(LogLines().All(x => x.Length < 1500), "the log stays short");
            Ok(!LogLines().Any(x => x.Contains("ERROR")), "no errors");
        });

        Part("with Bellum Civile's milestone ages", () =>
        {
            MoveAges(true);
            Ok((int)AccessTools.Method(typeof(EducationCampaignBehavior), "ChildStateToAge").Invoke(null, new[] { Enum.ToObject(States, 3) }) == 10, "the fourth milestone is at 10 now");
            var after = BothNames();
            Ok(after.Applied == after.Sent && after.Repaired == 0, "changed after this module started: all six stages, both names, " + after.Applied + " of " + after.Sent);

            Type core = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "CoopMilestoneFix.Core").GetType("CoopMilestoneFix.Education", true);
            object missing = core.GetMethod("Find", Any).Invoke(null, null);
            var before = BothNames();
            Ok(missing == null && before.Applied == before.Sent && before.Repaired == 0, "changed before it started: it finds everything (" + (missing ?? "nothing missing") + "), " + before.Applied + " of " + before.Sent);

            var clan = (Clan)Registry["Clan_clan"];
            Hero child = MakeChild(7, _player);
            Set(child, "_clan", clan);
            Done[child] = 2;
            BornYearsAgo(child, 10.3f);
            ((MBList<Hero>)Get(clan, "_heroesCache")).Add(child);
            Asked.Clear();
            _coop.OnDailyTick();
            bool asked = Asked.Count == 1 && Asked[0].Age == 10;
            Ok(asked && Send(child, 3, Choose(PcStage(child, 3, "Year11"), 3)) && Done[child] == 3, "Coop asks for it at 10 and the answer is applied");
            Done[child] = 4;
            BornYearsAgo(child, 15.2f);
            _coop.OnDailyTick();
            Ok(Asked.Last().Age == 15 && Send(child, 5, Choose(PcStage(child, 5, "Last"), 4)) && Done[child] == 5, "and for the last one at 15");
            ((MBList<Hero>)Get(clan, "_heroesCache")).Clear();
            MoveAges(false);
        });

        Part("through Coop's handler", () =>
        {
            Type type = typeof(ContainerProvider).Assembly.GetType("GameInterface.Services.Education.Handlers.EducationCampaignBehaviorHandler", true);
            GameThread.Instance.MarkGameThread();
            object handler = Activator.CreateInstance(type, MessageBroker.Instance, _container.Resolve<IObjectManager>(), _container.Resolve<INetwork>(), _players, _coop);
            Line l = bad;
            Hero child = MakeChild(l.Number);
            uint handle = (uint)Registry.Keys.ToList().IndexOf("Hero_" + child.StringId);
            Sent.Clear();
            Pending[(child, 2)] = Me;
            Type message = typeof(ContainerProvider).Assembly.GetType("GameInterface.Services.Education.Messages.NetworkEducationStageUpdated", true);
            MethodInfo publish = typeof(MessageBroker).GetMethods(Any).First(m => m.Name == "Publish" && m.IsGenericMethodDefinition && m.GetParameters().Length == 2).MakeGenericMethod(message);
            void Arrive() => publish.Invoke(MessageBroker.Instance, new[] { _peer, Activator.CreateInstance(message, Any, null, new object[] { handle, (short)0, new List<string>(l.Chosen) }, null) });
            Arrive();
            Ok(Has(child) == l.Gains && Sent.Count == 0, "the PC's message is applied and no refusal goes back");
            Arrive();
            Ok(Has(child) == l.Gains && Sent.Count == 1 && Sent[0].GetType().Name == "NetworkEducationStageRejected", "sent twice: Coop refuses the second as always");
            ((IDisposable)handler).Dispose();
        });

        Part("restart and errors", () =>
        {
            NewBehavior();
            NewService();
            Connect();
            int applied = _pc.Count(l => { Hero child = MakeChild(l.Number); return AskAndSend(child, l.Target, new List<string>(l.Chosen)) && Has(child) == l.Gains; });
            Ok(applied == _pc.Length, "a new campaign and a new Coop service: all " + applied + " applied");

            Type education = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "CoopMilestoneFix.Core").GetType("CoopMilestoneFix.Education", true);
            FieldInfo field = education.GetField("_available", Any);
            object real = field.GetValue(null);
            field.SetValue(null, null);
            Line good = _pc.First(l => l.Target == 1);
            int accepted = 0;
            for (int i = 0; i < 50; i++) if (AskAndSend(MakeChild(good.Number), 1, new List<string>(good.Chosen))) accepted++;
            Hero other = MakeChild(bad.Number);
            bool refused = !AskAndSend(other, 0, new List<string>(bad.Chosen));
            Ok(accepted == 50 && refused && Pending.ContainsKey((other, 2)), "errors inside the module: Coop decides alone, and the milestone stays open");
            Ok(LogLines().Count(l => l.Contains("ERROR")) == 1, "the error is logged once");
            field.SetValue(null, real);
            Ok(Send(other, 0, new List<string>(bad.Chosen)) && Has(other) == bad.Gains, "after 51 errors it still works");
        });

        Console.WriteLine((_count - _failed) + " of " + _count + " checks passed");
        return _failed;
    }

    static string Sorted(string words) => string.Join(" ", words.Split(' ', StringSplitOptions.RemoveEmptyEntries).OrderBy(w => w, StringComparer.Ordinal));
    static IEnumerable<string> NamesOf(int target) => Enum.GetNames(States).Where(n => Convert.ToInt32(Enum.Parse(States, n)) == target);

    /// <summary>The stage as a program builds it that knows it by this name. Written from the description of Coop's seed: FNV-1a of id_name.</summary>
    static object PcStage(Hero child, int target, string name)
    {
        uint hash = 2166136261;
        foreach (char c in child.StringId + "_" + name) hash = (hash ^ c) * 16777619;
        object before = Get(Game.Current, "RandomGenerator");
        Set(Game.Current, "RandomGenerator", new MBFastRandom(hash));
        try { return AccessTools.Method(typeof(EducationCampaignBehavior), "CreateStage" + Years[target]).Invoke(Behavior, new object[] { child }); }
        finally { Set(Game.Current, "RandomGenerator", before); }
    }

    /// <summary>All ways through a stage.</summary>
    static IEnumerable<List<string>> PathsOf(object stage, List<string> before = null)
    {
        before ??= new List<string>();
        if (before.Count == Pages(stage)) { yield return before; yield break; }
        foreach (string option in Offers(stage, before))
            foreach (List<string> path in PathsOf(stage, before.Append(option).ToList())) yield return path;
    }

    /// <summary>Other points for the same hero.</summary>
    static void Mix(Hero hero, int number)
    {
        int[] values = Attributes.Select(hero.GetAttributeValue).ToArray();
        var owner = (PropertyOwner<CharacterAttribute>)Get(hero, "_characterAttributes");
        for (int i = 0; i < 6; i++) owner.SetPropertyValue(Attributes[i], values[(i + number % 5 + 1) % 6]);
    }
}
