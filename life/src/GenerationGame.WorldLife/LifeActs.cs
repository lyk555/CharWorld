using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// One thing a body does: which of the twelve (LifeWorld.Verbs), to whom or whose, what and how much, where. Whoever thinks it up, the
    /// rules (LifeWrongs) or a mind (LifeDeedHand), hands over the same; there is no "steal" among them, nor any other name for what it comes
    /// to: that follows from the facts of it (LifeWrong.Kind). The twelve are all there are; what is made of them is open.
    /// </summary>
    public sealed class LifeAct
    {
        /// <summary>go, watch, take, put, give, say, hit, spoil, hide, fire (or douse), shut, help.</summary>
        public string Do = "";
        /// <summary>Whom it is done to, or whose it is that is taken or spoilt; said: to whom ("*": to whoever is there and listens).</summary>
        public string Who = "";
        /// <summary>Goods by their id, a thing or an animal by its own; "" coins (hidden: "" themselves).</summary>
        public string What = "";
        public double Amount;
        /// <summary>Where to ("" here): a place.</summary>
        public string At = "";
        /// <summary>Said: of whom. Put: whose it was before ("" their own).</summary>
        public string Of = "";
        /// <summary>Said: what, in a sentence; done to a thing or an animal: how.</summary>
        public string Text = "";
        /// <summary>Said: whether it is so, as far as they know themselves; given: whether it is as much as they say.</summary>
        public bool True = true;
        /// <summary>Said, to somebody else than whom it is of: to whom ("*": to whoever listens); "" to their face.</summary>
        public string Ear = "";
        /// <summary>Said or given: they have the amount by it from whom it is said or given to.</summary>
        public bool Pays;
        /// <summary>Taken: straight home into the larder ("home"), turned into coins somewhere ("sold"), or in hand ("").</summary>
        public string Into = "";
        /// <summary>Watched, helped with, hidden: how long.</summary>
        public double Minutes;
    }

    /// <summary>
    /// The body: what somebody does with their own hands and mouth, done. It moves what there is to move and writes the line of the ledger; it
    /// does not ask whether it is right, nor who sees it, nor what comes of it (LifeWrongs, LifeLedger).
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>
        /// The twelve things a body can do. What people call wrongs, and kindnesses, are made of them with the facts: theft is to take what
        /// nobody said yes to; spoiling, to spoil what is another's; a swindle, to say what is not so and have money by it; short measure, to
        /// give less than one says; a debt denied, a false accusation, talk behind a back, telling on somebody and hush money are all said,
        /// true or not, to this ear or that; a blow is to hit; the door shut on somebody, to shut. To put what was taken from one into the
        /// house of another lays it on them; into the house it came from, gives it back; one's own, unseen, helps somebody who will not know whom to thank.
        /// </summary>
        public static readonly IReadOnlyList<string> Verbs = new[] { "go", "watch", "take", "put", "give", "say", "hit", "spoil", "hide", "fire", "douse", "shut", "help" };

        /// <summary>
        /// Somebody does this, here and now: coins and goods pass as far as the act says (there must be so much: whoever hands it over has
        /// looked), and it is written into the ledger (`store`: where what is taken or spoilt lies; null: with them, or laid by in their house).
        /// </summary>
        LifeWrong Acts(Resident r, LifeAct act, string place, double t, int cause = 0, SortedDictionary<string, double> store = null)
        {
            string me = PersonOf(r);
            _byId.TryGetValue(act.Who, out var other);
            double n = act.Amount;
            bool got = false;
            if (n > 0 && other != null)
                switch (act.Do)
                {
                    case "take":
                        got = true;
                        if (act.What.Length == 0)
                            Pays(other, r, n);
                        else
                        {
                            Add(store ?? StoreOf(other, r, act.What, place), act.What, -n);
                            if (act.Into == "sold")
                                r.State.Money += .5 * n * Goods(act.What).Price;
                            else
                                Add(act.Into == "home" ? LarderOf(r.State.Person.Home) : r.State.Stock, act.What, n);
                        }
                        break;
                    case "spoil":
                        if (act.What.Length == 0)
                            other.State.Money -= n;
                        else
                            Add(store ?? StoreOf(other, r, act.What, place), act.What, -n);
                        break;
                    case "put":
                        LetsGo(r, act.What, n);
                        break;
                    case "give" when !act.Pays:
                        LetsGo(r, act.What, n);
                        Gets(other, act.What, n);
                        break;
                    case "say":
                    case "give":
                        if (act.Pays)
                        {
                            got = true;
                            Pays(other, r, n);
                        }
                        break;
                }
            var w = Does(act.Do, me, act.Who, place, t, cause, act.Do == "put" ? "" : act.Of, act.True, act.Ear, got, whose: act.Do == "put" ? act.Of : "");
            (w.Goods, w.Amount) = (act.What, n);
            if (act.Do == "put" && n > 0)
            {
                w.Lies = true;
                _laid.Add(w.Id);
            }
            return w;
        }

        static void Pays(Resident from, Resident to, double n)
        {
            from.State.Money -= n;
            to.State.Money += n;
        }

        SortedDictionary<string, double> LarderOf(string home)
        {
            if (!_larders.TryGetValue(home, out var larder))
                _larders[home] = larder = new SortedDictionary<string, double>(StringComparer.Ordinal);
            return larder;
        }
    }
}
