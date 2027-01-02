// Up to three players' PCs as processes of their own that only share the bytes Coop would send. Anna hosts: her PC runs the enemy.
// Ben and Cleo joined. Run with and without this module, so that every check of what it fixes also shows the fault.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

class Soldier
{
    public string Id, Troop, Controller, State, Items, Shown, Cloth, Origin;
    public int Seed, Main, Off, Drops;
    public bool Known, Strikes;
    public string Party;
    public bool Extra => Troop == "ryb_banner_bearer";
    public string[] Slots;
    public bool Large => Slots[4].StartsWith("RYB_malfoy_banner") || Slots[4].StartsWith("RYT_");
    public bool Pennant => Slots[4].StartsWith("RYB_small_");
    public bool OnSpear => Shown.Split(',').Take(4).Any(s => s.StartsWith("RYB_small_"));
    public bool Plain => Slots[4] == "-" && Items == Shown;
    /// <summary>What a player sees of him.</summary>
    public string Sight => Troop + " " + Items + " looks " + Shown + " cloth " + (Slots[4] == "-" ? "-" : Cloth);

    public Soldier(string line)
    {
        string[] p = line.Split(' ');
        Id = p[0]; Seed = int.Parse(p[1]); Troop = p[2]; Controller = p[3]; State = p[4]; Main = int.Parse(p[5]); Off = int.Parse(p[6]); Drops = int.Parse(p[7]);
        Items = p[8]; Shown = p[9]; Cloth = p[10]; Origin = p[11]; Known = bool.Parse(p[12]); Strikes = bool.Parse(p[13]); Party = p[14];
        Slots = Items.Split(',');
    }
}

class Player : IDisposable
{
    static int _count;
    public readonly string Name;
    readonly Process _pc;
    public readonly List<(string To, string Data)> Sent = new();
    public readonly List<string> Out = new(), Men = new();
    public readonly List<(string Id, string Data)> Moves = new();

    public Player(string name)
    {
        Name = name;
        var start = new ProcessStartInfo(Environment.ProcessPath) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet") start.ArgumentList.Add(typeof(Player).Assembly.Location);
        start.ArgumentList.Add("pc"); start.ArgumentList.Add(name);
        // Each PC has its own copy of the module, and so its own log.
        string to = Path.Combine(Path.GetTempPath(), "ryb-pcs", ++_count + "-" + name, "bin", "Win64_Shipping_Client"), dll = Boot.Value("MODULE_DLL");
        if (Directory.Exists(to)) Directory.Delete(to, true);
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(Path.GetDirectoryName(dll), "*.dll")) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        start.Environment["MODULE_DLL"] = Path.Combine(to, Path.GetFileName(dll));
        _pc = Process.Start(start);
        _pc.ErrorDataReceived += (_, e) => { if (e.Data != null && Environment.GetEnvironmentVariable("SHOW") == "1") Console.WriteLine("      [" + name + "] " + e.Data); };
        _pc.BeginErrorReadLine();
    }

    public void Do(string command)
    {
        _pc.StandardInput.WriteLine(command);
        _pc.StandardInput.Flush();
        for (string line; ;)
        {
            line = _pc.StandardOutput.ReadLine() ?? throw new InvalidOperationException(Name + "'s PC ended during: " + command);
            if (line == "#END") return;
            string[] p = line.Split(' ');
            if (p[0] == "#MSG") Sent.Add((p[1], p[3]));
            else if (p[0] == "#MAN") Men.Add(line.Substring(5));
            else if (p[0] == "#ACT") Moves.Add((p[1], p[2]));
            else if (p[0] == "#OUT") Out.Add(line.Length > 5 ? line.Substring(5) : "");
            else if (p[0] == "#ERR") Tests.Error(Name, line.Substring(5));
        }
    }

    public string Ask(string command) { Out.Clear(); Do(command); return Out.LastOrDefault(); }
    public List<Soldier> Look() { Men.Clear(); Do("look"); return Men.Select(m => new Soldier(m)).ToList(); }
    public void Dispose() { try { _pc.StandardInput.Close(); if (!_pc.WaitForExit(3000)) _pc.Kill(); } catch { } }
}

class Battle : IDisposable
{
    public readonly List<Player> All = new();
    public readonly List<Player> In = new();
    public Player Anna => All[0];
    public Player Ben => All[1];
    public Player Cleo => All[2];
    readonly Random _random = new(5);

    public Battle(string how, params string[] names)
    {
        foreach (string n in names) { var p = new Player(n); p.Do("start " + how); All.Add(p); }
    }

    public Battle Set(string name, string value) { foreach (Player p in All) p.Do("set " + name + " " + value); return this; }
    public void Open(string how, params Player[] who) { foreach (Player p in who.Length == 0 ? All.ToArray() : who) { p.Do("battle " + how); if (!In.Contains(p)) In.Add(p); } Pump(); }

    /// <summary>Every PC gets what the others sent. Cleo gets each bunch in another order, as she would in an order of their own routes.</summary>
    public void Pump()
    {
        for (bool any = true; any;)
        {
            any = false;
            foreach (Player from in In)
            {
                var sent = from.Sent.ToList();
                from.Sent.Clear();
                any |= sent.Count > 0;
                foreach (Player to in In.Where(p => p != from))
                    foreach (var (_, data) in to.Name == "cleo" ? sent.Where(s => s.To == "all" || s.To == to.Name).OrderBy(_ => _random.Next()).ToList() : sent.Where(s => s.To == "all" || s.To == to.Name).ToList())
                        to.Do("recv " + data);
            }
            foreach (Player p in In) p.Do("flush");
            any |= In.Any(p => p.Sent.Count > 0);
        }
    }

