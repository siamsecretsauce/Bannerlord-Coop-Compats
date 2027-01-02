// Three players' PCs as three processes that only share the bytes Coop would send. Anna hosts: her PC moves the enemy soldiers. Ben
// and Cleo joined. Run with and without this module, so that every check of what it fixes also shows the fault.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

class Player : IDisposable
{
    public readonly string Name;
    static int _count;
    readonly Process _pc;
    public readonly List<(string Type, string Data)> Sent = new();
    public readonly List<string> Out = new(), Jobs = new();

    public Player(string name)
    {
        Name = name;
        var start = new ProcessStartInfo(Environment.ProcessPath) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        if (System.IO.Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet") start.ArgumentList.Add(typeof(Player).Assembly.Location);
        start.ArgumentList.Add("pc"); start.ArgumentList.Add(name);
        // Each PC has its own copy of both modules, and so its own logs.
        string home = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dismemberment-pcs", ++_count + "-" + name);
        if (System.IO.Directory.Exists(home)) System.IO.Directory.Delete(home, true);
        foreach (string variable in new[] { "MODULE_DLL", "CLEAVE_BIN" })
        {
            string bin = variable == "MODULE_DLL" ? System.IO.Path.GetDirectoryName(Boot.Value(variable)) : Boot.Value(variable), to = System.IO.Path.Combine(home, variable, "bin", "Win64_Shipping_Client");
            System.IO.Directory.CreateDirectory(to);
            foreach (string file in System.IO.Directory.GetFiles(bin, "*.dll")) System.IO.File.Copy(file, System.IO.Path.Combine(to, System.IO.Path.GetFileName(file)));
            start.Environment[variable] = variable == "MODULE_DLL" ? System.IO.Path.Combine(to, System.IO.Path.GetFileName(Boot.Value(variable))) : to;
        }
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
            if (line.StartsWith("#MSG ")) { string[] p = line.Split(' '); Sent.Add((p[1], p[2])); }
            else if (line.StartsWith("#JOB ")) Jobs.Add(line.Substring(5));
            else if (line.StartsWith("#OUT ")) Out.Add(line.Substring(5));
            else if (line.StartsWith("#ERR ")) Tests.Error(Name, line.Substring(5));
        }
    }

    public string Ask(string command) { Out.Clear(); Do(command); return Out.LastOrDefault(); }
    public List<string> Look() { Jobs.Clear(); Do("jobs"); return Jobs.ToList(); }
    public void Dispose() { try { _pc.StandardInput.Close(); if (!_pc.WaitForExit(3000)) _pc.Kill(); } catch { } }
}

class Battle : IDisposable
{
    public readonly Player Anna = new("anna"), Ben = new("ben"), Cleo = new("cleo");
    public Player[] All;
    public readonly List<string> Passed = new();
    public Func<Player, Player, string, bool> Lose = (_, _, _) => false;
    public string Via = "direct";

    public Battle(bool patched)
    {
        All = new[] { Anna, Ben, Cleo };
        foreach (Player p in All) p.Do("start " + (patched ? "patched" : "plain") + " anna ben cleo");
        foreach (Player p in All) { p.Do("config EveryBlow true"); p.Do("config HeroesCanBeCut true"); p.Do("config OwnDeathChance 100"); p.Do("camera 0 0"); }
        // The same man stands a little differently on every PC: he is turned by another angle.
        Man("anna", "anna", 0, 3, true); Man("ben", "ben", 2, 3, true); Man("cleo", "cleo", 4, 3, true);
    }

    int _n;
    public void Man(string name, string owner, float x, float y, bool hero = false)
    {
        string id = new Guid(++_n, 7, 7, new byte[8]).ToString();
        float turn = 0.3f;
        foreach (Player p in All) { p.Do(FormattableString.Invariant($"man {name} {id} {owner} {x} {y} {turn}") + (hero ? " hero" : "")); turn += 0.9f; }
    }

    public void Pump()
    {
        for (bool any = true; any;)
        {
            any = false;
            foreach (Player from in All)
            {
                var sent = from.Sent.ToList();
                from.Sent.Clear();
                foreach (var (type, data) in sent)
                {
                    any |= type != "DccView";
                    Passed.Add(from.Name + ":" + type);
                    foreach (Player to in All) if (to != from && !Lose(from, to, type)) to.Do("recv " + (Via == "direct" ? from.Name : "relay") + " " + data);
                }
            }
            if (any) foreach (Player p in All) p.Do("tick 0.1");
        }
    }

