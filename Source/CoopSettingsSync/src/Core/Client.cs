using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Common;
using Common.Messaging;
using Common.Network;
using Common.Serialization;
using CoopSettingsSync.Net;
using GameInterface;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace CoopSettingsSync
{
    /// <summary>
    /// A player's PC. Puts the server's settings in for as long as the session lasts, keeps them there, and puts the player's own
    /// values back afterwards. Only settings that a mod on this PC really has are touched.
    /// </summary>
    internal sealed class Client
    {
        private sealed class Held
        {
            internal CssGroup Group;
            internal Target Target;
            internal readonly Dictionary<string, Action> Own = new Dictionary<string, Action>();
            internal string Todo;
            internal double NextTry;
        }

        private static Client _running;
        private static INetwork _network;
        private static CssSettings _settings;
        private static List<Held> _held = new List<Held>();
        private static readonly List<Target> _closing = new List<Target>();
        private static bool _asked, _told;
        private static double _nextLook, _nextAsk, _nextKeep, _nextWarning;

        /// <summary>Real seconds. Replaced in tests.</summary>
        internal static Func<double> Seconds = () => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

        internal static void Start()
        {
            if (_running != null) return;
            var client = new Client();
            MessageBroker.Instance.Subscribe<CssSettings>(client.Receive);
            _running = client;
        }

        private void Receive(MessagePayload<CssSettings> payload)
        {
            CssSettings settings = payload.What;
            if (settings != null && !ModInformation.IsServer) GameThread.RunSafe(() => Apply(settings), false, "CoopSettingsSync settings");
        }

        internal static void Tick()
        {
            double now = Seconds();
            if (now < _nextLook) return;
            _nextLook = now + 0.25;
            INetwork network;
            if (ModInformation.IsServer || !ContainerProvider.TryResolve<INetwork>(out network)) network = null;
            if (!ReferenceEquals(network, _network))
            {
                if (_network != null || network == null) End();
                _network = network;
                _nextAsk = 0;
                _asked = _told = false;
                ISerializableTypeMapper mapper;
                if (network != null && ContainerProvider.TryResolve<ISerializableTypeMapper>(out mapper)) mapper.AddTypes(new[] { typeof(CssAsk), typeof(CssSettings) });
            }
            if (_closing.Count > 0 && Campaign.Current == null)
            {
                List<Target> closed = _closing.ToList();
                _closing.Clear();
                // Already in the next session: its settings decide.
                if (_settings == null) foreach (Target target in closed) target.Restored();
            }
            if (network == null) return;

            // Until there is an answer, and once more in the world: a change made while the world was loading doesn't reach a joining player.
            bool inWorld = InWorld;
            if ((_settings == null || inWorld && !_asked) && now >= _nextAsk)
            {
                _nextAsk = now + 2;
                _asked = inWorld && _settings != null;
                network.SendAll(new CssAsk { Protocol = Server.Protocol, Stamp = _settings == null ? null : _settings.Stamp });
            }
            if (_settings == null || now < _nextKeep) return;
            _nextKeep = now + 2;
            Keep(true);
            if (inWorld && !_told) Tell();
        }

        /// <summary>Not Hero.MainHero: while a player joins there is a campaign but no character yet, and then the game throws for it.</summary>
        private static bool InWorld
        {
            get
            {
                if (Campaign.Current == null || Game.Current == null) return false;
                var player = Game.Current.PlayerTroop as CharacterObject;
                return player != null && player.HeroObject != null;
            }
        }

        internal static void Apply(CssSettings settings)
        {
            if (settings.Protocol != Server.Protocol)
            {
                Log.Once("version", "the server has another version of this module, so its settings are not used.");
                return;
            }
            if (_settings != null && _settings.Stamp == settings.Stamp) return;
            // Too late, the session is already over.
            INetwork network;
            if (!ContainerProvider.TryResolve<INetwork>(out network)) return;
            bool again = _settings != null;
            if (again) PutBack(h => !(settings.Groups ?? new List<CssGroup>()).Any(g => g.Kind == h.Group.Kind && g.Id == h.Group.Id));
            _settings = settings;
            foreach (CssGroup group in settings.Groups ?? new List<CssGroup>())
            {
                Held held = _held.FirstOrDefault(h => h.Group.Kind == group.Kind && h.Group.Id == group.Id);
                if (held == null) _held.Add(held = new Held());
                else
                    // A setting that is no longer in the file belongs to the player again.
                    foreach (string key in held.Own.Keys.Where(k => group.Keys == null || !group.Keys.Contains(k)).ToList())
                    {
                        Attempt(held, held.Own[key]);
                        held.Own.Remove(key);
                    }
                held.Group = group;
            }
            Keep(false);
            Log.Line("the server sent settings for " + _held.Count + " mods: " + string.Join(", ", _held.Select(h => h.Group.Id + (h.Target == null ? " (not found here yet)" : "")).ToArray()) + ".");
            if (again && Campaign.Current != null) Tell();
        }

        /// <summary>Puts everything that differs to the server's value.</summary>
        private static void Keep(bool warn)
        {
            foreach (Held held in _held)
            {
                try
                {
                    if (held.Target != null && !held.Target.Current) { held.Target = null; held.Own.Clear(); }
                    if (held.Target == null)
                    {
                        if (Seconds() < held.NextTry) continue;
                        held.NextTry = Seconds() + 20;
                        held.Target = Target.Find(held.Group.Kind, held.Group.Id);
                        if (held.Target == null) continue;
                    }
                }
                catch (Exception e)
                {
                    Log.Once(held.Group.Id, held.Group.Id + ": its settings can't be reached: " + e.GetBaseException().Message);
                    continue;
                }
                var changed = new List<Slot>();
                bool byPlayer = false;
                for (int i = 0; held.Group.Keys != null && held.Group.Values != null && i < Math.Min(held.Group.Keys.Count, held.Group.Values.Count); i++)
                {
                    string key = held.Group.Keys[i], value = held.Group.Values[i];
                    Slot slot;
                    if (!held.Target.Slots.TryGetValue(key, out slot)) continue;
                    try
                    {
                        bool known = held.Own.ContainsKey(key);
                        if (!known) held.Own[key] = slot.Keep();
                        if (slot.Same(value)) continue;
                        slot.Put(value);
                        // A mod may not accept a value and keep its own. Trying that for ever would help nobody.
                        if (!slot.Same(value)) { Log.Once(held.Group.Id + "/" + key, held.Group.Id + ": " + key + " doesn't take " + value + "."); continue; }
                        changed.Add(slot);
                        byPlayer |= known;
                    }
                    catch (Exception e) { Log.Once(held.Group.Id + "/" + key, held.Group.Id + ": " + key + " can't be set to " + value + ": " + e.GetBaseException().Message); }
                }
                if (changed.Count == 0) continue;
                Attempt(held, () => held.Todo = held.Target.Changed() ?? held.Todo);
                List<Slot> restart = changed.Where(s => s.NeedsRestart).ToList();
                if (restart.Count > 0 && !byPlayer)
                    Log.Line(held.Target.Name + ": its author says these need a restart. If they don't seem to work, set them in Mod Options yourself and restart: "
                        + string.Join(", ", restart.Select(s => s.Title + " = " + s.Text).ToArray()));
                if (held.Todo != null) Log.Once(held.Group.Id + held.Todo, held.Target.Name + ": to make all of the server's settings count, " + held.Todo + ".");
                if (warn && byPlayer && Campaign.Current != null && Seconds() >= _nextWarning)
                {
                    _nextWarning = Seconds() + 15;
                    Say(held.Target.Name + ": these settings come from the server, so your change was undone.");
                }
            }
        }

        private static void Tell()
        {
            _told = true;
            List<Held> here = _held.Where(h => h.Target != null).ToList();
            if (_held.Count == 0) Say("Coop Settings Sync: this server has no settings files, so everyone plays with their own settings.");
            if (here.Count == 0) return;
            Say("Settings from the server: " + string.Join(", ", here.Select(h => h.Target.Name).ToArray()) + ".");
            foreach (Held held in here.Where(h => h.Todo != null)) Say(held.Target.Name + ": please " + held.Todo + " to make all of the server's settings count.");
        }

        private static void Say(string text) { InformationManager.DisplayMessage(new InformationMessage(text)); }

        /// <summary>The session is over, or the game is closing.</summary>
        internal static void End()
        {
            _settings = null;
            PutBack(h => true);
        }

        private static void PutBack(Func<Held, bool> which)
        {
            List<Held> back = _held.Where(which).ToList();
            _held = _held.Except(back).ToList();
            foreach (Held held in back.Where(h => h.Target != null))
            {
                foreach (Action own in held.Own.Values) Attempt(held, own);
                Target target = held.Target;
                Attempt(held, () => { if (!target.Restored()) _closing.Add(target); });
                Log.Line(held.Target.Name + ": your own settings are back.");
            }
        }

        private static void Attempt(Held held, Action action)
        {
            try { action(); }
            catch (Exception e) { Log.Once(held.Group.Id + e.GetBaseException().Message, held.Group.Id + ": " + e.GetBaseException().Message); }
        }
    }
}
