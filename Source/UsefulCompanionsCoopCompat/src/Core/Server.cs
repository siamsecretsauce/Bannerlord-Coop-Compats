using System;
using System.Collections.Generic;
using System.Linq;
using Common.Messaging;
using Common.Network;
using GameInterface.Services.Heroes.HeirSelection.Messages;
using LiteNetLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using UsefulCompanionsCoopCompat.Net;

namespace UsefulCompanionsCoopCompat
{
    /// <summary>
    /// The server's side: keeps every player's orders to their quartermaster, buys the food and resets skills. Messages arrive on the
    /// network thread and are handled one after the other on the game thread.
    /// </summary>
    internal sealed class Server
    {
        internal const int Protocol = 1;

        private sealed class Seen { internal long Session; internal int Number; }

        // Coop's broker only keeps weak references, so this has to be held here.
        private static Server _running;
        private static readonly Dictionary<NetPeer, Seen> Peers = new Dictionary<NetPeer, Seen>(new Coop.SamePeer());
        /// <summary>Players who were told that nobody is quartermaster, so they hear it once and not in every town.</summary>
        private static readonly HashSet<string> Told = new HashSet<string>();

        internal static OrderBook Orders = new OrderBook();
        internal static Options Options = new Options();

        /// <summary>A new world is starting. Its orders follow when the save has been read.</summary>
        internal static void Prepare()
        {
            Peers.Clear();
            Told.Clear();
            Options = Options.ReadForServer();
            Load(null);
            Listen();
        }

        internal static void Listen()
        {
            if (_running != null) return;
            var server = new Server();
            MessageBroker.Instance.Subscribe<UccRequest>(server.Receive);
            MessageBroker.Instance.Subscribe<ChangePlayerCharacterAfterHeirSelection>(server.HeirFollows);
            _running = server;
            Log.Line("server ready. Switched on: " + string.Join(", ", Options.Names.Where(n => Options.On(n))) + ".");
        }

        internal static void Load(string saved)
        {
            Orders = OrderBook.Read(saved);
            if (Orders.Foreign != null) Log.Line("this world's orders were saved by a newer version of this module. They are kept as they are, and no food is bought.");
            else if (Orders.Count > 0) Log.Line("orders of " + Orders.Count + " players loaded.");
        }

        internal static void ForgetClosed()
        {
            foreach (NetPeer gone in Peers.Keys.Where(p => p.ConnectionState != ConnectionState.Connected).ToList()) Peers.Remove(gone);
        }

        // ---- requests

        private void Receive(MessagePayload<UccRequest> payload)
        {
            var peer = payload.Who as NetPeer;
            UccRequest request = payload.What;
            if (peer == null || request == null || !Coop.IsServer) return;
            Coop.OnGameThread(() => OrdersBehavior.Guard("request", () => Handle(peer, request)), "request");
        }

        private static void Handle(NetPeer peer, UccRequest request)
        {
            if (Campaign.Current == null) return;
            var reply = new UccReply { Protocol = Protocol, Session = request.Session, Number = request.Number, Kind = request.Kind };
            if (request.Protocol != Protocol)
            {
                reply.Code = Answer.WrongVersion;
                Send(peer, reply);
                return;
            }
            // Still joining, or a connection that was replaced by a newer one. The player's side asks again.
            Hero hero = Coop.HeroOf(peer);
            if (hero == null) return;

            Seen seen;
            if (!Peers.TryGetValue(peer, out seen)) Peers[peer] = seen = new Seen();
            if (seen.Session != request.Session) { seen.Session = request.Session; seen.Number = 0; }
            if (request.Kind != Ask.Hello)
            {
                if (request.Number <= seen.Number) reply.Code = Answer.Repeated;
                else
                {
                    seen.Number = request.Number;
                    string problem = "Something went wrong on the server.";
                    OrdersBehavior.Guard("request " + request.Kind, () => { problem = Decide(hero, request, reply); });
                    if (problem != null) { reply.Code = Answer.Refused; reply.Text = problem; }
                }
            }
            Fill(reply, hero);
            Send(peer, reply);
        }

