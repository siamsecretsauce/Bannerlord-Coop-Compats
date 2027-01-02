using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace RaiseYourBannerCoopCompat
{
    /// <summary>Writes to the console and to RaiseYourBannerCoopCompat.log in this module's folder. Never throws.</summary>
    internal static class Log
    {
        private const string Name = "RaiseYourBannerCoopCompat";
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
            try { Console.WriteLine("[" + Name + "] " + text); } catch { }
            lock (Gate)
            {
                try
                {
                    if (!_started)
                    {
                        _started = true;
                        string file = Path.Combine(ModuleFolder(), Name + ".log");
                        try { File.WriteAllText(file, ""); }
                        catch (Exception)
                        {
                            // The module's folder can't be written to.
                            file = Path.Combine(Path.GetTempPath(), Name + ".log");
                            File.WriteAllText(file, "");
                        }
                        _file = file;
                    }
                    if (_file != null) File.AppendAllText(_file, DateTime.Now.ToString("HH:mm:ss.fff ") + text + Environment.NewLine);
                }
                catch { _file = null; }
            }
        }

        internal static string BinFolder() { return Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location); }

        private static string ModuleFolder() { return Path.GetDirectoryName(Path.GetDirectoryName(BinFolder())); }
    }
}
