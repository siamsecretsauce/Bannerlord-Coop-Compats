using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;

namespace BellumCivileCoopCompat
{
    /// <summary>
    /// Server: writes every different error between the main menu and the opened world to BellumLoadErrors.log. The game drops
    /// the reason when a save can't be read, and the server only says that no world was loaded. Many lines in there are harmless;
    /// the last ones count. Changes nothing, and is off once the world runs.
    /// </summary>
    internal static class LoadWatch
    {
        private static readonly object Gate = new object();
        private static readonly HashSet<string> Seen = new HashSet<string>();
        private static string _file;
        [ThreadStatic] private static bool _busy;

        public static void Start()
        {
            if (!Installed.OnDedicatedServer || _file != null) return;
            try
            {
                _file = Path.Combine(Installed.OwnFolder, "BellumLoadErrors.log");
                File.WriteAllText(_file, "Errors while the server opens a world. Many are harmless, the last ones count.\r\n");
                AppDomain.CurrentDomain.FirstChanceException += Note;
                AppDomain.CurrentDomain.ProcessExit += Exit;
                SubModule.Log("Server: errors while a world loads are written to " + _file + ".");
            }
            catch (Exception ex) { SubModule.Log("Server: load errors can't be recorded: " + ex.Message); }
        }

        public static void Tick()
        {
            if (_file == null || Seen.Contains("") || Campaign.Current == null || !(Game.Current?.GameStateManager?.ActiveState is TaleWorlds.CampaignSystem.GameState.MapState)) return;
            Stop("The world is open.");
        }

        private static void Exit(object sender, EventArgs e) => Stop("The server stopped.");

        private static void Stop(string why)
        {
            AppDomain.CurrentDomain.FirstChanceException -= Note;
            lock (Gate) if (!Seen.Add("")) return;
            Write(why);
        }

        private static void Note(object sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                var error = e.Exception;
                var key = error.GetType().FullName + "|" + error.Message;
                lock (Gate) if (Seen.Count >= 1000 || !Seen.Add(key)) return;
                Write(error.GetType().FullName + ": " + error.Message + (error.InnerException == null ? "" : " <- " + error.GetBaseException()) + "\r\n" + new StackTrace(1, false));
            }
            catch { }
            finally { _busy = false; }
        }

        private static void Write(string text)
        {
            try { lock (Gate) File.AppendAllText(_file, DateTime.Now.ToString("HH:mm:ss.fff ") + text + "\r\n"); }
            catch { }
        }
    }
}
