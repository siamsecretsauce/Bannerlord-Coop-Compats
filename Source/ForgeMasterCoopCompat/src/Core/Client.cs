using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Common.Messaging;
using Common.Network;
using ForgeMasterCoopCompat.Net;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace ForgeMasterCoopCompat
{
    /// <summary>
    /// A player's side. The mod still decides what an item costs and how good it gets, but the change itself is made by the server. An order
    /// for many items goes one by one: the next waits until the last one is in the baggage. In single player the mod is left alone.
    /// </summary>
    internal static class Client
    {
        private const double Patience = 20;

        // Coop's broker only keeps weak references, so this has to be held here.
        private sealed class Ears
        {
            internal void Reply(MessagePayload<FmcReply> payload)
            {
                FmcReply reply = payload.What;
                if (reply != null && !Coop.IsServer) Coop.OnGameThread(() => Answered(reply), "answer");
            }
        }

        private static Ears _ears;
        private static bool _tried, _patched;
        private static INetwork _network;
        private static long _session;
        private static int _number, _waitingFor;
        private static double _since;
        private static string _what;
        private static FmcStamina _told;

        /// <summary>Real seconds. Replaced in tests.</summary>
        internal static Func<double> Seconds = () => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

        /// <summary>Replaced in tests.</summary>
        internal static Func<bool> InSmithy = () => GameStateManager.Current != null && GameStateManager.Current.ActiveState is CraftingState;

        internal static bool Waiting { get { return _waitingFor != 0; } }

        /// <summary>
        /// Called on every frame. The patches go in only once a session runs: patching compiles the mod's methods anew, and that must
        /// not happen before Coop has changed the game's methods that they call.
        /// </summary>
        internal static void Tick()
        {
            INetwork network = Coop.IsServer ? null : Coop.Network();
            if (!ReferenceEquals(network, _network))
            {
                _network = network;
                _session = BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0);
                _number = _waitingFor = 0;
                _told = null;
                if (network != null) { Coop.RegisterMessages(); Listen(); }
            }
            if (network == null || Campaign.Current == null) return;
            if (!_tried) { _tried = true; Install(); }
            if (_patched) TellStamina();
            if (_waitingFor == 0 || Seconds() - _since < Patience) return;
            _waitingFor = 0;
            Log.Line("no answer from the server for " + _what + ".");
            Stopped("The server didn't answer. It needs ForgeMaster Coop Compat too.");
        }

        /// <summary>Every time the smithy opens, and again when a setting changes in there.</summary>
        private static void TellStamina()
        {
            if (!InSmithy()) { _told = null; return; }
            bool player = Mod.EndlessPlayer, companions = Mod.EndlessCompanions;
            float cost = Mod.StaminaCost;
            if (_told != null && _told.EndlessPlayer == player && _told.EndlessCompanions == companions && _told.Cost == cost) return;
            _told = new FmcStamina { Protocol = Server.Protocol, EndlessPlayer = player, EndlessCompanions = companions, Cost = cost };
            _network.SendAll(_told);
        }

        private static void Listen()
        {
            if (_ears != null) return;
            _ears = new Ears();
            MessageBroker.Instance.Subscribe<FmcReply>(_ears.Reply);
        }

        private static void Install()
        {
            string missing = Mod.Find();
            if (missing == "DLL in memory") { Log.Line("ForgeMaster isn't running here, so there is nothing to do."); return; }
            if (missing != null)
            {
                Log.Line("ERROR: this version of ForgeMaster has no " + missing + ", so its Forge tab still changes only this PC.");
                Tell("ForgeMaster Coop Compat doesn't fit this version of ForgeMaster. Please don't use the Forge tab.", true);
                return;
            }
            var harmony = new Harmony("coop.forgemastercoopcompat");
            try
            {
                harmony.Patch(Mod.Craft, Own("Craft"));
                harmony.Patch(Mod.Smelt, Own("Smelt"));
                harmony.Patch(Mod.Tick, Own("Order"));
                _patched = true;
                Log.Line("ready: the Forge tab asks the server.");
            }
            catch (Exception)
            {
                harmony.UnpatchAll(harmony.Id);
                throw;
            }
        }

        private static HarmonyMethod Own(string name) { return new HarmonyMethod(typeof(Client).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)); }

        internal static bool Patched { get { return _patched; } }

        private static bool InSession { get { return _network != null && ReferenceEquals(_network, Coop.Network()); } }

        // ---- in front of the mod's own methods. An error here must never let them change this PC alone.

        private static bool Craft(ItemObject item, Hero hero, ref EquipmentElement crafted, ref bool __result)
        {
            if (!InSession) return true;
            crafted = default(EquipmentElement);
            __result = false;
            try
            {
                SmithingModel model = Campaign.Current.Models.SmithingModel;
                List<KeyValuePair<ItemObject, int>> costs = Mod.ToForge(item);
                if (costs == null || Waiting) return false;
                ItemModifier quality = Mod.Quality(item, hero);
                if (!Ask(false, item, quality, hero, costs, model.GetEnergyCostForSmithing(item, hero), Mod.Experience(item, model.GetSkillXpForSmithingInFreeBuildMode(item)))) return false;
                crafted = new EquipmentElement(item, quality);
                __result = true;
            }
            catch (Exception e) { Log.Once("craft", "ERROR: nothing was forged: " + e.GetBaseException()); }
            return false;
        }

        private static bool Smelt(EquipmentElement element, Hero hero, ref bool __result)
        {
            if (!InSession) return true;
            __result = false;
            try
            {
                SmithingModel model = Campaign.Current.Models.SmithingModel;
                List<KeyValuePair<ItemObject, int>> output = Mod.ToMelt(element.Item);
                if (output == null || Waiting) return false;
                __result = Ask(true, element.Item, element.ItemModifier, hero, output, model.GetEnergyCostForSmelting(element.Item, hero), model.GetSkillXpForSmelting(element.Item));
            }
            catch (Exception e) { Log.Once("smelt", "ERROR: nothing was melted down: " + e.GetBaseException()); }
            return false;
        }

        /// <summary>The mod works off an order here, one item per frame.</summary>
        private static bool Order() { return !Waiting || !InSession; }

        // ----

        private static bool Ask(bool smelt, ItemObject item, ItemModifier quality, Hero smith, List<KeyValuePair<ItemObject, int>> materials, int stamina, int experience)
        {
            string id = Coop.IdOf(smith);
            if (id == null) { Log.Once("smith", "Coop doesn't know the smith " + smith.Name + "."); return false; }
            var request = new FmcRequest
            {
                Protocol = Server.Protocol, Session = _session, Number = ++_number, Smelt = smelt, Smith = id, Item = item.StringId, Modifier = quality == null ? "" : quality.StringId,
                Materials = materials.Select(m => m.Key.StringId).ToList(), Amounts = materials.Select(m => m.Value).ToList(), Stamina = Math.Max(0, stamina), Experience = Math.Max(0, experience)
            };
            _what = item.Name == null ? item.StringId : item.Name.ToString();
            _network.SendAll(request);
            _waitingFor = request.Number;
            _since = Seconds();
            return true;
        }

        private static void Answered(FmcReply reply)
        {
            if (reply.Session != _session || reply.Number != _waitingFor) return;
            _waitingFor = 0;
            if (string.IsNullOrEmpty(reply.Problem)) Refresh();
            else Stopped(reply.Problem);
        }

        private static void Stopped(string why)
        {
            try { Mod.StopOrder(); } catch (Exception e) { Log.Once("stop", "the order could not be stopped: " + e.GetBaseException().Message); }
            Tell(_what + ": not done. " + why, true);
            Refresh();
        }

        private static void Refresh()
        {
            try { Mod.Refresh(); } catch (Exception e) { Log.Once("refresh", "the Forge tab could not be refreshed: " + e.GetBaseException().Message); }
        }

        private static void Tell(string text, bool warning) { InformationManager.DisplayMessage(new InformationMessage(text, warning ? Colors.Red : Colors.White)); }
    }
}
