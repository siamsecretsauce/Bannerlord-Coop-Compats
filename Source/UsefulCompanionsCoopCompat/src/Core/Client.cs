using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Common.Messaging;
using Common.Network;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;
using UsefulCompanionsCoopCompat.Net;

namespace UsefulCompanionsCoopCompat
{
    /// <summary>
    /// A player's side. It never buys anything and never changes a hero. It tells the server what the player chose in the mod's
    /// dialogue, puts the server's answer back into the dialogue and shows what was bought.
    /// </summary>
    internal sealed class Client
    {
        private static Client _running;
        private static INetwork _network;
        private static Campaign _campaign;
        private static long _session;
        private static int _number, _unanswered, _waitingFor;
        private static double _nextHello, _nextLook, _sentAt;
        private static bool _known, _warned, _refused;
        /// <summary>The orders both sides agree on. Before the first answer: what the dialogue held when the world was loaded.</summary>
        private static UccRequest _agreed;

        /// <summary>Real seconds. Replaced in tests.</summary>
        internal static Func<double> Seconds = () => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

        /// <summary>True in a co-op session. In single player the mod is left completely alone.</summary>
        internal static bool InSession { get { return Coop.Network() != null; } }

        internal static void Listen()
        {
            if (_running != null) return;
            var client = new Client();
            MessageBroker.Instance.Subscribe<UccReply>(client.Receive);
            _running = client;
        }

        private static void Reset()
        {
            _session = BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0);
            _number = _unanswered = _waitingFor = 0;
            _nextHello = _nextLook = _sentAt = 0;
            _known = _warned = _refused = false;
            _agreed = null;
        }

        /// <summary>Not Hero.MainHero: while a player joins there is a campaign but no character yet, and then the game throws for it.</summary>
        private static bool NoCharacter
        {
            get
            {
                var player = Game.Current == null ? null : Game.Current.PlayerTroop as CharacterObject;
                return player == null || player.HeroObject == null;
            }
        }

        /// <summary>Called on every frame.</summary>
        internal static void Tick()
        {
            double now = Seconds();
            if (now < _nextLook) return;
            _nextLook = now + 0.5;
            INetwork network = Coop.IsServer ? null : Coop.Network();
            if (!ReferenceEquals(network, _network) || !ReferenceEquals(Campaign.Current, _campaign))
            {
                Reset();
                _network = network;
                _campaign = Campaign.Current;
                if (network != null) Coop.RegisterMessages();
            }
            // GameStarted: while the world is still loading, the mod fills its dialogue from the save. That is no choice of the player.
            if (network == null || _campaign == null || _refused || !_campaign.GameStarted || NoCharacter || _campaign.MainParty == null) return;

            UccRequest shown = Mod.Orders();
            if (_agreed == null) _agreed = shown;
            if (!_known)
            {
                if (now >= _nextHello)
                {
                    // 5 seconds apart at first, then less often. Joining can take a while.
                    _nextHello = now + (_unanswered < 6 ? 5 : 30);
                    if (++_unanswered == 4) Log.Line("the server has not answered yet. It needs this module too.");
                    network.SendAll(New(Ask.Hello));
                }
                if (_unanswered > 4 && !_warned && shown != null && shown.Active)
                {
                    _warned = true;
                    Tell("Your quartermaster can't buy food: the server doesn't answer. It needs Useful Companions Coop Compat too.", true);
                }
                return;
            }
            // An answer that never came. Asking for the state again is always safe.
            if (_waitingFor != 0 && now - _sentAt > 15) { _waitingFor = 0; _known = false; _nextHello = 0; return; }
            if (shown != null && _waitingFor == 0 && !Same(shown, _agreed)) SendOrders(shown);
        }

        private static bool Same(UccRequest a, UccRequest b) { return b != null && a.Active == b.Active && a.Days == b.Days && a.Percent == b.Percent && a.Morale == b.Morale; }

        private static UccRequest New(int kind) { return new UccRequest { Protocol = Server.Protocol, Session = _session, Number = ++_number, Kind = kind }; }