    public void Field(Player on, int first, int count, string troop, string side, string party) { for (int i = 0; i < count; i++) on.Do($"spawn {first + i} {troop} {side} {party}"); }

    /// <summary>Everybody presses Start Battle.</summary>
    public void Begin() { Pump(); foreach (Player p in In) p.Do("commit"); Pump(); foreach (Player p in In) p.Do("deployed"); Pump(); foreach (Player p in In) p.Do("tick"); Pump(); }

    /// <summary>Every soldier moves once. Counts the copies that could make the move, and those that couldn't because they hold something else.</summary>
    public (int Moves, int Stuck, List<string> Who) Move()
    {
        int moves = 0, stuck = 0;
        var who = new List<string>();
        foreach (Player from in In)
        {
            from.Moves.Clear();
            from.Do("acts");
            foreach (Player to in In.Where(p => p != from))
                foreach (var (id, data) in from.Moves)
                    if (to.Ask("act " + id + " " + data) == "moves") moves++; else { stuck++; who.Add(id); }
        }
        return (moves, stuck, who);
    }

    /// <summary>The ids of soldiers that don't look the same on every PC, or are missing on one.</summary>
    public List<string> Differ()
    {
        var views = In.Select(p => p.Look().Where(s => s.Known).ToDictionary(s => s.Id, s => s.Sight)).ToList();
        return views.SelectMany(v => v.Keys).Distinct().Where(id => views.Select(v => v.TryGetValue(id, out string s) ? s : "missing").Distinct().Count() > 1).ToList();
    }

    public void Dispose() { foreach (Player p in All) p.Dispose(); }
}

static class Tests
{
    static int _passed, _failed;
    static readonly List<string> Errors = new();
    public static void Error(string who, string what) { Errors.Add(who + ": " + what); Console.WriteLine("  ERROR " + who + ": " + what); if (Errors.Count > 6) { Console.WriteLine("too many errors"); Environment.Exit(1); } }
    static void Ok(bool good, string what) { if (good) _passed++; else _failed++; Console.WriteLine((good ? "  ok    " : "  FAIL  ") + what); }
    static void Part(string title) => Console.WriteLine(title);

    public static int Run()
    {
        Clones();
        Rearmed();
        Together();
        Extras();
        ExtrasLeft();
        ExtrasLimits();
        Order();
        Ratios();
        Siege();
        LateAndLeft();
        Mismatch();
        Torches();
        WrongOrder();
        UnknownItem();
        Alone();
        Ok(Errors.Count == 0, "no errors on any PC");
        Console.WriteLine(_failed == 0 ? "all " + _passed + " passed" : _failed + " of " + (_passed + _failed) + " FAILED");
        return _failed;
    }

    static void Army(Battle b)
    {
        int n = 1000;
        foreach (string troop in new[] { "footman", "spearman", "glaiveman", "archer", "rider", "horsearcher", "other" }) { b.Field(b.Anna, n, 40, troop, "defender", "lord"); n += 100; }
        b.Field(b.Anna, 5000, 30, "footman", "attacker", "anna"); b.Field(b.Anna, 5100, 20, "spearman", "attacker", "anna");
        b.Field(b.Ben, 6000, 30, "footman", "attacker", "ben"); b.Field(b.Ben, 6100, 20, "spearman", "attacker", "ben");
    }
    const int ArmySize = 7 * 40 + 100;

    static void Clones()
    {
        Part("Without this module, RYB mode on (its default): extra soldiers");
        using var b = new Battle("plain", "anna", "ben");
        b.Open(""); Army(b); b.Pump();
        b.Begin();
        List<Soldier> anna = b.Anna.Look(), ben = b.Ben.Look();
        int a = anna.Count(s => s.Troop == "ryb_banner_bearer" && s.Controller == "AI"), c = ben.Count(s => s.Troop == "ryb_banner_bearer" && s.Controller == "AI");
        Console.WriteLine($"        {ArmySize} soldiers were sent into battle. Anna's PC added {a} bearers, Ben's {c}. Anna has {anna.Count} on her field, Ben {ben.Count}.");
        Ok(a > 10 && c > 10, "FAULT: every PC adds bearers of its own, also for the soldiers of the others");
        Ok(anna.Count > ArmySize + a && ben.Count > ArmySize + c, "FAULT: Coop passes them on, so each PC has its own and the other's");
        Ok(anna.Concat(ben).Where(s => s.Troop == "ryb_banner_bearer" && s.Controller == "AI").All(s => s.Origin == "PartyAgentOrigin"), "they carry no party that Coop knows: it has nothing to report when they fall");
        var copies = ben.Where(s => s.Troop == "ryb_banner_bearer" && s.Controller == "None").ToList();
        Ok(copies.Count > 0 && copies.All(s => !s.Large), "FAULT: the copies of them have the weapons of the soldier they were made from, and no banner");
        var (moves, stuck, who) = b.Move();
        var extra = anna.Concat(ben).Where(s => s.Troop == "ryb_banner_bearer").Select(s => s.Id).ToHashSet();
        Console.WriteLine($"        {moves} copies can make the move their owner sends, {stuck} can't. {who.Count(extra.Contains)} of those are extra bearers.");
        Ok(who.Count(extra.Contains) == a + c, "FAULT: every copied extra bearer is stuck: Coop holds his moves back because he holds something else");

        b.Field(b.Anna, 20000, 60, "footman", "defender", "lord"); b.Pump();
        ben = b.Ben.Look();
        int ghosts = ben.Count(s => !s.Known);
        Console.WriteLine($"        60 reinforcements came. Ben has {ghosts} soldiers that Coop doesn't know.");
        Ok(ghosts > 0 && ben.Where(s => !s.Known).All(s => s.Troop == "ryb_banner_bearer" && s.Controller == "AI"), "FAULT: bearers added while Coop builds a copy are known to nobody: only Ben's PC has them, and its AI runs them");

        // Who hits what: the enemy's copy on Ben's PC
        b.Field(b.Ben, 30000, 60, "footman", "attacker", "ben"); b.Field(b.Anna, 31000, 60, "footman", "attacker", "anna"); b.Pump();
        string enemy = b.Ben.Look().First(s => s.Seed == 1001).Id;
        int before = int.Parse(b.Anna.Ask("hits"));
        int dropped = int.Parse(b.Anna.Ask("cooplog unresolved-attacker"));
        b.Ben.Do("ghosthit " + enemy + " known"); b.Pump();
        int known = int.Parse(b.Anna.Ask("hits"));
        for (int i = 0; i < 5; i++) b.Ben.Do("ghosthit " + enemy + " ghost");
        b.Pump();
        int ghost = int.Parse(b.Anna.Ask("hits"));
        Ok(known == before + 1, "a normal soldier of Ben's PC hits an enemy: Anna's PC takes the health off");
        Ok(ghost == known && int.Parse(b.Anna.Ask("cooplog unresolved-attacker")) == dropped + 5, "FAULT: such an unknown bearer hits him five times (if the mod's setting lets bearers attack): Anna's PC throws the blows away");
    }

