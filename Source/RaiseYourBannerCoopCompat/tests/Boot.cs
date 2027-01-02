using System;
using System.IO;
using System.Linq;
using System.Runtime.Loader;

/// <summary>Finds the DLLs in the folders given by environment variables. "pc name" runs one player's PC, anything else the tests.</summary>
static class Boot
{
    static int Main(string[] args)
    {
        string[] folders = { Path.GetDirectoryName(Value("MODULE_DLL")), Value("HARMONY_BIN"), Value("GAME_BIN"), Value("SANDBOX_BIN"), Value("COOP_BIN"), Path.Combine(Value("RYB_MODULE"), "bin", "Win64_Shipping_Client") };
        Environment.SetEnvironmentVariable("COOP_DISABLE_SEQ", "1");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            // The loader has to find the rest by itself.
            if (name.Name == "RaiseYourBannerCoopCompat.Core") return null;
            string file = folders.Select(f => Path.Combine(f, name.Name + ".dll")).FirstOrDefault(File.Exists);
            return file == null ? null : context.LoadFromAssemblyPath(file);
        };
        return args.Length == 2 && args[0] == "pc" ? Run(args[1]) : Tests.Run();
    }

    static int Run(string name) { Pc.Run(name); return 0; }

    public static string Value(string variable)
    {
        string value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(value)) throw new InvalidOperationException("Set " + variable + " first. See README.md.");
        return Path.GetFullPath(value);
    }
}