    public void Tick(float s) { foreach (Player p in All) p.Do(FormattableString.Invariant($"tick {s}")); Pump(); }
    public void Dispose() { foreach (Player p in All) p.Dispose(); }
}

static class Tests
{
    static int _passed, _failed;
    static readonly List<string> Errors = new();
    public static void Error(string who, string what) { Errors.Add(who + ": " + what); if (Errors.Count > 6) { Console.WriteLine("too many errors"); Environment.Exit(1); } Console.WriteLine("  ERROR " + who + ": " + what); }
    static void Ok(bool good, string what) { if (good) _passed++; else _failed++; Console.WriteLine((good ? "  ok    " : "  FAIL  ") + what); }
    static string Shape(List<string> jobs, string kind, string man) => jobs.Where(j => j.StartsWith(kind + " " + man + " ")).Select(j => j.Substring(j.IndexOf(" : ") + 3)).FirstOrDefault();
    static void Part(string title) { Console.WriteLine(title); }

    public static int Run()
    {
        using (var b = new Battle(false)) Without(b);
        using (var b = new Battle(true)) With(b);
        using (var b = new Battle(true)) Rules(b);
        Ok(Errors.Count == 0, "no errors on any PC");
        Console.WriteLine(_failed == 0 ? "all " + _passed + " passed" : _failed + " of " + (_passed + _failed) + " FAILED");
        return _failed;
    }

    static void Without(Battle b)
    {
        Part("Without this module");
        b.Man("foe1", "anna", 1, 1); b.Man("foe2", "anna", 2, 1); b.Man("foe3", "anna", 3, 1);
        b.Tick(0.1f);
        b.Anna.Do("strike anna foe1 forearm 150"); b.Pump(); b.Tick(0.1f);
        Ok(Shape(b.Anna.Look(), "Cut", "foe1")?.StartsWith("left forearm") == true, "Anna kills her PC's soldier: the forearm comes off on her screen");
        Ok(b.Ben.Ask("state foe1").StartsWith("Killed") && b.Cleo.Ask("state foe1").StartsWith("Killed"), "he dies on the others' screens");
        Ok(b.Ben.Look().Count == 0 && b.Cleo.Look().Count == 0, "FAULT: but nothing comes off there");
        Ok(b.Ben.Ask("deaths") == "foe1:Head", "FAULT: a blow to the forearm makes him fall there as if hit on the head (" + b.Ben.Ask("deaths") + ")");
        foreach (Player p in b.All) p.Do("clear");
        b.Ben.Do("strike ben foe2 forearm 150"); b.Tick(0.2f); b.Tick(0.1f);
        Ok(b.Ben.Ask("state foe2").StartsWith("Killed"), "Ben kills a soldier of Anna's PC: Coop sends her the whole blow");
        Ok(Shape(b.Anna.Look(), "Cut", "foe2") != null && b.Ben.Look().Count == 0, "FAULT: the forearm comes off on Anna's screen only, Ben who struck sees nothing");
        foreach (Player p in b.All) p.Do("clear");
        b.Man("foe4", "anna", 4, 1);
        b.Ben.Do("strike ben foe4 axe:forearm 150"); b.Tick(0.2f); b.Tick(1f); b.Tick(0.1f);
        Ok(b.Anna.Ask("state foe4").StartsWith("Killed") && b.All.All(p => p.Look().Count == 0), "FAULT: a friend's thrown axe kills, but never cuts on any PC");
        foreach (Player p in b.All) p.Do("clear");
        b.Anna.Do("camera 200 0");
        b.Ben.Do("strike ben foe3 forearm 150"); b.Tick(0.2f); b.Tick(0.1f);
        Ok(b.Ben.Ask("state foe3").StartsWith("Killed") && b.All.All(p => p.Look().Count == 0), "FAULT: with Anna's camera far away the same kill cuts nothing anywhere");
        Ok(b.Anna.Ask("told SlowMotionMode") == "1", "FAULT: the mod's slow motion is on by default, and would slow down one PC only");
        b.Anna.Do("aftermath foe1 left_forearm");
        Ok(b.Anna.Ask("done foe1") == "drop", "FAULT: a dead man drops a weapon that only this PC knows");
    }

