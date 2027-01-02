using System;
using System.Collections.Generic;
using System.Linq;
using Common.Messaging;
using Common.Network;
using ForgeMasterCoopCompat.Net;
using LiteNetLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Core;
using TaleWorlds.ObjectSystem;

namespace ForgeMasterCoopCompat
{
    /// <summary>
    /// The server's side: it makes the item in the real world, and Coop passes that on to everyone. ForgeMaster itself doesn't run on a
    /// server, so the recipe comes from the player's PC. The server checks everything it can know by itself: who asks, where the
    /// party is, what is in its baggage and how tired the smith is.
    /// </summary>
    internal sealed class Server
    {
        internal const int Protocol = 1;
        private const int MostKinds = 20, MostOfOne = 1000, MostExperience = 5000;

        private sealed class Seen { internal long Session; internal int Number; }

        // Coop's broker only keeps weak references, so this has to be held here.
        private static Server _running;
        private static readonly Dictionary<NetPeer, Seen> Peers = new Dictionary<NetPeer, Seen>(new Coop.SamePeer());

        internal static void Start()
        {
            Peers.Clear();
            StaminaRules.Clear();
            Coop.RegisterMessages();
            if (_running != null) return;
            var server = new Server();
            MessageBroker.Instance.Subscribe<FmcRequest>(server.Receive);
            MessageBroker.Instance.Subscribe<FmcStamina>(server.Stamina);
            _running = server;
            Log.Line("server ready: items from ForgeMaster's Forge tab are made here.");
        }

        private void Receive(MessagePayload<FmcRequest> payload)
        {
            var peer = payload.Who as NetPeer;
            FmcRequest request = payload.What;
            if (peer != null && request != null && Coop.IsServer) Coop.OnGameThread(() => Handle(peer, request), "request");
        }

        private void Stamina(MessagePayload<FmcStamina> payload)
        {
            var peer = payload.Who as NetPeer;
            FmcStamina settings = payload.What;
            if (peer != null && settings != null && settings.Protocol == Protocol && Coop.IsServer) Coop.OnGameThread(() => StaminaRules.Learn(peer, settings), "stamina settings");
        }

        private static void Handle(NetPeer peer, FmcRequest request)
        {
            if (Campaign.Current == null) return;
            foreach (NetPeer gone in Peers.Keys.Where(p => p.ConnectionState != ConnectionState.Connected).ToList()) Peers.Remove(gone);
            var reply = new FmcReply { Protocol = Protocol, Session = request.Session, Number = request.Number };
            try
            {
                if (request.Protocol != Protocol) reply.Problem = "The server has another version of ForgeMaster Coop Compat.";
                else
                {
                    Hero player = Coop.HeroOf(peer);
                    Seen seen;
                    if (!Peers.TryGetValue(peer, out seen)) Peers[peer] = seen = new Seen();
                    if (seen.Session != request.Session) { seen.Session = request.Session; seen.Number = 0; }
                    if (request.Number <= seen.Number) return;
                    seen.Number = request.Number;
                    reply.Problem = player == null ? "The server doesn't know you yet." : Work(player, request);
                }
            }
            catch (Exception e)
            {
                reply.Problem = "Something went wrong on the server.";
                Log.Line("ERROR: " + e);
            }
            if (reply.Problem != null) Log.Line("refused: " + (request.Smelt ? "melting " : "forging ") + request.Item + ". " + reply.Problem);
            INetwork network = Coop.Network();
            if (network != null && peer.ConnectionState == ConnectionState.Connected) network.Send(peer, reply);
        }

