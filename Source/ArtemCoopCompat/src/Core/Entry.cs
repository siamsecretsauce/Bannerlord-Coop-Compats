using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Common;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyTitle("Artem's Cinematic Combat Coop Compat (core)")]
[assembly: AssemblyProduct("Artem's Cinematic Combat Coop Compat")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: InternalsVisibleTo("ArtemCoopCompat.Tests")]

namespace ArtemCoopCompat
{
    /// <summary>
    /// Puts the patches in, once. Called when a campaign starts or loads and before each battle, on the server and on players' PCs.
    /// On a player's PC this waits until Coop's own patches are in, which is when the player joins. Some methods patched here call
    /// Agent.RegisterBlow, which is so short that the runtime copies it into its callers. A caller compiled before Coop has patched it would
    /// keep the unpatched copy, and Coop would never hear of those hits. It also means that single player is left alone completely.
    /// </summary>
    internal static class Entry
    {
        internal static readonly Harmony Harmony = new Harmony("siamsecretsauce.artemcoopcompat");
        private static bool _done;

        internal static bool CoopIsIn
        {
            get
            {
                Patches patches = Harmony.GetPatchInfo(AccessTools.DeclaredMethod(typeof(Agent), "RegisterBlow"));
                if (patches == null) return false;
                foreach (Patch patch in patches.Prefixes)
                {
                    string from = patch.PatchMethod.DeclaringType == null ? "" : patch.PatchMethod.DeclaringType.Assembly.GetName().Name;
                    if (from == "GameInterface" || from == "Missions") return true;
                }
                return false;
            }
        }

        internal static void Start()
        {
            if (_done || !(ModInformation.IsServer || Log.OnServer || CoopIsIn))
            {
                if (_done && !Log.OnServer) Numbers.Write();
                return;
            }
            _done = true;
            try
            {
                // The patch for both mods that came before this one. It does the same, and twice would be wrong.
                if (Mod("CombatAnimationsCoopCompat")) { Log.Line("ERROR: Combat Animations Coop Compat is still on. This patch replaces it. Delete its folder, on the server and on every PC."); return; }
                if (ModInformation.IsServer || Log.OnServer)
                {
                    if (Mod("ArtemCore")) Calendar.Patch();
                    else Log.Line("ArtemCore's code doesn't run on this server, so there is nothing to fix in it.");
                    return;
                }
                if (!Mod("ArtemsCinematicCombat")) { Log.Line("Artem's Cinematic Combat isn't on. Nothing to do."); return; }
                if (Mod("CombatAnimationOverhaul")) Log.Line("WARNING: HEMA Combat Animation Overhaul is on too. The two aren't made for each other; use one.");
                Artem.Patch();
                Numbers.Write();
            }
            catch (Exception e) { Log.Line("ERROR: the fixes are not complete: " + e.GetBaseException()); }
        }

        private static bool Mod(string assembly)
        {
            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies()) if (loaded.GetName().Name == assembly) return true;
            return false;
        }
    }

    /// <summary>Patches by name. What another version of a mod doesn't have is left out with one line in the log.</summary>
    internal sealed class Patcher
    {
        private readonly string _mod;
        private readonly Type _patches;
        private int _good, _missing;

        internal Patcher(string mod, Type patches) { _mod = mod; _patches = patches; }

        internal void Add(string type, string method, Type[] arguments, string prefix, string postfix, string loses)
        {
            try
            {
                Type target = AccessTools.TypeByName(type);
                MethodBase original = target == null ? null : arguments == null ? AccessTools.DeclaredMethod(target, method) : AccessTools.DeclaredMethod(target, method, arguments);
                if (original == null) throw new MissingMethodException(type, method);
                Entry.Harmony.Patch(original, Own(prefix), Own(postfix));
                _good++;
            }
            catch (Exception e)
            {
                _missing++;
                Log.Line(_mod + ": " + loses + " is NOT fixed, because this version of the mod differs: " + e.GetBaseException().Message);
            }
        }

        private HarmonyMethod Own(string name)
        {
            // First, so that no other mod's patch on the same method acts on an agent that isn't ours.
            return name == null ? null : new HarmonyMethod(AccessTools.DeclaredMethod(_patches, name)) { priority = Priority.First };
        }

        internal void Report() { Log.Line(_mod + ": " + _good + " fixes are in" + (_missing == 0 ? "." : ", " + _missing + " are not.")); }
    }
}
