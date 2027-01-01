// Added in the community edition (v1.18.0).
using System;
using System.IO;
using System.Text;

namespace BellumCivileCoopCompat
{
    /// <summary>The module's log lines, also in BellumCoopCompat.log in its own folder (new at every start) and, on a server, its console.</summary>
    internal static class LogFile
    {
        private const long Most = 5 * 1024 * 1024;
        private static readonly object Gate = new object();
        private static string _file;
        private static bool _tried;
        private static long _written;

        public static void Write(string text)
        {
            var line = DateTime.Now.ToString("HH:mm:ss ") + text + Environment.NewLine;
            if (Installed.OnDedicatedServer)
                try { Console.Write("[BellumCoopCompat] " + line); } catch { }
            lock (Gate)
            {
                try
                {
                    if (!_tried)
                    {
                        _tried = true;
                        var file = Path.Combine(Installed.OwnFolder, "BellumCoopCompat.log");
                        File.WriteAllText(file, "");
                        _file = file;
                    }
                    if (_file == null || _written > Most) return;
                    File.AppendAllText(_file, line, Encoding.UTF8);
                    _written += line.Length;
                }
                catch { _file = null; }
            }
        }
    }
}
