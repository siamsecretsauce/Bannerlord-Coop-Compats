using System;
using System.Collections.Generic;
using System.Linq;
using Common.Messaging;
using Common.Network;
using GameInterface.Services.Heroes.HeirSelection.Messages;
using LiteNetLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using XorberaxCoopCompat.Net;

namespace XorberaxCoopCompat
{
    /// <summary>
    /// The server's side: takes requests, checks them, changes the world and answers. Messages arrive on the network thread and are
    /// handled one after the other on the game thread, so two players at the same bank can't get in each other's way, and a save
    /// always holds the gold and the balances of the same moment.
    /// </summary>
    internal sealed class Server
    {
        internal const int Protocol = 1;

        private sealed class Seen { internal long Session; internal int Number; }

        // Coop's broker only keeps weak references, so this has to be held here.
        private static Server _running;
        private static readonly Dictionary<NetPeer, Seen> Peers = new Dictionary<NetPeer, Seen>(new Coop.SamePeer());

        private static readonly HashSet<string> Silent = new HashSet<string>();

        internal static Ledger Ledger = new Ledger();
        internal static Rules Rules = new Rules();

        /// <summary>A new world is starting. Its ledger follows when the save has been read.</summary>
        internal static void Prepare()
        {
            Peers.Clear();
            Rules = Rules.ReadForServer();
            Load(null);
            Listen();
        }

        internal static void Listen()
        {
            if (_running != null) return;
            var server = new Server();
            MessageBroker.Instance.Subscribe<XcRequest>(server.Receive);
            MessageBroker.Instance.Subscribe<ChangePlayerCharacterAfterHeirSelection>(server.HeirFollows);
            _running = server;
            Log.Line("server ready. Banks " + OnOff("EnableBanksofCalradiaMod") + ", scholars " + OnOff("EnableScholarsofCalradiaMod") + ", troop training "
                + OnOff("EnableTrainingFieldMod") + ", honest work " + OnOff("EnableHonestWorkMod") + ".");
        }

        private static string OnOff(string rule) { return Rules.On(rule) ? "on" : "off"; }

        internal static void Load(string saved)
        {
            Ledger = Ledger.Read(saved);
            if (Ledger.Foreign != null) Log.Line("this world's ledger was saved by a newer version of this module. It is kept as it is, and everything here stays closed.");
            else if (!string.IsNullOrEmpty(saved)) Log.Line("ledger loaded: " + Ledger.Accounts.Count + " accounts and loans.");
        }

        private void Receive(MessagePayload<XcRequest> payload)
        {
            var peer = payload.Who as NetPeer;
            XcRequest request = payload.What;
            if (peer == null || request == null || !Coop.IsServer) return;
            Coop.OnGameThread(() => Handle(peer, request), "request");
        }

        private static void Handle(NetPeer peer, XcRequest request)
        {
            if (Campaign.Current == null) return;
            var reply = new XcReply { Protocol = Protocol, Session = request.Session, Number = request.Number, Kind = request.Kind, Lines = new List<string>() };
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
            if (seen.Session != request.Session)
            {
                seen.Session = request.Session;
                seen.Number = 0;
                // A fresh start of the game: its waiting menu is gone, so work and training that were still running end here.
                EndInterrupted(hero, reply.Lines);
            }
            if (request.Kind != Ask.Hello)
            {
                if (request.Number <= seen.Number) reply.Code = Answer.Repeated;
                else
                {
                    seen.Number = request.Number;
                    Result result;
                    try { result = Decide(hero, request); }
                    catch (Exception e)
                    {
                        Log.Line("a request (" + request.Kind + ") failed: " + e);
                        result = Result.No("Something went wrong on the server. Please check your gold and your balance.");
                    }
                    reply.Code = result.Ok ? Answer.Ok : Answer.Refused;
                    if (!string.IsNullOrEmpty(result.Text)) reply.Lines.Add(result.Text);
                }
            }
            Fill(reply, hero);
            Send(peer, reply);
        }