        /// <summary>Returns why a request is refused, or null.</summary>
        private static string Decide(Hero hero, UccRequest request, UccReply reply)
        {
            if (request.Kind == Ask.Orders)
            {
                if (Orders.Foreign != null) return "The server needs a newer version of Useful Companions Coop Compat.";
                if (!Options.On("Quartermaster") && request.Active) return "Buying food is switched off on the server.";
                if (!Order.Valid(request.Days, request.Percent)) return "The quartermaster doesn't understand these orders.";
                bool before = Orders.Of(hero.StringId).Active;
                Orders.Put(new Order { Hero = hero.StringId, Active = request.Active, Days = request.Days, Percent = request.Percent, Morale = request.Morale });
                Told.Remove(hero.StringId);
                if (request.Active && !before) reply.Text = "Your quartermaster will buy food whenever you leave a town or village.";
                return null;
            }
            if (request.Kind == Ask.Reset)
            {
                if (!Options.On("SkillReset")) return "This is switched off on the server.";
                Hero companion = Coop.Find(request.Hero);
                if (companion == null || companion == hero || !companion.IsAlive || !Coop.MayManage(hero, companion)) return "You can't decide that for this companion.";
                var reset = new SkillReset(companion);
                if (!reset.Possible) return companion.Name + " has no points to give back.";
                reset.Apply();
                reply.Text = companion.Name + " got back " + reset.Focus + " focus and " + reset.Attributes + " attribute points to spend.";
                Log.Line(hero.Name + " reset " + companion.Name + ": " + reset.Focus + " focus and " + reset.Attributes + " attribute points.");
                return null;
            }
            return "The server doesn't know this request.";
        }

        private static void Fill(UccReply reply, Hero hero)
        {
            Order order = Orders.Of(hero.StringId);
            reply.Active = order.Active;
            reply.Days = order.Days;
            reply.Percent = order.Percent;
            reply.Morale = order.Morale;
            reply.Shops = Options.On("Quartermaster") && Orders.Foreign == null;
        }

        private static void Send(NetPeer peer, UccReply reply)
        {
            INetwork network = Coop.Network();
            if (network != null && peer.ConnectionState == ConnectionState.Connected) network.Send(peer, reply);
        }

        private static void News(Joined player, UccReply news)
        {
            news.Protocol = Protocol;
            news.Session = Peers[player.Peer].Session;
            news.Kind = Ask.News;
            Fill(news, player.Hero);
            Send(player.Peer, news);
        }

        // ---- shopping

        /// <summary>A party left a place. Called while the game is still moving it out, so the shopping itself comes right after that.</summary>
        internal static void Left(MobileParty party, Settlement place)
        {
            if (!Coop.IsServer || !Options.On("Quartermaster") || Orders.Foreign != null || Orders.Count == 0 || party == null || place == null || (!place.IsTown && !place.IsVillage)) return;
            Hero hero = party.LeaderHero;
            if (hero == null || !Orders.Of(hero.StringId).Active) return;
            float room = party.InventoryCapacity - party.TotalWeightCarried;
            Campaign campaign = Campaign.Current;
            Coop.Later(() => OrdersBehavior.Guard("shopping", () => { if (ReferenceEquals(campaign, Campaign.Current)) Shop(hero, party, place, room); }), "shopping");
        }

