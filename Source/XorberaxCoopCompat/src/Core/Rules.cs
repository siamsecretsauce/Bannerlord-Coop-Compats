using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace XorberaxCoopCompat
{
    /// <summary>
    /// The mod's own settings, by the names it gives them. The server reads them from the file the mod's settings menu writes
    /// and sends them to the players, so everybody sees and uses the server's numbers.
    /// </summary>
    internal sealed class Rules
    {
        private struct Limits { internal double Default, Min, Max; internal Limits(double d, double min, double max) { Default = d; Min = min; Max = max; } }

        // Name, default, lowest and highest value of the mod's settings menu. On/off is 1/0.
        private static readonly Dictionary<string, Limits> Known = new Dictionary<string, Limits>
        {
            { "EnableBanksofCalradiaMod", new Limits(1, 0, 1) },
            { "MinimumRenownRequiredToTakeOutLoan", new Limits(5, 1, 100) },
            { "AvailableLoanAmountPerRenown", new Limits(200, 1, 5000) },
            { "MinimumLoanAmount", new Limits(100, 1, 100) },
            { "RenownCostPerLoanAmountDivisor", new Limits(1, 1, 100) },
            { "LoanTerm", new Limits(7, 1, 180) },
            { "RenownLossForUnpaidLoan", new Limits(20, 1, 100) },
            { "CrimeRatingIncreaseForUnpaidLoan", new Limits(10, 1, 100) },
            { "RecurringCrimeRatingIncreaseForUnpaidLoan", new Limits(20, 1, 100) },
            { "LoanLateFeeInterestRatePerSettlementProsperityFactor", new Limits(0.15, 0.01, 1) },
            { "InterestRatePerSettlementProsperityFactor", new Limits(0.0875, 0.01, 1) },
            { "InterestAccrualRateInDays", new Limits(7, 0, 30) },
            { "BankAccountOpeningCostBase", new Limits(3000, 1, 10000) },
            { "BankAccountOpeningCostSettlementProsperityFactor", new Limits(0.001, 0.001, 1) },
            { "MaxCriminalRatingForUnpaidLoan", new Limits(50, 1, 100) },
            { "MaxBankBalance", new Limits(100000000, 1, 100000000) },

            { "EnableScholarsofCalradiaMod", new Limits(1, 0, 1) },
            { "NoviceScholarExperienceGain", new Limits(100, 1, 2500) },
            { "NoviceScholarCostPerAttendee", new Limits(2500, 1, 10000) },
            { "NoviceLectureDurationInHours", new Limits(5, 1, 12) },
            { "IntermediateScholarExperienceGain", new Limits(250, 1, 2500) },
            { "IntermediateScholarCostPerAttendee", new Limits(1000, 1, 10000) },
            { "IntermediateLectureDurationInHours", new Limits(4, 1, 12) },
            { "AdvancedScholarExperienceGain", new Limits(500, 1, 2500) },
            { "AdvancedScholarCostPerAttendee", new Limits(3000, 1, 10000) },
            { "AdvancedLectureDurationInHours", new Limits(3, 1, 12) },
            { "ExpertScholarExperienceGain", new Limits(1000, 1, 2500) },
            { "ExpertScholarCostPerAttendee", new Limits(5000, 1, 10000) },
            { "ExpertLectureDurationInHours", new Limits(2, 1, 12) },
            { "ScholarAppearanceProbability", new Limits(0.25, 0, 1) },

            { "EnableTrainingFieldMod", new Limits(1, 0, 1) },
            { "MaxSkillValue", new Limits(275, 1, 10000) },
            { "MaximumHoursToTrain", new Limits(24, 1, 1000) },
            { "TrainingCooldownHours", new Limits(72, 0, 10000) },
            { "TrainingCostPerUnit", new Limits(50, 0, 100000) },
            { "AdditionalFeeForSettlementFactor", new Limits(0.05, 0, 100) },
            { "AdditionalExperiencePerHourPerSettlementMilitia", new Limits(0.1, 0, 100) },
            { "EnableTrainingInjury", new Limits(1, 0, 1) },
            { "EnableSkillBasedExperienceGain", new Limits(1, 0, 1) },
            { "ArenaExperiencePerHour", new Limits(50, 0, 100000) },
            { "ArenaInjuryProbability", new Limits(0.02, 0, 1) },

            { "EnableHonestWorkMod", new Limits(1, 0, 1) },
            { "HoursInShift", new Limits(8, 1, 12) },
            { "WorkCooldownInHours", new Limits(24, 1, 168) },
            { "MaxPercentageOfSettlementFundsToEarnFromFullShift", new Limits(0.02, 0, 1) },
            { "RelationChangeWithVillageNotablesFromFullShift", new Limits(1, 1, 10) },
            { "AthleticsExperienceGainedFromFullShift", new Limits(50, 1, 100) },
            { "BonusPercentageOfPaymentGainedPerWorker", new Limits(0.015, 0, 1) },
            { "PaymentLimit", new Limits(500, 1, 2500) },
            { "ProbabilityOfReceivingGift", new Limits(0.1, 0, 1) },
            { "MaxGiftQuantity", new Limits(15, 1, 100) }
        };

        private readonly Dictionary<string, double> _values = new Dictionary<string, double>();

        internal Rules() { foreach (KeyValuePair<string, Limits> known in Known) _values[known.Key] = known.Value.Default; }

        internal static IEnumerable<string> Names { get { return Known.Keys; } }

        internal bool On(string name) { return _values[name] >= 0.5; }
        internal int Int(string name) { return (int)Math.Round(_values[name]); }
        internal double Number(string name) { return _values[name]; }
        internal bool TryGet(string name, out double value) { return _values.TryGetValue(name, out value); }

        private bool Put(string name, double value)
        {
            Limits limits;
            if (double.IsNaN(value) || !Known.TryGetValue(name, out limits)) return false;
            _values[name] = Math.Max(limits.Min, Math.Min(limits.Max, value));
            return true;
        }

        /// <summary>Reads "Name": value pairs of the settings menu's json file, however they are grouped. Returns how many were used.</summary>
        internal int ReadJson(string json)
        {
            int count = 0;
            foreach (Match match in Regex.Matches(json, "\"([^\"\\\\]+)\"\\s*:\\s*(true|false|-?[0-9][0-9.eE+-]*)"))
            {
                string text = match.Groups[2].Value;
                double value;
                if (text == "true") value = 1;
                else if (text == "false") value = 0;
                else if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) continue;
                if (Put(match.Groups[1].Value, value)) count++;
            }
            return count;
        }

        internal string Write()
        {
            var text = new StringBuilder();
            foreach (KeyValuePair<string, double> value in _values)
                text.Append(value.Key).Append('=').Append(value.Value.ToString("R", CultureInfo.InvariantCulture)).Append(';');
            return text.ToString();
        }

        internal static Rules Parse(string text)
        {
            var rules = new Rules();
            foreach (string part in (text ?? "").Split(';'))
            {
                int at = part.IndexOf('=');
                double value;
                if (at > 0 && double.TryParse(part.Substring(at + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) rules.Put(part.Substring(0, at), value);
            }
            return rules;
        }

        private static IEnumerable<string> Shared(string name)
        {
            try
            {
                string folder = Path.Combine(Path.GetDirectoryName(Log.ModuleFolder()), "CoopSettingsSync", "Settings");
                if (Directory.Exists(folder)) return Directory.GetFiles(folder, name, SearchOption.AllDirectories).OrderByDescending(f => f, StringComparer.Ordinal);
            }
            catch (Exception e) { Log.Line("could not look into the folder of Coop Settings Sync: " + e.Message); }
            return new string[0];
        }

        /// <summary>The shared folder of Coop Settings Sync first, then this module's Settings folder, then where the settings menu saves on this PC, then the mod's defaults.</summary>
        internal static Rules ReadForServer()
        {
            var rules = new Rules();
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string[] files = Shared("XorberaxLegacy.json").Concat(new[]
            {
                Path.Combine(Log.ModuleFolder(), "Settings", "XorberaxLegacy.json"),
                Path.Combine(documents, "Mount and Blade II Bannerlord", "Configs", "ModSettings", "Global", "XorberaxLegacy", "XorberaxLegacy.json")
            }).ToArray();
            foreach (string file in files)
            {
                try
                {
                    if (!File.Exists(file)) continue;
                    int count = rules.ReadJson(File.ReadAllText(file));
                    Log.Line(count + " settings read from " + file);
                    return rules;
                }
                catch (Exception e) { Log.Line("could not read " + file + ": " + e.Message); }
            }
            Log.Line("no XorberaxLegacy.json found, so the mod's default settings are used.");
            return rules;
        }
    }
}
