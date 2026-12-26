using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// Getting something to eat, where going without tells on one's strength (LifeHealth): the laid-up eat at home and are brought
    /// something; the small ones eat first; whoever's house has nothing goes out to buy before the day's work; and whoever finds
    /// nothing to buy, or has nothing to buy it with, looks along the shore and the fields, the less for each the more do. So a town
    /// goes hungry when there is no food, not because nobody went for it.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>How many went looking for food today (the more, the less each finds), and the day it is of.</summary>
        int _foraging, _forageDay = -1;

        bool HungerTells => Aging && Trading;

        // Laid up: a meal of what is in the house when hungry, in bed; what they do otherwise as the bed has it.
        bool SickMeal(Resident r, LifePlace bed, double t, out Choice choice)
        {
            choice = default;
            if (!HungerTells || r.State.Hunger < .7 || Meals(bed.Id) < 1)
                return false;
            choice = new Choice { Place = bed, Doing = "eat", Why = LifeWhy.Hungry, Until = t + 35 * Minute };
            return true;
        }

        // What little there is at home is left to the small ones who have not eaten (but by one starving).
        bool LeftToSmall(Resident r, string home)
        {
            if (!HungerTells || Small(r) || r.State.Fasted > 24)
                return false;
            double small = 0;
            foreach (var x in _people)
                if (!x.Gone && x.State.Person.Home == home && x.State.Stage == LifeAges.AChild && x.State.Fasted > 5)
                    small += Eats(x);
            return small > 0 && Meals(home) - 1 < small;
        }

        // A meal (of so much of a grown one's) out of a larder, of this and that if no one thing is enough; false: not even half of it there.
        bool Meal(SortedDictionary<string, double> larder, double much)
        {
            var foods = larder.Where(kv => kv.Value > 1e-6 && Goods(kv.Key)?.Food == true).Select(kv => (Id: kv.Key, Meals: kv.Value * Goods(kv.Key).Meals)).ToList();
            if (much <= 0 || foods.Sum(f => f.Meals) < much * .5)
                return false;
            foreach (var f in foods.OrderBy(f => f.Meals >= much ? 0 : 1).ThenBy(f => f.Id, StringComparer.Ordinal).ToList())
            {
                double take = Math.Min(much, f.Meals);
                Add(larder, f.Id, -take / Goods(f.Id).Meals);
                much -= take;
                if (much <= 1e-9)
                    break;
            }
            return true;
        }

        // Nothing in the house and someone in it hungry: whether someone is to go for food now, work or not (one of them, not all).
        bool GoesForFood(Resident r)
        {
            if (!HungerTells || Small(r) || r.State.Person.Home.Length == 0 || Meals(r.State.Person.Home) >= 1)
                return false;
            string home = r.State.Person.Home;
            double longest = 0;
            foreach (var x in _people)
                if (!x.Gone && x.State.Person.Home == home)
                {
                    longest = Math.Max(longest, x.State.Fasted);
                    if (x != r && (x.State.Doing == "shop" || x.State.Doing == "forage"))
                        return false;
                }
            return longest > 14;
        }

        void Forage(Resident r, double t, List<Choice> options, bool awake, bool sleep)
        {
            var s = r.State;
            var p = s.Person;
            if (!HungerTells || sleep || !awake || p.Home.Length == 0 || Meals(p.Home) >= 1 || s.Health < .25)
                return;
            double hour = HourOf(t);
            if (hour < 6 || hour > 19)
                return;
            // A baker with flour bakes, and one without goes to the ship for it: that is the way to bread, not shellfish.
            if (options.Any(o => o.Why == LifeWhy.Restock) || MakesOf(p).Any(m => m.Who.Length > 0 && Goods(m.Makes)?.Food == true && m.Uses.Count > 0 && m.Uses.All(u => Have(s.Stock, u.Key) >= u.Value)) && hour < 14)
                return;
            double longest = Household(r).Max(x => x.State.Fasted);
            bool can = s.Money >= 3 && _town.Places.Any(pl => SellsFood(pl) && pl.OpenAt(hour) && HasFor(pl, "eat"));
            if (longest < (can ? 40 : 18))
                return;
            foreach (var place in _town.Places)
                if (!place.Gone && !place.Inside && (place.Kind == "quay" || place.Kind == "view" || place.Kind == "gate" || place.Kind == "yard"))
                    options.Add(new Choice { Place = place, Doing = "forage", Why = LifeWhy.Hungry, Until = t + 100 * Minute, Score = 1.1 + (longest - 18) / 24 - Far(s.To, place) + (place.Kind == "quay" || place.Kind == "view" ? .15 : 0) });
        }

        // An hour of looking: shellfish, greens, what others left; next to nothing in winter, and shared among all who look.
        void Forages(Resident r, double hours, double t)
        {
            int day = DayOf(t);
            if (_forageDay != day)
            {
                _forageDay = day;
                _foraging = 0;
            }
            var place = _town.Place(r.State.Place);
            bool shore = place != null && (place.Kind == "quay" || place.Kind == "view");
            string food = FoodFound(shore);
            if (food == null)
                return;
            int season = SeasonOf(day);
            double found = hours * 1.1 * (season == 3 ? .5 : season == 2 ? 1.1 : 1) * Works(r, t) / (1 + _foraging / 8.0);
            _foraging += hours > .5 ? 1 : 0;
            Add(r.State.Stock, food, found / Math.Max(.25, Goods(food).Meals));
        }

        [LifeNotSaved] readonly Dictionary<bool, string> _foodFound = new Dictionary<bool, string>();

        string FoodFound(bool shore)
        {
            if (_foodFound.TryGetValue(shore, out string known) && (known == null || Goods(known) != null))
                return known;
            var foods = _town.Goods.Where(g => g.Food).ToList();
            string best = foods.Where(g => shore ? g.Id.Contains("fish") || g.Name.Contains("鱼") || Names.Has(g.Name, "fish") : g.Id.Contains("veg") || g.Name.Contains("菜") || Names.Has(g.Name, "vegetables?|greens|cabbages?|potatoes|turnips?")).Select(g => g.Id).FirstOrDefault()
                          ?? foods.OrderBy(g => g.Price / Math.Max(.25, g.Meals)).ThenBy(g => g.Id, StringComparer.Ordinal).Select(g => g.Id).FirstOrDefault();
            return _foodFound[shore] = best;
        }

        // A trader who has run out and has not the coins for more is trusted by the ship with two packs of it (sacks, casks: one feeds
        // the baker's own and no more), while they owe it for no more than two: else a baker once without a coin would never bake again. How much of it; 0: no.
        double ShipTrusts(Resident r, string goods, double price)
        {
            if (!HungerTells)
                return 0;
            double pack = Goods(goods) is LifeGoods g && g.Size.Length > 0 && g.Per > 1 ? g.Per : 10;
            return r.State.OwesShip <= 2 * pack * price && Owned(r, goods) < pack * .25 && Keep(r, goods) >= pack * .5 && r.State.Money - 3 < pack * price ? Math.Min(2 * pack, Math.Floor(Keep(r, goods) / pack) * pack) : 0;
        }

        // The ship in: what was had on credit is paid for first, out of half the purse (the other half is to go on with).
        void PaysShip(Resident r, LifePlace quay, double t)
        {
            var s = r.State;
            if (s.OwesShip <= .01 || s.Money <= 3)
                return;
            double pay = Math.Round(Math.Min(s.OwesShip, (s.Money - 3) / 2) * 10) / 10;
            s.Money -= pay;
            s.OwesShip = Math.Max(0, s.OwesShip - pay);
        }

        // Winter in a world without cells (no fires are lit there one by one: years gone through at once): every house that can still buys its bundle a day.
        void WinterWood(double t)
        {
            if (!HungerTells || Cells != null || SeasonOf(DayOf(t)) != 3 || _town.Goods.FirstOrDefault(g => g.Fuel) is not LifeGoods wood)
                return;
            var seller = _town.Trades.Where(x => x.Sells.Contains(wood.Id) && _byId.TryGetValue(x.Who, out var by) && !by.Gone && Have(by.State.Stock, wood.Id) >= 1).Select(x => _byId[x.Who]).FirstOrDefault();
            if (seller == null)
                return;
            double price = PriceOf(seller.State.Person.Id, wood.Id);
            foreach (var home in _people.Where(x => !x.Gone && x != _player && x != seller && x.State.Person.Home.Length > 0 && AdultNow(x)).GroupBy(x => x.State.Person.Home).OrderBy(g => g.Key, StringComparer.Ordinal).ToList())
            {
                var pays = home.OrderByDescending(x => x.State.Money).ThenBy(x => x.Index).First();
                if (pays.State.Money < 6 || Have(seller.State.Stock, wood.Id) < 1)
                    continue;
                Add(seller.State.Stock, wood.Id, -1);
                pays.State.Money -= price;
                seller.State.Money += price;
            }
        }

        // What one heard a year ago and more and was no great matter (who was refused a tab, who paid) is forgotten; deaths, births, quarrels
        // and what somebody came up with are not. Nobody tells it any more by then (LifeSocial's Stale), so nothing that is said changes.
        void Forgets(double t)
        {
            foreach (var x in _people)
                x.State.Heard.RemoveAll(h => h.News.Weight < .7 && h.News.Goods.Length == 0 && t - h.Time > YearDays * Day && t - h.Time > Stale);
        }

        // Tabs a year old that will not be paid: a keeper strikes out half of them, a little one altogether, and trusts them again.
        void OldTabs(double t)
        {
            if (DayOf(t) % YearDays == 0)
                foreach (var x in _people)
                    x.State.OwesShip = x.State.OwesShip < 6 ? 0 : x.State.OwesShip / 2;
            foreach (var debt in _debts.Where(d => d.Amount > 0 && d.Debtor != PlayerId && d.Creditor != PlayerId && t - d.Since >= YearDays * Day).ToList())
            {
                if (!_byId.TryGetValue(debt.Debtor, out var by) || by.Gone || by.State.Money > debt.Amount * 2)
                    continue;
                bool all = debt.Amount < 6;
                debt.Amount = all ? 0 : Math.Round(debt.Amount * 5) / 10;
                debt.Since = t;
                Nudge(by, debt.Creditor, .06, Tongue.S("陈账给我勾掉了些"));
                if (all)
                    _debts.Remove(debt);
            }
        }

        // What went off tonight (so many meals of it): whoever in the house has gone long without eats it all the same, and may pay for it.
        void EatsFoul(string home, double meals)
        {
            if (meals < .25)
                return;
            foreach (var x in _people.Where(x => !x.Gone && x.State.Person.Home == home && x.State.Fasted > 16 && Eats(x) > 0).OrderByDescending(x => x.State.Fasted).ThenBy(x => x.Index))
            {
                double much = Math.Min(meals, Eats(x));
                if (much < .25)
                    return;
                meals -= much;
                x.State.AteFoul = true;
                x.State.Fasted *= 1 - much / Eats(x);
                x.State.Hunger *= 1 - .7 * much / Eats(x);
            }
        }

        // One who eats out and has small ones at home with nothing in the house: something for them from the same counter, as far as the purse goes.
        void HomeForSmall(Resident r, Resident keeper, LifePlace place, double t)
        {
            var s = r.State;
            string home = s.Person.Home;
            if (!HungerTells || keeper == null || s.Doing != "eat" || home.Length == 0 || Small(r))
                return;
            double small = _people.Where(x => !x.Gone && x.State.Person.Home == home && x.State.Stage == LifeAges.AChild).Sum(Eats);
            if (small > 0 && Meals(home) < small)
                StockUp(r, keeper, place, t);
        }

        // Something has come into the house: the small ones who have gone long without are fed first, the hungriest before the rest, at
        // whatever hour (woken for it), not whoever happens to sit down first.
        void FeedsSmall(string home)
        {
            if (!HungerTells || home.Length == 0 || !_larders.TryGetValue(home, out var larder))
                return;
            foreach (var x in _people.Where(x => !x.Gone && x.State.Person.Home == home && x.State.Stage == LifeAges.AChild && x.State.Fasted > 14).OrderByDescending(x => x.State.Fasted).ThenBy(x => x.Index).ToList())
            {
                if (!Meal(larder, Eats(x)))
                    return;
                x.State.Fasted = 0;
                x.State.Hunger = 0;
            }
        }

        // Eating on the tab with small ones at home gone long without: something for them on the same tab, if the keeper will have it.
        void TabForSmall(Resident r, Resident keeper, LifeDebt debt, double limit)
        {
            string home = r.State.Person.Home;
            if (!HungerTells || r.State.Doing != "eat" || home.Length == 0 || Small(r))
                return;
            foreach (var x in _people.Where(x => !x.Gone && x.State.Person.Home == home && x.State.Stage == LifeAges.AChild && x.State.Fasted > 14).ToList())
            {
                string food = Wanted(keeper, "eat");
                double price = food == null ? 0 : PriceOf(keeper.State.Person.Id, food);
                if (food == null || debt.Amount + price > limit + 4)
                    return;
                Add(keeper.State.Stock, food, -1);
                debt.Amount += price;
                if (!_larders.TryGetValue(home, out var larder))
                    _larders[home] = larder = new SortedDictionary<string, double>(StringComparer.Ordinal);
                Add(larder, food, 1);
                FeedsSmall(home);
            }
        }

        // Nights: to the house of someone laid up, or old, or small, with nothing in, someone near them with enough brings a couple of meals.
        void Brings(double t)
        {
            if (!HungerTells)
                return;
            foreach (var home in _people.Where(x => !x.Gone && x.State.Stage > LifeAges.InArms && x.State.Fasted > 16 && x.State.Person.Home.Length > 0).GroupBy(x => x.State.Person.Home).OrderBy(g => g.Key, StringComparer.Ordinal).ToList())
            {
                // (A house with a small one going without is helped, whatever its grown ones could do.)
                bool small = home.Any(x => Small(x) && x.State.Fasted > 20);
                if (Meals(home.Key) >= (small ? .25 : 1) || !small && home.Any(x => AdultNow(x) && x.State.Stage < LifeAges.AnOld && !Sick(x, t) && x.State.Fasted < 40 && x.State.Health > .4))
                    continue;
                var needs = home.OrderByDescending(x => x.State.Fasted).First();
                Resident best = null;
                double top = .15;
                foreach (var x in _people)
                {
                    if (x.Gone || !AdultNow(x) || x.State.Person.Home.Length == 0 || x.State.Person.Home == home.Key || Meals(x.State.Person.Home) < 1.5 + MealsWanted(x.State.Person.Home) * .5)
                        continue;
                    double score = home.Max(h => x.State.Close(h.State.Person.Id)) + .5 * x.State.Person.Trait("warm") + (home.Any(h => Blood(h.State.Person.Id, x.State.Person.Id)) ? 1 : 0) + .05 * Math.Min(6, Meals(x.State.Person.Home));
                    if (score > top)
                    {
                        top = score;
                        best = x;
                    }
                }
                if (best == null)
                    continue;
                double meals = Math.Min(2, Meals(best.State.Person.Home) - 1);
                var from = _larders[best.State.Person.Home];
                if (!_larders.TryGetValue(home.Key, out var to))
                    _larders[home.Key] = to = new SortedDictionary<string, double>(StringComparer.Ordinal);
                foreach (string food in from.Keys.Where(g => Goods(g)?.Food == true && from[g] >= 1).ToList())
                {
                    double n = Math.Min(Math.Floor(from[food]), Math.Ceiling(meals / Goods(food).Meals));
                    if (meals <= 0 || n < 1)
                        continue;
                    Add(from, food, -n);
                    Add(to, food, n);
                    meals -= n * Goods(food).Meals;
                }
                FeedsSmall(home.Key);
                Nudge(needs, best.State.Person.Id, .06, Tongue.S("家里揭不开锅时送过吃的"));
                LifeNote(t, Tongue.F($"{Name(best.State.Person.Id)}给{Name(needs.State.Person.Id)}家送了吃的"));
            }
        }
    }
}
