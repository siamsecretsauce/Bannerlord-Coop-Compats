using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using TaleWorlds.ModuleManager;

namespace CoopServerModRunner
{
    /// <summary>The server's Modules folder. Mods are found by the id in SubModule.xml, because folder names differ.</summary>
    internal sealed class ModuleFolders
    {
        private static readonly string[] Bins = { "Win64_Shipping_Server", "Win64_Shipping_Client" };
        private readonly Dictionary<string, string> _folders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _versions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        internal ModuleFolders(string root)
        {
            foreach (string folder in Directory.GetDirectories(root))
            {
                try
                {
                    string file = Path.Combine(folder, "SubModule.xml");
                    if (!File.Exists(file)) continue;
                    string xml = Regex.Replace(File.ReadAllText(file), "<!--.*?-->", "", RegexOptions.Singleline);
                    Match id = Regex.Match(xml, "<Id\\s+value\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
                    if (!id.Success || _folders.ContainsKey(id.Groups[1].Value)) continue;
                    _folders[id.Groups[1].Value] = folder;
                    _versions[id.Groups[1].Value] = Regex.Match(xml, "<Version\\s+value\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase).Groups[1].Value;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        internal string Version(string id) { string version; return _versions.TryGetValue(id, out version) ? version : ""; }

        internal string FindDll(string id, string dll)
        {
            string folder;
            if (!_folders.TryGetValue(id, out folder)) return null;
            return Bins.Select(bin => Path.Combine(folder, "bin", bin, dll)).FirstOrDefault(File.Exists);
        }

        internal bool IsActive(string id)
        {
            try { return ActiveIds().Contains(id, StringComparer.OrdinalIgnoreCase); }
            catch (Exception e)
            {
                Log.Once("active", "the list of active mods could not be read (" + e.GetBaseException().Message + "), so installed mods count as turned on.");
                return _folders.ContainsKey(id);
            }
        }

        private static List<string> ActiveIds()
        {
            List<string> ids = ModuleHelper.GetActiveModules().Where(m => m != null).Select(m => m.Id).ToList();
            if (ids.Count == 0) throw new InvalidOperationException("it is empty");
            return ids;
        }

        /// <summary>Mods name libraries such as MCM that the server lists but does not load. They are only looked up when something asks.</summary>
        internal void ResolveMissingLibraries(params string[] moduleIds)
        {
            AppDomain.CurrentDomain.AssemblyResolve += (sender, request) =>
            {
                try
                {
                    string name = new AssemblyName(request.Name).Name;
                    foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
                        if (loaded.GetName().Name == name) return loaded;
                    string file = moduleIds.Select(id => FindDll(id, name + ".dll")).FirstOrDefault(found => found != null);
                    return file == null ? null : Assembly.LoadFrom(file);
                }
                catch (Exception) { return null; }
            };
        }
    }
}
