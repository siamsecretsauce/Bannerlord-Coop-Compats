using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Settlements;

namespace XorberaxCoopCompat
{
    /// <summary>What came of a request, and the sentence for the player.</summary>
    internal struct Result
    {
        internal bool Ok;
        internal string Text;
        internal static Result Done(string text) { return new Result { Ok = true, Text = text }; }
        internal static Result No(string text) { return new Result { Text = text }; }
    }

    /// <summary>
    /// Moves a hero's gold with the game's own action, which Coop sends to every player, and returns what really moved.
    /// Every balance is changed by exactly that number, so nothing can appear or vanish even if the game moves less than asked
    /// or another mod throws an error in the middle.
    /// </summary>
    internal static class Money
    {
        internal static int Take(Hero hero, int amount, Settlement to)
        {
            int before = hero.Gold;
            try
            {
                if (to == null) GiveGoldAction.ApplyBetweenCharacters(hero, null, amount, true);
                else GiveGoldAction.ApplyForCharacterToSettlement(hero, to, amount, true);
            }
            catch (Exception e) { Log.Line("an error while taking gold: " + e); }
            return before - hero.Gold;
        }

        internal static int Give(Hero hero, int amount, Settlement from)
        {
            int before = hero.Gold;
            try
            {
                if (from == null) GiveGoldAction.ApplyBetweenCharacters(null, hero, amount, true);
                else GiveGoldAction.ApplyForSettlementToCharacter(from, hero, amount, true);
            }
            catch (Exception e) { Log.Line("an error while giving gold: " + e); }
            return hero.Gold - before;
        }

        internal static bool Fits(Hero hero, long amount) { return hero.Gold + amount <= int.MaxValue; }
        internal static string Text(long amount) { return amount.ToString("#,##0", System.Globalization.CultureInfo.InvariantCulture) + " denars"; }
    }

    /// <summary>The bank's rules. Runs only on the server, on its game thread. The caller has already checked who asks and where they are.</summary>
    internal static class Bank
    {
        private const string MustRepay = "You must repay your loan first.";

        internal static Result Open(Ledger ledger, Rules rules, Hero hero, Settlement town)
        {
            Account account = ledger.Find(hero.StringId, town.StringId);
            if (account != null && account.Open) return Result.No("You already have an account here.");
            int price = OpeningCost(rules, town);
            if (hero.Gold < price) return Result.No("You cannot afford to open an account here. It costs " + Money.Text(price) + ".");
            int paid = Money.Take(hero, price, town);
            if (paid < price)
            {
                if (paid > 0) Money.Give(hero, paid, town);
                return Result.No("The payment failed, no account was opened.");
            }
            account = ledger.Ensure(hero.StringId, town.StringId);
            account.Open = true;
            account.Opened = account.LastInterest = Clock.Now;
            account.Interest = Interest(rules, town, account.Balance);
            ledger.Changed(account);
            return Result.Done("You opened an account with the bank of " + town.Name + " for " + Money.Text(paid) + ".");
        }

        internal static Result Deposit(Ledger ledger, Rules rules, Hero hero, Settlement town, int amount)
        {
            Account account = ledger.Find(hero.StringId, town.StringId);
            if (account == null || !account.Open) return Result.No("You have no account here.");
            if (Overdue(account)) return Result.No(MustRepay);
            if (amount <= 0) return Result.No("That is not a valid amount.");
            if (amount > hero.Gold) return Result.No("You do not have enough money to deposit.");
            if (account.Balance + amount > rules.Int("MaxBankBalance")) return Result.No("The bank is unable to hold more than " + Money.Text(rules.Int("MaxBankBalance")) + ".");
            int moved = Money.Take(hero, amount, null);
            if (moved <= 0) return Result.No("The deposit failed, nothing was changed.");
            account.Balance += moved;
            ledger.Changed(account);
            return Result.Done("You deposited " + Money.Text(moved) + ".");
        }

