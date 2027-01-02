using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Common.Messaging;
using Common.Network;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using XorberaxCoopCompat.Net;

namespace XorberaxCoopCompat
{
    /// <summary>
    /// A player's side. It never changes gold, balances or experience. It sends one request at a time, waits for the answer and shows
    /// what the server says. A request without an answer is never sent again: the current state is asked for instead.
    /// </summary>
    internal sealed class Client
    {
        internal const string TrainMenu = "town_arena_train_troops_wait", WorkMenu = "village_work_wait", LectureMenu = "scholar_lecture_attend_wait", BankMenu = "bank_account";
        private const double AnswerSeconds = 15;

        private static Client _running;
        private static INetwork _network;
        private static Campaign _campaign;
        private static long _session;
        private static int _number, _unanswered, _away;
        private static double _nextHello, _nextLook;
        private static XcRequest _pending;
        private static double _pendingSince;
        private static object _pendingData;
        private static XcReply _state;
        private static int _busy;

        /// <summary>Real seconds. Replaced in tests.</summary>
        internal static Func<double> Seconds = () => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

        /// <summary>Set when something needed is missing. Everything then stays blocked in co-op.</summary>
        internal static string Broken;

        internal static Rules Rules { get; private set; }

        /// <summary>True on a player's PC in a co-op session. In single player the mod is left completely alone.</summary>
        internal static bool InSession
        {
            get
            {
                try { return !Coop.IsServer && Coop.Network() != null; }
                catch (Exception e)
                {
                    Broken = "this Coop version is not supported";
                    Log.Once("session", "Coop can't be used, so the mod's campaign features stay blocked: " + e.GetBaseException().Message);
                    return true;
                }
            }
        }

        /// <summary>Why nothing can be done right now, or null.</summary>
        internal static string Blocked(string feature)
        {
            if (Broken != null) return "Closed: Xorberax Coop Compat doesn't work here (" + Broken + ").";
            if (_state == null || Rules == null)
                return _unanswered >= 3 ? "Closed: the server doesn't answer. It needs the Xorberax Coop Compat module too." : "Closed: waiting for the server.";
            return Rules.On(feature) ? null : "Closed: this is switched off on the server.";
        }

        internal static XcAccount AccountAt(Settlement town)
        {
            return _state == null || _state.Accounts == null || town == null ? null : _state.Accounts.FirstOrDefault(a => a.Town == town.StringId);
        }

        internal static bool HadLecture(Settlement town) { return _state != null && _state.Lectures != null && _state.Lectures.Contains(town.StringId); }

        internal static void Listen()
        {
            if (_running != null) return;
            var client = new Client();
            MessageBroker.Instance.Subscribe<XcReply>(client.Receive);
            _running = client;
        }

        private static void Reset()
        {
            _session = BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0);
            _number = _unanswered = _busy = _away = 0;
            _nextHello = _nextLook = 0;
            _pending = null;
            _pendingData = null;
            _state = null;
            Rules = null;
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
            if (network == null || _campaign == null || Broken != null || NoCharacter || MobilePartyMissing()) return;

            if (_pending != null && now - _pendingSince > AnswerSeconds)
            {
                _pending = null;
                _pendingData = null;
                bool had = _state != null;
                _state = null;
                _nextHello = 0;
                _unanswered = 0;
                if (had) Tell("The server has not answered. Your request is not sent again. Your real balance will be shown as soon as the server answers.", true);
            }
            if (_state == null && now >= _nextHello)
            {
                // 5 seconds apart at first, then less often. Joining can take a while.
                _nextHello = now + (_unanswered < 6 ? 5 : 30);
                if (++_unanswered == 4) Log.Line("the server has not answered yet. It needs this module too.");
                network.SendAll(New(Ask.Hello, null));
            }
            if (_state == null) return;
            ShowWaitingTimes();
            WatchMenu();
        }

        private static bool MobilePartyMissing() { return Campaign.Current.MainParty == null; }

        private static XcRequest New(int kind, Settlement place)
        {
            return new XcRequest { Protocol = Server.Protocol, Session = _session, Number = ++_number, Kind = kind, Town = place == null ? "" : place.StringId };
        }

