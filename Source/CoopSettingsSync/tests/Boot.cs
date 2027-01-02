using System;
using System.IO;
using System.Linq;
using System.Runtime.Loader;

/// <summary>Finds the DLLs in the folders given by environment variables, then runs the tests.</summary>
static class Boot
{
    static int Main()
    {
        string bin = Path.Combine("bin", "Win64_Shipping_Client"), module = Path.GetDirectoryName(Value("MODULE_DLL"));
        string[] folders = new[] { module, Value("GAME_BIN"), Value("COOP_BIN") }.Concat(Directory.GetDirectories(Value("MODULES_DIR")).Select(m => Path.Combine(m, bin))).ToArray();
        Environment.SetEnvironmentVariable("COOP_DISABLE_SEQ", "1");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            // The mods' copy of this library only runs on .NET Framework. The .NET SDK has one for .NET.
            if (name.Name == "Newtonsoft.Json")
                return context.LoadFromAssemblyPath(Directory.GetFiles(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "sdk"), "Newtonsoft.Json.dll", SearchOption.AllDirectories).Select(Path.GetFullPath).OrderBy(f => f.Length).First());
            string file = folders.Select(f => Path.Combine(f, name.Name + ".dll")).FirstOrDefault(File.Exists);
            return file == null ? null : context.LoadFromAssemblyPath(file);
        };
        return Tests.Run();
    }

    public static string Value(string variable)
    {
        string value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(value)) throw new InvalidOperationException("Set " + variable + " first. See README.md.");
        return Path.GetFullPath(value);
    }
}