    static void With(Battle b)
    {
        Part("With it");
        Ok(b.Anna.Out.Any(o => o == "hooks 15"), "the loader starts it and all hooks are in place (" + b.Anna.Out.FirstOrDefault(o => o.StartsWith("hooks")) + ")");
        Ok(b.Anna.Out.Contains("early 0"), "but not before Coop's own patches, which come when a player joins");
        for (int i = 1; i <= 9; i++) b.Man("foe" + i, "anna", i, 1);
        b.Tick(0.1f); b.Tick(0.1f);
        Ok(b.Anna.Ask("told SlowMotionMode") == "0", "slow motion is off in a co-op battle");

        b.Anna.Do("strike anna foe1 forearm 150"); b.Pump(); b.Tick(0.1f);
        string a = Shape(b.Anna.Look(), "Cut", "foe1"), ben = Shape(b.Ben.Look(), "Cut", "foe1"), cleo = Shape(b.Cleo.Look(), "Cut", "foe1");
        Console.WriteLine("        " + a);
        Ok(a != null && a == ben && a == cleo, "the host's kill: the same limb at the same place and angle on all three");
        Ok(b.Ben.Look().Any(j => j.StartsWith("Cut")) && b.Ben.Look().First(j => j.StartsWith("Cut")).Contains(" by anna "), "the others know who struck");
        Ok(b.Ben.Ask("deaths") == "foe1:Stab" || !b.Ben.Ask("deaths").Contains("Head"), "he no longer falls as if hit on the head (" + b.Ben.Ask("deaths") + ")");
        Clear(b);

        b.Anna.Do("camera 200 0");
        b.Ben.Do("strike ben foe2 thigh 150"); b.Tick(0.2f); b.Tick(0.1f);
        ben = Shape(b.Ben.Look(), "Cut", "foe2"); cleo = Shape(b.Cleo.Look(), "Cut", "foe2");
        Console.WriteLine("        " + ben);
        Ok(ben != null && ben.StartsWith("right leg") && ben == cleo, "Ben's kill far from the host: he and Cleo see the same leg come off");
        Ok(b.Anna.Look().Count == 0, "the host's PC decides it but doesn't make what is too far away for her");
        Ok(b.Anna.Ask("told Distance") == "40", "her own distance setting is untouched");
        b.Anna.Do("camera 0 0");
        Clear(b);

        b.Ben.Do("strike ben foe3 head 150"); b.Tick(0.2f); b.Tick(0.1f);
        Same(b, "foe3", "a blow to the head");
        b.Ben.Do("strike ben foe4 belly 150"); b.Tick(0.2f); b.Tick(0.1f);
        Same(b, "foe4", "a cut across the belly");
        foreach (Player p in b.All) p.Do("weapon ben TwoHandedMace");
        b.Ben.Do("strike ben foe5 mace:head 150"); b.Tick(0.2f); b.Tick(0.1f);
        Ok(Of(b.Anna, "foe5").Any(j => j.StartsWith("Crush") || j.StartsWith("Split")), "a mace crushes the head or takes the jaw");
        Same(b, "foe5", "a mace on the head");
        foreach (Player p in b.All) p.Do("weapon ben OneHandedSword");

        foreach (Player p in b.All) { p.Do("config CrushHeads true"); }
        b.Cleo.Do("strike cleo foe6 forearm 30"); b.Tick(0.2f); b.Tick(0.1f);
        a = Shape(b.Anna.Look(), "Wound", "foe6"); ben = Shape(b.Ben.Look(), "Wound", "foe6"); cleo = Shape(b.Cleo.Look(), "Wound", "foe6");
        Console.WriteLine("        " + a);
        Ok(a != null && a == ben && a == cleo, "a wound that doesn't kill is the same on all three");
        Ok(b.Cleo.Ask("state foe6") == "Active 100" && b.Anna.Ask("state foe6") == "Active 70", "only the owner's PC took his health (Coop's rule), this module changes none");
        Ok(!b.Anna.Look().Any(j => j.StartsWith("Cut")), "nobody loses a limb alive by default");
        Clear(b);

        b.Man("quiet1", "anna", 1, 4); b.Man("quiet2", "anna", 2, 4); b.Man("quiet3", "ben", 3, 4); b.Tick(0.1f);
        b.Anna.Do("setting ShowCuts false"); b.Anna.Do("setting ShowWounds false");
        b.Anna.Do("strike anna quiet1 forearm 150"); b.Tick(0.2f); b.Tick(0.1f);
        Ok(b.Anna.Look().Count == 0 && Shape(b.Ben.Look(), "Cut", "quiet1") != null && Shape(b.Cleo.Look(), "Cut", "quiet1") != null, "Anna has hidden cuts: her PC shows none, and the others still see what it decides");
        Clear(b);
        b.Cleo.Do("strike cleo quiet2 forearm 30"); b.Tick(0.2f); b.Tick(0.1f);
        Ok(b.Anna.Look().Count == 0 && Shape(b.Ben.Look(), "Wound", "quiet2") != null, "wounds too");
        Clear(b);
        b.Ben.Do("strike ben quiet3 forearm 150"); b.Tick(0.2f); b.Tick(0.1f);
        Ok(b.Anna.Look().Count == 0 && Shape(b.Cleo.Look(), "Cut", "quiet3") != null, "and nothing from the others is shown to her");
        b.Anna.Do("setting ShowCuts true"); b.Anna.Do("setting ShowWounds true");
        Clear(b);

        b.Man("bensman", "ben", 5, 2);
        b.Anna.Do("strike anna bensman forearm 150"); b.Tick(0.2f); b.Tick(0.1f);
        Same(b, "bensman", "a soldier of Ben's PC, killed by the host");

        b.Ben.Do("strike ben foe7 axe:forearm 150"); b.Tick(0.2f); b.Tick(1f); b.Tick(0.1f);
        Same(b, "foe7", "a friend's thrown axe");
        int sent = b.Passed.Count(p => p.EndsWith(":DccInjury"));
        b.Tick(1f);
        Ok(b.Passed.Count(p => p.EndsWith(":DccInjury")) == sent, "nothing is sent twice or sent back");
        Ok(b.Passed.Count(p => p.EndsWith(":DccInjury") && p.StartsWith("cleo")) == 0, "a PC that owns none of them decides nothing");

        b.Ben.Do("strike ben foe9 forearm 100"); b.Tick(0.2f); b.Tick(0.1f);
        Ok(Of(b.Anna, "foe9").Any(Cut), "a hit for exactly his whole health, as Xorberax Coop Compat 1.0.4 sends deadly hits, cuts too");
        Same(b, "foe9", "that one");

        b.Via = "relay";
        b.Ben.Do("strike ben foe8 forearm 150"); b.Tick(0.2f); b.Tick(0.1f);
        Same(b, "foe8", "the same through the server's relay");
        foreach (Player p in b.All) p.Do("end");
    }

