using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace XorberaxCoopCompat
{
    /// <summary>One player hero's account and loan at one town. Times are campaign milliseconds.</summary>
    internal sealed class Account
    {
        internal string Hero, Town;
        internal bool Open, Punished;
        internal long Balance, Revision, Loan, Owed;
        internal double Interest;
        internal long Opened, LastInterest, LoanStart, LoanDue, LastFee;
    }

    /// <summary>What a player's party is busy with: a lecture, training or work.</summary>
    internal sealed class Activity
    {
        internal string Hero, Town, Skill = "";
        internal int Kind, Hours, HoursDone, Xp, Day;
        internal long Start;
        internal List<string> People = new List<string>();
    }

    /// <summary>Everything the server remembers. Stored in the save as one string, a type every save can hold with or without this module.</summary>
    internal sealed class Ledger
    {
        private const string Header = "xorberax-coop-ledger 1";

        private long _counter;
        internal readonly List<Account> Accounts = new List<Account>();
        internal readonly List<Activity> Activities = new List<Activity>();
        internal readonly Dictionary<string, long> TrainAgain = new Dictionary<string, long>();
        internal readonly Dictionary<string, KeyValuePair<string, long>> WorkAgain = new Dictionary<string, KeyValuePair<string, long>>();
        /// <summary>"hero|town" and the day of the lecture that was attended there.</summary>
        internal readonly Dictionary<KeyValuePair<string, string>, int> Lectures = new Dictionary<KeyValuePair<string, string>, int>();
        private readonly List<string> _unreadable = new List<string>();

        /// <summary>Set when the save was written by a newer version. It is then kept as it is and nothing is changed.</summary>
        internal string Foreign { get; private set; }

        internal Account Find(string hero, string town) { return Accounts.FirstOrDefault(a => a.Hero == hero && a.Town == town); }

        internal Account Ensure(string hero, string town)
        {
            Account account = Find(hero, town);
            if (account == null) Accounts.Add(account = new Account { Hero = hero, Town = town });
            return account;
        }

        /// <summary>Called after every change, so a request made for an older state is recognised. Numbers are never used twice.</summary>
        internal void Changed(Account account)
        {
            account.Revision = ++_counter;
            if (!account.Open && account.Owed <= 0 && account.Balance <= 0) Accounts.Remove(account);
        }

        internal Activity ActivityOf(string hero) { return Activities.FirstOrDefault(a => a.Hero == hero); }

        /// <summary>An heir takes over the accounts and debts of the hero they follow, as with workshops and caravans.</summary>
        internal int Move(string from, string to)
        {
            int count = 0;
            foreach (Account old in Accounts.Where(a => a.Hero == from).ToList())
            {
                Account own = Find(to, old.Town);
                if (own == null) old.Hero = to;
                else
                {
                    own.Balance += old.Balance;
                    if (old.Open && !own.Open) { own.Open = true; own.Opened = old.Opened; own.LastInterest = old.LastInterest; own.Interest = old.Interest; }
                    if (old.Owed > 0)
                    {
                        if (own.Owed <= 0 || old.LoanDue < own.LoanDue) { own.LoanStart = old.LoanStart; own.LoanDue = old.LoanDue; own.Punished = old.Punished; own.LastFee = old.LastFee; }
                        own.Loan += old.Loan;
                        own.Owed += old.Owed;
                    }
                    Accounts.Remove(old);
                }
                Changed(own ?? old);
                count++;
            }
            Activities.RemoveAll(a => a.Hero == from);
            return count;
        }

        internal string Write()
        {
            if (Foreign != null) return Foreign;
            var text = new StringBuilder(Header).Append('\n');
            Put(text, "N", _counter);
            foreach (Account a in Accounts)
                Put(text, "A", a.Hero, a.Town, a.Open, a.Balance, a.Interest, a.Opened, a.LastInterest, a.Revision, a.Loan, a.Owed, a.LoanStart, a.LoanDue, a.Punished, a.LastFee);
            foreach (Activity a in Activities)
                Put(text, "B", a.Hero, a.Town, a.Kind, a.Start, a.Hours, a.HoursDone, a.Skill, a.Xp, a.Day, string.Join(",", a.People.Select(Uri.EscapeDataString)));
            foreach (KeyValuePair<string, long> t in TrainAgain) Put(text, "T", t.Key, t.Value);
            foreach (KeyValuePair<string, KeyValuePair<string, long>> w in WorkAgain) Put(text, "W", w.Key, w.Value.Key, w.Value.Value);
            foreach (KeyValuePair<KeyValuePair<string, string>, int> l in Lectures) Put(text, "L", l.Key.Key, l.Key.Value, l.Value);
            foreach (string line in _unreadable) text.Append(line).Append('\n');
            return text.ToString();
        }

        private static void Put(StringBuilder text, string kind, params object[] values)
        {
            text.Append(kind);
            foreach (object value in values)
            {
                var number = value as IFormattable;
                string part = value is bool ? ((bool)value ? "1" : "0")
                    : value is double ? ((double)value).ToString("R", CultureInfo.InvariantCulture)
                    : number != null ? number.ToString(null, CultureInfo.InvariantCulture) : (string)value;
                text.Append('|').Append(Uri.EscapeDataString(part ?? ""));
            }
            text.Append('\n');
        }

        internal static Ledger Read(string saved)
        {
            var ledger = new Ledger();
            if (string.IsNullOrEmpty(saved)) return ledger;
            string[] lines = saved.Split('\n');
            if (lines[0] != Header)
            {
                ledger.Foreign = saved;
                return ledger;
            }
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Length == 0) continue;
                try { ledger.ReadLine(lines[i].Split('|').Select(Uri.UnescapeDataString).ToArray()); }
                catch (Exception e)
                {
                    // Kept and written back, so a damaged line never silently deletes someone's money.
                    ledger._unreadable.Add(lines[i]);
                    Log.Line("a line of the saved ledger can't be read (" + e.Message + ") and is kept as it is: " + lines[i]);
                }
            }
            foreach (Account a in ledger.Accounts) if (a.Revision > ledger._counter) ledger._counter = a.Revision;
            return ledger;
        }

        private void ReadLine(string[] p)
        {
            switch (p[0])
            {
                case "N": _counter = Long(p[1]); break;
                case "A":
                    var a = new Account
                    {
                        Hero = p[1], Town = p[2], Open = p[3] == "1", Balance = Long(p[4]), Interest = double.Parse(p[5], CultureInfo.InvariantCulture),
                        Opened = Long(p[6]), LastInterest = Long(p[7]), Revision = Long(p[8]), Loan = Long(p[9]), Owed = Long(p[10]),
                        LoanStart = Long(p[11]), LoanDue = Long(p[12]), Punished = p[13] == "1", LastFee = Long(p[14])
                    };
                    if (a.Hero == "" || a.Town == "" || a.Balance < 0 || a.Owed < 0 || Find(a.Hero, a.Town) != null) throw new FormatException("not a valid account");
                    Accounts.Add(a);
                    break;
                case "B":
                    Activities.Add(new Activity
                    {
                        Hero = p[1], Town = p[2], Kind = (int)Long(p[3]), Start = Long(p[4]), Hours = (int)Long(p[5]), HoursDone = (int)Long(p[6]),
                        Skill = p[7], Xp = (int)Long(p[8]), Day = (int)Long(p[9]),
                        People = p[10].Split(',').Where(x => x != "").Select(Uri.UnescapeDataString).ToList()
                    });
                    break;
                case "T": TrainAgain[p[1]] = Long(p[2]); break;
                case "W": WorkAgain[p[1]] = new KeyValuePair<string, long>(p[2], Long(p[3])); break;
                case "L": Lectures[new KeyValuePair<string, string>(p[1], p[2])] = (int)Long(p[3]); break;
                default: throw new FormatException("unknown kind " + p[0]);
            }
        }

        private static long Long(string text) { return long.Parse(text, CultureInfo.InvariantCulture); }
    }
}