        /// <summary>Returns why it isn't possible, or null when it is done. Nothing changes until everything has been checked.</summary>
        private static string Work(Hero player, FmcRequest request)
        {
            MobileParty party = player.PartyBelongedTo;
            Hero smith = Coop.Find(request.Smith);
            if (party == null || party.LeaderHero != player || player.IsPrisoner || party.MapEvent != null || party.CurrentSettlement == null || !party.CurrentSettlement.IsTown) return "Your party isn't in a town.";
            if (smith == null || !smith.IsAlive || smith.PartyBelongedTo != party || (smith != player && Coop.IsPlayer(smith))) return "This smith isn't in your party.";

            MBObjectManager objects = MBObjectManager.Instance;
            ItemObject item = string.IsNullOrEmpty(request.Item) ? null : objects.GetObject<ItemObject>(request.Item);
            if (item == null) return "The server doesn't know this item.";
            ItemModifier quality = null;
            if (!string.IsNullOrEmpty(request.Modifier))
            {
                quality = objects.GetObject<ItemModifier>(request.Modifier);
                if (quality == null) return "The server doesn't know this quality.";
                ItemModifierGroup group = item.ItemComponent == null ? null : item.ItemComponent.ItemModifierGroup;
                if (!request.Smelt && (group == null || !group.ItemModifiers.Contains(quality))) return "This item can't have this quality.";
            }

            var changes = new Dictionary<ItemObject, int>();
            List<string> ids = request.Materials ?? new List<string>();
            List<int> amounts = request.Amounts ?? new List<int>();
            if (ids.Count != amounts.Count || ids.Count > MostKinds) return "The server can't read the recipe.";
            for (int i = 0; i < ids.Count; i++)
            {
                ItemObject material = string.IsNullOrEmpty(ids[i]) ? null : objects.GetObject<ItemObject>(ids[i]);
                if (material == null || !material.IsTradeGood || Math.Abs((long)amounts[i]) > MostOfOne) return "The server can't read the recipe.";
                int so;
                changes.TryGetValue(material, out so);
                changes[material] = so + amounts[i];
            }
            if (request.Stamina < 0 || request.Experience < 0 || request.Experience > MostExperience) return "The server can't read the recipe.";
            // Forging only ever takes materials.
            if (!request.Smelt && changes.Values.Any(a => a > 0)) return "The server can't read the recipe.";

            ItemRoster baggage = party.ItemRoster;
            foreach (KeyValuePair<ItemObject, int> change in changes) if (baggage.GetItemNumber(change.Key) < -change.Value) return "Not enough materials.";
            var element = new EquipmentElement(item, quality);
            if (request.Smelt && Amount(baggage, element) < 1) return "The item isn't in your baggage.";

            var smithy = Campaign.Current.GetCampaignBehavior<ICraftingCampaignBehavior>();
            if (smithy == null) return "The server has no smithy.";
            int stamina = smithy.GetHeroCraftingStamina(smith);
            if (stamina < request.Stamina) { Coop.TellStamina(smith, stamina); return "Not enough stamina."; }

            foreach (KeyValuePair<ItemObject, int> change in changes) if (change.Value != 0) baggage.AddToCounts(change.Key, change.Value);
            baggage.AddToCounts(element, request.Smelt ? -1 : 1);
            smithy.SetHeroCraftingStamina(smith, stamina - request.Stamina);
            Log.Line(smith.Name + (request.Smelt ? " melted " : " forged ") + request.Item + (quality == null ? "" : " (" + request.Modifier + ")") + ": "
                + string.Join(", ", changes.Select(c => (c.Value > 0 ? "+" : "") + c.Value + " " + c.Key.StringId)) + "; stamina " + stamina + " -> " + (stamina - request.Stamina) + ".");

            // The work is done. What follows must not turn it into a refusal.
            try { if (request.Experience > 0) smith.AddSkillXp(DefaultSkills.Crafting, request.Experience); }
            catch (Exception e) { Log.Once("xp", "experience could not be given: " + e.GetBaseException().Message); }
            try { Coop.TellStamina(smith, stamina - request.Stamina); Coop.SendNow(baggage); }
            catch (Exception e) { Log.Once("now", "the player sees the result a moment later: " + e.GetBaseException().Message); }
            return null;
        }

        private static int Amount(ItemRoster roster, EquipmentElement element)
        {
            int index = roster.FindIndexOfElement(element);
            return index < 0 ? 0 : roster.GetElementNumber(index);
        }
    }
}
