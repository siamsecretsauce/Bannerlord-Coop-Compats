// Added in the community edition (v1.18.0).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using HarmonyLib;

namespace BellumCivileCoopCompat
{
    /// <summary>
    /// Bellum's options on a dedicated server. Mod Configuration Menu doesn't run there, so Bellum would see only its defaults.
    /// The file it saves is read instead: first from this module's Settings folder, then from where MCM saves it on this PC.
    /// The options go to Bellum itself and MCM is left alone, so another module that does the same for other mods isn't disturbed.
    /// </summary>
    public static class ServerSettings
    {
        private const string Options = "BellumCivile.BellumCivileOptions", Type_ = "BellumCivile.BellumCivileSettings", Titles = "BellumCivile.FeudalTitleConfig";

        private static object _settings;

        public static void Load(Harmony harmony, Assembly bellum)
        {
            try
            {
                var type = bellum.GetType(Type_, true);
                var kept = AccessTools.Field(bellum.GetType(Options, true), "_settings");
                if (kept == null) throw new MissingFieldException(Options, "_settings");
                var live = FromMcm(type);
                var settings = live ?? Activator.CreateInstance(type);
                var name = (string)type.GetProperty("Id").GetValue(settings, null) + ".json";
                if (live != null)
                {
                    // The host's own file for this server wins over what Mod Configuration Menu has loaded here.
                    var own = Chosen(name).FirstOrDefault(File.Exists);
                    SubModule.Log(own != null ? "Settings: " + Fill(live, File.ReadAllText(own)) + " of Bellum's settings read from " + own + " (Mod Configuration Menu runs on this server too)."
                        : "Settings: Mod Configuration Menu runs on this server, so its settings are used.");
                    return;
                }

                var folder = (string)type.GetProperty("FolderName").GetValue(settings, null);
                var file = Chosen(name).Concat(new[]
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Mount and Blade II Bannerlord", "Configs", "ModSettings", "Global", folder, name),
                }).FirstOrDefault(File.Exists);
                if (file == null) SubModule.Log("Settings: no " + name + " found, so Bellum's default settings are used on this server.");
                else SubModule.Log("Settings: " + Fill(settings, File.ReadAllText(file)) + " of Bellum's settings read from " + file + ".");

                _settings = settings;
                kept.SetValue(null, settings);
                // The one place that asks MCM itself: which words are used for titles.
                foreach (var method in AccessTools.GetDeclaredMethods(bellum.GetType(Titles, true)).Where(Asks))
                    harmony.Patch(method, transpiler: new HarmonyMethod(typeof(ServerSettings), nameof(Transpiler)));
            }
            catch (Exception ex) { SubModule.Log("Settings: Bellum's settings can't be read, so it uses its defaults: " + ex.GetBaseException().Message); }
        }

        /// <summary>The files the host chose for this server: the shared folder of Coop Settings Sync, then this module's own.</summary>
        private static IEnumerable<string> Chosen(string name)
        {
            var found = new List<string>();
            try
            {
                var shared = Path.Combine(Path.GetDirectoryName(Installed.OwnFolder) ?? "", "CoopSettingsSync", "Settings");
                if (Directory.Exists(shared)) found.AddRange(Directory.GetFiles(shared, name, SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).Reverse());
            }
            catch (Exception ex) { SubModule.Log("Settings: the folder of Coop Settings Sync can't be read: " + ex.Message); }
            found.Add(Path.Combine(Installed.OwnFolder, "Settings", name));
            return found;
        }

        private static object FromMcm(Type type)
        {
            try { return type.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)?.GetValue(null, null); }
            catch { return null; }
        }

        private static bool Asked(CodeInstruction code) => code.operand is MethodInfo m && m.Name == "get_Instance" && m.ReturnType.FullName == Type_;

        private static bool Asks(MethodInfo method)
        {
            try { return !method.ContainsGenericParameters && method.GetMethodBody() != null && PatchProcessor.GetOriginalInstructions(method).Any(Asked); }
            catch { return false; }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var code in instructions)
            {
                if (!Asked(code)) { yield return code; continue; }
                var type = ((MethodInfo)code.operand).ReturnType;
                code.opcode = OpCodes.Call;
                code.operand = AccessTools.Method(typeof(ServerSettings), nameof(Current));
                yield return code;
                yield return new CodeInstruction(OpCodes.Castclass, type);
            }
        }

        public static object Current() => _settings;

        /// <summary>Takes over the numbers and switches of MCM's file, and the chosen line of each list. Returns how many.</summary>
        internal static int Fill(object settings, string json)
        {
            var count = 0;
            foreach (Match match in Regex.Matches(json, "\"([^\"\\\\]+)\"\\s*:\\s*(true|false|-?[0-9][0-9.eE+-]*|\\{\\s*\"SelectedIndex\"\\s*:\\s*[0-9]+\\s*\\})"))
            {
                var property = settings.GetType().GetProperty(match.Groups[1].Value, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (property == null || !property.CanRead) continue;
                var text = Regex.Replace(match.Groups[2].Value, "^\\{.*:\\s*([0-9]+)\\s*\\}$", "$1", RegexOptions.Singleline);
                var type = property.PropertyType;
                if (type == typeof(bool))
                {
                    if (!property.CanWrite || text != "true" && text != "false") continue;
                    property.SetValue(settings, text == "true", null);
                }
                else if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) continue;
                else if (type == typeof(float) && property.CanWrite) property.SetValue(settings, number, null);
                else if (type == typeof(int) && property.CanWrite) property.SetValue(settings, (int)Math.Round(number), null);
                else
                {
                    // MCM's list of choices: the number of the chosen line.
                    var index = type.GetProperty("SelectedIndex");
                    var list = index == null ? null : property.GetValue(settings, null);
                    if (list == null || !(list is System.Collections.ICollection lines) || number < 0 || number >= lines.Count) continue;
                    index.SetValue(list, (int)number, null);
                }
                count++;
            }
            return count;
        }
    }
}
