using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace UsefulCompanionsCoopCompat
{
    /// <summary>Writes to the console (the server's log) and to UsefulCompanionsCoopCompat.log in this module's folder.</summary>
    internal static class Log
    {
        private static readonly object Gate = new object();
        private static readonly HashSet<string> Said = new HashSet<string>();
        private static string _file;
        private static bool _started;

        internal static void Once(string key, string text)
        {
            lock (Gate) if (!Said.Add(key)) return;
            Line(text);
        }

        internal static void Line(string text)
        {
            try { Console.WriteLine("[UsefulCompanionsCoopCompat] " + text); } catch { }
            lock (Gate)
            {
                try
                {
                    if (!_started)
                    {
                        _started = true;
                        string file = Path.Combine(ModuleFolder(), "UsefulCompanionsCoopCompat.log");
                        try { File.WriteAllText(file, ""); }
                        catch (Exception)
                        {
                            // The module's folder can't be written to.
                            file = Path.Combine(Path.GetTempPath(), "UsefulCompanionsCoopCompat.log");
                            File.WriteAllText(file, "");
                        }
                        _file = file;
                    }
                    if (_file != null) File.AppendAllText(_file, DateTime.Now.ToString("HH:mm:ss ") + text + Environment.NewLine);
                }
                catch { _file = null; }
            }
        }

        /// <summary>The folder of this DLL: bin/Win64_Shipping_Client or bin/Win64_Shipping_Server.</summary>
        internal static string BinFolder() { return Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location); }

        internal static string ModuleFolder() { return Path.GetDirectoryName(Path.GetDirectoryName(BinFolder())); }
    }
}
