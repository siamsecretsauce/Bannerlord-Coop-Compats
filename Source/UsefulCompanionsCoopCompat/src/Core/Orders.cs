using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace UsefulCompanionsCoopCompat
{
    /// <summary>What one player told their quartermaster. The defaults are the mod's.</summary>
    internal sealed class Order
    {
        internal string Hero;
        internal bool Active, Morale = true;
        internal int Days = 14, Percent = 5;

        /// <summary>Only what the mod's dialogue offers.</summary>
        internal static bool Valid(int days, int percent)
        {
            return (days == 7 || days == 14 || days == 21 || days == 28) && (percent == 1 || percent == 5 || percent == 10 || percent == 20);
        }
    }

    /// <summary>All players' orders. Stored in the save as one string, a type every save can hold with or without this module.</summary>
    internal sealed class OrderBook
    {
        private const string Header = "useful-companions-coop-orders 1";

        private readonly List<Order> _orders = new List<Order>();
        private readonly List<string> _unreadable = new List<string>();

        /// <summary>Set when the save was written by a newer version. It is then kept as it is and nothing is bought.</summary>
        internal string Foreign { get; private set; }
        internal int Count { get { return _orders.Count; } }

        /// <summary>The player's orders, or the mod's defaults if they never gave any.</summary>
        internal Order Of(string hero) { return _orders.FirstOrDefault(o => o.Hero == hero) ?? new Order { Hero = hero }; }

        internal void Put(Order order)
        {
            _orders.RemoveAll(o => o.Hero == order.Hero);
            _orders.Add(order);
        }

        /// <summary>An heir keeps the orders of the hero they follow, unless they have their own.</summary>
        internal void Move(string from, string to)
        {
            Order old = _orders.FirstOrDefault(o => o.Hero == from);
            if (old == null) return;
            _orders.Remove(old);
            if (_orders.Any(o => o.Hero == to)) return;
            old.Hero = to;
            _orders.Add(old);
        }

        internal string Write()
        {
            if (Foreign != null) return Foreign;
            var text = new StringBuilder(Header).Append('\n');
            foreach (Order o in _orders)
                text.Append("O|").Append(Uri.EscapeDataString(o.Hero)).Append('|').Append(o.Active ? 1 : 0).Append('|').Append(o.Days.ToString(CultureInfo.InvariantCulture))
                    .Append('|').Append(o.Percent.ToString(CultureInfo.InvariantCulture)).Append('|').Append(o.Morale ? 1 : 0).Append('\n');
            foreach (string line in _unreadable) text.Append(line).Append('\n');
            return text.ToString();
        }

        internal static OrderBook Read(string saved)
        {
            var book = new OrderBook();
            if (string.IsNullOrEmpty(saved)) return book;
            string[] lines = saved.Split('\n');
            if (lines[0] != Header) { book.Foreign = saved; return book; }
            foreach (string line in lines.Skip(1).Where(l => l.Length > 0))
            {
                string[] p = line.Split('|');
                int days, percent;
                if (p.Length == 6 && p[0] == "O" && p[1].Length > 0 && int.TryParse(p[3], NumberStyles.None, CultureInfo.InvariantCulture, out days)
                    && int.TryParse(p[4], NumberStyles.None, CultureInfo.InvariantCulture, out percent) && Order.Valid(days, percent))
                    book.Put(new Order { Hero = Uri.UnescapeDataString(p[1]), Active = p[2] == "1", Days = days, Percent = percent, Morale = p[5] == "1" });
                else
                {
                    book._unreadable.Add(line);
                    Log.Line("a line of the saved orders can't be read and is kept as it is: " + line);
                }
            }
            return book;
        }
    }
}
