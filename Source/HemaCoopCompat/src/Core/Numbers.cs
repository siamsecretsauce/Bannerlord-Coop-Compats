using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Xml;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace HemaCoopCompat
{
    /// <summary>
    /// Coop sends animations as numbers. The engine numbers them in load order, so PCs with another order would show the wrong ones. This writes
    /// one number for all of the mod's animations to the log, to compare between players.
    /// </summary>
    internal static class Numbers
    {
        private const string Mod = "CombatAnimationOverhaul";
        private static bool _written;

        internal static void Write()
        {
            if (_written || Mission.Current == null) return;
            _written = true;
            try
            {
                int count = 0;
                uint check = 2166136261;
                foreach (string name in Read(ModuleFolder(Mod), false))
                {
                    count++;
                    unchecked { check = (check ^ (uint)ActionIndexCache.Create(name).Index) * 16777619; }
                }
                Log.Line("Check number of " + count + " animations: " + check.ToString("X8") + ". It has to be the same on every player's PC; if not, the mods are in a different order.");
            }
            catch (Exception e) { Log.Once("numbers", "The check number for the load order can't be written: " + e.GetBaseException().Message); }
        }

        internal static string ModuleFolder(string assembly)
        {
            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
                if (loaded.GetName().Name == assembly && !loaded.IsDynamic) return Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(loaded.Location)));
            return null;
        }

        /// <summary>The names in the mod's action lists. Those with a type are sent by Coop anyway.</summary>
        internal static List<string> Read(string module, bool withoutType)
        {
            var names = new List<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(module, "ModuleData"), "*action_types.xml"))
            {
                var xml = new XmlDocument();
                xml.XmlResolver = null;
                xml.Load(file);
                foreach (XmlElement action in xml.GetElementsByTagName("action"))
                    if (action.HasAttribute("name") && !(withoutType && action.HasAttribute("type"))) names.Add(action.GetAttribute("name"));
            }
            return names;
        }
    }
}
