using System;
using System.IO;
using System.Linq;
using System.Runtime.Loader;

/// <summary>Finds the DLLs in the folders given by environment variables, then runs one test group.</summary>
static class Boot
{
    static int Main(string[] args)
    {
        // Harmony first: Coop's client folder holds a .NET Framework build of it.
        string[] folders = new[] { "HARMONY_BIN", "COOP_BIN", "GAME_BIN", "SANDBOX_BIN", "MCM_BIN", "UIX_BIN" }.Select(Value).ToArray();
        Environment.SetEnvironmentVariable("COOP_DISABLE_SEQ", "1");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            if (Missing.Contains(name.Name)) return null;
            foreach (string folder in folders)
            {
                if (WithoutCoop && folder == folders[1]) continue;
                string path = Path.Combine(folder, name.Name + ".dll");
                if (File.Exists(path)) return context.LoadFromAssemblyPath(path);
            }
            return null;
        };
        return Tests.Run(args);
    }

    /// <summary>Assemblies a group wants to be absent, as they are on a server.</summary>
    public static readonly System.Collections.Generic.HashSet<string> Missing = new();

    /// <summary>Coop's folder is not looked in: a server finds Coop's DLLs in its own way.</summary>
    public static bool WithoutCoop;

    public static string Value(string variable)
    {
        string value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(value)) throw new InvalidOperationException("Set " + variable + " first. See README.md.");
        return Path.GetFullPath(value);
    }
}