        private static Result Decide(Hero hero, XcRequest request)
        {
            if (Ledger.Foreign != null) return Result.No("The server needs a newer version of Xorberax Coop Compat.");
            string rule = request.Kind <= Ask.Repay ? "EnableBanksofCalradiaMod" : request.Kind == Ask.Lecture || request.Kind == Ask.LectureDone ? "EnableScholarsofCalradiaMod"
                : request.Kind == Ask.Train ? "EnableTrainingFieldMod" : request.Kind == Ask.Work ? "EnableHonestWorkMod" : null;
            if (rule != null && !Rules.On(rule)) return Result.No("This is switched off on the server.");

            Activity busy = Ledger.ActivityOf(hero.StringId);
            if (request.Kind == Ask.Stop) return Result.Done(busy == null ? null : Stop(hero, busy));
            if (request.Kind == Ask.LectureDone)
            {
                string line;
                if (busy == null || busy.Kind != Ask.Lecture) return Result.Done(null);
                if (!At(hero, busy.Town)) return Result.Done(Leave(hero, busy));
                return Lectures.TryFinish(Ledger, hero, busy, out line) ? Result.Done(line) : Result.Done(null);
            }

            Settlement place = hero.PartyBelongedTo == null ? null : hero.PartyBelongedTo.CurrentSettlement;
            if (!hero.IsAlive || hero.IsPrisoner || place == null || place.StringId != request.Town || hero.PartyBelongedTo.MapEvent != null)
                return Result.No("The server doesn't see your party at this place.");
            if (request.Kind == Ask.Work ? !place.IsVillage : !place.IsTown) return Result.No("That is not possible here.");
            if (hero.MapFaction != null && place.MapFaction != null && FactionManager.IsAtWarAgainstFaction(place.MapFaction, hero.MapFaction))
                return Result.No("Nobody here deals with an enemy.");

            if (request.Kind >= Ask.Open && request.Kind <= Ask.Repay)
            {
                Account account = Ledger.Find(hero.StringId, place.StringId);
                if ((account == null ? 0 : account.Revision) != request.Revision) return Result.No("Your account has changed in the meantime. Nothing was done, please try again.");
                switch (request.Kind)
                {
                    case Ask.Open: return Bank.Open(Ledger, Rules, hero, place);
                    case Ask.Close: return Bank.Close(Ledger, hero, place);
                    case Ask.Deposit: return Bank.Deposit(Ledger, Rules, hero, place, request.Amount);
                    case Ask.Withdraw: return Bank.Withdraw(Ledger, Rules, hero, place, request.Amount);
                    case Ask.Loan: return Bank.Borrow(Ledger, Rules, hero, place, request.Amount);
                    default: return Bank.Repay(Ledger, hero, place);
                }
            }
            if (busy != null) return Result.No("Your party is already busy.");
            switch (request.Kind)
            {
                case Ask.Lecture: return Lectures.Start(Ledger, Rules, hero, place, request.Lecture, request.People);
                case Ask.Train: return Training.Start(Ledger, Rules, hero, place);
                case Ask.Work: return HonestWork.Start(Ledger, Rules, hero, place);
                default: return Result.No("The server doesn't know this request.");
            }
        }

        private static bool At(Hero hero, string town)
        {
            MobileParty party = hero.PartyBelongedTo;
            return hero.IsAlive && !hero.IsPrisoner && party != null && party.MapEvent == null && party.CurrentSettlement != null && party.CurrentSettlement.StringId == town;
        }

        /// <summary>The player chose to stop.</summary>
        private static string Stop(Hero hero, Activity busy)
        {
            if (busy.Kind == Ask.Lecture)
            {
                string line;
                if (At(hero, busy.Town) && Lectures.TryFinish(Ledger, hero, busy, out line)) return line;
            }
            return Leave(hero, busy);
        }

        private static string Leave(Hero hero, Activity busy)
        {
            if (busy.Kind == Ask.Train)
            {
                Training.End(Ledger, Rules, busy);
                return "Your troops stopped training.";
            }
            if (busy.Kind == Ask.Work && hero.IsAlive && hero.PartyBelongedTo != null) return HonestWork.End(Ledger, Rules, hero, Settlement.Find(busy.Town), busy);
            Ledger.Activities.Remove(busy);
            return busy.Kind == Ask.Lecture ? "You left the lecture." : null;
        }

        private static void EndInterrupted(Hero hero, List<string> lines)
        {
            Activity busy = Ledger.ActivityOf(hero.StringId);
            if (busy == null || busy.Kind == Ask.Lecture) return;
            string line = Leave(hero, busy);
            if (line != null) lines.Add(line);
        }

        internal static void Hour()
        {
            if (!Coop.IsServer || Ledger.Foreign != null || Ledger.Activities.Count == 0) return;
            List<Joined> players = Coop.Players();
            foreach (Activity busy in Ledger.Activities.ToList())
            {
                try
                {
                    Joined player = players.FirstOrDefault(p => p.Hero.StringId == busy.Hero);
                    if (player == null) { Ledger.Activities.Remove(busy); continue; }
                    string line = HourOf(player, busy);
                    if (line != null) News(player, new List<string> { line }, null);
                }
                catch (Exception e)
                {
                    // Never paid or trained twice because of an error.
                    Ledger.Activities.Remove(busy);
                    Log.Line("an activity was ended by an error: " + e);
                }
            }
        }

        private static string HourOf(Joined player, Activity busy)
        {
            Hero hero = player.Hero;
            if (!At(hero, busy.Town)) return Leave(hero, busy);
            Settlement place = hero.PartyBelongedTo.CurrentSettlement;
            string line;
            if (busy.Kind == Ask.Lecture) return Lectures.TryFinish(Ledger, hero, busy, out line) ? line : null;
            if (player.Peer == null) return Leave(hero, busy);
            if (busy.Kind == Ask.Train)
            {
                line = Training.Hour(Rules, hero, place, busy);
                if (busy.HoursDone < busy.Hours) return line;
                Training.End(Ledger, Rules, busy);
                return line + " The training is finished.";
            }
            if (place.Village == null || place.Village.VillageState != Village.VillageStates.Normal) return Leave(hero, busy);
            busy.HoursDone++;
            return busy.HoursDone >= busy.Hours ? HonestWork.End(Ledger, Rules, hero, place, busy) : "";
        }

