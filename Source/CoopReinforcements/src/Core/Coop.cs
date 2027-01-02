using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Common;
using Common.Messaging;
using Common.Network;
using Common.Util;
using GameInterface;
using GameInterface.Services.GameDebug.Messages;
using GameInterface.Services.MapEvents;
using GameInterface.Services.ObjectManager;
using GameInterface.Services.Players;
using GameInterface.Services.Players.Data;
using LiteNetLib;
using Missions.Messages;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;

namespace CoopReinforcements
{
    /// <summary>The only place that touches Bannerlord Coop.</summary>
    internal static class Coop
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static Ears _ears;
        private static object _windows;
        private static MethodInfo _get, _add, _remove, _join;
        private static ConstructorInfo _open;

        /// <summary>Battles whose host has reported a winner.</summary>
        internal static readonly HashSet<string> Decided = new HashSet<string>();

        // Coop's broker holds its subscribers weakly, so this has to stay in a field.
        private sealed class Ears
        {
            internal void Won(MessagePayload<BattleResolvedStateRecorded> payload)
            {
                string id = payload.What.MapEventId;
                if (id != null) lock (Decided) Decided.Add(id);
            }
        }

        /// <summary>Null, or what this Coop version doesn't have. Then nothing may be done.</summary>
        internal static string Find()
        {
            Type patches = typeof(ContainerProvider).Assembly.GetType("GameInterface.Services.MapEvents.Patches.InteractionPatches");
            FieldInfo windows = patches == null ? null : patches.GetField("playerBattleWindows", Any);
            Type window = patches == null ? null : patches.GetNestedType("PlayerBattleWindows", Any);
            _windows = windows == null ? null : windows.GetValue(null);
            if (_windows == null || window == null) return "join window";
            _get = _windows.GetType().GetMethod("TryGetValue");
            _add = _windows.GetType().GetMethod("Add", new[] { typeof(MapEvent), window });
            _remove = _windows.GetType().GetMethod("Remove", new[] { typeof(MapEvent) });
            _open = window.GetConstructor(Any, null, new[] { typeof(int), typeof(int) }, null);
            _join = typeof(MapEventSide).GetMethod("AddNearbyPartyToPlayerMapEvent", Any, null, new[] { typeof(MobileParty) }, null);
            if (_get == null || _add == null || _remove == null || _open == null) return "join window";
            if (_join == null) return "way to join";
            if (_ears == null)
            {
                _ears = new Ears();
                MessageBroker.Instance.Subscribe<BattleResolvedStateRecorded>(_ears.Won);
            }
            return null;
        }

        internal static bool IsServer { get { return ModInformation.IsServer; } }

        /// <summary>As Coop's own reinforcements do it: changes made in there are passed on to the players.</summary>
        internal static void OnGameThread(Action action) { GameThread.RunSafe(() => { using (AllowedThread.Suspend()) action(); }, false, "CoopReinforcements"); }

        internal static bool IsPlayers(MobileParty party)
        {
            IPlayerManager players;
            return party != null && ContainerProvider.TryResolve<IPlayerManager>(out players) && players.Contains(party);
        }

        /// <summary>Coop's id of the battle if it is being fought on a player's PC and nobody has won yet, or else null.</summary>
        internal static string Running(MapEvent battle)
        {
            IObjectManager objects;
            IBattleHostRegistry hosts;
            BattleHostAssignment host;
            string id;
            if (!ContainerProvider.TryResolve<IObjectManager>(out objects) || !ContainerProvider.TryResolve<IBattleHostRegistry>(out hosts)) return null;
            if (!objects.TryGetId(battle, out id) || !hosts.TryGet(id, out host) || host == null || host.KeptAfterResult) return null;
            lock (Decided) return Decided.Contains(id) ? null : id;
        }

        /// <summary>
        /// Coop lets computer parties join for some hours on the map. That is 20 seconds at normal speed for 6 hours, or never when everyone is
        /// in a battle, because the time stands still then. This holds the window open while the action runs and puts it back as it was.
        /// </summary>
        internal static void WithOpenWindow(MapEvent battle, Action action)
        {
            object[] ask = { battle, null };
            bool had = (bool)_get.Invoke(_windows, ask);
            _remove.Invoke(_windows, new object[] { battle });
            _add.Invoke(_windows, new[] { battle, _open.Invoke(new object[] { 24, 24 }) });
            try { action(); }
            finally
            {
                _remove.Invoke(_windows, new object[] { battle });
                if (had) _add.Invoke(_windows, new[] { battle, ask[1] });
            }
        }

        /// <summary>The same call that Coop's reinforcements use, so that Coop also sends them home when the last player leaves.</summary>
        internal static void Join(MapEventSide side, MobileParty party) { _join.Invoke(side, new object[] { party }); }

        /// <summary>A line on the screens of the players who are in this battle.</summary>
        internal static void Tell(MapEvent battle, string text)
        {
            INetwork network;
            IPlayerManager players;
            IObjectManager objects;
            if (!ContainerProvider.TryResolve<INetwork>(out network) || !ContainerProvider.TryResolve<IPlayerManager>(out players) || !ContainerProvider.TryResolve<IObjectManager>(out objects)) return;
            foreach (Player player in players.Players)
            {
                MobileParty party;
                NetPeer peer;
                if (objects.TryGetObject<MobileParty>(player.MobilePartyId, out party) && party != null && party.MapEvent == battle && players.TryGetCurrentConnectedPeer(player.ControllerId, out peer))
                    network.Send(peer, new SendInformationMessage(text));
            }
        }
    }
}
