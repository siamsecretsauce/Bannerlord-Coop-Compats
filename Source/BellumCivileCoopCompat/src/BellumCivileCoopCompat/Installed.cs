// Added in the community edition (v1.18.0).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using TaleWorlds.ModuleManager;

namespace BellumCivileCoopCompat
{
    /// <summary>Which modules are here, and whether this one may run: the right Bellum, and no second copy of this patch.</summary>
    internal static class Installed
    {
        public const string Bellum = "BellumCivile", Original = "BellumCivile.CoopCompat", Made = "1.5.10";

        private static Dictionary<string, (string Folder, string Version)> _folders;

        /// <summary>What a player has to know, shown at the main menu and again on the campaign map.</summary>
        public static readonly List<string> Warnings = new List<string>();

        /// <summary>False: another copy of this patch is turned on, and this one stays out of its way.</summary>
        public static bool MayRun { get; private set; } = true;

        public static bool OnDedicatedServer =>
            string.Equals(Path.GetFileName(OwnBin), "Win64_Shipping_Server", StringComparison.OrdinalIgnoreCase);

        public static string OwnBin => Path.GetDirectoryName(typeof(Installed).Assembly.Location) ?? "";

        /// <summary>This module's folder: &lt;module&gt;/bin/&lt;platform&gt;/this.dll.</summary>
        public static string OwnFolder => Path.GetDirectoryName(Path.GetDirectoryName(OwnBin) ?? "") ?? "";

        public static void Check()
        {
            if (IsActive(Original, assumeWhenUnknown: false) || Loaded(Original))
            {
                MayRun = false;
                Warn("Bellum Civile Coop Compat is turned on twice: the original by PlueRyvius and this community edition. This one does nothing. Turn one of them off, on the server and on every PC.");
                return;
            }
            var version = Version(Bellum);
            if (version != null && !IsMade(version))
                Warn("This Bellum Civile Coop Compat is made for Bellum Civile " + Made + ", but " + version + " is installed. Co-op with Bellum is not safe like this. Install " + Made + " on the server and on every PC, or a matching version of this patch.");
        }

        public static bool IsMade(string version) => version != null && Regex.IsMatch(version, "^[a-z]?1\\.5\\.10(\\.0)?$", RegexOptions.IgnoreCase);

        private static void Warn(string text)
        {
            Warnings.Add(text);
            SubModule.Log("WARNING: " + text);
        }

        public static bool Loaded(string assembly) => AppDomain.CurrentDomain.GetAssemblies().Any(a =>
        {
            try { return a.GetName().Name == assembly; }
            catch { return false; }
        });

        /// <summary>The version a module's SubModule.xml gives ("v1.5.10"), or null when it isn't installed.</summary>
        public static string Version(string id) => Folders.TryGetValue(id, out var module) ? module.Version : null;

        /// <summary>A module's DLL: its server build if it has one, else the game's.</summary>
        public static string FindDll(string id, string dll) => !Folders.TryGetValue(id, out var module) ? null
            : new[] { "Win64_Shipping_Server", "Win64_Shipping_Client" }.Select(bin => Path.Combine(module.Folder, "bin", bin, dll)).FirstOrDefault(File.Exists);

        public static bool IsActive(string id, bool assumeWhenUnknown)
        {
            try
            {
                var ids = ActiveIds();
                if (ids.Count > 0) return ids.Contains(id, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex) { SubModule.Log("The list of active modules could not be read: " + ex.GetBaseException().Message); }
            return assumeWhenUnknown && Folders.ContainsKey(id);
        }

        private static List<string> ActiveIds() => ModuleHelper.GetActiveModules().Where(m => m != null).Select(m => m.Id).ToList();

        // By the id in SubModule.xml, because folder names differ (the Steam Workshop's are numbers). The game's own list knows
        // modules in other places; the folder this module is in is read besides.
        private static Dictionary<string, (string Folder, string Version)> Folders
        {
            get
            {
                if (_folders != null) return _folders;
                var found = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
                var places = new List<string>();
                try { places.AddRange(ActiveFolders()); }
                catch { }
                try { places.AddRange(Directory.GetDirectories(Path.GetDirectoryName(OwnFolder))); }
                catch { }
                foreach (var folder in places)
                {
                    try
                    {
                        var file = Path.Combine(folder, "SubModule.xml");
                        if (!File.Exists(file)) continue;
                        var xml = Regex.Replace(File.ReadAllText(file), "<!--.*?-->", "", RegexOptions.Singleline);
                        var id = Regex.Match(xml, "<Id\\s+value\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase).Groups[1].Value;
                        if (id.Length > 0 && !found.ContainsKey(id))
                            found[id] = (folder, Regex.Match(xml, "<Version\\s+value\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase).Groups[1].Value);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                return _folders = found;
            }
        }

        private static IEnumerable<string> ActiveFolders() => ModuleHelper.GetActiveModules().Where(m => m != null && !string.IsNullOrEmpty(m.FolderPath)).Select(m => m.FolderPath).ToList();
    }
}
