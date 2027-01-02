using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Common;
using Common.Messaging;
using Common.Network;
using Coop.Core.Server.Connections.Messages;
using CoopSettingsSync.Net;
using GameInterface;
using LiteNetLib;

namespace CoopSettingsSync
{
    /// <summary>Hands out the settings files. They are read again when one was saved, and then everyone gets the new ones.</summary>
    internal sealed class Server
    {
        internal const int Protocol = 1;

        // Coop's broker only keeps weak references, so this has to be held here.
        private static Server _running;
        private static string _files;
        private static double _nextLook;

        /// <summary>Never changed after it is set, because the network's own thread sends it.</summary>
        private static volatile CssSettings _now = new CssSettings { Protocol = Protocol, Stamp = "", Groups = new List<CssGroup>() };

        internal static string Folder = Path.Combine(Log.ModuleFolder(), "Settings");

        internal static void Start()
        {
            if (_running != null) return;
            var server = new Server();
            MessageBroker.Instance.Subscribe<CssAsk>(server.Asked);
            _running = server;
            Look();
            try { server.WatchJoins(); }
            catch (Exception e) { Log.Line("players get the settings a moment later than usual, because this Coop version is different: " + e.GetBaseException().Message); }
        }

        // The very first message of a joining player. Answering it right away brings the settings in before the world is loaded.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void WatchJoins() { MessageBroker.Instance.Subscribe<NetworkModuleVersionsValidate>(Joining); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Joining(MessagePayload<NetworkModuleVersionsValidate> payload) { Send(payload.Who as NetPeer); }

        private void Asked(MessagePayload<CssAsk> payload)
        {
            CssAsk ask = payload.What;
            if (ask != null && ModInformation.IsServer && (ask.Protocol != Protocol || ask.Stamp != _now.Stamp)) Send(payload.Who as NetPeer);
        }

        // SendImmediate also reaches a player who is still joining.
        private static void Send(NetPeer peer)
        {
            INetwork network;
            if (peer == null || !ModInformation.IsServer || !ContainerProvider.TryResolve<INetwork>(out network)) return;
            try { network.SendImmediate(peer, _now); }
            catch (Exception e) { Log.Once("send", "the settings could not be sent: " + e.GetBaseException().Message); }
        }

        internal static void Tick()
        {
            double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            if (now < _nextLook) return;
            _nextLook = now + 5;
            if (!Look()) return;
            INetwork network;
            if (ContainerProvider.TryResolve<INetwork>(out network)) network.SendAll(_now);
        }

        /// <summary>True when the files have changed.</summary>
        internal static bool Look()
        {
            string files;
            try { files = SettingsFiles.Stamp(Folder); }
            catch (Exception e) { Log.Once("folder", "the Settings folder can't be read: " + e.Message); return false; }
            if (files == _files) return false;
            bool first = _files == null;
            _files = files;
            List<CssGroup> groups = SettingsFiles.Read(Folder, Log.Line);
            // That module brings its own rules, and two hands on the same settings would fight.
            if (groups.RemoveAll(g => g.Kind == "mcm" && g.Id == "XorberaxLegacy" && AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "XorberaxCoopCompat")) > 0)
                Log.Line("XorberaxLegacy.json is left to Xorberax Coop Compat. Put the file into that module's Settings folder instead.");
            _now = new CssSettings { Protocol = Protocol, Stamp = Guid.NewGuid().ToString("N"), Groups = groups };
            if (groups.Count == 0) Log.Line("no settings files in " + Folder + ", so every player keeps their own settings.");
            else Log.Line((first ? "players get " : "changed, players now get ") + groups.Sum(g => g.Keys.Count) + " settings of " + groups.Count + " mods from this server.");
            return true;
        }
    }
}
