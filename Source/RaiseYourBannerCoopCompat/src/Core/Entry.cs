using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using TaleWorlds.MountAndBlade;

[assembly: AssemblyVersion("1.1.1.0")]
[assembly: AssemblyFileVersion("1.1.1.0")]
[assembly: AssemblyTitle("Raise your Banner Coop Compat")]
[assembly: AssemblyProduct("Raise your Banner Coop Compat")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: InternalsVisibleTo("RaiseYourBannerCoopCompat.Tests")]

namespace RaiseYourBannerCoopCompat
{
    /// <summary>What the loader calls: Start once in the main menu, and what it returns at the start of every co-op battle.</summary>
    internal static class Entry
    {
        /// <summary>Null if a name is missing. The loader then only takes Raise your Banner out of co-op battles.</summary>
        internal static Action<Mission> Start()
        {
            string missing = Mod.Find();
            string of = "Raise your Banner";
            if (missing == null) { missing = Coop.Find(); of = "Bannerlord Coop"; }
            if (missing != null)
            {
                Log.Line("this version of " + of + " has no " + missing + ". Raise your Banner does nothing in co-op battles. Single player is as usual.");
                return null;
            }
            Log.Line("ready. In a co-op battle this module hands out the banners. Single player is as usual.");
            return Prepare;
        }

        private static void Prepare(Mission mission)
        {
            MissionBehavior core = Battle.TakeOut(mission);
            // Like the mod: only battles with a deployment. If this module stands above the mod in the list, the mod adds its code after
            // this, so Banners looks again.
            if (core == null && mission.GetMissionBehavior<DeploymentMissionController>() == null) return;
            mission.AddMissionBehavior(new Banners(core));
        }
    }
}