        private static void Shop(Hero hero, MobileParty party, Settlement place, float room)
        {
            Order order = Orders.Of(hero.StringId);
            Joined player = Coop.Players().FirstOrDefault(p => p.Hero == hero);
            // Not while offline or still joining.
            if (!order.Active || player == null || player.Peer == null || !Peers.ContainsKey(player.Peer)) return;
            if (!hero.IsAlive || hero.IsPrisoner || !party.IsActive || party.LeaderHero != hero || hero.PartyBelongedTo != party || party.MapEvent != null || party.CurrentSettlement != null) return;
            if (place.IsUnderSiege) return;
            // Where the game wouldn't sell to the player either.
            if (place.IsVillage && (place.Village.VillageState != Village.VillageStates.Normal || (hero.MapFaction != null && place.MapFaction != null && hero.MapFaction.IsAtWarWith(place.MapFaction)))) return;

            Hero quartermaster = party.EffectiveQuartermaster;
            if (quartermaster == null || quartermaster == hero)
            {
                if (Told.Add(hero.StringId)) News(player, new UccReply { Short = Short.Nobody });
                return;
            }
            Told.Remove(hero.StringId);

            // With its own ships at sea less may fit than on land. On a ferry the ships are not there, and what fitted on land counts.
            if (party.IsCurrentlyAtSea && party.Ships.Count > 0) room = Math.Min(room, party.InventoryCapacity - party.TotalWeightCarried);

            IMarketData prices = place.IsVillage ? (IMarketData)place.Village.MarketData : place.Town.MarketData;
            var shelves = new List<Shelf>();
            var goods = new Dictionary<Shelf, EquipmentElement>();
            foreach (ItemRosterElement element in place.ItemRoster)
            {
                ItemObject item = element.EquipmentElement.Item;
                if (item == null || !item.IsFood || element.Amount <= 0) continue;
                var shelf = new Shelf { Food = item, Stock = element.Amount, Weight = item.Weight, Price = prices.GetPrice(element.EquipmentElement, party, false, place.Party) };
                shelves.Add(shelf);
                goods[shelf] = element.EquipmentElement;
            }
            var own = new Dictionary<object, int>();
            foreach (ItemRosterElement element in party.ItemRoster)
            {
                ItemObject item = element.EquipmentElement.Item;
                if (item == null || !item.IsFood) continue;
                int have;
                own.TryGetValue(item, out have);
                own[item] = have + element.Amount;
            }
            int food = party.ItemRoster.TotalFood;
            var plan = new Shopping(shelves, -party.FoodChange, order.Days, order.Morale, food, own, (long)hero.Gold * order.Percent / 100, room);

            var news = new UccReply { Items = new List<string>(), Amounts = new List<int>(), Short = plan.Shortage };
            try
            {
                foreach (Shelf shelf in shelves.Where(s => s.Buy > 0))
                {
                    int moved = Move(hero, party, place, goods[shelf], shelf.Buy, shelf.Price);
                    if (moved <= 0) continue;
                    news.Items.Add(((ItemObject)shelf.Food).StringId);
                    news.Amounts.Add(moved);
                    news.Cost += moved * shelf.Price;
                }
            }
            finally
            {
                // Also after an error: what was bought until then is real.
                int bought = news.Amounts.Sum();
                Log.Line(hero.Name + " left " + place.Name + ": " + food + " food, " + plan.Wanted + " wanted, " + bought + " bought for " + news.Cost
                    + (plan.Shortage == Short.Funds ? ", not enough funds" : plan.Shortage == Short.Room ? ", no room left" : plan.Shortage == Short.Stock ? ", nothing more on sale" : "") + ".");
                if (bought > 0 || plan.Shortage != Short.No) News(player, news);
                if (bought > 0) quartermaster.AddSkillXp(DefaultSkills.Trade, news.Cost / 2);
            }
        }

        /// <summary>Moves one kind of food and pays for exactly what was moved, whatever goes wrong in between.</summary>
        private static int Move(Hero hero, MobileParty party, Settlement place, EquipmentElement food, int amount, int price)
        {
            int before = Amount(party.ItemRoster, food);
            try
            {
                place.ItemRoster.AddToCounts(food, -amount);
                party.ItemRoster.AddToCounts(food, amount);
            }
            finally
            {
                int moved = Amount(party.ItemRoster, food) - before;
                if (moved > 0) GiveGoldAction.ApplyForCharacterToSettlement(hero, place, moved * price, true);
            }
            return Amount(party.ItemRoster, food) - before;
        }

        private static int Amount(ItemRoster roster, EquipmentElement food)
        {
            int index = roster.FindIndexOfElement(food);
            return index < 0 ? 0 : roster.GetElementNumber(index);
        }

        // ---- heirs

        private void HeirFollows(MessagePayload<ChangePlayerCharacterAfterHeirSelection> payload)
        {
            Hero from = payload.What.OriginalHero, to = payload.What.Heir;
            if (from == null || to == null || !Coop.IsServer) return;
            // Coop may still refuse the heir while it handles this same message, so the result is looked at afterwards.
            Coop.Later(() => OrdersBehavior.Guard("heir", () =>
            {
                Joined player = Coop.Players().FirstOrDefault(p => p.Hero == to);
                if (player == null || Orders.Foreign != null) return;
                Orders.Move(from.StringId, to.StringId);
                if (player.Peer != null && Peers.ContainsKey(player.Peer)) News(player, new UccReply());
            }), "heir");
        }
    }
}
