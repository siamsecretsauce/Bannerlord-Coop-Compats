using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Common;
using Common.Messaging;
using Common.Network;
using Common.Serialization;
using GameInterface;
using GameInterface.Services.ObjectManager;
using GameInterface.Services.Players;
using GameInterface.Services.Players.Data;
using LiteNetLib;
using TaleWorlds.CampaignSystem;
using XorberaxCoopCompat.Net;

namespace XorberaxCoopCompat
{
    /// <summary>A joined player. Peer is null while they are offline.</summary>
    internal sealed class Joined
    {
        internal Hero Hero;
        internal NetPeer Peer;
    }

    /// <summary>The only place, with Messages.cs and the two subscriptions in Server and Client, that touches Coop.</summary>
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
            if (ContainerProvider.TryResolve<ISerializableTypeMapper>(out mapper)) mapper.AddTypes(new[] { typeof(XcRequest), typeof(XcReply) });
        }

        internal static void OnGameThread(Action action, string what) { GameThread.RunSafe(action, false, "XorberaxCoopCompat " + what); }
        internal static void Later(Action action, string what) { GameThread.EnqueueSafe(action, "XorberaxCoopCompat " + what); }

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
            return hero != null && ContainerProvider.TryResolve<IPlayerManager>(out players) && Players().Any(p => p.Hero == hero);
        }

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

        /// <summary>
        /// Raises a player's crime rating up to a limit. Ratings are per player in Coop, which keeps them in a service that is not public,
        /// so it is looked up by name. Without it only this part of the punishment is left out. Returns how much was added.
        /// </summary>
        internal static float AddCrime(Hero hero, IFaction faction, float amount, float limit)
        {
            if (faction == null) return 0;
            try
            {
                Type type = typeof(ContainerProvider).Assembly.GetType("GameInterface.Services.Crime.ICrimeRatingService", true);
                object[] found = { null };
                if (!(bool)typeof(ContainerProvider).GetMethod("TryResolve").MakeGenericMethod(type).Invoke(null, found)) throw new MissingMemberException("crime rating service");
                amount = Math.Min(amount, limit - Crime(hero, faction));
                if (amount <= 0) return 0;
                MethodInfo apply = type.GetMethod("Apply", new[] { typeof(Hero), typeof(IFaction), typeof(float), typeof(bool) });
                if (apply == null) throw new MissingMethodException("ICrimeRatingService.Apply");
                apply.Invoke(found[0], new object[] { hero, faction, amount, false });
                return amount;
            }
            catch (Exception e)
            {
                Log.Once("crime", "the crime rating for an unpaid loan can't be changed: " + e.GetBaseException().Message);
                return 0;
            }
        }

        private static float Crime(Hero hero, IFaction faction)
        {
            IPlayerManager players;
            IObjectManager objects;
            Player player;
            string id;
            float rating;
            return ContainerProvider.TryResolve<IPlayerManager>(out players) && ContainerProvider.TryResolve<IObjectManager>(out objects)
                && players.TryGetPlayer(hero, out player) && objects.TryGetId(faction, out id) && player.CrimeRatings.TryGetValue(id, out rating) ? rating : 0;
        }

        /// <summary>Compares connections by identity: two connections from the same address count as equal otherwise.</summary>
        internal sealed class SamePeer : IEqualityComparer<NetPeer>
        {
            public bool Equals(NetPeer a, NetPeer b) { return ReferenceEquals(a, b); }
            public int GetHashCode(NetPeer peer) { return RuntimeHelpers.GetHashCode(peer); }
        }
    }
}