    static void Same(Battle b, string man, string what)
    {
        List<string> a = Of(b.Anna, man), ben = Of(b.Ben, man), cleo = Of(b.Cleo, man);
        foreach (string j in a) Console.WriteLine("        " + (j.Length > 150 ? j.Substring(0, 150) + "..." : j));
        Ok(a.Count > 0 && a.SequenceEqual(ben) && a.SequenceEqual(cleo), what + ": the same on all three (" + a.Count + ", " + ben.Count + ", " + cleo.Count + ")");
        Clear(b);
    }
    static bool Cut(string job) => job.StartsWith("Cut ");
    static List<string> Of(Player p, string man) => p.Look().Where(j => j.Split(' ')[1] == man).OrderBy(j => j, StringComparer.Ordinal).ToList();
    static void Clear(Battle b) { foreach (Player p in b.All) p.Do("clear"); }

    static void Rules(Battle b)
    {
        Part("Rules");
        for (int i = 1; i <= 9; i++) b.Man("foe" + i, "anna", i, 1);
        b.Man("bensman", "ben", 5, 2);
        b.Tick(0.1f); b.Tick(0.1f);

        // The cut arrives before the death.
        string cut = null;
        b.Lose = (from, to, type) => to == b.Cleo && type == "NetworkBattleAgentDied";
        b.Anna.Do("strike anna foe1 forearm 150"); b.Anna.Do("tick 0.1");
        string died = b.Anna.Sent.First(m => m.Type == "NetworkBattleAgentDied").Data;
        cut = b.Anna.Sent.First(m => m.Type == "DccInjury").Data;
        b.Pump(); b.Tick(0.2f);
        Ok(!b.Cleo.Look().Any(Cut) && b.Ben.Look().Any(Cut), "a cut that comes before the death waits");
        b.Cleo.Do("recv anna " + died); b.Cleo.Do("tick 0.1");
        Ok(b.Cleo.Look().Count(Cut) == 1, "and is made when he falls");
        b.Lose = (_, _, _) => false;
        Clear(b);

        // Who may decide
        b.Ben.Do("recv cleo " + cut); b.Ben.Do("tick 0.1");
        Ok(b.Ben.Look().Count == 0, "a cut from a player who doesn't own the man is refused");
        b.Anna.Do("recv ben " + cut); b.Anna.Do("tick 0.1");
        Ok(b.Anna.Look().Count == 0, "nobody decides about this PC's own men");
        b.Ben.Do("recv anna " + cut); b.Ben.Do("tick 0.1");
        Ok(b.Ben.Look().Count == 1, "the same message from the owner is taken (the check itself works)");
        Clear(b);

        // Nonsense
        foreach (string data in new[] { "", "AAAA", "BWhlbGxvAAAAAAAAAAAAAAAA" })
            for (int kind = 1; kind <= 7; kind++) { string m = b.Anna.Ask("raw " + kind + " foe1 true " + (data == "" ? "AA==" : data)); b.Ben.Do("recv anna " + m); }
        b.Ben.Do("tick 0.2");
        Ok(!b.Ben.Look().Any(j => j.StartsWith("Cut") || j.StartsWith("Wound") || j.StartsWith("Dent")), "unreadable messages make nothing");

        // Alive, and protected
        foreach (Player p in b.All) p.Do("config PlayerCanBeCut false");
        b.Anna.Do("strike anna ben forearm 150"); b.Tick(0.2f); b.Tick(0.1f);
        if (Environment.GetEnvironmentVariable("SHOW") == "1") foreach (Player p in b.All) foreach (string j in p.Look()) Console.WriteLine("      " + p.Name + " " + j + " " + p.Ask("state ben"));
        Ok(b.Anna.Ask("state ben").StartsWith("Killed") && b.All.All(p => !p.Look().Any(j => j.StartsWith("Cut"))), "a player who switched off being cut is left whole on every PC");
        Clear(b);

        b.Anna.Do("config AttackerFilter 1");
        b.Cleo.Do("strike cleo foe2 forearm 150"); b.Tick(0.2f); b.Tick(0.1f);
        Ok(Of(b.Cleo, "foe2").Any(j => j.StartsWith("Cut")), "'only you' on the host means any player, so Cleo's kills count");
        b.Man("annasman", "anna", 6, 2);
        Clear(b);
        b.Anna.Do("strike annasman foe3 forearm 150"); b.Tick(0.2f); b.Tick(0.1f);
        Ok(!b.All.Any(p => Of(p, "foe3").Any(j => j.StartsWith("Cut"))), "but not a soldier's");
        b.Anna.Do("config AttackerFilter 0");
        Clear(b);

        // Losing a limb alive
        Ok(b.Ben.Ask("losehand foe4") == "nothing" && b.Ben.Ask("done foe4") == "", "another PC's man never loses weapons or health here");
        b.Anna.Ask("losehand foe4");
        Ok(b.Anna.Ask("done foe4").Contains("unequip"), "on his own PC the mod works as it always does");
        b.Anna.Do("aftermath foe1 left_forearm");
        Ok(b.Anna.Ask("done foe1") == "", "no weapon that only one PC knows");

        // Far away for one
        b.Cleo.Do("camera 500 0"); b.Cleo.Do("clock 2000"); b.Tick(0.1f);
        b.Anna.Do("strike anna foe5 forearm 150"); b.Pump(); b.Tick(0.1f);
        Ok(Of(b.Ben, "foe5").Count > 0 && b.Cleo.Look().Count == 0, "a player whose camera is far away isn't bothered");
        Clear(b);

        // Everyone gone: no viewers, nothing is sent
        b.Lose = (_, _, type) => type == "DccView";
        b.Anna.Do("clock 10000"); b.Passed.Clear();
        b.Tick(0.1f);
        b.Anna.Do("strike anna foe6 forearm 150"); b.Tick(0.1f); b.Tick(0.1f);
        Ok(Of(b.Anna, "foe6").Count > 0 && !b.Passed.Contains("anna:DccInjury"), "without other players who can see it nothing is sent");
        b.Lose = (_, _, _) => false;
    }
}