    static void Rearmed()
    {
        Part("Without this module, RYB mode off: soldiers become bearers");
        using var b = new Battle("plain", "anna", "ben").Set("RYBMode", "false");
        b.Open(""); Army(b); b.Pump();
        b.Begin();
        List<Soldier> anna = b.Anna.Look(), ben = b.Ben.Look();
        var onAnna = anna.Where(s => s.Large).Select(s => s.Id).ToHashSet(); var onBen = ben.Where(s => s.Large).Select(s => s.Id).ToHashSet();
        Console.WriteLine($"        bearers on Anna's PC: {onAnna.Count}, on Ben's: {onBen.Count}, the same man on both: {onAnna.Intersect(onBen).Count()}. Different in any way: {b.Differ().Count} of {ArmySize}.");
        Ok(anna.Count == ArmySize && ben.Count == ArmySize, "nobody extra");
        Ok(onAnna.Except(onBen).Any() && onBen.Except(onAnna).Any(), "FAULT: each PC picks other men");
        Ok(ben.Any(s => s.Controller == "None" && s.Large && s.Slots.Contains("vlandia_sword_1_t2")), "FAULT: copies are disarmed and get a sword and a banner, while the man himself keeps his weapons");
        var (moves, stuck, _) = b.Move();
        Console.WriteLine($"        {moves} copies can make the move their owner sends, {stuck} can't.");
        Ok(stuck > 10, "FAULT: the copies with other weapons in hand are stuck");
    }

