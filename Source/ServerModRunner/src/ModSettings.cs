using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace CoopServerModRunner
{
    /// <summary>
    /// Mod Configuration Menu does not run on a server, so a mod there would only see its defaults. The saved file is read instead:
    /// first from the shared folder of Coop Settings Sync, then from this module's Settings folder, then from where MCM saves it on this PC.
    /// </summary>
    internal static class ModSettings
    {
        private static string _own, _mcm;
        private static MethodInfo _add;

        internal static void Prepare(string ownFolder, string bin)
        {
            _own = Path.Combine(ownFolder, "Settings");
            _mcm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Mount and Blade II Bannerlord", "Configs", "ModSettings", "Global");
            try
            {
                // In its own file, because it names MCM's types and this one has to load without them.
                Type provider = Assembly.LoadFrom(Path.Combine(bin, "CoopServerModRunner.Settings.dll")).GetType("CoopServerModRunner.ServerSettingsProvider", true);
                if ((bool)provider.GetMethod("Install").Invoke(null, null)) _add = provider.GetMethod("Add");
                else Log.Line("MCM already provides settings on this server, they are used as they are.");
            }
            catch (Exception e) { Log.Line("settings can't be read, so mods use their defaults: " + e.GetBaseException().Message); }
        }

        internal static void Load(string moduleId, Type type)
        {
            if (_add == null) return;
            object settings = Activator.CreateInstance(type);
            string id = (string)type.GetProperty("Id").GetValue(settings, null);
            string folder = (string)type.GetProperty("FolderName").GetValue(settings, null);
            string file = Shared(id + ".json") ?? Path.Combine(_own, id + ".json");
            if (!File.Exists(file)) file = Path.Combine(_mcm, folder, id + ".json");
            if (File.Exists(file)) Log.Line(moduleId + ": " + Fill(settings, File.ReadAllText(file)) + " settings read from " + file);
            else Log.Line(moduleId + ": no " + id + ".json found, so its default settings are used.");
            _add.Invoke(null, new[] { settings });
        }

        private static string Shared(string name)
        {
            try
            {
                string folder = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(_own)), "CoopSettingsSync", "Settings");
                if (!Directory.Exists(folder)) return null;
                string[] found = Directory.GetFiles(folder, name, SearchOption.AllDirectories);
                Array.Sort(found, StringComparer.Ordinal);
                return found.Length == 0 ? null : found[found.Length - 1];
            }
            catch (Exception e) { Log.Line("the folder of Coop Settings Sync can't be read: " + e.Message); return null; }
        }

        private static int Fill(object settings, string json)
        {
            int count = 0;
            foreach (Match match in Regex.Matches(json, "\"([^\"\\\\]+)\"\\s*:\\s*(true|false|-?[0-9][0-9.eE+-]*)"))
            {
                PropertyInfo property = settings.GetType().GetProperty(match.Groups[1].Value, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (property == null || !property.CanWrite) continue;
                string text = match.Groups[2].Value;
                object value;
                float number;
                if (property.PropertyType == typeof(bool)) { if (text != "true" && text != "false") continue; value = text == "true"; }
                else if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) continue;
                else if (property.PropertyType == typeof(float)) value = number;
                else if (property.PropertyType == typeof(int)) value = (int)Math.Round(number);
                else continue;
                property.SetValue(settings, value, null);
                count++;
            }
            return count;
        }
    }
}
