using System;
using System.IO;
using System.Linq;
using System.Runtime.Loader;

/// <summary>Finds the DLLs in the folders given by environment variables, then runs the tests.</summary>
static class Boot
{
    static int Main(string[] args)
    {
        // Harmony first: Coop's client folder holds a .NET Framework build of it.
        string[] folders = new[] { "HARMONY_BIN", "COOP_BIN", "GAME_BIN", "XORBERAX_BIN", "MCM_BIN" }.Select(Value).ToArray();
        string[] coop = { "Common", "GameInterface", "Coop.Core" };
        string module = Value("MODULE_DLL");
        Environment.SetEnvironmentVariable("COOP_DISABLE_SEQ", "1");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            // Two extra runs: without Coop, and with a Coop that has none of the types this module needs.
            if (args.Length > 0 && coop.Contains(name.Name)) return null;
            if (name.Name.StartsWith("XorberaxCoopCompat") && name.Name != "XorberaxCoopCompat.Tests") return context.LoadFromAssemblyPath(Path.Combine(Path.GetDirectoryName(module), name.Name + ".dll"));
            foreach (string folder in folders)
            {
                string path = Path.Combine(folder, name.Name + ".dll");
                if (File.Exists(path)) return context.LoadFromAssemblyPath(path);
            }
            return null;
        };
        return args.Length > 0 ? WithoutCoop.Run(args[0] == "othercoop") : Tests.Run();
    }

    static string Value(string variable)
    {
        string value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(value)) throw new InvalidOperationException("Set " + variable + " first. See README.md.");
        return Path.GetFullPath(value);
    }
}
