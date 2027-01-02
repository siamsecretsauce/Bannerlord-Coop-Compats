using System;
using System.IO;
using System.Linq;
using System.Runtime.Loader;

/// <summary>Finds the DLLs in the folders given in FOLDERS, then runs the tests.</summary>
static class Boot
{
    static int Main(string[] arguments)
    {
        Environment.SetEnvironmentVariable("COOP_DISABLE_SEQ", "1");
        string[] folders = Environment.GetEnvironmentVariable("FOLDERS").Split(':');
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            string file = folders.Select(f => Path.Combine(f, name.Name + ".dll")).FirstOrDefault(File.Exists);
            return file == null ? null : context.LoadFromAssemblyPath(file);
        };
        return Run(arguments);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Run(string[] arguments) { return Tests.Run(arguments); }
}
