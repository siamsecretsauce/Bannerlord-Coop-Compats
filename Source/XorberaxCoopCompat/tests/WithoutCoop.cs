using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using MCM.Abstractions.Base;

/// <summary>A PC without Coop (the mod must work as usual) or with a Coop version that doesn't fit (its money code must stay blocked).</summary>
static class WithoutCoop
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    public static int Run(bool otherVersion)
    {
        int failed = 0;
        void Ok(bool good, string what) { if (!good) failed++; Console.WriteLine((good ? "  ok    " : "  FAIL  ") + what); }

        if (otherVersion)
            foreach (string name in new[] { "Common", "GameInterface" })
                AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.Run).DefineDynamicModule("m").DefineType("Empty").CreateType();

        Assembly mod = Assembly.LoadFrom(Path.Combine(Environment.GetEnvironmentVariable("XORBERAX_BIN"), "XorberaxLegacy.dll"));
        // Without the test's own settings provider the mod would have none; any object of its settings class will do.
        object settings = Activator.CreateInstance(mod.GetType("XorberaxLegacy.Settings.Settings"));
        Type submodule = Assembly.LoadFrom(Environment.GetEnvironmentVariable("MODULE_DLL")).GetType("XorberaxCoopCompat.SubModule", true);
        object instance = Activator.CreateInstance(submodule);
        foreach (string method in new[] { "OnSubModuleLoad", "OnBeforeInitialModuleScreenSetAsRoot" }) submodule.GetMethod(method, Any).Invoke(instance, null);
        submodule.GetMethod("OnApplicationTick", Any).Invoke(instance, new object[] { 0.1f });
        Assembly core = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "XorberaxCoopCompat.Core");
        if (!otherVersion)
        {
            Ok(core == null, "the rest of the module is not loaded");
            Ok(!Harmony.GetAllPatchedMethods().Any(m => m.DeclaringType.Assembly == mod), "the mod is left as it is");
            return failed;
        }
        Ok(Harmony.GetAllPatchedMethods().Count(m => m.DeclaringType.Assembly == mod) > 50, "the module starts");
        Ok((int)settings.GetType().GetProperty("MaxBankBalance").GetValue(settings) == 100000000, "settings can be read");

        Type patches = core.GetType("XorberaxCoopCompat.Patches");
        bool Runs(string patch, params object[] a) => (bool)patches.GetMethod(patch, Any).Invoke(null, a);
        Ok(Runs("NotInCoop") != otherVersion && Runs("BankDeposit", 100, null) != otherVersion && Runs("BankWithdraw", 100, null) != otherVersion && Runs("BankOpen", null, false) != otherVersion
            && Runs("BankLoan", 100, null) != otherVersion && Runs("BankRepay", new object[] { null }) != otherVersion && Runs("BankClose", new object[] { null }) != otherVersion,
            otherVersion ? "the mod's own money code is blocked" : "the mod's own money code runs as usual");
        object[] door = { (true, "") };
        patches.GetMethod("BankDoor", Any).Invoke(null, door);
        var answer = ((bool, string))door[0];
        Ok(answer.Item1 != otherVersion, otherVersion ? "the bank is closed: " + answer.Item2 : "the bank is open");
        return failed;
    }
}
