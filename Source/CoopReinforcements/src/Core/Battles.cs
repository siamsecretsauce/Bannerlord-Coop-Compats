using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace CoopReinforcements
{
    /// <summary>
    /// Watches the field battles of players. Parties on the map that could help one of the sides set out, and join when they would have
    /// arrived. From then on everything is Coop's: it sends their soldiers to the PC that runs the battle, which brings them in.
    /// </summary>
    internal static class Battles
    {
        private sealed class Coming
        {
            internal MobileParty Party;
            internal BattleSideEnum Side;
            internal double At;
        }

        private sealed class Watched
        {
            internal string Id;
            internal MapEvent Battle;
            internal double NextLook;
            internal Settings Settings;
            internal readonly HashSet<MobileParty> Asked = new HashSet<MobileParty>();
            internal readonly List<Coming> Coming = new List<Coming>();
            internal readonly int[] Joined = new int[2];
        }

        /// <summary>Only for the log: what a party had when it joined, to compare after the battle.</summary>
        private sealed class Came
        {
            internal string Battle;
            internal MapEvent Where;
            internal MobileParty Party;
            internal string Name, Had;
        }

        private static readonly List<Watched> All = new List<Watched>();
        private static readonly List<Came> Joined = new List<Came>();
        private static Random _dice = new Random();
        private static Campaign _campaign;
        private static double _next;

        /// <summary>Real seconds. Replaced in tests, like the dice and the distance.</summary>
        internal static Func<double> Seconds = () => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        internal static Func<double> Dice = () => _dice.NextDouble();
        internal static Func<MobileParty, MobileParty, float, float> Way = Distance;

        internal static void Tick()
        {
            double now = Seconds();
            if (now < _next) return;
            _next = now + 1;
            if (!ReferenceEquals(_campaign, Campaign.Current)) { _campaign = Campaign.Current; All.Clear(); Joined.Clear(); lock (Coop.Decided) Coop.Decided.Clear(); }
            if (_campaign == null || !_campaign.GameStarted || _campaign.MapEventManager == null || !Coop.IsServer) return;
            // Coop would swallow an error in there, so it is counted here.
            Coop.OnGameThread(() => Entry.Guard(() => Look(now)));
        }

        internal static void Look(double now)
        {
            List<MapEvent> battles = _campaign.MapEventManager.MapEvents.ToList();
            for (int i = All.Count - 1; i >= 0; i--)
            {
                Watched w = All[i];
                if (battles.Contains(w.Battle) && Fits(w.Battle) && Coop.Running(w.Battle) == w.Id) continue;
                All.RemoveAt(i);
                if (w.Coming.Count > 0) Log.Line("battle " + w.Id + " is over or has no host; " + w.Coming.Count + " parties turn back.");
            }
            foreach (MapEvent battle in battles)
            {
                if (!Fits(battle) || All.Any(w => w.Battle == battle)) continue;
                string id = Coop.Running(battle);
                if (id == null) continue;
                var watched = new Watched { Id = id, Battle = battle, Settings = Settings.Now() };
                All.Add(watched);
                Log.Line("battle " + id + " has started: " + Alive(battle.DefenderSide) + " defenders (" + Who(battle.DefenderSide) + "), " + Alive(battle.AttackerSide) + " attackers (" + Who(battle.AttackerSide) + ").");
            }
            foreach (Watched w in All)
            {
                if (now >= w.NextLook) { w.NextLook = now + 60; Ask(w, now); }
                foreach (Coming due in w.Coming.Where(c => now >= c.At).ToList())
                {
                    w.Coming.Remove(due);
                    Arrive(w, due);
                }
            }
            Afterwards();
        }

        /// <summary>A field battle on land with a player in it. Coop doesn't send help to other kinds either, and ships would need more than this.</summary>
        private static bool Fits(MapEvent battle)
        {
            return battle != null && !battle.IsFinalized && battle.BattleState == BattleState.None && battle.IsFieldBattle && !battle.IsNavalMapEvent && battle.MapEventSettlement == null
                && battle.DefenderSide != null && battle.AttackerSide != null && Parties(battle).Any(Coop.IsPlayers)
                && !Parties(battle).Any(p => p != null && p.IsCurrentlyUsedByAQuest);
        }

        private static IEnumerable<MobileParty> Parties(MapEvent battle)
        {
            return battle.DefenderSide.Parties.Concat(battle.AttackerSide.Parties).Where(p => p != null && p.Party != null).Select(p => p.Party.MobileParty).Where(p => p != null);
        }

        // ---- who sets out

        /// <summary>Every party is asked once in a battle. New ones may come near while the battle lasts.</summary>
        private static void Ask(Watched w, double now)
        {
            Settings s = w.Settings;
            if (s.Distance <= 0 || s.MostParties <= 0) return;
            MobileParty player = Parties(w.Battle).FirstOrDefault(Coop.IsPlayers);
            if (player == null) return;
            var near = new List<MobileParty>();
            float most = s.Distance * s.Distance;
            foreach (MobileParty party in MobileParty.All)
                if (!w.Asked.Contains(party) && party.Position.DistanceSquared(w.Battle.Position) <= most && Free(party, s)) near.Add(party);
            foreach (MobileParty party in near)
            {
                BattleSideEnum side = SideOf(w.Battle, party);
                if (side == BattleSideEnum.None) continue;
                w.Asked.Add(party);
                MapEventSide helped = w.Battle.GetMapEventSide(side);
                bool withPlayer = helped.Parties.Any(p => p.Party != null && Coop.IsPlayers(p.Party.MobileParty));
                bool family = withPlayer && party.ActualClan != null && helped.Parties.Any(p => p.Party != null && Coop.IsPlayers(p.Party.MobileParty) && p.Party.MobileParty.ActualClan == party.ActualClan);
                if (!family && Dice() * 100 >= (withPlayer ? s.ChanceForPlayers : s.ChanceForEnemies)) continue;
                float way = Way(party, player, s.Distance);
                if (way < 0 || way > s.Distance) continue;
                double delay = s.Delay(way, party.Speed, Dice());
                w.Coming.Add(new Coming { Party = party, Side = side, At = now + delay });
                Log.Line("battle " + w.Id + ": " + party.Name + " of " + Faction(party) + " (" + Men(party) + ") sets out for the " + side.ToString().ToLowerInvariant() + "s, " + way.ToString("0") + " away, there in " + delay.ToString("0") + " s.");
            }
        }

        private static bool Free(MobileParty party, Settings s)
        {
            if (party == null || party.Party == null || !party.IsActive || party.IsMainParty || Coop.IsPlayers(party)) return false;
            if (party.MapEvent != null || party.SiegeEvent != null || party.BesiegedSettlement != null || party.AttachedTo != null) return false;
            if (party.IsCurrentlyAtSea || party.IsInRaftState || party.IsTransitionInProgress) return false;
            if (party.ShouldBeIgnored || party.IsDisbanding || party.IsCurrentlyUsedByAQuest || party.Ai == null || party.Ai.IsDisabled) return false;
            // An army whose leader or member is a player follows that player.
            if (party.Army != null && (party.Army.LeaderParty != party || party.Army.Parties.Any(Coop.IsPlayers))) return false;
            if (party.Party.NumberOfHealthyMembers < 1) return false;
            if (party.CurrentSettlement != null)
            {
                Settlement place = party.CurrentSettlement;
                if (!s.FromSettlements || !party.IsLordParty || !(place.IsTown || place.IsCastle || place.IsVillage) || place.SiegeEvent != null || place.Party.MapEvent != null) return false;
            }
            if (party.IsGarrison || party.IsMilitia) return false;
            if (party.IsLordParty || party.IsPatrolParty) return true;
            if (party.IsBandit) return s.Bandits && !party.IsBanditBossParty;
            if (party.IsCaravan) return s.Caravans;
            if (party.IsVillager) return s.Villagers;
            return party.ShouldJoinPlayerBattles;
        }

        /// <summary>The game's own rule: at peace with everyone on one side and at war with everyone on the other.</summary>
        private static BattleSideEnum SideOf(MapEvent battle, MobileParty party)
        {
            bool attacker = false, defender = false;
            Coop.WithOpenWindow(battle, () =>
            {
                attacker = battle.CanPartyJoinBattle(party.Party, BattleSideEnum.Attacker);
                defender = battle.CanPartyJoinBattle(party.Party, BattleSideEnum.Defender);
            });
            return attacker == defender ? BattleSideEnum.None : attacker ? BattleSideEnum.Attacker : BattleSideEnum.Defender;
        }

        private static float Distance(MobileParty party, MobileParty to, float most)
        {
            float way, land;
            return DistanceHelper.FindClosestDistanceFromMobilePartyToMobileParty(party, to, MobileParty.NavigationType.Default, most, out way, out land) ? way : -1;
        }

        // ---- who arrives

        private static void Arrive(Watched w, Coming c)
        {
            string why = Hindered(w, c);
            if (why != null) { Log.Line("battle " + w.Id + ": " + c.Party.Name + " doesn't come: " + why + "."); return; }
            int men = Men(c.Party);
            MapEventSide side = w.Battle.GetMapEventSide(c.Side);
            if (c.Party.CurrentSettlement != null) LeaveSettlementAction.ApplyForParty(c.Party);
            Coop.WithOpenWindow(w.Battle, () => Coop.Join(side, c.Party));
            if (c.Party.MapEvent != w.Battle) { Log.Line("battle " + w.Id + ": " + c.Party.Name + " was turned away by Coop."); return; }
            w.Joined[(int)c.Side]++;
            Log.Line("battle " + w.Id + ": " + c.Party.Name + " of " + Faction(c.Party) + " joins the " + c.Side.ToString().ToLowerInvariant() + "s with " + men + " men.");
            Remember(w, c.Party);
            if (c.Party.Army != null && c.Party.Army.LeaderParty == c.Party) foreach (MobileParty member in c.Party.AttachedParties) Remember(w, member);
            if (!w.Settings.Messages) return;
            try { Coop.Tell(w.Battle, c.Party.Name + " arrives with " + men + " men to help the " + (c.Side == BattleSideEnum.Attacker ? "attackers." : "defenders.")); }
            catch (Exception e) { Log.Once("tell", "the players can't be told: " + e.GetBaseException().Message); }
        }

        // ---- for the log: who they were, and what became of them

        private static void Remember(Watched w, MobileParty party)
        {
            Joined.Add(new Came { Battle = w.Id, Where = w.Battle, Party = party, Name = Safe(() => party.Name.ToString()), Had = Troops(party) });
        }

        // A line in the log is never worth an error in a battle.
        private static string Safe(Func<string> text) { try { return text() ?? "?"; } catch (Exception) { return "?"; } }

        private static void Afterwards()
        {
            for (int i = Joined.Count - 1; i >= 0; i--)
            {
                Came h = Joined[i];
                if (h.Party.IsActive && h.Party.MapEvent == h.Where && !h.Where.IsFinalized) continue;
                Joined.RemoveAt(i);
                Log.Line("after battle " + h.Battle + ": " + h.Name + " came with " + h.Had + "; " + (h.Party.IsActive ? "now " + Troops(h.Party) : "the party no longer exists") + ".");
            }
        }

        private static string Troops(MobileParty party)
        {
            return Safe(() =>
            {
                int all = party.MemberRoster.TotalManCount, wounded = party.MemberRoster.TotalWounded;
                return (all - wounded) + " healthy, " + wounded + " wounded, " + (party.PrisonRoster == null ? 0 : party.PrisonRoster.TotalManCount) + " prisoners";
            });
        }

        private static string Faction(MobileParty party) { return Safe(() => party.MapFaction == null || party.MapFaction.Name == null ? "no faction" : party.MapFaction.Name.ToString()); }

        private static string Who(MapEventSide side)
        {
            return Safe(() => string.Join(", ", side.Parties.Where(p => p != null && p.Party != null).Select(p => p.Party.MobileParty == null ? p.Party.Name.ToString() : p.Party.MobileParty.Name + " of " + Faction(p.Party.MobileParty))));
        }

        private static string Hindered(Watched w, Coming c)
        {
            if (!Free(c.Party, w.Settings)) return "it has something else to do by now";
            if (SideOf(w.Battle, c.Party) != c.Side) return "it has changed its mind about who is its enemy";
            if (w.Joined[(int)c.Side] >= w.Settings.MostParties) return "enough others have come";
            int own = Alive(w.Battle.GetMapEventSide(c.Side)), others = Alive(w.Battle.GetMapEventSide(c.Side == BattleSideEnum.Attacker ? BattleSideEnum.Defender : BattleSideEnum.Attacker));
            // A side without soldiers has lost, even if the players' PC hasn't said so yet. Joining now would only mean being captured.
            if (own < 1 || others < 1) return "the battle is as good as over";
            own += Men(c.Party);
            if (own * 100f < w.Settings.LeastShare * (own + others)) return "it would be hopeless";
            return null;
        }

        private static int Men(MobileParty party)
        {
            return party.Party.NumberOfHealthyMembers + (party.Army != null && party.Army.LeaderParty == party ? party.AttachedParties.Sum(p => p.Party.NumberOfHealthyMembers) : 0);
        }

        /// <summary>Who can still fight. Coop reports every fallen soldier to the server while the battle lasts.</summary>
        private static int Alive(MapEventSide side)
        {
            int alive = 0;
            foreach (MapEventParty party in side.Parties)
            {
                FlattenedTroopRoster troops = party.Troops;
                if (troops != null) { foreach (FlattenedTroopRosterElement man in troops) if (!man.IsKilled && !man.IsWounded && !man.IsRouted) alive++; }
                else if (party.Party != null) alive += party.Party.NumberOfHealthyMembers;
            }
            return alive;
        }
    }
}
