using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Common;
using Common.Network;
using Common.Serialization;
using Common.Util;
using GameInterface;
using GameInterface.Services.Clans;
using GameInterface.Services.Clans.Extensions;
using GameInterface.Services.ObjectManager;
using GameInterface.Services.Players;
using GameInterface.Services.Players.Data;
using LiteNetLib;
using TaleWorlds.CampaignSystem;
using UsefulCompanionsCoopCompat.Net;

namespace UsefulCompanionsCoopCompat
{
    /// <summary>A joined player. Peer is null while they are offline.</summary>
    internal sealed class Joined
    {
        internal Hero Hero;
        internal NetPeer Peer;
    }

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
            if (ContainerProvider.TryResolve<ISerializableTypeMapper>(out mapper)) mapper.AddTypes(new[] { typeof(UccRequest), typeof(UccReply) });
        }

        internal static void OnGameThread(Action action, string what) { GameThread.RunSafe(action, false, "UsefulCompanionsCoopCompat " + what); }

        /// <summary>After what the game thread is doing now. Changes made there are always passed on to the players by Coop.</summary>
        internal static void Later(Action action, string what)
        {
            GameThread.EnqueueSafe(() => { using (AllowedThread.Suspend()) action(); }, "UsefulCompanionsCoopCompat " + what);
        }

        /// <summary>The living hero the sending connection currently controls. Nothing in a message can influence this.</summary>
        internal static Hero HeroOf(NetPeer peer)
        {
            IPlayerManager players;
            Hero hero;
            return ContainerProvider.TryResolve<IPlayerManager>(out players) && players.TryGetSenderHero(peer, out hero) ? hero : null;
        }

        internal static bool IsPlayer(Hero hero) { return hero != null && Players().Any(p => p.Hero == hero); }

        internal static bool IsPlayers(Clan clan) { return clan != null && clan.IsPlayerClan(); }

        internal static List<Joined> Players()
        {
            var joined = new List<Joined>();
            IPlayerManager players;
            IObjectManager objects;
            if (!ContainerProvider.TryResolve<IPlayerManager>(out players) || !ContainerProvider.TryResolve<IObjectManager>(out objects)) return joined;
            foreach (Player player in players.Players)
            {
                Hero hero;
                NetPeer peer;
                if (!objects.TryGetObject<Hero>(player.HeroId, out hero) || hero == null) continue;
                if (!players.TryGetCurrentConnectedPeer(player.ControllerId, out peer)) peer = null;
                joined.Add(new Joined { Hero = hero, Peer = peer });
            }
            return joined;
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

        /// <summary>Coop's own rule for who may change a companion: not other players, and not another player's party.</summary>
        internal static bool MayManage(Hero player, Hero companion)
        {
            ICoopClanPermissions permissions;
            return ContainerProvider.TryResolve<ICoopClanPermissions>(out permissions) && permissions.CanManageHero(player, companion);
        }

        /// <summary>Compares connections by identity: two connections from the same address count as equal otherwise.</summary>
        internal sealed class SamePeer : IEqualityComparer<NetPeer>
        {
            public bool Equals(NetPeer a, NetPeer b) { return ReferenceEquals(a, b); }
            public int GetHashCode(NetPeer peer) { return RuntimeHelpers.GetHashCode(peer); }
        }
    }
}
