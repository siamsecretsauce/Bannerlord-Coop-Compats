using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace CoopReinforcements
{
    /// <summary>
    /// Writes to the console and to CoopReinforcements.log in this module's folder. The file is kept when the server restarts, which many
    /// servers do several times a day. When it gets big it becomes CoopReinforcements.old.log.
    /// </summary>
    internal static class Log
    {
        private static readonly object Gate = new object();
        private static readonly HashSet<string> Said = new HashSet<string>();
        internal const long Biggest = 1000000;
        private static string _file;
        private static bool _started;

        internal static void Once(string key, string text)
        {
            lock (Gate) if (!Said.Add(key)) return;
            Line(text);
        }

        internal static void Line(string text)
        {
            try { Console.WriteLine("[CoopReinforcements] " + text); } catch { }
            lock (Gate)
            {
                try
                {
                    if (!_started)
                    {
                        _started = true;
                        string file = Path.Combine(ModuleFolder(), "CoopReinforcements.log");
                        try { Open(file); }
                        catch (Exception)
                        {
                            // The module's folder can't be written to.
                            file = Path.Combine(Path.GetTempPath(), "CoopReinforcements.log");
                            Open(file);
                        }
                        _file = file;
                    }
                    if (_file != null) File.AppendAllText(_file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + text + Environment.NewLine);
                }
                catch { _file = null; }
            }
        }

        private static void Open(string file)
        {
            var old = new FileInfo(file);
            if (old.Exists && old.Length > Biggest)
            {
                File.Copy(file, Path.ChangeExtension(file, ".old.log"), true);
                File.WriteAllText(file, "");
            }
            File.AppendAllText(file, Environment.NewLine + "---- server start" + Environment.NewLine);
        }

        /// <summary>The folder of this DLL: bin/Win64_Shipping_Client or bin/Win64_Shipping_Server.</summary>
        internal static string BinFolder() { return Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location); }

        internal static string ModuleFolder() { return Path.GetDirectoryName(Path.GetDirectoryName(BinFolder())); }
    }
}
