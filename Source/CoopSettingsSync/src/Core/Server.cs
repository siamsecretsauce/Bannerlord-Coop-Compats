using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Common;
using Common.Messaging;
using Common.Network;
using Coop.Core.Server.Connections.Messages;
using CoopSettingsSync.Net;
using GameInterface;
using LiteNetLib;

namespace CoopSettingsSync
{
    /// <summary>Hands out the settings files. They are read again when one was saved, and then everyone gets the new ones.</summary>
    internal sealed class Server
    {
        internal const int Protocol = 1;

        // Coop's broker only keeps weak references, so this has to be held here.
        private static Server _running;
        private static string _files;
        private static double _nextLook;
        private static readonly HashSet<string> _here = new HashSet<string>();
        private static readonly Dictionary<string, Target> _targets = new Dictionary<string, Target>();

        /// <summary>Never changed after it is set, because the network's own thread sends it.</summary>
        private static volatile CssSettings _now = new CssSettings { Protocol = Protocol, Stamp = "", Groups = new List<CssGroup>() };

        internal static string Folder = Path.Combine(Log.ModuleFolder(), "Settings");

        internal static void Start()
        {
            if (_running != null) return;
            var server = new Server();
            MessageBroker.Instance.Subscribe<CssAsk>(server.Asked);
            _running = server;
            Look();
            try { server.WatchJoins(); }
            catch (Exception e) { Log.Line("players get the settings a moment later than usual, because this Coop version is different: " + e.GetBaseException().Message); }
        }

        // The very first message of a joining player. Answering it right away brings the settings in before the world is loaded.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void WatchJoins() { MessageBroker.Instance.Subscribe<NetworkModuleVersionsValidate>(Joining); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Joining(MessagePayload<NetworkModuleVersionsValidate> payload) { Send(payload.Who as NetPeer); }

        private void Asked(MessagePayload<CssAsk> payload)
        {
            CssAsk ask = payload.What;
            if (ask != null && ModInformation.IsServer && (ask.Protocol != Protocol || ask.Stamp != _now.Stamp)) Send(payload.Who as NetPeer);
        }

        // SendImmediate also reaches a player who is still joining.
        private static void Send(NetPeer peer)
        {
            INetwork network;
            if (peer == null || !ModInformation.IsServer || !ContainerProvider.TryResolve<INetwork>(out network)) return;
            try { network.SendImmediate(peer, _now); }
            catch (Exception e) { Log.Once("send", "the settings could not be sent: " + e.GetBaseException().Message); }
        }

        internal static void Tick()
        {
            double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            if (now < _nextLook) return;
            _nextLook = now + 5;
            bool changed = Look();
            UseHere();
            if (!changed) return;
            INetwork network;
            if (ContainerProvider.TryResolve<INetwork>(out network)) network.SendAll(_now);
        }

        /// <summary>The settings that Xorberax Coop Compat sends by itself (its Rules.cs).</summary>
        private static readonly HashSet<string> XorberaxRules = new HashSet<string>
        {
            "EnableBanksofCalradiaMod", "MinimumRenownRequiredToTakeOutLoan", "AvailableLoanAmountPerRenown", "MinimumLoanAmount", "RenownCostPerLoanAmountDivisor", "LoanTerm",
            "RenownLossForUnpaidLoan", "CrimeRatingIncreaseForUnpaidLoan", "RecurringCrimeRatingIncreaseForUnpaidLoan", "LoanLateFeeInterestRatePerSettlementProsperityFactor",
            "InterestRatePerSettlementProsperityFactor", "InterestAccrualRateInDays", "BankAccountOpeningCostBase", "BankAccountOpeningCostSettlementProsperityFactor",
            "MaxCriminalRatingForUnpaidLoan", "MaxBankBalance",
            "EnableScholarsofCalradiaMod", "NoviceScholarExperienceGain", "NoviceScholarCostPerAttendee", "NoviceLectureDurationInHours", "IntermediateScholarExperienceGain",
            "IntermediateScholarCostPerAttendee", "IntermediateLectureDurationInHours", "AdvancedScholarExperienceGain", "AdvancedScholarCostPerAttendee", "AdvancedLectureDurationInHours",
            "ExpertScholarExperienceGain", "ExpertScholarCostPerAttendee", "ExpertLectureDurationInHours", "ScholarAppearanceProbability",
            "EnableTrainingFieldMod", "MaxSkillValue", "MaximumHoursToTrain", "TrainingCooldownHours", "TrainingCostPerUnit", "AdditionalFeeForSettlementFactor",
            "AdditionalExperiencePerHourPerSettlementMilitia", "EnableTrainingInjury", "EnableSkillBasedExperienceGain", "ArenaExperiencePerHour", "ArenaInjuryProbability",
            "EnableHonestWorkMod", "HoursInShift", "WorkCooldownInHours", "MaxPercentageOfSettlementFundsToEarnFromFullShift", "RelationChangeWithVillageNotablesFromFullShift",
            "AthleticsExperienceGainedFromFullShift", "BonusPercentageOfPaymentGainedPerWorker", "PaymentLimit", "ProbabilityOfReceivingGift", "MaxGiftQuantity"
        };