        private static void SendOrders(UccRequest orders)
        {
            UccRequest request = New(Ask.Orders);
            request.Active = orders.Active;
            request.Days = orders.Days;
            request.Percent = orders.Percent;
            request.Morale = orders.Morale;
            _agreed = orders;
            _waitingFor = request.Number;
            _sentAt = Seconds();
            _network.SendAll(request);
        }

        /// <summary>Returns false if the server can't be asked.</summary>
        internal static bool AskReset(Hero companion)
        {
            string id = Coop.IdOf(companion);
            if (!_known || id == null || _network == null) return false;
            UccRequest request = New(Ask.Reset);
            request.Hero = id;
            _network.SendAll(request);
            return true;
        }

        private void Receive(MessagePayload<UccReply> payload)
        {
            UccReply reply = payload.What;
            if (reply != null && !Coop.IsServer) Coop.OnGameThread(() => Apply(reply), "answer");
        }

        private static void Apply(UccReply reply)
        {
            if (reply.Session != _session || Campaign.Current == null) return;
            if (reply.Code == Answer.WrongVersion || reply.Protocol != Server.Protocol)
            {
                if (_refused) return;
                _refused = true;
                Log.Line("the server has another version of this module, so nothing of it works here.");
                Tell("Useful Companions Coop Compat: the server has another version. Your quartermaster can't buy food.", true);
                return;
            }
            bool first = !_known;
            _known = true;
            _unanswered = 0;
            UccRequest servers = new UccRequest { Active = reply.Active, Days = reply.Days, Percent = reply.Percent, Morale = reply.Morale };
            UccRequest shown = Mod.Orders();
            if (reply.Kind == Ask.Orders && reply.Number == _waitingFor) _waitingFor = 0;
            // What the player has changed in the dialogue meanwhile is newer. It is sent at the next look.
            bool changed = shown != null && !Same(shown, _agreed);
            if (_waitingFor == 0)
            {
                _agreed = servers;
                if (shown != null && !changed && !Same(shown, servers)) Mod.Show(servers);
            }
            if (first) Log.Line("connected to the server's module. Quartermaster: " + (reply.Active ? reply.Days + " days, " + reply.Percent + "% of gold, " + (reply.Morale ? "best morale" : "cheapest") : "not buying") + (reply.Shops ? "." : ". Switched off on the server."));
            if (!string.IsNullOrEmpty(reply.Text)) Tell(reply.Text, reply.Code != Answer.Ok);
            Report(reply);
        }

        private static void Report(UccReply reply)
        {
            if (reply.Kind != Ask.News) return;
            if (reply.Short == Short.Nobody) { Tell("No food was bought: none of your companions is quartermaster of your party.", true); return; }
            Hero hero = MobileParty.MainParty == null ? null : MobileParty.MainParty.EffectiveQuartermaster;
            string name = (hero == null || hero.Name == null ? "Quartermaster" : hero.Name.ToString()) + ": ";
            bool bought = reply.Items != null && reply.Amounts != null && reply.Items.Count > 0 && reply.Items.Count == reply.Amounts.Count;
            if (bought) Tell(name + "bought " + string.Join(", ", reply.Items.Select((id, i) => reply.Amounts[i] + " " + NameOf(id))) + " for " + reply.Cost + " denars.", false);
            if (reply.Short == Short.Funds) Tell(name + new TextObject("{=UCDqs030}I need more funds to buy supplies."), true);
            if (reply.Short == Short.Room) Tell(name + new TextObject("{=UCDqs029}we can't carry more supplies."), true);
            if (reply.Short == Short.Stock && !bought) Tell(name + "there was no food on sale.", true);
        }

        private static string NameOf(string id)
        {
            ItemObject item = MBObjectManager.Instance == null ? null : MBObjectManager.Instance.GetObject<ItemObject>(id);
            return item == null || item.Name == null ? id : item.Name.ToString();
        }

        internal static void Tell(string text, bool warning) { InformationManager.DisplayMessage(new InformationMessage(text, warning ? Colors.Red : Colors.White)); }
    }
}
