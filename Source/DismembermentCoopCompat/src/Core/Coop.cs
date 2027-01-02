using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Common.Messaging;
using Common.Serialization;
using DismembermentCoopCompat.Net;
using GameInterface;
using GameInterface.Services.Entity;
using GameInterface.Services.Heroes.Extensions;
using GameInterface.Services.MapEvents;
using LiteNetLib;
using Missions;
using Missions.Services.Network;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace DismembermentCoopCompat
{
    /// <summary>The only place, with Messages.cs, that touches Bannerlord Coop.</summary>
    internal static class Coop
    {
        internal const int Protocol = 1;
        private const int MostWaiting = 2000;

        internal struct Arrived
        {
            internal DccInjury Injury;
            internal NetPeer From;
        }

        // Filled by the network's thread, emptied by the game's.
        internal static readonly ConcurrentQueue<Arrived> Injuries = new ConcurrentQueue<Arrived>();
        internal static readonly ConcurrentQueue<DccView> Views = new ConcurrentQueue<DccView>();

        private static Ears _ears;
        private static INetworkAgentRegistry _registry;
        private static readonly Dictionary<Guid, string> Gone = new Dictionary<Guid, string>();

        // Coop's broker holds its subscribers weakly, so this has to stay in a field.
        private sealed class Ears
        {
            internal void Injury(MessagePayload<DccInjury> payload)
            {
                if (payload.What != null && Injuries.Count < MostWaiting) Injuries.Enqueue(new Arrived { Injury = payload.What, From = payload.Who as NetPeer });
            }

            internal void View(MessagePayload<DccView> payload)
            {
                if (payload.What != null && Views.Count < MostWaiting) Views.Enqueue(payload.What);
            }

            internal void Left(CoopAgentInfo info) { lock (Gone) Gone[info.AgentId] = info.CurrentAuthority; }
        }

        internal static void Listen()
        {
            if (_ears != null) return;
            _ears = new Ears();
            MessageBroker.Instance.Subscribe<DccInjury>(_ears.Injury);
            MessageBroker.Instance.Subscribe<DccView>(_ears.View);
        }

        /// <summary>Coop finds message types by itself. This only makes sure of it, and reports a clash of numbers right away.</summary>
        internal static void RegisterMessages()
        {
            ISerializableTypeMapper mapper;
            if (ContainerProvider.TryResolve(out mapper)) mapper.AddTypes(new[] { typeof(DccInjury), typeof(DccView) });
        }

        internal static bool InBattle { get { return BattleSpawnGate.IsCoopBattleActive; } }

        internal static bool InSession { get { INetworkAgentRegistry registry; return ContainerProvider.TryResolve(out registry); } }

        internal static bool IsReplicatedDeath(Agent man) { return BattleSpawnGate.IsReplicatedDeath(man); }

        internal static WeaponComponentData RoutedWeapon { get { return BattleSpawnGate.RoutedAttackerWeapon; } }

        /// <summary>At the start of a battle. Coop forgets whose a man was when he falls, and the cut comes right after that.</summary>
        internal static void NewBattle()
        {
            lock (Gone) Gone.Clear();
            Arrived old;
            DccView view;
            while (Injuries.TryDequeue(out old)) { }
            while (Views.TryDequeue(out view)) { }
            INetworkAgentRegistry registry;
            if (!ContainerProvider.TryResolve(out registry) || ReferenceEquals(registry, _registry)) return;
            if (_registry != null) _registry.AgentRemoved -= _ears.Left;
            _registry = registry;
            registry.AgentRemoved += _ears.Left;
        }

        internal static Guid IdOf(Agent man)
        {
            INetworkAgentRegistry registry;
            Guid id;
            return man != null && ContainerProvider.TryResolve(out registry) && registry.TryGetCosmeticAgentId(man, out id) ? id : Guid.Empty;
        }

        internal static Agent ManOf(Guid id)
        {
            INetworkAgentRegistry registry;
            Agent man;
            return id != Guid.Empty && ContainerProvider.TryResolve(out registry) && registry.TryGetCosmeticAgent(id, out man) ? man : null;
        }

        /// <summary>The player whose PC moves this man, or moved him when he fell. Null if it isn't known.</summary>
        private static string OwnerOf(Guid id)
        {
            INetworkAgentRegistry registry;
            CoopAgentInfo info;
            string owner;
            if (ContainerProvider.TryResolve(out registry) && registry.TryGetAgentInfo(id, out info)) return info.CurrentAuthority;
            lock (Gone) return Gone.TryGetValue(id, out owner) ? owner : null;
        }

        private static string Me
        {
            get { IControllerIdProvider me; return ContainerProvider.TryResolve(out me) ? me.ControllerId : null; }
        }

        internal static bool IsMine(Guid id)
        {
            string owner = OwnerOf(id);
            return owner != null && owner == Me;
        }

        /// <summary>A man that Coop knows and another PC moves. Everything about his body and his fight is decided there.</summary>
        internal static bool IsAnothers(Agent man)
        {
            if (!InBattle) return false;
            Guid id = IdOf(man);
            return id != Guid.Empty && !IsMine(id);
        }

        /// <summary>
        /// Only the PC that owns a man decides about him. Who sent something is taken from the connection. What came through the server
        /// has the server's connection; the server has checked there that the sender is in this battle.
        /// </summary>
        internal static bool MayDecide(NetPeer from, Guid man)
        {
            string owner = OwnerOf(man);
            if (owner == null || owner == Me) return false;
            IMissionContext context;
            if (from == null || !ContainerProvider.TryResolve(out context)) return true;
            foreach (string player in context.ControllersInMission)
            {
                NetPeer peer;
                if (context.TryGetPeer(player, out peer) && ReferenceEquals(peer, from)) return player == owner;
            }
            return true;
        }

        internal static void Send(IMessage message)
        {
            IBattleNetwork network;
            if (ContainerProvider.TryResolve(out network)) network.SendAll(message);
        }

        /// <summary>This player's hero, or in a co-op battle any player's.</summary>
        internal static bool IsPlayer(Agent man)
        {
            if (man.IsMainAgent) return true;
            try { return InBattle && IsPlayersHero(man); }
            catch (Exception e) { Log.Once("player", "other players' heroes can't be told from soldiers: " + e.GetBaseException().Message); return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsPlayersHero(Agent man)
        {
            var character = man.Character as CharacterObject;
            return character != null && character.IsHero && character.HeroObject != null && character.HeroObject.IsPlayerHero();
        }
    }
}