        /// <summary>A matter of taste and of the screen, not of the rules.</summary>
        private static bool Camera(string key)
        {
            return key.Contains("Camera") || key.Contains("PositionXOffset") || key.Contains("PositionYOffset") || key.Contains("PositionZOffset")
                || key == "BearingOffset" || key == "ElevationOffset" || key == "ThirdPersonFieldOfView" || key == "RevertWhenAimingReturnDelay" || key == "TemporaryShoulderSwitchDuration";
        }

        private static int Keep(CssGroup group, Func<string, bool> wanted)
        {
            int removed = 0;
            for (int i = group.Keys.Count - 1; i >= 0; i--)
            {
                if (wanted(group.Keys[i])) continue;
                group.Keys.RemoveAt(i);
                group.Values.RemoveAt(i);
                removed++;
            }
            return removed;
        }

        /// <summary>
        /// Mods that run on the server use the same files, and not the settings saved on the PC the server runs on. Only for mods in Mod
        /// Configuration Menu that are there; nothing is saved. Looked at every time, because a mod can load its settings later.
        /// </summary>
        internal static void UseHere()
        {
            foreach (CssGroup group in _now.Groups)
            {
                if (group.Kind != "mcm") continue;
                try
                {
                    Target target;
                    if (!_targets.TryGetValue(group.Id, out target) || !target.Current)
                    {
                        _targets.Remove(group.Id);
                        target = Target.Find(group.Kind, group.Id);
                        if (target == null) continue;
                        _targets[group.Id] = target;
                    }
                    int changed = 0;
                    for (int i = 0; i < group.Keys.Count; i++)
                    {
                        Slot slot;
                        if (!target.Slots.TryGetValue(group.Keys[i], out slot)) continue;
                        try
                        {
                            if (slot.Same(group.Values[i])) continue;
                            slot.Put(group.Values[i]);
                            changed++;
                        }
                        catch (Exception e) { Log.Once("here/" + group.Id + "/" + group.Keys[i], group.Id + ": " + group.Keys[i] + " can't be set to " + group.Values[i] + " on this server: " + e.GetBaseException().Message); }
                    }
                    if (_here.Add(group.Id) || changed > 0) Log.Line(target.Name + ": this server uses the file in the Settings folder too (" + changed + " settings were different).");
                }
                catch (Exception e) { Log.Once("here/" + group.Id, group.Id + ": its settings on this server can't be reached: " + e.GetBaseException().Message); }
            }
        }

        /// <summary>True when the files have changed.</summary>
        internal static bool Look()
        {
            string files;
            try { files = SettingsFiles.Stamp(Folder); }
            catch (Exception e) { Log.Once("folder", "the Settings folder can't be read: " + e.Message); return false; }
            if (files == _files) return false;
            bool first = _files == null;
            _files = files;
            List<CssGroup> groups = SettingsFiles.Read(Folder, Log.Line);
            // That module brings its own rules, and two hands on the same settings would fight. The rest of the file is ours.
            foreach (CssGroup group in groups.Where(g => g.Kind == "mcm" && g.Id == "XorberaxLegacy").ToList())
            {
                Assembly compat = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "XorberaxCoopCompat.Core" || a.GetName().Name == "XorberaxCoopCompat");
                if (compat == null) break;
                int rules = Keep(group, k => !XorberaxRules.Contains(k)), camera = Keep(group, k => !Camera(k));
                Log.Line("XorberaxLegacy.json: " + rules + " settings of banks, scholars, training and work are sent by Xorberax Coop Compat, "
                    + group.Keys.Count + " of its battles from here. " + camera + " camera settings stay each player's own.");
                if (group.Keys.Count == 0) groups.Remove(group);
            }
            _now = new CssSettings { Protocol = Protocol, Stamp = Guid.NewGuid().ToString("N"), Groups = groups };
            if (groups.Count == 0) Log.Line("no settings files in " + Folder + ", so every player keeps their own settings.");
            else Log.Line((first ? "players get " : "changed, players now get ") + groups.Sum(g => g.Keys.Count) + " settings of " + groups.Count + " mods from this server.");
            return true;
        }
    }
}