        internal static void Day()
        {
            if (!Coop.IsServer || Ledger.Foreign != null) return;
            foreach (NetPeer gone in Peers.Keys.Where(p => p.ConnectionState != ConnectionState.Connected).ToList()) Peers.Remove(gone);
            Lectures.Forget(Ledger);
            bool banks = Rules.On("EnableBanksofCalradiaMod");
            foreach (Joined player in Coop.Players())
            {
                // Nobody's account is touched after their death. It waits for the heir.
                if (!player.Hero.IsAlive) continue;
                if (player.Peer == null || Peers.ContainsKey(player.Peer)) Silent.Remove(player.Hero.StringId);
                else if (!Silent.Add(player.Hero.StringId)) // the second day, so not somebody who is only just joining
                    Log.Once("without " + player.Hero.StringId, player.Hero.Name + " is playing without this module, or it doesn't work on their PC. What the mod's bank shows them isn't real.");
                var lines = new List<string>();
                string alert = null;
                if (banks)
                    foreach (Account account in Ledger.Accounts.Where(a => a.Hero == player.Hero.StringId).ToList())
                    {
                        try
                        {
                            Settlement town = Settlement.Find(account.Town);
                            if (town != null && town.IsTown) Bank.Day(Ledger, Rules, player.Hero, town, account, player.Peer != null, lines, ref alert);
                        }
                        catch (Exception e) { Log.Line("the day at one account failed: " + e); }
                    }
                News(player, lines, alert);
            }
        }

        private static void News(Joined player, List<string> lines, string alert)
        {
            Seen seen;
            if (player.Peer == null || !Peers.TryGetValue(player.Peer, out seen)) return;
            var reply = new XcReply { Protocol = Protocol, Session = seen.Session, Kind = Ask.News, Lines = lines.Where(l => l.Length > 0).ToList(), Alert = alert };
            Fill(reply, player.Hero);
            Send(player.Peer, reply);
        }

        private static void Fill(XcReply reply, Hero hero)
        {
            string id = hero.StringId;
            reply.Rules = Rules.Write();
            reply.Accounts = Ledger.Accounts.Where(a => a.Hero == id).Select(a => new XcAccount
            {
                Town = a.Town, Open = a.Open, Balance = (int)Math.Min(a.Balance, int.MaxValue), Interest = (float)a.Interest, Opened = a.Opened, LastInterest = a.LastInterest,
                Revision = a.Revision, Loan = (int)Math.Min(a.Loan, int.MaxValue), Owed = (int)Math.Min(a.Owed, int.MaxValue), LoanDue = a.LoanDue
            }).ToList();
            reply.Lectures = Ledger.Lectures.Where(l => l.Key.Key == id && l.Value == Clock.Today).Select(l => l.Key.Value).ToList();
            long train;
            if (Ledger.TrainAgain.TryGetValue(id, out train)) reply.TrainAgain = train;
            KeyValuePair<string, long> work;
            if (Ledger.WorkAgain.TryGetValue(id, out work)) { reply.WorkTown = work.Key; reply.WorkAgain = work.Value; }
            Activity busy = Ledger.ActivityOf(id);
            if (busy != null) { reply.Busy = busy.Kind; reply.BusyTown = busy.Town; reply.BusyHoursLeft = busy.Hours - busy.HoursDone; }
        }

        private static void Send(NetPeer peer, XcReply reply)
        {
            INetwork network = Coop.Network();
            if (network != null && peer.ConnectionState == ConnectionState.Connected) network.Send(peer, reply);
        }

        private void HeirFollows(MessagePayload<ChangePlayerCharacterAfterHeirSelection> payload)
        {
            Hero from = payload.What.OriginalHero, to = payload.What.Heir;
            if (from == null || to == null || !Coop.IsServer) return;
            // Coop may still refuse the heir while it handles this same message, so the result is looked at afterwards.
            Coop.Later(() =>
            {
                if (!Coop.IsPlayer(to)) { Log.Line(to.Name + " did not become a player, so the accounts of " + from.Name + " stay where they are."); return; }
                int count = Ledger.Foreign == null ? Ledger.Move(from.StringId, to.StringId) : 0;
                if (count > 0) Log.Line(count + " accounts and loans went from " + from.Name + " to " + to.Name + ".");
                Joined player = Coop.Players().FirstOrDefault(p => p.Hero == to);
                if (player != null) News(player, count > 0 ? new List<string> { "You have inherited the bank accounts and debts of " + from.Name + "." } : new List<string>(), null);
            }, "heir");
        }
    }
}
