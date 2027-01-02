using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using TaleWorlds.CampaignSystem;

/// <summary>A PC or server without Coop (the mod must work as usual), or with a Coop version that doesn't fit.</summary>
static class WithoutCoop
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    class Store : IDataStore
    {
        public string Value;
        public bool Loading;
        public bool IsSaving => !Loading;
        public bool IsLoading => Loading;
        public bool SyncData<T>(string key, ref T data) { if (Loading) data = (T)(object)Value; else Value = (string)(object)data; return true; }
    }

    public static int Run(bool otherVersion)
    {
        int failed = 0;
        void Ok(bool good, string what) { if (!good) failed++; Console.WriteLine((good ? "  ok    " : "  FAIL  ") + what); }

        if (otherVersion)
            foreach (string name in new[] { "Common", "GameInterface" })
                AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.Run).DefineDynamicModule("m").DefineType("Empty").CreateType();

        string dll = Environment.GetEnvironmentVariable("MODULE_DLL");
        bool server = Path.GetFileName(Path.GetDirectoryName(dll)) == "Win64_Shipping_Server";
        Assembly mod = Assembly.LoadFrom(Path.Combine(Environment.GetEnvironmentVariable("UC_BIN"), "UsefulCompanions.dll"));
        Type submodule = Assembly.LoadFrom(dll).GetType("UsefulCompanionsCoopCompat.SubModule", true);
        object instance = Activator.CreateInstance(submodule);
        foreach (string method in new[] { "OnSubModuleLoad", "OnBeforeInitialModuleScreenSetAsRoot" }) submodule.GetMethod(method, Any).Invoke(instance, null);
        var starter = new CampaignGameStarter(null, null);
        submodule.GetMethod("OnGameStart", Any).Invoke(instance, new object[] { null, starter });
        for (int i = 0; i < 30; i++) submodule.GetMethod("OnApplicationTick", Any).Invoke(instance, new object[] { 0.1f });
        Ok(true, "starting and running raises no error");

        // The server's part can't start: the saved orders must survive all the same.
        CampaignBehaviorBase keeper = starter.CampaignBehaviors.SingleOrDefault(b => b.StringId == "UsefulCompanionsCoopCompat.OrdersBehavior");
        if (server)
        {
            var next = new Store();
            keeper?.SyncData(new Store { Loading = true, Value = "saved orders" });
            keeper?.SyncData(next);
            Ok(next.Value == "saved orders", "the server saves the players' orders again as they were");
            return failed;
        }
        Ok(keeper == null, "nothing is added to a player's campaign");
        bool Patched() => Harmony.GetAllPatchedMethods().Any(m => m.DeclaringType.Assembly == mod);
        if (!otherVersion)
        {
            Ok(AppDomain.CurrentDomain.GetAssemblies().All(a => a.GetName().Name != "UsefulCompanionsCoopCompat.Core") && !Patched(), "the rest is not loaded and the mod is left as it is");
            return failed;
        }
        Ok(Patched(), "the mod is patched");
        Type patches = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "UsefulCompanionsCoopCompat.Core").GetType("UsefulCompanionsCoopCompat.Patches");
        Ok(!(bool)patches.GetMethod("NotInCoop").Invoke(null, null), "what would change one PC only stays blocked");
        return failed;
    }
}