        internal static Result Withdraw(Ledger ledger, Rules rules, Hero hero, Settlement town, int amount)
        {
            Account account = ledger.Find(hero.StringId, town.StringId);
            if (account == null || !account.Open) return Result.No("You have no account here.");
            if (Overdue(account)) return Result.No(MustRepay);
            if (amount <= 0) return Result.No("That is not a valid amount.");
            if (amount > account.Balance) return Result.No("You do not have that much money in this bank.");
            if (!Money.Fits(hero, amount)) return Result.No("You cannot carry that much money on you.");
            int moved = Money.Give(hero, amount, null);
            if (moved <= 0) return Result.No("The withdrawal failed, nothing was changed.");
            account.Balance -= moved;
            // The interest is fixed when it is paid. Without this, it would still be paid next time on money that was taken out.
            account.Interest = Math.Min(account.Interest, Interest(rules, town, account.Balance));
            ledger.Changed(account);
            return Result.Done("You withdrew " + Money.Text(moved) + ".");
        }

        internal static Result Close(Ledger ledger, Hero hero, Settlement town)
        {
            Account account = ledger.Find(hero.StringId, town.StringId);
            if (account == null || !account.Open) return Result.No("You have no account here.");
            if (!Money.Fits(hero, account.Balance)) return Result.No("You cannot carry that much money on you.");
            int moved = account.Balance == 0 ? 0 : Money.Give(hero, (int)account.Balance, null);
            account.Balance -= moved;
            account.Open = account.Balance > 0;
            ledger.Changed(account);
            return account.Open ? Result.No("The bank could not pay out everything, so your account stays open.")
                : Result.Done("You closed your account with the bank of " + town.Name + ". " + Money.Text(moved) + " were returned to you.");
        }

        internal static Result Borrow(Ledger ledger, Rules rules, Hero hero, Settlement town, int amount)
        {
            if (hero.Clan == null) return Result.No("You need a clan to take out a loan.");
            Account account = ledger.Find(hero.StringId, town.StringId);
            if (account != null && account.Owed > 0) return Result.No("You already have a loan here.");
            if ((int)hero.Clan.Renown < rules.Int("MinimumRenownRequiredToTakeOutLoan"))
                return Result.No("You must have at least " + rules.Int("MinimumRenownRequiredToTakeOutLoan") + " renown to take out a loan.");
            if (amount < rules.Int("MinimumLoanAmount")) return Result.No("The bank doesn't lend less than " + Money.Text(rules.Int("MinimumLoanAmount")) + ".");
            long most = MostLoan(rules, hero.Clan.Renown);
            if (amount > most) return Result.No("The bank doesn't lend you more than " + Money.Text(most) + ".");
            if (!Money.Fits(hero, amount)) return Result.No("You cannot carry that much money on you.");
            int moved = Money.Give(hero, amount, null);
            if (moved <= 0) return Result.No("The loan failed, nothing was changed.");
            float renown = (float)Math.Max((double)moved / rules.Int("AvailableLoanAmountPerRenown") * rules.Int("RenownCostPerLoanAmountDivisor"), 1);
            account = ledger.Ensure(hero.StringId, town.StringId);
            account.Loan = account.Owed = moved;
            account.LoanStart = Clock.Now;
            account.LoanDue = Clock.Now / Clock.Day * Clock.Day + rules.Int("LoanTerm") * Clock.Day;
            account.Punished = false;
            account.LastFee = 0;
            ledger.Changed(account);
            LoseRenown(hero.Clan, renown);
            return Result.Done("You took out a loan of " + Money.Text(moved) + " and lost " + renown.ToString("0.#") + " renown. Repay it at this bank within " + DaysLeft(account) + ".");
        }

        internal static Result Repay(Ledger ledger, Hero hero, Settlement town)
        {
            Account account = ledger.Find(hero.StringId, town.StringId);
            if (account == null || account.Owed <= 0) return Result.No("You have no loan here.");
            if (hero.Gold < account.Owed) return Result.No("You do not have enough money to repay this loan.");
            int moved = Money.Take(hero, (int)account.Owed, town);
            if (moved <= 0) return Result.No("The repayment failed, nothing was changed.");
            account.Owed -= moved;
            bool paid = account.Owed <= 0;
            if (paid)
            {
                account.Loan = account.Owed = account.LoanStart = account.LoanDue = account.LastFee = 0;
                account.Punished = false;
            }
            ledger.Changed(account);
            return paid ? Result.Done("You repaid your loan of " + Money.Text(moved) + " at " + town.Name + ".") : Result.No("Only " + Money.Text(moved) + " of your loan could be repaid.");
        }