    static void Together()
    {
        Part("With it, \"Spawn Banner Bearers\" (RYB mode) off: soldiers carry the banners. Three PCs, one battle");
        using var b = new Battle("patched", "anna", "ben", "cleo").Set("RYBMode", "false");
        b.Open("");
        Ok(b.Anna.Ask("told") == "CoopBattleDeploymentMissionController,CoopSide,Banners", "the mod's battle code is out, this module's is in");
        Army(b);
        b.Field(b.Cleo, 7000, 40, "footman", "attacker", "cleo");
        b.Anna.Do("spawn 8000 captain defender lord"); b.Anna.Do("spawn 8001 anna_hero attacker anna"); b.Ben.Do("spawn 8002 ben_hero attacker ben");
        b.Field(b.Anna, 8100, 60, "recruit", "defender", "lord"); b.Field(b.Anna, 8200, 60, "villager", "defender", "lord"); b.Field(b.Anna, 8300, 60, "footman", "defender", "bandits");
        b.Field(b.Ben, 8400, 60, "villager", "attacker", "ben");
        b.Pump();
        Ok(b.Ben.Look().Any(s => s.Controller == "None" && s.Large), "the enemy's bearers show on the others' PCs while they still deploy");
        b.Begin();
        int all = ArmySize + 40 + 3 + 240;
        foreach (Player p in b.All) { string count = p.Ask("count"); Ok(count == $"spawned={all} agents={all} announced=0", p.Name + ": nobody extra (" + count + ")"); }
        List<Soldier> men = b.Ben.Look();
        Ok(b.All.All(p => p.Look().All(s => s.Known)), "Coop knows everybody");
        List<string> differ = b.Differ();
        Console.WriteLine($"        {men.Count(s => s.Large)} large banners, {men.Count(s => s.Pennant)} small ones, {men.Count(s => s.OnSpear)} on spears. Different in any way: {differ.Count} of {all}.");
        Ok(differ.Count == 0, "every man has the same weapons, banner, cloth and looks on all three PCs");
        Ok(men.Any(s => s.Large) && men.Any(s => s.Pennant) && men.Any(s => s.OnSpear), "and there are banners of all kinds");
        foreach (Player p in b.All) { var mine = p.Look().Where(s => s.Large && s.Controller == "AI").ToList(); Ok(mine.Count > 0 && mine.All(s => s.Off == 4), p.Name + ": all " + mine.Count + " bearers that this PC runs hold the banner up, also those with a shield"); }
        var (moves, stuck, _) = b.Move();
        Ok(stuck == 0 && moves == 2 * all, $"all {moves} copies can make the move their owner sends, none is stuck");
        Ok(b.Differ().Count == 0 && b.Ben.Look().Where(s => s.Large).All(s => s.Off == 4), "and hold the banner up too");
        Ok(men.Where(s => s.Large).All(s => s.Slots.Contains("vlandia_sword_1_t2")), "bearers have a sword");
        Ok(men.Where(s => s.Large && s.Troop == "footman").All(s => s.Slots[1] == "shield"), "and keep their shield");
        Ok(men.Where(s => s.OnSpear).All(s => s.Slots.Contains("spear")), "the spear under a small banner is still the soldier's spear");
        Ok(!men.Any(s => s.OnSpear && s.Troop == "glaiveman"), "a glaive is never shown as a banner, as in the mod");
        Ok(men.Where(s => s.Troop.EndsWith("_hero") || s.Troop == "captain").All(s => s.Plain), "heroes and players are untouched");
        Ok(men.Where(s => s.Troop == "recruit").All(s => s.Plain), "so are soldiers below the lowest level");
        Ok(men.Where(s => s.Seed >= 8200 && s.Seed < 8300).All(s => s.Plain), "and the enemy's people who aren't soldiers");
        Ok(men.Any(s => s.Seed >= 8400 && s.Seed < 8500 && !s.Plain), "those of the player's side may carry one, as in the mod");
        Ok(men.Where(s => s.Seed >= 8300 && s.Seed < 8400).All(s => s.Plain), "bandits have none");
        Ok(men.Where(s => s.Large && s.Seed < 5000).All(s => s.Cloth.StartsWith("4.")) && men.Where(s => s.Large && s.Seed >= 6000 && s.Seed < 7000).All(s => s.Cloth.StartsWith("2.")), "the cloth is that of the party he fights for");

        Part("  Reinforcements");
        b.Field(b.Anna, 40000, 120, "footman", "defender", "lord"); b.Field(b.Ben, 41000, 80, "archer", "attacker", "ben"); b.Pump();
        foreach (Player p in b.All) p.Do("tick");
        men = b.Cleo.Look();
        Ok(men.Count == all + 200 && men.All(s => s.Known) && men.Any(s => s.Seed >= 40000 && s.Large), "come with banners and without extra men");
        Ok(b.Differ().Count == 0, "and are the same everywhere");
        Ok(b.Anna.Look().Where(s => s.Seed >= 40000 && s.Large && s.Controller == "AI").All(s => s.Off == 4) && b.Move().Stuck == 0, "hold them up, and none is stuck");

        Part("  Death");
        Soldier bearer = b.Anna.Look().First(s => s.Large && s.Seed < 5000), plain = b.Anna.Look().First(s => s.Plain && s.Troop == "footman" && s.Seed < 5000), runner = b.Anna.Look().Last(s => s.Large && s.Controller == "AI"), fleet = b.Ben.Look().First(s => s.Large && s.Controller == "AI");
        b.Anna.Do("kill " + bearer.Id); b.Anna.Do("kill " + plain.Id); b.Ben.Do("kill " + fleet.Id); b.Anna.Do("rout " + runner.Id); b.Pump();
        foreach (Player p in b.All)
        {
            List<Soldier> now = p.Look();
            Soldier One(Soldier s) => now.Single(x => x.Id == s.Id);
            Ok(One(bearer).State == "Killed" && One(bearer).Drops == 1 && One(fleet).State == "Killed" && One(fleet).Drops == 1, p.Name + ": a fallen bearer is dead and his banner fell once");
            Ok(One(plain).State == "Killed" && One(plain).Drops == 0 && One(runner).Drops == 0, p.Name + ": others drop none, nor do those who run away");
            Ok(p.Ask("count").EndsWith("announced=0"), p.Name + ": no PC sends a second drop to the others");
        }
        foreach (Player p in b.All) p.Do("end");
        string log = b.Anna.Ask("log");
        Ok(log.Contains("battle over. Given by this PC: ") && !log.Contains("ERROR"), "the log counts them: " + log.Split('|').Last(l => l.Contains("battle over")).Trim());
    }