        /// <summary>Sends a request, unless the last one has not been answered yet.</summary>
        internal static bool Send(string feature, int kind, Settlement place, int amount, string lecture, List<string> people, object data)
        {
            string blocked = Blocked(feature);
            if (blocked == null && _pending != null) blocked = "The server is still working on your last request.";
            INetwork network = Coop.Network();
            if (blocked == null && network == null) blocked = "You are not connected.";
            if (blocked != null) { Tell(blocked, true); return false; }
            XcRequest request = New(kind, place);
            XcAccount account = AccountAt(place);
            request.Amount = amount;
            request.Revision = account == null ? 0 : account.Revision;
            request.Lecture = lecture;
            request.People = people;
            _pending = request;
            _pendingSince = Seconds();
            _pendingData = data;
            network.SendAll(request);
            return true;
        }

        private void Receive(MessagePayload<XcReply> payload)
        {
            XcReply reply = payload.What;
            if (reply != null && !Coop.IsServer) Coop.OnGameThread(() => Apply(reply), "answer");
        }

        private static void Apply(XcReply reply)
        {
            if (reply.Session != _session || Campaign.Current == null) return;
            if (reply.Code == Answer.WrongVersion || reply.Protocol != Server.Protocol)
            {
                Broken = "the server has another version of it";
                Log.Line("the server has another version of this module, so everything stays closed.");
                return;
            }
            bool first = _state == null, mine = _pending != null && reply.Number == _pending.Number && reply.Kind == _pending.Kind;
            object data = _pendingData;
            if (mine) { _pending = null; _pendingData = null; }
            _unanswered = 0;
            _state = reply;
            Rules = Rules.Parse(reply.Rules);
            if (first) Log.Line("connected to the server's module. Accounts and loans: " + (reply.Accounts == null ? 0 : reply.Accounts.Count) + ".");

            object bank = Xorberax.Behaviour(Xorberax.Bank);
            if (bank != null) Xorberax.ShowAccounts(bank, reply.Accounts ?? new List<XcAccount>(), Rules);
            ShowWaitingTimes();
            if (reply.Lines != null) foreach (string line in reply.Lines) Tell(line, reply.Code != Answer.Ok);
            if (!string.IsNullOrEmpty(reply.Alert))
                InformationManager.ShowInquiry(new InquiryData("Loan payment overdue", reply.Alert, true, false, "OK", "", () => InformationManager.HideInquiry(), null), true);

            string menu = Menu();
            if (mine && reply.Code == Answer.Ok) Begin(reply.Kind, data);
            else if (menu == WorkMenu && mine && reply.Kind == Ask.Work) GameMenu.SwitchToMenu("village");
            if (_busy != 0 && reply.Busy != _busy)
            {
                // Over, also when the server ended it. Leave its waiting menu if it is still open.
                int ended = _busy;
                _busy = 0;
                string open = Menu();
                if (ended == Ask.Lecture && open == LectureMenu) GameMenu.SwitchToMenu("town");
                if (ended == Ask.Train && open == TrainMenu) GameMenu.SwitchToMenu("town_arena");
                if (ended == Ask.Work && open == WorkMenu) GameMenu.SwitchToMenu("village");
            }
            if (mine && reply.Kind == Ask.Lecture && reply.Code != Answer.Ok && menu == "scholar") GameMenu.SwitchToMenu("town");
            if (menu == BankMenu) GameMenu.SwitchToMenu(BankMenu);
            else if (first && (menu == "town" || menu == "village")) GameMenu.SwitchToMenu(menu);
        }

        /// <summary>The server agreed to a lecture, training or work: only now the mod's own waiting menu opens.</summary>
        private static void Begin(int kind, object data)
        {
            if (kind != Ask.Lecture && kind != Ask.Train && kind != Ask.Work) return;
            _busy = kind;
            _away = 0;
            try
            {
                if (kind == Ask.Lecture)
                {
                    object scholars = Xorberax.Behaviour(Xorberax.Scholars);
                    var lecture = (KeyValuePair<Offer, List<string>>)data;
                    Xorberax.Set(Xorberax.Scholars, scholars, "_lectureSkillId", lecture.Key.Skill);
                    Xorberax.Set(Xorberax.Scholars, scholars, "_heroIdsOfLectureAttendees", lecture.Value);
                    Xorberax.Set(Xorberax.Scholars, scholars, "_lectureExperienceGainPerAttendee", lecture.Key.Xp);
                    Xorberax.Set(Xorberax.Scholars, scholars, "_startTimeOfLecture", CampaignTime.Now);
                    Xorberax.Set(Xorberax.Scholars, scholars, "_lectureDurationInHours", lecture.Key.Hours);
                    Xorberax.Call(Xorberax.Scholars, scholars, "UpdateMenuTextVariables");
                    GameMenu.SwitchToMenu(LectureMenu);
                }
                else if (kind == Ask.Train)
                {
                    Xorberax.Set(Xorberax.Training, Xorberax.Behaviour(Xorberax.Training), "_isTraining", true);
                    GameMenu.SwitchToMenu(TrainMenu);
                }
                else
                {
                    object work = Xorberax.Behaviour(Xorberax.Work);
                    Xorberax.Set(Xorberax.Work, work, "_isWorking", true);
                    Xorberax.Set(Xorberax.Work, work, "_lastSettlementWorkedAt", Settlement.CurrentSettlement);
                    if (Menu() != WorkMenu) GameMenu.SwitchToMenu(WorkMenu);
                }
            }
            catch (Exception e) { Log.Line("the waiting menu could not be opened: " + e.GetBaseException()); }
        }

