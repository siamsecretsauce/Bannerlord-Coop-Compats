using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using DismembermentCoopCompat.Net;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace DismembermentCoopCompat
{
    /// <summary>
    /// In a Coop battle each soldier belongs to one PC. Only that PC gets the whole blow (weapon, place, direction), so only there the
    /// mod can work out a cut. The others are told that the man died, and the mod cuts nothing. This sends the finished decision of the
    /// owner's PC to the others, which make the same cut with their own copy of the mod.
    /// </summary>
    internal static class Mirror
    {
        private const long ViewEvery = 1500, ViewLasts = 6000, WaitAtMost = 5000;
        private const float Stretched = 1000f, Slack = 8f;

        private sealed class Battle
        {
            internal bool Started;
            internal float Far, Near;          // what this player chose
            internal long NextView;
            internal readonly long Token = BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0);
            internal readonly Dictionary<long, Viewer> Viewers = new Dictionary<long, Viewer>();
            internal readonly HashSet<object> Seen = new HashSet<object>(Same.One);
            internal readonly HashSet<Agent> Halved = new HashSet<Agent>();
            internal readonly List<Waits> Waiting = new List<Waits>();
            internal readonly SortedDictionary<string, int> Counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        }

        private sealed class Viewer { internal Vec3 At; internal float Far, Near; internal long Seen; }
        private sealed class Waits { internal DccInjury What; internal Guid Man; internal long Since; }

        private sealed class Same : IEqualityComparer<object>
        {
            internal static readonly Same One = new Same();
            bool IEqualityComparer<object>.Equals(object a, object b) { return ReferenceEquals(a, b); }
            int IEqualityComparer<object>.GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
        }

        private static readonly ConditionalWeakTable<object, Battle> Battles = new ConditionalWeakTable<object, Battle>();
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static object _current;
        private static int _errors, _lines;

        /// <summary>For tests: moves this module's clock.</summary>
        internal static long ClockOffset;
        private static long Now { get { return Clock.ElapsedMilliseconds + ClockOffset; } }

        internal static bool Off { get { return _errors >= 10; } }

        internal static void Failed(string where, Exception e)
        {
            e = e.GetBaseException();
            if (++_errors <= 3) Log.Line("error in " + where + ": " + e);
            if (_errors == 10) Log.Line("too many errors: this module does nothing more until the game is restarted. Cuts are then only seen by the player whose PC owns the man.");
        }

        private static Battle Of(object cleave)
        {
            Battle battle = Battles.GetValue(cleave, c => new Battle());
            if (!battle.Started)
            {
                battle.Started = true;
                _current = cleave;
                battle.Far = Mod.Far(cleave);
                battle.Near = Mod.Near(cleave);
                Coop.NewBattle();
                bool slow = Mod.SwitchOffSlowMotion(cleave), living = !Settings.LivingAmputations && Mod.SwitchOffLivingAmputations(cleave);
                if (Hidden(false)) Mod.SwitchOffGuts(cleave);
                Log.Line("co-op battle: cuts are shared with the other players." + (slow ? " The mod's slow motion is off." : "") + (living ? " Living amputations are off (see DismembermentCoopCompat.ini)." : ""));
            }
            return battle;
        }

        // ----- Every frame, around the mod's own -----

        internal static void Before(MissionBehavior cleave)
        {
            if (!Coop.InBattle)
            {
                // A town or a hideout's quiet part: nothing is shared there, but the clock still has to run alike.
                if (!ReferenceEquals(_current, cleave) && Coop.InSession) { _current = cleave; Mod.SwitchOffSlowMotion(cleave); Mod.SwitchOffLivingAmputations(cleave); }
                return;
            }
            Battle battle = Of(cleave);
            TakeViews(battle);
            if (!Mod.Running(cleave)) { Receive(cleave, battle, false); return; }
            Vec3 eye = cleave.Mission.Scene.LastFinalRenderCameraPosition;
            if (Now >= battle.NextView)
            {
                battle.NextView = Now + ViewEvery;
                Coop.Send(new DccView { Protocol = Coop.Protocol, Token = battle.Token, X = eye.x, Y = eye.y, Z = eye.z, Far = battle.Far, Near = battle.Near });
            }
            Share(cleave, battle, eye);
            Receive(cleave, battle, true);
        }

        internal static void After(MissionBehavior cleave)
        {
            Battle battle;
            if (!Coop.InBattle || !Battles.TryGetValue(cleave, out battle) || !Mod.Running(cleave)) return;
            Share(cleave, battle, cleave.Mission.Scene.LastFinalRenderCameraPosition);
        }

        // ----- Who is looking -----

        private static void TakeViews(Battle battle)
        {
            DccView view;
            while (Coop.Views.TryDequeue(out view))
            {
                if (view.Protocol != Coop.Protocol || view.Token == battle.Token || !Sane(view.X) || !Sane(view.Y) || !Sane(view.Z) || !Sane(view.Far) || !Sane(view.Near)) continue;
                Viewer viewer;
                if (!battle.Viewers.TryGetValue(view.Token, out viewer))
                {
                    if (battle.Viewers.Count >= 64) continue;
                    battle.Viewers[view.Token] = viewer = new Viewer();
                    Log.Line("another player sees cuts up to " + view.Far.ToString("0") + " m and wounds up to " + view.Near.ToString("0") + " m away.");
                }
                viewer.At = new Vec3(view.X, view.Y, view.Z);
                viewer.Far = view.Far; viewer.Near = view.Near; viewer.Seen = Now;
            }
            foreach (long gone in battle.Viewers.Where(v => Now - v.Value.Seen > ViewLasts).Select(v => v.Key).ToList()) battle.Viewers.Remove(gone);
        }

        private static bool Sane(float number) { return number > -100000f && number < 100000f; }

        private static bool SomeoneNear(Battle battle, Vec3 at, bool mark)
        {
            foreach (Viewer viewer in battle.Viewers.Values) if (viewer.At.Distance(at) <= (mark ? viewer.Near : viewer.Far) + Slack) return true;
            return false;
        }

        /// <summary>
        /// While the mod decides about a man that another player can see, its two distance settings are wide. It rolls and decides as
        /// usual then, and what is too far from this player is taken out again before it is made.
        /// </summary>
        internal static bool Stretch(object cleave, Agent man, out Vec2 before)
        {
            before = Vec2.Zero;
            Battle battle;
            if (man == null || !Coop.InBattle || !Battles.TryGetValue(cleave, out battle) || battle.Viewers.Count == 0) return false;
            Vec3 at = man.Position;
            bool far = SomeoneNear(battle, at, false), near = Settings.WoundsAndDents && SomeoneNear(battle, at, true);
            if (!far && !near) return false;
            before = new Vec2(Mod.Far(cleave), Mod.Near(cleave));
            Mod.Reach(cleave, far ? Math.Max(Stretched, before.x) : before.x, near ? Math.Max(Stretched, before.y) : before.y);
            return true;
        }

        // ----- From this PC -----

        private static void Share(MissionBehavior cleave, Battle battle, Vec3 eye)
        {
            List<object> decided = Mod.Decided(cleave, true);
            if (decided.Count == 0) return;
            foreach (object job in decided)
            {
                if (!battle.Seen.Add(job)) continue;
                Agent man = Mod.ManOf(job);
                if (man == null) continue;
                bool mark = Mod.IsMark(job);
                Vec3 at = man.Position;
                if ((!mark || Settings.WoundsAndDents) && SomeoneNear(battle, at, mark)) Tell(battle, job, man);
                if (Hidden(mark) || !man.IsMainAgent && at.Distance(eye) > (mark ? battle.Near : battle.Far))
                {
                    Mod.TakeOut(cleave, job);
                    Count(battle, "only for others");
                }
            }
        }

        // Who lives on without a limb really has lost it, so that is always shown.
        private static bool Hidden(bool mark) { return mark ? !Settings.ShowWounds : !Settings.ShowCuts && !Settings.LivingAmputations; }

        private static void Tell(Battle battle, object job, Agent man)
        {
            Shape kind;
            Agent by;
            bool living;
            byte[] data = Mod.Write(job, out kind, out by, out living);
            if (data == null) return;
            if (kind == Shape.Cut) battle.Halved.Add(man);
            Tell(battle, kind, man, by, living, data);
        }

        private static void Tell(Battle battle, Shape kind, Agent man, Agent by, bool living, byte[] data)
        {
            Guid id = Coop.IdOf(man);
            if (id == Guid.Empty || !Coop.IsMine(id)) { Count(battle, "not ours to tell"); return; }
            Coop.Send(new DccInjury { Protocol = Coop.Protocol, Kind = (int)kind, Man = id.ToByteArray(), By = Coop.IdOf(by).ToByteArray(), Living = living, Data = data });
            Count(battle, "sent " + kind);
            Say("sent: " + kind + " of " + Short(id));
        }

        /// <summary>Spilt guts have no job. A man who was cut is left out: his cut spills them on every PC by itself.</summary>
        internal static void GutsSpilt(Agent man, Agent by)
        {
            if (Off) return;
            try
            {
                Battle battle;
                if (_receiving || _current == null || man == null || !Coop.InBattle || !Battles.TryGetValue(_current, out battle) || battle.Halved.Contains(man)) return;
                if (SomeoneNear(battle, man.Position, false)) Tell(battle, Shape.Guts, man, by, false, null);
            }
            catch (Exception e) { Failed("spilt guts", e); }
        }

        // ----- From the others -----

        private static bool _receiving;

        private static void Receive(MissionBehavior cleave, Battle battle, bool running)
        {
            Coop.Arrived arrived;
            while (Coop.Injuries.TryDequeue(out arrived))
            {
                DccInjury what = arrived.Injury;
                if (what.Protocol != Coop.Protocol || what.Man == null || what.Man.Length != 16) { Count(battle, "dropped: unreadable"); continue; }
                var id = new Guid(what.Man);
                if (!Coop.MayDecide(arrived.From, id)) { Count(battle, "dropped: not the owner"); continue; }
                battle.Waiting.Add(new Waits { What = what, Man = id, Since = Now });
            }
            if (!running || battle.Waiting.Count == 0) return;
            for (int i = 0; i < battle.Waiting.Count; i++)
            {
                Waits next = battle.Waiting[i];
                string why;
                try { why = Show(cleave, battle, next); }
                catch (Exception e) { why = "unreadable"; if (!Unreadable(e)) Failed("a cut from another player", e); }
                if (why == "not yet" && Now - next.Since <= WaitAtMost) continue;
                battle.Waiting.RemoveAt(i--);
                if (why == "not yet") why = "he never fell here";
                Count(battle, why == null ? "shown " + (Shape)next.What.Kind : "dropped: " + why);
                Say((why == null ? "shown: " : "not shown, " + why + ": ") + (Shape)next.What.Kind + " of " + Short(next.Man) + ", " + (Now - next.Since) + " ms after it came");
            }
        }

        // A broken message is the sender's fault. It must not count towards switching this module off.
        private static bool Unreadable(Exception e) { return e is System.IO.IOException || e is System.IO.InvalidDataException || e is FormatException; }

        private static string Show(MissionBehavior cleave, Battle battle, Waits next)
        {
            Agent man = Coop.ManOf(next.Man);
            // The message can be quicker than the man himself or his death.
            if (man == null || !next.What.Living && man.IsActive()) return "not yet";
            var kind = (Shape)next.What.Kind;
            bool mark = kind == Shape.Wound || kind == Shape.Dent;
            if (mark && !Settings.WoundsAndDents) return "switched off";
            if (Hidden(mark)) return "this player doesn't want to see it";
            if (!man.IsMainAgent && man.Position.Distance(cleave.Mission.Scene.LastFinalRenderCameraPosition) > (mark ? battle.Near : battle.Far)) return "too far away";
            Agent by = next.What.By != null && next.What.By.Length == 16 ? Coop.ManOf(new Guid(next.What.By)) : null;
            _receiving = true;
            try { return Mod.Queue(cleave, kind, man, by, next.What.Living, next.What.Data, cleave.Mission.CurrentTime, Stopwatch.GetTimestamp(), made => battle.Seen.Add(made)); }
            finally { _receiving = false; }
        }

        // ----- For the log -----

        private static void Count(Battle battle, string what)
        {
            int so;
            battle.Counts.TryGetValue(what, out so);
            battle.Counts[what] = so + 1;
        }

        private static string Short(Guid id) { return id.ToString("N").Substring(0, 8); }

        private static void Say(string text) { if (_lines++ < 400) Log.Line(text); else if (_lines == 401) Log.Line("(no more single lines)"); }

        internal static void Ended(object cleave)
        {
            Battle battle;
            if (!Battles.TryGetValue(cleave, out battle)) return;
            Log.Line("end of the battle: " + (battle.Counts.Count == 0 ? "nothing was shared" : string.Join(", ", battle.Counts.Select(c => c.Key + " " + c.Value))) + "; other players seen at the end: " + battle.Viewers.Count);
            Battles.Remove(cleave);
            if (ReferenceEquals(_current, cleave)) _current = null;
        }
    }
}