    static void Extras()
    {
        Part("With it, \"Spawn Banner Bearers\" (RYB mode) on, its default: extra bearers. Three PCs, one battle");
        using var b = new Battle("patched", "anna", "ben", "cleo");
        b.Open("");
        Army(b); b.Field(b.Cleo, 7000, 60, "footman", "attacker", "cleo"); b.Field(b.Anna, 8300, 60, "footman", "defender", "bandits"); b.Field(b.Anna, 8400, 60, "recruit", "defender", "lord");
        b.Pump();
        int all = ArmySize + 180;
        Ok(b.All.All(p => p.Look().All(s => !s.Extra && !s.Large)), "nobody is added while the players deploy, as in the mod");
        b.Begin();
        var views = b.All.Select(p => p.Look()).ToList();
        List<Soldier> men = views[1];
        int extra = men.Count(s => s.Extra);
        Console.WriteLine($"        {all} soldiers, {extra} extra bearers. Run by " + string.Join(", ", b.All.Select((p, i) => p.Name + ": " + views[i].Count(s => s.Extra && s.Controller == "AI"))) + ".");
        Ok(extra > 15 && views.All(v => v.Count == all + extra), "the same number on all three PCs");
        Ok(views.Sum(v => v.Count(s => s.Extra && s.Controller == "AI")) == extra, "each is run by one PC and is a copy on the others");
        Ok(views[1].Where(s => s.Extra && s.Controller == "AI").All(s => s.Party == "ben") && views[2].Where(s => s.Extra && s.Controller == "AI").All(s => s.Party == "cleo") && views[0].Where(s => s.Extra && s.Controller == "AI").All(s => s.Party == "anna" || s.Party == "lord"), "every PC adds them for its own soldiers only");
        Ok(views.All(v => v.All(s => s.Known)), "Coop knows them all: no ghosts");
        Ok(b.Differ().Count == 0, "everybody has the same weapons, banner, cloth and looks on all three PCs");
        Ok(men.Where(s => s.Extra).All(s => s.Large && s.Slots.Contains("vlandia_sword_1_t2")) && men.Where(s => s.Large).All(s => s.Extra), "every extra man has a sword and a large banner, and no soldier gave up his weapons");
        Ok(men.Any(s => !s.Extra && s.Pennant) && men.Any(s => !s.Extra && s.OnSpear), "small banners are still carried by soldiers");
        Ok(men.Where(s => s.Seed >= 8300 && s.Seed < 8500).All(s => s.Plain) && !men.Any(s => s.Extra && s.Party == "bandits"), "none for bandits and recruits");
        var party = men.ToDictionary(s => s.Id, s => s.Party);
        Ok(views.All(v => v.All(s => s.Party == party[s.Id])) && men.Where(s => s.Extra).Select(s => s.Party).Distinct().Count() == 4, "he belongs to the same party on every PC, so he has its colours and leaves with it");
        Ok(men.Where(s => s.Extra && s.Party == "ben").All(s => s.Cloth.StartsWith("2.")) && men.Where(s => s.Extra && s.Party == "lord").All(s => s.Cloth.StartsWith("4.")), "and carries the banner of that party's leader");
        Ok(men.Where(s => s.Extra).All(s => s.Seed == 0), "his number is 0, which no soldier on the server has");
        for (int i = 0; i < 3; i++) Ok(views[i].Where(s => s.Extra && s.Controller == "AI").All(s => s.Off == 4), b.All[i].Name + ": hers hold the banner up");
        var (moves, stuck, _) = b.Move();
        Ok(stuck == 0 && moves == 2 * (all + extra), $"all {moves} copies can make the move their owner sends, none is stuck");
        Ok(views.All(v => v.Where(s => s.Extra && s.Controller == "AI").All(s => !s.Strikes)) && views[0].Where(s => !s.Extra && s.Controller == "AI").All(s => s.Strikes), "extra bearers don't attack, everybody else does");

        Part("  Reinforcements");
        b.Field(b.Anna, 40000, 120, "footman", "defender", "lord"); b.Pump();
        foreach (Player p in b.All) p.Do("tick");
        b.Pump();
        List<Soldier> now = b.Cleo.Look();
        int more = now.Count(s => s.Extra) - extra;
        Ok(more > 2 && now.Count == all + 120 + extra + more && now.All(s => s.Known), $"bring {more} more bearers");
        Ok(b.Differ().Count == 0 && b.Move().Stuck == 0 && b.Ben.Look().Count == now.Count && b.Anna.Look().Count == now.Count, "the same on every PC, none stuck, no ghosts");

        Part("  Blows and death");
        Soldier target = b.Anna.Look().First(s => s.Extra && s.Controller == "AI");
        int before = int.Parse(b.Anna.Ask("hits"));
        b.Ben.Do("ghosthit " + target.Id + " known"); b.Ben.Do("ghosthit " + target.Id + " known"); b.Pump();
        Ok(int.Parse(b.Anna.Ask("hits")) == before + 2, "Ben's soldiers hit a bearer that Anna's PC runs: she takes the health off");
        b.Ben.Do("ghosthit " + target.Id + " known"); b.Pump();
        foreach (Player p in b.All) { Soldier him = p.Look().Single(s => s.Id == target.Id); Ok(him.State == "Killed" && him.Drops == 1, p.Name + ": the third blow kills him, and his banner falls once"); }
        foreach (Player p in b.All) Ok(p.Look().Count(s => s.State == "Killed") == 1, p.Name + ": nobody else died");
        foreach (Player p in b.All) p.Do("end");
        string log = b.Anna.Ask("log");
        Ok(log.Contains("to extra bearers") && !log.Contains("ERROR"), "the log counts them: " + log.Split('|').Last(l => l.Contains("battle over")).Trim());
    }