        /// <summary>One day at one account. Loans are only punished while their player is online, so nobody comes back to a war.</summary>
        internal static void Day(Ledger ledger, Rules rules, Hero hero, Settlement town, Account account, bool online, List<string> lines, ref string alert)
        {
            bool changed = false;
            long now = Clock.Now;
            int most = rules.Int("MaxBankBalance");
            if (account.Open && account.Balance < most && now - account.LastInterest >= rules.Int("InterestAccrualRateInDays") * Clock.Day)
            {
                if (account.Owed <= 0)
                {
                    long grown = account.Balance + (long)Math.Max(account.Interest, 0);
                    account.Interest = Interest(rules, town, grown);
                    account.Balance = Math.Min(grown, most);
                    lines.Add("Your balance at the bank of " + town.Name + " has grown to " + Money.Text(account.Balance) + ".");
                }
                account.LastInterest = now;
                changed = true;
            }
            if (account.Owed > 0 && online)
            {
                if (now <= account.LoanDue)
                {
                    if (account.LoanDue - now <= 2 * Clock.Day) lines.Add("Your loan of " + Money.Text(account.Owed) + " at " + town.Name + " is due in less than " + DaysLeft(account) + ".");
                }
                else if (!account.Punished)
                {
                    account.Punished = true;
                    account.LastFee = now;
                    changed = true;
                    float renown = rules.Int("RenownLossForUnpaidLoan");
                    if (hero.Clan != null) LoseRenown(hero.Clan, renown);
                    Coop.AddCrime(hero, town.MapFaction, rules.Int("CrimeRatingIncreaseForUnpaidLoan"), 100);
                    alert = "You failed to repay your loan to the bank of " + town.Name + " in time and lost " + renown + " renown. The "
                        + FactionName(town) + " will treat you as an outlaw if you do not repay your debt.";
                }
                else if (now - account.LastFee >= 7 * Clock.Day)
                {
                    account.LastFee = now;
                    changed = true;
                    long fee = (long)Math.Round(town.Town.Prosperity * rules.Number("LoanLateFeeInterestRatePerSettlementProsperityFactor"));
                    account.Owed = Math.Min(account.Owed + Math.Max(fee, 0), int.MaxValue);
                    float crime = Coop.AddCrime(hero, town.MapFaction, rules.Int("RecurringCrimeRatingIncreaseForUnpaidLoan"), rules.Int("MaxCriminalRatingForUnpaidLoan"));
                    lines.Add("Your unpaid loan at " + town.Name + " has grown to " + Money.Text(account.Owed) + "."
                        + (crime > 0 ? " Your criminal rating with the " + FactionName(town) + " has increased by " + crime.ToString("0") + "." : ""));
                }
            }
            if (changed) ledger.Changed(account);
        }

        internal static bool Overdue(Account account) { return account.Owed > 0 && Clock.Now > account.LoanDue; }

        private static string DaysLeft(Account account)
        {
            long days = (account.LoanDue - Clock.Now + Clock.Day - 1) / Clock.Day;
            return days <= 1 ? "1 day" : days + " days";
        }

        internal static int OpeningCost(Rules rules, Settlement town)
        {
            return (int)(rules.Int("BankAccountOpeningCostBase") + Math.Round(town.Town.Prosperity * rules.Number("BankAccountOpeningCostSettlementProsperityFactor")));
        }

        internal static double Interest(Rules rules, Settlement town, long balance)
        {
            return Math.Round((balance + (double)town.Town.Prosperity) * rules.Number("InterestRatePerSettlementProsperityFactor"));
        }

        internal static long MostLoan(Rules rules, float renown)
        {
            int step = rules.Int("MinimumLoanAmount");
            return Math.Min((long)(Math.Max((double)renown * rules.Int("AvailableLoanAmountPerRenown"), 0) / step) * step, int.MaxValue);
        }

        /// <summary>The game can only add renown. It is set here, and adding nothing afterwards is what makes Coop send the new number to everyone.</summary>
        private static void LoseRenown(Clan clan, float amount)
        {
            clan.Renown = Math.Max(clan.Renown - amount, 0);
            clan.AddRenown(0f, false);
        }

        private static string FactionName(Settlement town) { return town.MapFaction == null || town.MapFaction.Name == null ? "town" : town.MapFaction.Name.ToString(); }
    }
}
