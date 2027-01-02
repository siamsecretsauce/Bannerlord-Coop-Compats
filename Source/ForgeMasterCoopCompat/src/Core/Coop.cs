using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Common;
using Common.Network;
using Common.Network.Coalescing;
using Common.Serialization;
using Common.Util;
using ForgeMasterCoopCompat.Net;
using GameInterface;
using GameInterface.Services.ObjectManager;
using GameInterface.Services.Players;
using GameInterface.Services.Smithing.Messages;
using LiteNetLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Roster;

namespace ForgeMasterCoopCompat
{
    /// <summary>The only place, with Messages.cs and the subscriptions in Server and Client, that touches Coop.</summary>
    internal static class Coop
    {
        internal static bool IsServer { get { return ModInformation.IsServer; } }

        /// <summary>The running session's network, or null in single player and in the main menu.</summary>
        internal static INetwork Network()
        {
            INetwork network;
            return ContainerProvider.TryResolve<INetwork>(out network) ? network : null;
        }

        /// <summary>Coop finds message types by itself. This only makes sure of it, and reports a clash of numbers right away.</summary>
        internal static void RegisterMessages()
        {
            ISerializableTypeMapper mapper;
            if (ContainerProvider.TryResolve<ISerializableTypeMapper>(out mapper)) mapper.AddTypes(new[] { typeof(FmcRequest), typeof(FmcReply), typeof(FmcSettings) });
        }

        /// <summary>Changes made in there are always passed on to the players by Coop.</summary>
        internal static void OnGameThread(Action action, string what)
        {
            GameThread.RunSafe(() => { using (AllowedThread.Suspend()) action(); }, false, "ForgeMasterCoopCompat " + what);
        }

        /// <summary>The living hero the sending connection currently controls. Nothing in a message can influence this.</summary>
        internal static Hero HeroOf(NetPeer peer)
        {
            IPlayerManager players;
            Hero hero;
            return ContainerProvider.TryResolve<IPlayerManager>(out players) && players.TryGetSenderHero(peer, out hero) ? hero : null;
        }

        internal static bool IsPlayer(Hero hero)
        {
            IPlayerManager players;
            return ContainerProvider.TryResolve<IPlayerManager>(out players) && players.Contains(hero);
        }

        internal static string IdOf(Hero hero)
        {
            IObjectManager objects;
            string id;
            return hero != null && ContainerProvider.TryResolve<IObjectManager>(out objects) && objects.TryGetId(hero, out id) ? id : null;
        }

        internal static Hero Find(string id)
        {
            IObjectManager objects;
            Hero hero;
            return !string.IsNullOrEmpty(id) && ContainerProvider.TryResolve<IObjectManager>(out objects) && objects.TryGetObject<Hero>(id, out hero) ? hero : null;
        }

        /// <summary>Coop's own message for it. Every PC shows the smith's stamina.</summary>
        internal static void TellStamina(Hero smith, int stamina)
        {
            INetwork network = Network();
            string id = IdOf(smith);
            if (network != null && id != null) network.SendAll(new NetworkSetHeroCraftingStamina(id, stamina));
        }

        /// <summary>Coop collects changes of a baggage for a moment. This sends them now, so they arrive before the answer does.</summary>
        internal static void SendNow(ItemRoster roster)
        {
            IObjectManager objects;
            ISendCoalescer waiting;
            uint handle;
            INetwork network = Network();
            if (network != null && ContainerProvider.TryResolve<IObjectManager>(out objects) && ContainerProvider.TryResolve<ISendCoalescer>(out waiting) && objects.TryGetHandle(roster, out handle))
                waiting.FlushInstance(handle, network);
        }

        /// <summary>Compares connections by identity: two connections from the same address count as equal otherwise.</summary>
        internal sealed class SamePeer : IEqualityComparer<NetPeer>
        {
            public bool Equals(NetPeer a, NetPeer b) { return ReferenceEquals(a, b); }
            public int GetHashCode(NetPeer peer) { return RuntimeHelpers.GetHashCode(peer); }
        }
    }
}