    static void ExtrasLeft()
    {
        Part("Extra bearers when somebody leaves or joins late");
        using var b = new Battle("patched", "anna", "ben", "cleo");
        b.Open("", b.Anna, b.Ben); Army(b); b.Field(b.Ben, 6200, 100, "footman", "attacker", "ben"); b.Begin();
        int extra = b.Anna.Look().Count(s => s.Extra);
        b.Anna.Do("adopt ben"); b.In.Remove(b.Ben);
        List<Soldier> anna = b.Anna.Look();
        Ok(anna.Any(s => s.Extra && s.Party == "ben") && anna.Where(s => s.Extra).All(s => s.Controller == "AI" && !s.Strikes), "Anna's PC takes over Ben's. They still don't attack");
        b.Open("", b.Cleo); b.Cleo.Do("commit"); b.Anna.Do("join cleo"); b.Pump();
        List<Soldier> cleo = b.Cleo.Look();
        Ok(cleo.Count == ArmySize + 100 + extra && cleo.Count(s => s.Extra) == extra, $"Cleo joins late and has all {extra}");
        b.Cleo.Do("deployed"); b.Pump();
        Ok(b.Cleo.Look().Count == cleo.Count && b.Differ().Count == 0 && b.Move().Stuck == 0, "her PC adds none for them, and none is stuck");

        Part("Extra bearers that may attack, and different settings");
        using var c = new Battle("patched", "anna", "ben").Set("SpawnedBearerNoAttack", "false");
        c.Ben.Do("set RYBMode false");
        c.Open(""); Army(c); c.Field(c.Ben, 6200, 100, "footman", "attacker", "ben"); c.Begin();
        anna = c.Anna.Look();
        Ok(anna.Any(s => s.Extra) && anna.Where(s => s.Extra).All(s => s.Strikes && s.Party != "ben") && anna.Any(s => s.Large && !s.Extra && s.Party == "ben") && !anna.Any(s => s.Large && !s.Extra && s.Party != "ben"), "Anna's parties get extra men, Ben's own soldiers carry theirs: everybody's own setting counts");
        Ok(c.Ben.Look().Count == anna.Count && c.Ben.Look().Select(s => s.Id + s.Items + s.Cloth).OrderBy(x => x).SequenceEqual(anna.Select(s => s.Id + s.Items + s.Cloth).OrderBy(x => x)) && c.Move().Stuck == 0, "and both PCs see the same");
    }

    static void ExtrasLimits()
    {
        Part("When nobody can be added");
        using (var b = new Battle("patched", "anna", "ben"))
        {
            foreach (Player p in b.All) p.Do("most 300");
            b.Open(""); Army(b); b.Begin();
            List<Soldier> men = b.Ben.Look();
            Ok(men.Count == ArmySize && men.Any(s => s.Large) && b.Differ().Count == 0 && b.Move().Stuck == 0, "the battle is full: soldiers carry the banners, the same on both PCs");
            Ok(b.Anna.Ask("log").Contains("ERROR") == false, "no errors in the log");
        }
        using (var b = new Battle("patched", "anna", "ben"))
        {
            foreach (Player p in b.All) p.Do("unknown ryb_banner_bearer");
            b.Open(""); Army(b); b.Begin();
            List<Soldier> men = b.Ben.Look();
            Ok(men.Count == ArmySize && men.Any(s => s.Large) && b.Differ().Count == 0 && b.Move().Stuck == 0, "Coop doesn't know the mod's extra troop: soldiers carry the banners");
            Ok(b.Anna.Ask("log").Contains("nobody is added"), "and the log says so");
        }
        using (var b = new Battle("patched", "anna", "ben"))
        {
            b.Open("siege"); b.Field(b.Anna, 1, 200, "footman", "defender", "lord"); b.Field(b.Ben, 3001, 200, "rider", "attacker", "ben"); b.Begin();
            List<Soldier> men = b.Ben.Look();
            Ok(men.Any(s => s.Extra && s.Party == "lord") && men.Any(s => s.Extra && s.Party == "ben") && b.Differ().Count == 0 && b.Anna.Look().Count == men.Count, "a siege works too");
        }
        using (var b = new Battle("patched", "anna", "ben"))
        {
            b.Open(""); Army(b); b.Pump();
            foreach (Player p in b.In) p.Do("deployed");
            b.Pump();
            Ok(!b.Anna.Look().Any(s => s.Extra && s.Party == "ben"), "Ben's bearers stay hidden until Coop shows his soldiers");
            foreach (Player p in b.In) p.Do("commit");
            b.Pump();
            Ok(b.Anna.Look().Any(s => s.Extra && s.Party == "ben") && b.Differ().Count == 0 && b.Move().Stuck == 0, "and then come with them");
        }
    }

    static void Order()
    {
        Part("The order doesn't matter");
        string[][] seen = new string[2][];
        for (int run = 0; run < 2; run++)
        {
            using var b = new Battle("patched", run == 0 ? "anna" : "ben").Set("RYBMode", "false");   // another PC has other luck
            b.Open("");
            var random = new Random(run);
            foreach (string line in Enumerable.Range(0, 400).Select(i => $"spawn {100 + i} {(i % 2 == 0 ? "footman" : "spearman")} defender lord").OrderBy(_ => random.Next())) b.Anna.Do(line);
            b.Anna.Do("deployed");
            seen[run] = b.Anna.Look().OrderBy(s => s.Seed).Select(s => s.Seed + " " + s.Sight).ToArray();
        }
        Ok(seen[0].Length == 400 && seen[0].SequenceEqual(seen[1]), "400 soldiers built in two different orders on two PCs: the same men carry the same banners");
    }

