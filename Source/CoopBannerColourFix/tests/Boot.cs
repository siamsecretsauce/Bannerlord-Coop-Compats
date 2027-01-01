using System;
using System.IO;
using System.Runtime.Loader;

/// <summary>Finds the game, Coop and Harmony DLLs in the folders given by environment variables, then runs the tests.</summary>
static class Boot
{
    static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.WriteLine("Give the path of CoopBannerColourFix.dll. See README.md.");
            return 2;
        }

        // Harmony first: Coop's client folder holds a .NET Framework build of it.
        string[] folders = { Folder("HARMONY_BIN"), Folder("SANDBOX_BIN"), Folder("COOP_BIN"), Folder("GAME_BIN") };
        Environment.SetEnvironmentVariable("COOP_DISABLE_SEQ", "1");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            foreach (string folder in folders)
            {
                string path = Path.Combine(folder, name.Name + ".dll");
                if (File.Exists(path)) return context.LoadFromAssemblyPath(path);
            }
            return null;
        };
        return Tests.Run(args);
    }

    static string Folder(string variable)
    {
        string value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(value)) throw new InvalidOperationException("Set " + variable + " first. See README.md.");
        return Path.GetFullPath(value);
    }
}
