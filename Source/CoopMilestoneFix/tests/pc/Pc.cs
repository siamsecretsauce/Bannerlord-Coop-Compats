// The players' side: builds the stages with the game's code and Coop's seed patch, chooses, and writes the choices to a file, as a PC
// would send them. Runs on Mono, which names the stages as the players' .NET does.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TaleWorlds.CampaignSystem;

static class Pc
{
    static int Main(string[] arguments)
    {
        string[] folders = new[] { "HARMONY_PC", "COOP_BIN", "GAME_BIN" }.Select(Environment.GetEnvironmentVariable).ToArray();
        Environment.SetEnvironmentVariable("COOP_DISABLE_SEQ", "1");
        AppDomain.CurrentDomain.AssemblyResolve += (sender, request) =>
        {
            string name = new AssemblyName(request.Name).Name;
            Assembly loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == name);
            return loaded ?? folders.Select(f => Path.Combine(f, name + ".dll")).Where(File.Exists).Select(Assembly.LoadFrom).FirstOrDefault();
        };
        try { Play(arguments[0], int.Parse(arguments[1])); return 0; }
        catch (Exception e) { Console.WriteLine(e); return 1; }
    }

    static void Play(string file, int children)
    {
        World.Create();
        World.PatchSeed();
        var lines = new List<string> { "# .NET " + Environment.Version + ", " + (Type.GetType("Mono.Runtime") == null ? "not Mono" : "Mono") };
        for (int number = 0; number < children; number++)
        {
            Hero child = World.MakeChild(number);
            for (int target = 0; target < 6; target++)
            {
                object stage = World.Stage(child, target);
                List<string> chosen = World.Choose(stage, number * 5 + target);
                lines.Add(number + "|" + target + "|" + Enum.ToObject(World.States, target) + "|" + string.Join(",", chosen.ToArray()) + "|" + World.Gains(stage, chosen));
            }
        }
        File.WriteAllLines(file, lines.ToArray());
        Console.WriteLine("PC: " + (lines.Count - 1) + " sets of choices, " + lines[0].Substring(2));
    }
}