    static void Ratios()
    {
        Part("The mod's ratios");
        using var b = new Battle("patched", "anna").Set("Archer", "0").Set("RYBMode", "false");
        b.Open("");
        b.Field(b.Anna, 1, 3400, "footman", "defender", "lord"); b.Field(b.Anna, 10001, 2600, "rider", "defender", "lord"); b.Field(b.Anna, 20001, 700, "archer", "defender", "lord");
        List<Soldier> men = b.Anna.Look();
        int foot = men.Count(s => s.Troop == "footman" && s.Large), footSmall = men.Count(s => s.Troop == "footman" && s.Pennant), ride = men.Count(s => s.Troop == "rider" && s.Large), rideSmall = men.Count(s => s.Troop == "rider" && s.OnSpear), bow = men.Count(s => s.Troop == "archer" && s.Large), bowSmall = men.Count(s => s.Troop == "archer" && s.Pennant);
        Console.WriteLine($"        footmen: {foot} of 3400 large (1 in 17 is 200), {footSmall} small (1 in 7 of the rest is 457). Riders: {ride} of 2600 large (1 in 13 is 200), {rideSmall} small (1 in 5 of the rest is 480). Archers: {bowSmall} of 700 small (1 in 7 is 100).");
        static bool Near(int real, int wanted) => Math.Abs(real - wanted) < wanted * 0.25;
        Ok(Near(foot, 200) && Near(footSmall, 457) && Near(ride, 200) && Near(rideSmall, 480) && Near(bowSmall, 100), "are kept on average");
        Ok(bow == 0, "0 switches a kind of troop off");
        var kinds = men.Where(s => s.Large && s.Troop == "footman").GroupBy(s => s.Slots[4]).ToList();
        Ok(kinds.Count >= 12 && men.Where(s => s.Pennant).GroupBy(s => s.Slots[4]).Count() == 9, "all kinds of banner turn up");
        b.Pump(); b.Set("RYBMode", "false"); b.Open("");
        b.Field(b.Anna, 1, 600, "footman", "defender", "kinglord"); var own = b.Anna.Look().Where(s => s.Large).Select(s => s.Slots[4]).Distinct().ToHashSet();
        b.Pump(); b.Set("RYBMode", "true"); b.Open("");
        b.Field(b.Anna, 1, 600, "footman", "defender", "kinglord"); b.Anna.Do("deployed"); var kings = b.Anna.Look().Where(s => s.Large).Select(s => s.Slots[4]).Distinct().ToHashSet();
        // Empire has no "b", Sturgia has; Sturgia has no "u", Empire has.
        Ok(own.Any() && own.All(x => !x.Contains("_b1") && !x.Contains("_b2") && !x.EndsWith("_x")) && kings.Any() && kings.All(x => !x.EndsWith("_u") && !x.EndsWith("_y")), "soldiers carry their own people's banners, extra bearers those of the kingdom, as in the mod");
    }

    static void Siege()
    {
        Part("Sieges");
        using var b = new Battle("patched", "anna", "ben").Set("Cavalry", "0").Set("HorseArcher2", "0").Set("RYBMode", "false");
        b.Open("siege");
        b.Field(b.Anna, 1, 300, "archer", "defender", "lord"); b.Field(b.Anna, 1001, 300, "rider", "defender", "lord"); b.Field(b.Anna, 2001, 200, "horsearcher", "defender", "lord"); b.Field(b.Ben, 3001, 200, "footman", "attacker", "ben");
        b.Begin();
        List<Soldier> men = b.Ben.Look();
        Ok(b.Differ().Count == 0 && men.Count == 1000, "the same on both PCs, nobody extra");
        Ok(!men.Any(s => (s.Troop == "archer" || s.Troop == "horsearcher") && s.Large) && men.Any(s => s.Troop == "archer" && s.Pennant), "archers carry small banners only");
        Ok(men.Any(s => s.Troop == "rider" && s.Large) && men.Any(s => s.Troop == "horsearcher" && s.Pennant), "riders on foot count as infantry, horse archers as archers");
        b.Set("AttackerInSiege", "false"); b.Open("siege");
        b.Field(b.Anna, 1, 200, "footman", "defender", "lord"); b.Field(b.Ben, 3001, 200, "footman", "attacker", "ben"); b.Begin();
        men = b.Anna.Look();
        Ok(men.Where(s => s.Seed > 3000).All(s => s.Plain) && men.Any(s => s.Seed < 3000 && s.Large), "banners switched off for the attackers: only the defenders have some");
        b.Set("AttackerInSiege", "true").Set("DefenderInSiege", "false"); b.Open("siege");
        b.Field(b.Anna, 1, 200, "footman", "defender", "lord"); b.Field(b.Ben, 3001, 200, "footman", "attacker", "ben"); b.Begin();
        men = b.Anna.Look();
        Ok(men.Where(s => s.Seed < 3000).All(s => s.Plain) && men.Any(s => s.Seed > 3000 && s.Large), "and the other way round");
    }

    static void LateAndLeft()
    {
        Part("Somebody joins late, somebody leaves");
        using var b = new Battle("patched", "anna", "ben", "cleo").Set("RYBMode", "false");
        b.Open("", b.Anna, b.Ben); Army(b); b.Begin();
        b.Anna.Do("kill " + b.Anna.Look().First(s => s.Large).Id); b.Pump();
        List<Soldier> before = b.Ben.Look();
        // Ben leaves. Anna's PC takes over his soldiers and is the one that tells Cleo about them.
        b.Anna.Do("adopt ben"); b.In.Remove(b.Ben);
        List<Soldier> after = b.Anna.Look();
        Ok(after.Where(s => s.Seed >= 6000).All(s => s.Controller == "AI") && after.Where(s => s.Seed >= 6000).All(s => before.Single(x => x.Id == s.Id).Sight == s.Sight), "Anna's PC takes over Ben's soldiers with the banners they had");
        b.Open("", b.Cleo); b.Cleo.Do("commit");
        b.Anna.Do("join cleo"); b.Pump();
        List<Soldier> cleo = b.Cleo.Look();
        Ok(cleo.Count == ArmySize - 1, "Cleo joins late and has everybody who is still alive (" + cleo.Count + ")");
        var anna = b.Anna.Look().ToDictionary(s => s.Id);
        Ok(cleo.All(s => anna[s.Id].Sight == s.Sight) && cleo.Any(s => s.Large && s.Seed >= 6000) && cleo.Any(s => s.OnSpear), "with the same banners as on Anna's PC, also Ben's old soldiers");
        Ok(b.Move().Stuck == 0, "none is stuck");
        b.Field(b.Anna, 50000, 60, "footman", "defender", "lord"); b.Pump();
        Ok(b.Differ().Count == 0, "what comes after that is the same too");
    }