        /// <summary>Keeps the mod's own counters, which its menus show, in step with the server.</summary>
        private static void ShowWaitingTimes()
        {
            try
            {
                object training = Xorberax.Behaviour(Xorberax.Training);
                if (training != null)
                {
                    Xorberax.Set(Xorberax.Training, training, "_trainingCooldownHoursRemaining", HoursUntil(_state.TrainAgain));
                    Xorberax.Set(Xorberax.Training, training, "_trainingHoursRemaining", _state.Busy == Ask.Train ? _state.BusyHoursLeft : 0);
                    if (_state.Busy != Ask.Train) Xorberax.Set(Xorberax.Training, training, "_isTraining", false);
                }
                object work = Xorberax.Behaviour(Xorberax.Work);
                if (work != null)
                {
                    bool working = _state.Busy == Ask.Work;
                    if (!working) Xorberax.Set(Xorberax.Work, work, "_isWorking", false);
                    Xorberax.Set(Xorberax.Work, work, "_hoursRemainingUntilShiftFinished", working ? _state.BusyHoursLeft : Rules.Int("HoursInShift"));
                    Xorberax.Set(Xorberax.Work, work, "_hoursRemainingUntilAbleToWork", HoursUntil(_state.WorkAgain));
                    if (!working) Xorberax.Set(Xorberax.Work, work, "_lastSettlementWorkedAt", string.IsNullOrEmpty(_state.WorkTown) ? null : Settlement.Find(_state.WorkTown));
                }
            }
            catch (Exception e) { Log.Once("counters", "the mod's waiting times can't be shown: " + e.GetBaseException().Message); }
        }

        private static int HoursUntil(double time) { return (int)Math.Max(0, Math.Ceiling((time - Clock.Now) / Clock.Hour)); }

        /// <summary>
        /// Leaving a waiting menu by any way means stopping, so the server is told. This doesn't rely on the mod's own small methods for
        /// it, which the game may have compiled into others.
        /// </summary>
        private static void WatchMenu()
        {
            if (_pending != null) return;
            string menu = Menu();
            if (_busy == 0)
            {
                // The mod opened the working menu by itself. Ask the server now, or close it again.
                if (menu == WorkMenu && !Send("EnableHonestWorkMod", Ask.Work, Settlement.CurrentSettlement, 0, null, null, null)) GameMenu.SwitchToMenu("village");
                return;
            }
            string expected = _busy == Ask.Lecture ? LectureMenu : _busy == Ask.Train ? TrainMenu : WorkMenu;
            if (menu == expected) { _away = 0; return; }
            if (++_away < 3) return;
            _away = 0;
            _pending = New(Ask.Stop, Settlement.CurrentSettlement);
            _pendingSince = Seconds();
            Coop.Network().SendAll(_pending);
        }

        /// <summary>The mod's lecture menu reached its end.</summary>
        internal static void LectureOver()
        {
            GameMenu.SwitchToMenu("town");
            if (_busy != Ask.Lecture) return;
            _busy = 0;
            if (_pending != null) return; // the server finishes it by itself within the hour
            _pending = New(Ask.LectureDone, Settlement.CurrentSettlement);
            _pendingSince = Seconds();
            Coop.Network().SendAll(_pending);
        }

        internal static bool InScholarMenu { get { return Menu() == "scholar"; } }

        private static string Menu()
        {
            MenuContext context = Campaign.Current.CurrentMenuContext;
            return context == null || context.GameMenu == null ? null : context.GameMenu.StringId;
        }

        internal static void Tell(string text, bool warning)
        {
            InformationManager.DisplayMessage(new InformationMessage(text, warning ? Colors.Red : Colors.White));
        }
    }
}
