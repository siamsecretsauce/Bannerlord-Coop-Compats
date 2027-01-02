using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace CoopBannerColourFix
{
    /// <summary>Writes to the console (the server's log) and to CoopBannerColourFix.log in this module's folder.</summary>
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

        /// <summary>&lt;module&gt;/bin/&lt;platform&gt;/this.dll</summary>
        internal static string ModuleFolder()
        {
            string bin = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            return Path.GetDirectoryName(Path.GetDirectoryName(bin));
        }

        internal static void Line(string text)
        {
            try { Console.WriteLine("[CoopBannerColourFix] " + text); } catch { }
            lock (Gate)
            {
                try
                {
                    if (!_started)
                    {
                        _started = true;
                        string file = Path.Combine(ModuleFolder(), "CoopBannerColourFix.log");
                        File.WriteAllText(file, "");
                        _file = file;
                    }
                    if (_file != null) File.AppendAllText(_file, DateTime.Now.ToString("HH:mm:ss ") + text + Environment.NewLine);
                }
                catch { _file = null; }
            }
        }
    }
}
