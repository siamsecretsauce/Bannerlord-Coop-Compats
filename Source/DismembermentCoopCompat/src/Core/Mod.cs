using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace DismembermentCoopCompat
{
    /// <summary>
    /// Everything this module knows about Cleave Dismemberment 2.0.0, looked up by name once. If any of it isn't there, nothing is
    /// patched. The mod keeps what it has decided in lists of jobs and works them off later; those jobs are what the players share.
    /// </summary>
    internal static class Mod
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        private static Assembly _dll;
        private static string _missing;

        internal static Type Cleave, Blow, Job, CrushJob, SplitJob, WoundJob, DentJob, Body, LostHand, LostLeg;
        private static Type _cut, _limb, _woundOrder, _dentOrder, _splitOrder, _smash;

        // The battle logic
        private static FieldInfo _config, _ready, _over, _jobs, _job, _parked, _started, _crushJobs, _splitJobs, _split, _woundJobs, _wound, _dentJobs, _dent;
        // Its settings for this battle
        private static FieldInfo _enabled, _distance, _markDistance, _slowMotion, _living, _livingLegs, _perSecond, _otherMods, _guts, _gash;
        // Jobs
        private static FieldInfo _jobBlow, _jobSince, _blowBody, _blowCut, _blowOld, _blowAttacker, _blowLiving, _blowTime, _blowTicks, _blowTold, _blowByPlayer, _blowByCompanion, _blowBySide, _blowHero, _blowPlayer, _blowThrow, _blowPart;
        private static FieldInfo _crushBody, _crushBy, _crushTime, _crushBorn, _crushSmash;
        private static FieldInfo _splitMan, _splitBlow, _splitBorn, _splitTime, _splitOrderOf, _orderChest, _orderAt, _orderSwing, _orderBlade, _orderForce, _orderWhat, _orderThrow;
        private static FieldInfo _woundMan, _woundBy, _woundBody, _woundOrderOf, _woundBone, _woundBorn, _woundTime, _woundArtery, _woundAt;
        private static FieldInfo _dentMan, _dentBy, _dentBody, _dentOrderOf, _dentBone, _dentBorn, _dentTime, _dentAt;
        private static FieldInfo _bodyAgent, _cutLimb, _cutAt, _cutTilt, _cutWay, _limbName, _limbArm, _handAgent, _legAgent;
        private static PropertyInfo _rig;
        private static MethodInfo _bone, _makeCut, _limbNamed, _woundOf, _dentOf, _readyBody, _noteHit, _tryDent, _nameDeath, _forceGuts;
        private static ConstructorInfo _newSplitOrder;
        private static EventInfo _gutsSpilt;

        internal static MethodInfo Tick, Hit, Removed, Decide, EndMission, Aftermath, LoseHand, LoseLeg, HandTick, LegTick;
        /// <summary>Methods that ask whether the attacker or the victim is "the player".</summary>
        internal static MethodInfo[] AskForThePlayer;

        // The numbers that go over the network, in this order.
        private static FieldInfo[] _sendBlow, _sendCut, _sendCrush, _sendSmash, _sendWound, _sendDent;

        /// <summary>Null, or the first thing that wasn't found.</summary>
        internal static string Find()
        {
            _missing = null;
            _dll = null;
            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies()) if (loaded.GetName().Name == "CleaveDismemberment") _dll = loaded;
            if (_dll == null) return "DLL in memory";
            try { Look(); }
            catch (Exception e) { if (_missing == null) _missing = "readable types (" + e.GetBaseException().Message + ")"; }
            return _missing;
        }

        private static void Look()
        {
            Cleave = T("CleaveDismemberment.Cleave");
            Type config = T("CleaveDismemberment.Config"), api = T("CleaveDismemberment.CleaveApi");
            Blow = T("CleaveDismemberment.Cleave+Blow"); Job = T("CleaveDismemberment.Cleave+Job"); CrushJob = T("CleaveDismemberment.Cleave+CrushJob");
            SplitJob = T("CleaveDismemberment.Cleave+SplitJob"); WoundJob = T("CleaveDismemberment.Cleave+WoundJob"); DentJob = T("CleaveDismemberment.Cleave+DentJob");
            Body = T("DismembermentTest.Body"); _cut = T("DismembermentTest.Cut"); _limb = T("DismembermentTest.Limb");
            LostHand = T("DismembermentTest.LostHand"); LostLeg = T("DismembermentTest.LostLeg");
            _woundOrder = T("DismembermentTest.Wound+Order"); _dentOrder = T("DismembermentTest.Dents+Order"); _splitOrder = T("DismembermentTest.Split+Order");
            _smash = T("CleaveDismemberment.Rules+Smash");

            _config = F(Cleave, "_config", config); _ready = F(Cleave, "_ready", typeof(bool)); _over = F(Cleave, "_over", typeof(bool));
            _jobs = F(Cleave, "_jobs", typeof(Queue<>).MakeGenericType(Job)); _job = F(Cleave, "_job", Job); _parked = F(Cleave, "_parked", Job);
            _started = F(Cleave, "_started", typeof(Queue<float>));
            _crushJobs = F(Cleave, "_crushJobs", typeof(List<>).MakeGenericType(CrushJob));
            _splitJobs = F(Cleave, "_splitJobs", typeof(List<>).MakeGenericType(SplitJob)); _split = F(Cleave, "_split", SplitJob);
            _woundJobs = F(Cleave, "_woundJobs", typeof(List<>).MakeGenericType(WoundJob)); _wound = F(Cleave, "_wound", WoundJob);
            _dentJobs = F(Cleave, "_dentJobs", typeof(List<>).MakeGenericType(DentJob)); _dent = F(Cleave, "_dent", DentJob);

            _enabled = F(config, "Enabled", typeof(bool)); _distance = F(config, "Distance", typeof(float)); _markDistance = F(config, "MarkDistance", typeof(float));
            _slowMotion = F(config, "SlowMotionMode", typeof(int)); _living = F(config, "LivingAmputations", typeof(bool)); _livingLegs = F(config, "LivingLegs", typeof(bool));
            _perSecond = F(config, "CutsPerSecond", typeof(int)); _otherMods = F(config, "OtherMods", typeof(bool));
            _guts = F(config, "GutSpills", typeof(bool)); _gash = F(config, "BellyGash", typeof(bool));

            _jobBlow = F(Job, "Blow", Blow); _jobSince = F(Job, "Since", typeof(float));
            _blowBody = F(Blow, "Body", Body); _blowCut = F(Blow, "Cut", _cut); _blowOld = F(Blow, "Old", typeof(bool)); _blowAttacker = F(Blow, "Attacker", typeof(Agent));
            _blowLiving = F(Blow, "Living", typeof(bool)); _blowTime = F(Blow, "Time", typeof(float)); _blowTicks = F(Blow, "Ticks", typeof(long)); _blowTold = F(Blow, "Told", typeof(string));
            _blowByPlayer = F(Blow, "ByPlayer", typeof(bool)); _blowByCompanion = F(Blow, "ByCompanion", typeof(bool)); _blowBySide = F(Blow, "ByPlayerSide", typeof(bool));
            _blowHero = F(Blow, "VictimIsHero", typeof(bool)); _blowPlayer = F(Blow, "Player", typeof(bool)); _blowThrow = F(Blow, "Throw", typeof(Vec3)); _blowPart = F(Blow, "Part", typeof(BoneBodyPartType));

            _crushBody = F(CrushJob, "Body", Body); _crushBy = F(CrushJob, "By", typeof(Agent)); _crushTime = F(CrushJob, "Time", typeof(float)); _crushBorn = F(CrushJob, "Born", typeof(float)); _crushSmash = F(CrushJob, "Smash", _smash);

            _splitMan = F(SplitJob, "Man", typeof(Agent)); _splitBlow = F(SplitJob, "Blow", Blow); _splitBorn = F(SplitJob, "Born", typeof(float)); _splitTime = F(SplitJob, "Time", typeof(float)); _splitOrderOf = F(SplitJob, "Order", _splitOrder);
            _orderChest = F(_splitOrder, "Chest", typeof(bool)); _orderAt = F(_splitOrder, "At", typeof(Vec3)); _orderSwing = F(_splitOrder, "Swing", typeof(Vec3)); _orderBlade = F(_splitOrder, "Blade", typeof(Vec3));
            _orderForce = F(_splitOrder, "Force", typeof(float)); _orderWhat = F(_splitOrder, "What", null); _orderThrow = F(_splitOrder, "Throw", typeof(Vec3));
            _newSplitOrder = _splitOrder.GetConstructor(Any, null, new[] { Body, typeof(bool), typeof(float), typeof(Vec3), typeof(Vec3), typeof(Vec3) }, null);
            Need(_newSplitOrder, "Split.Order constructor");

            _woundMan = F(WoundJob, "Man", typeof(Agent)); _woundBy = F(WoundJob, "By", typeof(Agent)); _woundBody = F(WoundJob, "Body", Body); _woundOrderOf = F(WoundJob, "Order", _woundOrder); _woundBone = F(WoundJob, "Bone", typeof(sbyte));
            _woundBorn = F(WoundJob, "Born", typeof(float)); _woundTime = F(WoundJob, "Time", typeof(float)); _woundArtery = F(WoundJob, "Artery", typeof(bool)); _woundAt = F(_woundOrder, "At", typeof(Vec3));
            _dentMan = F(DentJob, "Man", typeof(Agent)); _dentBy = F(DentJob, "By", typeof(Agent)); _dentBody = F(DentJob, "Body", Body); _dentOrderOf = F(DentJob, "Order", _dentOrder); _dentBone = F(DentJob, "Bone", typeof(sbyte));
            _dentBorn = F(DentJob, "Born", typeof(float)); _dentTime = F(DentJob, "Time", typeof(float)); _dentAt = F(_dentOrder, "At", typeof(Vec3));

            _bodyAgent = F(Body, "Agent", typeof(Agent)); _cutLimb = F(_cut, "Limb", _limb); _cutAt = F(_cut, "At", typeof(float)); _cutTilt = F(_cut, "Tilt", typeof(float)); _cutWay = F(_cut, "Way", typeof(float)); _limbName = F(_limb, "Name", typeof(string)); _limbArm = F(_limb, "Arm", typeof(bool));
            _handAgent = F(LostHand, "_agent", typeof(Agent)); _legAgent = F(LostLeg, "_agent", typeof(Agent));
            _rig = Body.GetProperty("Rig", Any); Need(_rig, "Body.Rig");
            Type bone = typeof(Func<HumanBone, sbyte>);
            _bone = M(Body, "Bone", typeof(HumanBone)); _makeCut = M(_cut, "Make", Body, _limb, typeof(float), typeof(float), typeof(float)); _limbNamed = M(_limb, "Named", typeof(string));
            _woundOf = M(_woundOrder, "Of", _rig.PropertyType, bone, typeof(sbyte), typeof(Vec3), typeof(string).MakeByRefType());
            _dentOf = M(_dentOrder, "Of", _rig.PropertyType, bone, typeof(sbyte), typeof(Vec3));

            Type agent = typeof(Agent), weapon = typeof(WeaponComponentData), yes = typeof(bool), blow = typeof(Blow).MakeByRefType(), hit = typeof(AttackCollisionData).MakeByRefType(), number = typeof(float);
            Tick = M(Cleave, "OnMissionTick", number);
            Hit = M(Cleave, "OnScoreHit", agent, agent, weapon, yes, yes, blow, hit, number, number, number);
            Removed = M(Cleave, "OnAgentRemoved", agent, agent, typeof(AgentState), typeof(KillingBlow));
            Decide = M(Cleave, "Decide", agent, Blow);
            EndMission = M(Cleave, "OnEndMissionInternal");
            Aftermath = M(Cleave, "Aftermath", agent, _limb);
            LoseLeg = M(Cleave, "OneLeg", agent, _limb, Blow);
            LoseHand = M(LostHand, "Lose", agent, _limb, LostHand.GetNestedType("AmputeeMode", Any), agent, yes);
            HandTick = M(LostHand, "Tick", number);
            LegTick = M(LostLeg, "Tick", number);
            _readyBody = M(Cleave, "Ready", agent, typeof(string).MakeByRefType());
            _noteHit = M(Cleave, "NoteHit", agent, agent, weapon, yes, yes, blow, hit, number);
            _tryDent = M(Cleave, "TryDent", agent, agent, weapon, yes, yes, blow, hit);
            _nameDeath = M(Cleave, "NameHisDeath", agent, agent, yes, blow, hit, Blow);
            _forceGuts = M(Cleave, "ForceGuts", agent, agent, typeof(Vec3?), typeof(Vec3?), typeof(string).MakeByRefType());
            _gutsSpilt = api.GetEvent("GutsSpilt", BindingFlags.Public | BindingFlags.Static); Need(_gutsSpilt, "CleaveApi.GutsSpilt");
            AskForThePlayer = new[]
            {
                M(Cleave, "Note", agent, agent, null, number, weapon, blow, hit, number),
                M(Cleave, "NoteCrush", agent, agent, weapon, yes, blow, hit, number),
                M(Cleave, "JawByBlunt", agent, agent, Body, _smash, typeof(Vec3), typeof(Vec3), typeof(Vec3), typeof(Action)),
                M(Cleave, "TryWound", agent, agent, weapon, yes, yes, blow, hit, number),
                _tryDent
            };

            _sendBlow = Fields(Blow, "Throw", "Part", "BloodIntensity", "SwingWorld", "Along");
            _sendCut = Fields(_cut, "At", "Tilt", "Way");
            _sendCrush = Fields(CrushJob, "At", "Way", "Throw", "Lies", "Force");
            _sendSmash = Fields(_smash, "Kind", "Weight", "SwingSpeed", "Handling", "Progress", "Closing", "Skill", "Helmet", "Past", "RelDamage");
            _sendWound = Fields(_woundOrder, "At", "Way", "Blade", "Shallow", "Force", "Stiff", "With", "Stab", "Wide", "Round", "Burnt", "Burst");
            _sendDent = Fields(_dentOrder, "At", "Way", "Lies", "Force", "With", "FootLong", "FootWide", "Dying", "Into", "Blood", "Nick", "Soft");
        }

        // ----- Looking up -----

        private static T Need<T>(T found, string what) where T : class
        {
            if (found != null) return found;
            if (_missing == null) _missing = what;
            throw new MissingMemberException(what);
        }

        private static Type T(string name) { return Need(_dll.GetType(name), name); }

        private static FieldInfo F(Type of, string name, Type type)
        {
            FieldInfo field = of.GetField(name, Any);
            return Need(field != null && (type == null || field.FieldType == type) ? field : null, of.Name + "." + name);
        }

        private static FieldInfo[] Fields(Type of, params string[] names) { return Array.ConvertAll(names, n => Need(Pack.Knows(F(of, n, null)), of.Name + "." + n)); }

        /// <summary>A null parameter type fits every type.</summary>
        private static MethodInfo M(Type of, string name, params Type[] types)
        {
            foreach (MethodInfo method in of.GetMethods(Any))
            {
                ParameterInfo[] has = method.GetParameters();
                if (method.Name != name || has.Length != types.Length) continue;
                bool fits = true;
                for (int i = 0; i < has.Length; i++) fits &= types[i] == null || has[i].ParameterType == types[i];
                if (fits) return method;
            }
            return Need<MethodInfo>(null, of.Name + "." + name);
        }

        // ----- The battle logic and its settings -----

        internal static bool Running(object cleave) { return (bool)_ready.GetValue(cleave) && !(bool)_over.GetValue(cleave) && (bool)_enabled.GetValue(_config.GetValue(cleave)); }

        internal static float Far(object cleave) { return (float)_distance.GetValue(_config.GetValue(cleave)); }
        internal static float Near(object cleave) { return (float)_markDistance.GetValue(_config.GetValue(cleave)); }

        internal static void Reach(object cleave, float far, float near)
        {
            object config = _config.GetValue(cleave);
            _distance.SetValue(config, far);
            _markDistance.SetValue(config, near);
        }

        /// <summary>Slow motion would slow down one player's clock only, together with every soldier that PC moves for the others.</summary>
        internal static bool SwitchOffSlowMotion(object cleave)
        {
            object config = _config.GetValue(cleave);
            bool was = (int)_slowMotion.GetValue(config) != 0;
            _slowMotion.SetValue(config, 0);
            return was;
        }

        internal static bool SwitchOffLivingAmputations(object cleave)
        {
            object config = _config.GetValue(cleave);
            bool was = (bool)_living.GetValue(config);
            _living.SetValue(config, false);
            _livingLegs.SetValue(config, false);
            return was;
        }

        /// <summary>Guts are spilt at once, without waiting in a list. So they can only be left out altogether, for this PC's soldiers.</summary>
        internal static void SwitchOffGuts(object cleave)
        {
            object config = _config.GetValue(cleave);
            _guts.SetValue(config, false);
            _gash.SetValue(config, false);
        }

        internal static bool IsArm(object limb) { return limb != null && (bool)_limbArm.GetValue(limb); }
        internal static Agent CrippleOf(object lost) { return (Agent)(LostHand.IsInstanceOfType(lost) ? _handAgent : _legAgent).GetValue(lost); }

        internal static void WhenGutsSpill(Action<Agent, Agent> then) { _gutsSpilt.AddEventHandler(null, then); }

        // ----- What it has decided -----

        /// <summary>Everything that waits or is being worked on, in the mod's own objects.</summary>
        internal static List<object> Decided(object cleave, bool marks)
        {
            var all = new List<object>();
            All(all, _jobs, cleave); One(all, _job, cleave); One(all, _parked, cleave);
            All(all, _crushJobs, cleave);
            All(all, _splitJobs, cleave); One(all, _split, cleave);
            if (!marks) return all;
            All(all, _woundJobs, cleave); One(all, _wound, cleave);
            All(all, _dentJobs, cleave); One(all, _dent, cleave);
            return all;
        }

        private static void All(List<object> to, FieldInfo list, object cleave)
        {
            var from = (ICollection)list.GetValue(cleave);
            if (from.Count > 0) foreach (object job in from) if (job != null) to.Add(job);
        }

        private static void One(List<object> to, FieldInfo field, object cleave)
        {
            object job = field.GetValue(cleave);
            if (job != null && !to.Contains(job)) to.Add(job);
        }

        internal static bool IsMark(object job) { return WoundJob.IsInstanceOfType(job) || DentJob.IsInstanceOfType(job); }

        internal static Agent ManOf(object job)
        {
            object body = Job.IsInstanceOfType(job) ? _blowBody.GetValue(_jobBlow.GetValue(job)) : CrushJob.IsInstanceOfType(job) ? _crushBody.GetValue(job)
                : WoundJob.IsInstanceOfType(job) ? _woundBody.GetValue(job) : DentJob.IsInstanceOfType(job) ? _dentBody.GetValue(job) : null;
            return body != null ? (Agent)_bodyAgent.GetValue(body) : SplitJob.IsInstanceOfType(job) ? (Agent)_splitMan.GetValue(job) : null;
        }

        /// <summary>Takes a job out of the lists again that only the other players are near enough to see.</summary>
        internal static void TakeOut(object cleave, object job)
        {
            if (Job.IsInstanceOfType(job))
            {
                object queue = _jobs.GetValue(cleave);
                var kept = new List<object>();
                foreach (object other in (ICollection)queue) if (!ReferenceEquals(other, job)) kept.Add(other);
                if (kept.Count == ((ICollection)queue).Count) return;
                queue.GetType().GetMethod("Clear").Invoke(queue, null);
                foreach (object other in kept) Enqueue(queue, other);
                GiveBack(cleave);
            }
            else
            {
                var list = (IList)(CrushJob.IsInstanceOfType(job) ? _crushJobs : SplitJob.IsInstanceOfType(job) ? _splitJobs : WoundJob.IsInstanceOfType(job) ? _woundJobs : _dentJobs).GetValue(cleave);
                int at = list.IndexOf(job);
                if (at < 0) return;
                list.RemoveAt(at);
                if (SplitJob.IsInstanceOfType(job)) GiveBack(cleave);
            }
        }

        private static void Enqueue(object queue, object item) { queue.GetType().GetMethod("Enqueue").Invoke(queue, new[] { item }); }

        // The mod counts the cuts of the last second. One that isn't made here mustn't use up this player's share.
        private static void GiveBack(object cleave)
        {
            var started = (Queue<float>)_started.GetValue(cleave);
            float[] times = started.ToArray();
            started.Clear();
            for (int i = 0; i < times.Length - 1; i++) started.Enqueue(times[i]);
        }

        // ----- To and from the network -----

        /// <summary>Null for what isn't shared: the player's own challenge, which takes a limb off before the fight.</summary>
        internal static byte[] Write(object job, out Shape kind, out Agent by, out bool living)
        {
            var pack = new Pack();
            by = null;
            living = false;
            if (Job.IsInstanceOfType(job))
            {
                kind = Shape.Cut;
                object blow = _jobBlow.GetValue(job), cut = _blowCut.GetValue(blow);
                if (cut == null || (bool)_blowOld.GetValue(blow)) return null;
                by = (Agent)_blowAttacker.GetValue(blow);
                living = (bool)_blowLiving.GetValue(blow);
                pack.Text((string)_limbName.GetValue(_cutLimb.GetValue(cut)));
                pack.Put(cut, _sendCut);
                pack.Put(blow, _sendBlow);
            }
            else if (CrushJob.IsInstanceOfType(job))
            {
                kind = Shape.Crush;
                by = (Agent)_crushBy.GetValue(job);
                pack.Put(job, _sendCrush);
                pack.Put(_crushSmash.GetValue(job), _sendSmash);
            }
            else if (SplitJob.IsInstanceOfType(job))
            {
                kind = Shape.Split;
                object blow = _splitBlow.GetValue(job), order = _splitOrderOf.GetValue(job);
                by = (Agent)_blowAttacker.GetValue(blow);
                pack.Put(order, new[] { _orderChest, _orderForce, _orderAt, _orderSwing, _orderBlade, _orderWhat, _orderThrow });
                pack.Put(blow, new[] { _blowThrow, _blowPart });
            }
            else if (WoundJob.IsInstanceOfType(job))
            {
                kind = Shape.Wound;
                by = (Agent)_woundBy.GetValue(job);
                living = true;
                pack.Number((sbyte)_woundBone.GetValue(job));
                pack.Flag((bool)_woundArtery.GetValue(job));
                pack.Put(_woundOrderOf.GetValue(job), _sendWound);
            }
            else
            {
                kind = Shape.Dent;
                by = (Agent)_dentBy.GetValue(job);
                living = true;
                pack.Number((sbyte)_dentBone.GetValue(job));
                pack.Put(_dentOrderOf.GetValue(job), _sendDent);
            }
            return pack.Bytes();
        }

        /// <summary>
        /// Builds the same job for this PC's copy of the man and puts it in the mod's list, as if the mod had decided it here. All places
        /// and directions are on the body at rest, as the mod keeps them, so it doesn't matter how the man stands or lies on this PC.
        /// Null when it is queued, or else why not. The queued job goes into 'made', so that it isn't sent back.
        /// </summary>
        internal static string Queue(object cleave, Shape kind, Agent man, Agent by, bool living, byte[] data, float now, long ticks, Action<object> made)
        {
            string why;
            object body = BodyOf(cleave, man, out why);
            if (body == null) return why ?? "no body";
            var pack = new Pack(data);
            int most = Math.Max(3, (int)_perSecond.GetValue(_config.GetValue(cleave)));
            object job, list;
            if (kind == Shape.Cut)
            {
                list = _jobs.GetValue(cleave);
                if (((ICollection)list).Count >= most * 2) return "too many at once";
                object limb = LimbOf(pack.Text());
                if (limb == null) return "unknown limb";
                object shape = New(_cut), blow = NewBlow(man, by, body, now, ticks);
                pack.Get(shape, _sendCut);
                pack.Get(blow, _sendBlow);
                object cut = _makeCut.Invoke(null, new[] { body, limb, _cutAt.GetValue(shape), _cutTilt.GetValue(shape), _cutWay.GetValue(shape) });
                if (cut == null) return "no such limb on this body";
                _blowCut.SetValue(blow, cut);
                _blowLiving.SetValue(blow, living && man.IsActive());
                job = New(Job);
                _jobBlow.SetValue(job, blow);
                _jobSince.SetValue(job, now);
            }
            else if (kind == Shape.Crush)
            {
                list = _crushJobs.GetValue(cleave);
                if (((ICollection)list).Count >= most * 2) return "too many at once";
                job = New(CrushJob);
                object smash = New(_smash);
                pack.Get(job, _sendCrush);
                pack.Get(smash, _sendSmash);
                _crushSmash.SetValue(job, smash);
                _crushBody.SetValue(job, body); _crushBy.SetValue(job, by); _crushBorn.SetValue(job, now); _crushTime.SetValue(job, now + 0.08f);
            }
            else if (kind == Shape.Split)
            {
                list = _splitJobs.GetValue(cleave);
                if (((ICollection)list).Count >= most * 2) return "too many at once";
                object order = New(_splitOrder, false), blow = NewBlow(man, by, body, now, ticks);
                pack.Get(order, new[] { _orderChest, _orderForce, _orderAt, _orderSwing, _orderBlade, _orderWhat, _orderThrow });
                pack.Get(blow, new[] { _blowThrow, _blowPart });
                object whole = _newSplitOrder.Invoke(new[] { body, _orderChest.GetValue(order), _orderForce.GetValue(order), _orderAt.GetValue(order), _orderSwing.GetValue(order), _orderBlade.GetValue(order) });
                _orderWhat.SetValue(whole, _orderWhat.GetValue(order));
                _orderThrow.SetValue(whole, _orderThrow.GetValue(order));
                job = New(SplitJob);
                _splitMan.SetValue(job, man); _splitBlow.SetValue(job, blow); _splitOrderOf.SetValue(job, whole); _splitBorn.SetValue(job, now); _splitTime.SetValue(job, now + 0.05f);
            }
            else if (kind == Shape.Wound)
            {
                list = _woundJobs.GetValue(cleave);
                if (((ICollection)list).Count >= 6) return "too many at once";
                sbyte bone = (sbyte)pack.Number();
                bool artery = pack.Flag();
                object told = New(_woundOrder);
                pack.Get(told, _sendWound);
                object[] of = { _rig.GetValue(body, null), Bones(body), bone, _woundAt.GetValue(told), null };
                object order = _woundOf.Invoke(null, of);
                if (order == null) return (string)of[4] ?? "no such place";
                Pack.Copy(told, order, _sendWound);
                job = New(WoundJob);
                _woundMan.SetValue(job, man); _woundBy.SetValue(job, by); _woundBody.SetValue(job, body); _woundOrderOf.SetValue(job, order); _woundBone.SetValue(job, bone);
                _woundArtery.SetValue(job, artery); _woundBorn.SetValue(job, now); _woundTime.SetValue(job, now);
            }
            else if (kind == Shape.Dent)
            {
                list = _dentJobs.GetValue(cleave);
                if (((ICollection)list).Count >= 12) return "too many at once";
                sbyte bone = (sbyte)pack.Number();
                object told = New(_dentOrder);
                pack.Get(told, _sendDent);
                object order = _dentOf.Invoke(null, new[] { _rig.GetValue(body, null), Bones(body), bone, _dentAt.GetValue(told) });
                if (order == null) return "no such place";
                Pack.Copy(told, order, _sendDent);
                job = New(DentJob);
                _dentMan.SetValue(job, man); _dentBy.SetValue(job, by); _dentBody.SetValue(job, body); _dentOrderOf.SetValue(job, order); _dentBone.SetValue(job, bone);
                _dentBorn.SetValue(job, now); _dentTime.SetValue(job, now);
            }
            else if (kind == Shape.Guts)
            {
                object config = _config.GetValue(cleave), others = _otherMods.GetValue(config);
                object[] ask = { man, by, null, null, null };
                _otherMods.SetValue(config, true);   // the player's wish not to be cut by other mods isn't about this
                try { return (bool)_forceGuts.Invoke(cleave, ask) ? null : (string)ask[4] ?? "no"; }
                finally { _otherMods.SetValue(config, others); }
            }
            else return "unknown kind";

            made(job);
            var plain = list as IList;
            if (plain != null) plain.Add(job); else Enqueue(list, job);
            return null;
        }

        private static object New(Type type, bool constructor = true)
        {
            return constructor ? Activator.CreateInstance(type, true) : System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
        }

        private static object LimbOf(string name)
        {
            try { return _limbNamed.Invoke(null, new object[] { name }); } catch (TargetInvocationException) { return null; }
        }

        /// <summary>The mod's own check: this player's protection settings count here as well.</summary>
        private static object BodyOf(object cleave, Agent man, out string why)
        {
            object[] ask = { man, null };
            object body = _readyBody.Invoke(cleave, ask);
            why = (string)ask[1];
            return body;
        }

        private static Delegate Bones(object body) { return Delegate.CreateDelegate(typeof(Func<HumanBone, sbyte>), body, _bone); }

        private static object NewBlow(Agent man, Agent by, object body, float now, long ticks)
        {
            object blow = New(Blow);
            Agent me = Agent.Main;
            bool mine = by != null && by == me, side = by != null && me != null && by.Team != null && by.Team == me.Team;
            _blowTime.SetValue(blow, now); _blowTicks.SetValue(blow, ticks); _blowBody.SetValue(blow, body); _blowAttacker.SetValue(blow, by);
            _blowTold.SetValue(blow, "decided on another player's PC");
            _blowByPlayer.SetValue(blow, mine); _blowBySide.SetValue(blow, side);
            _blowByCompanion.SetValue(blow, !mine && side && by.Character != null && by.Character.IsHero);
            _blowHero.SetValue(blow, man.Character != null && man.Character.IsHero); _blowPlayer.SetValue(blow, man == me);
            return blow;
        }

        // ----- Calling it -----

        internal static void NoteHit(object cleave, Agent man, Agent by, WeaponComponentData weapon, bool blocked, bool siege, Blow_ blow, AttackCollisionData hit, float hp)
        {
            _noteHit.Invoke(cleave, new object[] { man, by, weapon, blocked, siege, blow.Value, hit, hp });
            _tryDent.Invoke(cleave, new object[] { man, by, weapon, blocked, siege, blow.Value, hit });
        }

        internal static void NameDeath(object cleave, Agent man, Agent by, Blow_ blow, AttackCollisionData hit)
        {
            _nameDeath.Invoke(cleave, new object[] { man, by, false, blow.Value, hit, null });
        }
    }

    /// <summary>The game's blow. The mod has a class of the same name.</summary>
    internal struct Blow_
    {
        internal TaleWorlds.MountAndBlade.Blow Value;
    }

    /// <summary>What kind of injury a message holds. Sent over the network, so the numbers never change.</summary>
    internal enum Shape { Cut = 1, Crush = 2, Split = 3, Wound = 4, Dent = 5, Guts = 6 }
}