    static void Mismatch()
    {
        Part("Two players with different settings");
        using var b = new Battle("patched", "anna", "ben").Set("RYBMode", "false");
        b.Ben.Do("set Infantry 3"); b.Ben.Do("set Infantry2 0"); b.Ben.Do("set UseSpearBannerAsWeapon false");
        b.Open(""); Army(b); b.Begin();
        List<Soldier> anna = b.Anna.Look(), ben = b.Ben.Look();
        Ok(anna.Count == ArmySize && ben.Count == ArmySize, "nobody extra");
        var weapons = anna.ToDictionary(s => s.Id, s => s.Items + s.Cloth);
        Ok(ben.All(s => weapons[s.Id] == s.Items + s.Cloth), "everybody has the same weapons and banners on both PCs: the owner's settings count");
        Ok(b.Move().Stuck == 0, "none is stuck");
        int looks = ben.Count(s => anna.Single(x => x.Id == s.Id).Shown != s.Shown);
        Ok(looks > 0 && ben.Where(s => anna.Single(x => x.Id == s.Id).Shown != s.Shown).All(s => s.Troop == "spearman" || s.Troop == "rider"), $"only the looks of {looks} spears differ");
    }

    static void Torches()
    {
        Part("With Raise your Torch, at night");
        using var b = new Battle("patched torch", "anna", "ben").Set("RYBMode", "false");
        b.Open(""); Army(b); b.Field(b.Anna, 8300, 60, "footman", "defender", "bandits"); b.Begin();
        List<Soldier> men = b.Ben.Look();
        Ok(!men.Any(s => s.Items.Contains("RYT_")) && men.Any(s => s.Large), "banners, but no torches from this mod");
        Ok(b.Differ().Count == 0 && men.Count == ArmySize + 60 && b.Move().Stuck == 0, "the same on both PCs, nobody extra, none stuck");
    }

    static void WrongOrder()
    {
        Part("This module above the mod in the list");
        using var b = new Battle("patched", "anna", "ben").Set("RYBMode", "false");
        b.Open("wrongorder"); Army(b); b.Begin();
        Ok(b.Anna.Ask("told").EndsWith("CoopSide,Banners"), "the mod's battle code is taken out at the first tick");
        Ok(b.Differ().Count == 0 && b.Ben.Look().Count == ArmySize && b.Ben.Look().Any(s => s.Large), "and everything works as usual");
        Ok(b.Anna.Ask("log").Contains("Move it below"), "the log says what to change");
        b.Open("nodeployment");
        Ok(b.Anna.Ask("told") == "CoopSide", "in a co-op mission without a deployment neither does anything");
    }

    static void UnknownItem()
    {
        Part("Coop doesn't know the mod's items");
        using var b = new Battle("patched", "anna", "ben");
        foreach (Player p in b.All) p.Do("unknown RYB_");
        b.Open(""); Army(b); b.Begin();
        Ok(b.Ben.Look().All(s => s.Plain) && b.Ben.Look().Count == ArmySize && b.Move().Stuck == 0, "nobody gets one, and everybody keeps his weapons");
        Ok(b.Anna.Ask("log").Contains("for the server too?"), "the log asks about the server");
    }

    static void Alone()
    {
        Part("Single player and custom battles");
        foreach (string setup in new[] { "true|", "false|", "true|siege", "true|custom", "false|custom" })
        {
            string[] s = setup.Split('|');
            var seen = new List<string>[2];
            string told = null;
            for (int run = 0; run < 2; run++)
            {
                using var b = new Battle(run == 0 ? "single plain" : "single patched", "anna").Set("RYBMode", s[0]);
                b.Open(s[1]);
                told = b.Anna.Ask("told");
                int n = 1;
                foreach (string troop in new[] { "footman", "spearman", "archer", "rider" }) { b.Field(b.Anna, n, 60, troop, "defender", "lord"); b.Field(b.Anna, n + 1000, 60, troop, "attacker", "anna"); n += 60; }
                b.Anna.Do("deployed");
                b.Field(b.Anna, 5000, 80, "footman", "defender", "lord");
                b.Anna.Do("tick");
                seen[run] = b.Anna.Look().Select(x => x.Seed + " " + x.Sight + " " + x.Main + x.Off + x.Controller).Append(b.Anna.Ask("count")).Append(b.Anna.Ask("random")).ToList();
            }
            Ok(told.EndsWith("RYB_Core") && seen[0].Count > 560 && seen[0].SequenceEqual(seen[1]), $"RYB mode {s[0]} {s[1]}: exactly as without this module, man for man ({seen[0].Count - 2} soldiers)");
        }
    }
}
