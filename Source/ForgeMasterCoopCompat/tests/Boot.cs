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
        string[] folders = new[] { "HARMONY_BIN", "COOP_BIN", "GAME_BIN", "FORGE_BIN", "MCM_BIN", "UIX_BIN" }.Select(Value).ToArray();
        string module = Value("MODULE_DLL");
        Environment.SetEnvironmentVariable("COOP_DISABLE_SEQ", "1");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            if (name.Name.StartsWith("ForgeMasterCoopCompat") && name.Name != "ForgeMasterCoopCompat.Tests") return context.LoadFromAssemblyPath(Path.Combine(Path.GetDirectoryName(module), name.Name + ".dll"));
            foreach (string folder in folders)
            {
                string path = Path.Combine(folder, name.Name + ".dll");
                if (File.Exists(path)) return context.LoadFromAssemblyPath(path);
            }
            return null;
        };
        return Tests.Run(args.Length > 0);
    }

    static string Value(string variable)
    {
        string value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(value)) throw new InvalidOperationException("Set " + variable + " first. See README.md.");
        return Path.GetFullPath(value);
    }
}
