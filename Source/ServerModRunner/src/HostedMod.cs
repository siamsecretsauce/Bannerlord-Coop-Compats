using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.MountAndBlade;

namespace CoopServerModRunner
{
    /// <summary>One mod whose own start-up class is run here, because the server skipped it.</summary>
    internal sealed class HostedMod
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private readonly string _id;
        private readonly MBSubModuleBase _entry;
        internal readonly Assembly Code;

        private HostedMod(string id, Assembly code, MBSubModuleBase entry) { _id = id; Code = code; _entry = entry; }

        internal static HostedMod Start(ModuleFolders modules, string id, string dll, string entryType, string settingsType, string harmonyId)
        {
            try
            {
                if (!modules.IsActive(id)) { Log.Line(id + ": not turned on, skipped."); return null; }
                string file = modules.FindDll(id, dll);
                if (file == null) { Log.Line(id + ": " + dll + " was not found in the server's Modules folder, skipped."); return null; }
                if (Harmony.HasAnyPatches(harmonyId)) { Log.Line(id + ": the server already runs it, left alone."); return null; }

                Assembly code = Assembly.LoadFrom(file);
                ModSettings.Load(id, code.GetType(settingsType, true));
                var entry = (MBSubModuleBase)Activator.CreateInstance(code.GetType(entryType, true));
                var mod = new HostedMod(id, code, entry);
                mod.Call("OnSubModuleLoad");

                int patched = Harmony.GetAllPatchedMethods().Count(m => Harmony.GetPatchInfo(m).Owners.Contains(harmonyId));
                Log.Line(id + " " + modules.Version(id) + ": " + (patched > 0 ? "running on the server, " + patched + " game methods changed." : "started, but it changed nothing. It may not fit this game version."));
                return mod;
            }
            catch (Exception e) { Log.Line(id + ": could not be started: " + e.GetBaseException().Message); return null; }
        }

        internal void Pass(string method, params object[] arguments)
        {
            try { Call(method, arguments); }
            catch (Exception e) { Log.Line(_id + ": " + method + " failed: " + e.GetBaseException().Message); }
        }

        private void Call(string method, params object[] arguments)
        {
            for (Type type = _entry.GetType(); type != null; type = type.BaseType)
            {
                MethodInfo found = type.GetMethod(method, Any | BindingFlags.DeclaredOnly);
                if (found == null) continue;
                found.Invoke(_entry, arguments);
                return;
            }
        }
    }
}
