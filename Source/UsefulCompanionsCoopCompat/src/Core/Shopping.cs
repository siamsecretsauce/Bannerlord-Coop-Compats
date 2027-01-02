using System;
using System.Collections.Generic;
using System.Linq;
using UsefulCompanionsCoopCompat.Net;

namespace UsefulCompanionsCoopCompat
{
    /// <summary>One kind of food on sale.</summary>
    internal sealed class Shelf
    {
        internal object Food;
        internal int Stock, Price, Buy;
        internal float Weight;
        internal int Left { get { return Stock - Buy; } }
    }

    /// <summary>
    /// Decides what a quartermaster buys. Only numbers, no game objects are changed here.
    /// Wanted is the food for the chosen number of days. "Cheapest" buys that amount from the cheapest food upwards and splits it
    /// between foods of nearly the same price. "Morale" evens out the different foods instead: no food counts for more than a
    /// share of the supply (2/7), so a party with plenty of only one food still gets others.
    /// </summary>
    internal sealed class Shopping
    {
        private const double Share = 3.5;
        private const int Most = 100000;

        private readonly List<Shelf> _shelves;
        private readonly Dictionary<object, int> _have = new Dictionary<object, int>();
        private long _money;
        private double _room;

        internal int Wanted { get; private set; }
        internal int Missing { get; private set; }
        internal long Cost { get; private set; }
        internal int Bought { get; private set; }
        internal int Shortage { get; private set; }

        /// <param name="perDay">What the party eats in a day.</param>
        /// <param name="food">All food the party has, including the meat of its livestock.</param>
        /// <param name="own">The party's amount of each food.</param>
        internal Shopping(List<Shelf> shelves, double perDay, int days, bool morale, int food, Dictionary<object, int> own, long money, double room)
        {
            _shelves = shelves.Where(s => s.Stock > 0 && s.Price > 0).OrderBy(s => s.Price).ToList();
            foreach (KeyValuePair<object, int> item in own) _have[item.Key] = Math.Max(0, item.Value);
            _money = Math.Max(0, money);
            _room = double.IsNaN(room) ? 0 : room;
            Wanted = double.IsNaN(perDay) || perDay <= 0 ? 0 : (int)Math.Min(Most, Math.Floor(perDay * days + 0.0001));
            Missing = Math.Max(0, Wanted - Math.Max(0, food));
            if (Wanted == 0) return;
            if (morale) Even(food); else Cheapest();
            Missing = Math.Max(0, Missing);
            if (Missing > 0) Shortage = Why();
        }

        private void Cheapest()
        {
            for (int i = 0; i < _shelves.Count && Missing > 0; i++)
            {
                int amount = Missing;
                if (i + 1 < _shelves.Count && _shelves[i + 1].Price < _shelves[i].Price * 1.1) amount -= Math.Min(_shelves[i + 1].Stock, amount / 2);
                Take(_shelves[i], amount);
            }
            for (int i = 0; i < _shelves.Count && Missing > 0; i++) Take(_shelves[i], Missing);
        }

        private void Even(int food)
        {
            int cap = (int)Math.Ceiling(Wanted / Share), meat = Math.Max(0, food - _have.Values.Sum());
            int variety = Wanted - meat - _have.Values.Sum(amount => Math.Min(amount, cap));
            while (variety > 0 && TakeRarest(cap)) variety--;
            while (Missing > 0 && TakeRarest(int.MaxValue)) { }
        }

        private bool TakeRarest(int cap)
        {
            Shelf best = null;
            int least = cap;
            // Sorted by price, so of two equally rare foods the cheaper one is taken.
            foreach (Shelf shelf in _shelves)
            {
                int have = Have(shelf);
                if (have >= least || !Possible(shelf)) continue;
                best = shelf;
                least = have;
            }
            if (best == null) return false;
            Take(best, 1);
            return true;
        }

        private int Have(Shelf shelf) { int have; return _have.TryGetValue(shelf.Food, out have) ? have : 0; }
        private bool Fits(Shelf shelf) { return shelf.Weight <= 0 || shelf.Weight <= _room; }
        private bool Possible(Shelf shelf) { return shelf.Left > 0 && shelf.Price <= _money && Fits(shelf); }

        private void Take(Shelf shelf, int amount)
        {
            amount = (int)Math.Min(Math.Min(amount, shelf.Left), _money / shelf.Price);
            if (shelf.Weight > 0) amount = (int)Math.Min(amount, Math.Max(0, Math.Floor(_room / shelf.Weight)));
            if (amount <= 0) return;
            shelf.Buy += amount;
            _have[shelf.Food] = Have(shelf) + amount;
            _money -= (long)amount * shelf.Price;
            _room -= (double)amount * shelf.Weight;
            Cost += (long)amount * shelf.Price;
            Bought += amount;
            Missing -= amount;
        }

        private int Why()
        {
            List<Shelf> left = _shelves.Where(s => s.Left > 0).ToList();
            if (left.Count == 0) return Short.Stock;
            return left.Any(Fits) ? Short.Funds : Short.Room;
        }
    }
}
