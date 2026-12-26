using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// Families and the generations (Docs/LifeCycle_Plan_20261222.md 6, 7): who is whose by blood; couples have children, by their age,
    /// strength, means and wish; children grow up into their parents' work or another's, marry, move out; what a shop is, someone takes
    /// over. What a mind decides (LifeWish, a proposal in a talk) goes before the rules here; the rules are for whoever says nothing.
    /// </summary>
    public sealed partial class LifeWorld
    {
        // ── by blood ──

        /// <summary>Whether two are near by blood (parent and child, brothers and sisters, grandparent and grandchild, uncle and niece): who does not marry whom.</summary>
        public bool Blood(string a, string b)
        {
            if (!Aging || a == b || !_byId.TryGetValue(a ?? "", out var x) || !_byId.TryGetValue(b ?? "", out var y))
                return false;
            IEnumerable<string> Up(LifeState s) => new[] { s.Mother, s.Father }.Where(p => p.Length > 0);
            IEnumerable<string> Up2(LifeState s) => Up(s).Where(_byId.ContainsKey).SelectMany(p => Up(_byId[p].State));
            var ux = Up(x.State).ToList();
            var uy = Up(y.State).ToList();
            if (ux.Contains(b) || uy.Contains(a) || ux.Any(uy.Contains))
                return true;
            var gx = Up2(x.State).ToList();
            var gy = Up2(y.State).ToList();
            return gx.Contains(b) || gy.Contains(a) || gx.Any(uy.Contains) || gy.Any(ux.Contains);
        }

        /// <summary>Someone's children, the eldest first (`living` only those living here).</summary>
        public IEnumerable<string> ChildrenOf(string id, bool living = true) => !Aging ? Enumerable.Empty<string>()
            : _people.Where(x => (!living || !x.Gone) && (x.State.Mother == id || x.State.Father == id)).OrderBy(x => x.State.Born).Select(x => x.State.Person.Id);

        // A parent's parent.
        bool BloodUp(string id, string other) => _byId.TryGetValue(id, out var x) && new[] { x.State.Mother, x.State.Father }.Any(p => p.Length > 0 && _byId.TryGetValue(p, out var up) && (up.State.Mother == other || up.State.Father == other));

        /// <summary>What another is to someone, in a word (爹, 娘, 儿子, 女儿, 丈夫, 妻子, 兄弟, 姐妹, 孙子…); "" nothing by blood or marriage.</summary>
        public string KinWord(string id, string other)
        {
            if (!Aging || !_byId.TryGetValue(id ?? "", out var x) || !_byId.TryGetValue(other ?? "", out var y))
                return "";
            bool she = y.State.Sex == "f";
            var a = x.State;
            var b = y.State;
            if (a.Spouse == other)
                return she ? Tongue.S("妻子") : Tongue.S("丈夫");
            if (a.Mother == other)
                return Tongue.S("娘");
            if (a.Father == other)
                return Tongue.S("爹");
            if (b.Mother == id || b.Father == id)
                return she ? Tongue.S("女儿") : Tongue.S("儿子");
            if (a.Mother.Length > 0 && a.Mother == b.Mother || a.Father.Length > 0 && a.Father == b.Father)
                return she ? Tongue.S("姐妹") : Tongue.S("兄弟");
            foreach (string p in new[] { a.Mother, a.Father })
                if (p.Length > 0 && _byId.TryGetValue(p, out var up) && (up.State.Mother == other || up.State.Father == other))
                    return she ? Tongue.S("奶奶辈") : Tongue.S("爷爷辈");
            foreach (string p in new[] { b.Mother, b.Father })
                if (p.Length > 0 && _byId.TryGetValue(p, out var up) && (up.State.Mother == id || up.State.Father == id))
                    return she ? Tongue.S("孙女") : Tongue.S("孙子");
            return "";
        }

        // ── with child ──

        // How much a woman (with her husband) would have a child now, by the rules: fewer the more there are, in want, or in a full house.
        double WantsChild(Resident her, Resident him)
        {
            var wishes = new[] { her.State.Wish?.Child ?? double.NaN, him.State.Wish?.Child ?? double.NaN }.Where(w => !double.IsNaN(w)).ToList();
            int have = ChildrenOf(her.State.Person.Id).Count();
            double wish = wishes.Count > 0 ? wishes.Average() : (have == 0 ? 1 : have == 1 ? .85 : have == 2 ? .65 : have == 3 ? .45 : have == 4 ? .25 : .1) * (.75 + .5 * her.State.Person.Trait("warm"));
            var house = Household(her).ToList();
            double each = house.Sum(x => x.State.Money) / Math.Max(1, house.Count);
            return Math.Min(1, wish) * (HungerTells && house.Any(x => x.State.Fasted > 26) ? .15 : 1) * (each < 2 ? .5 : each < 5 ? .8 : 1) * (house.Count >= 9 ? .15 : house.Count >= 7 ? .5 : 1);
        }

        void Conceive(double t)
        {
            double law = _town.Rules[LifeRules.Fertile];
            if (law <= 0)
                return;
            double year = YearDays;
            foreach (var her in _people)
            {
                var s = her.State;
                if (her.Gone || s.Sex != "f" || s.Spouse.Length == 0 || !double.IsNaN(s.Due) || s.Stage < LifeAges.Grown || s.Health < .35 || !_byId.TryGetValue(s.Spouse, out var him) || him.Gone
                    || him.State.Sex == "f" || him.State.Person.Home != s.Person.Home || Sick(her, t) || Sick(him, t))
                    continue;
                // The years one can bear in: as from sixteen to forty-five of a life whose old age begins at fifty-five.
                double age = (AgeOf(her, t) - _town.Ages.Adult) / Math.Max(1, _town.Ages.Old - _town.Ages.Adult);
                double can = age < 0 || age > .75 ? 0 : age < .1 ? .7 : age < .4 ? 1 : age < .58 ? .7 : .3;
                if (!double.IsNaN(s.Bore) && t - s.Bore < year * .8 * Day)
                    can *= .15;
                double chance = Math.Min(.97, .85 * can * WantsChild(her, him) * law * Math.Min(1, .4 + s.Health));
                if (chance <= 0 || Hash(her.Index, DayOf(t), 0, 320) >= 1 - Math.Pow(1 - chance, 1 / year))
                    continue;
                s.Due = t + .75 * year * Day * (.96 + .06 * Hash(her.Index, DayOf(t), 1, 320));
                s.DueBy = s.Spouse;
                LifeNote(t, Tongue.F($"{Name(s.Person.Id)}有了身孕"));
                React(s.Person.Id, Tongue.S("你有了身孕。"), s.Spouse, s.Place, t);
            }
        }

        void GivesBirth(Resident her, double t)
        {
            var s = her.State;
            var p = s.Person;
            string mother = p.Id, father = s.DueBy;
            s.Due = double.NaN;
            s.DueBy = "";
            s.Bore = t;
            var midwife = _people.Where(x => !x.Gone && x != her && HealSkill(x) >= .3 && !Sick(x, t) && (HealerOf(x).Birth || _town.Healers.All(h => h.Who != x.State.Person.Id))).OrderByDescending(HealSkill).FirstOrDefault();
            // What may go wrong has its reasons: little strength, a cold house, nobody who knows how to help.
            double risk = .02 + .1 * Math.Max(0, .8 - s.Health) + (s.Cold > .8 ? .03 : 0) + (midwife == null ? .025 : 0) + Math.Max(0, AgeOf(her, t) / _town.Ages.Old - .7) * .08;
            int n = ++_born;
            if (midwife != null)
            {
                double price = Math.Min(s.Money, HealerOf(midwife).Price);
                if (midwife.State.Person.Home != p.Home)
                {
                    s.Money -= price;
                    midwife.State.Money += price;
                }
                Nudge(her, midwife.State.Person.Id, .08, Tongue.S("给我接过生"));
                Learn(midwife, HealCraft, 6, t);
            }
            var childbed = Illness("childbed");
            if (childbed != null && s.Ill == null && Hash(her.Index, n, 0, 321) < (risk * 1.5 + childbed.Birth * .5) * _town.Rules[LifeRules.Catching])
                FallIll(her, "childbed", t, "", true);
            s.Health -= .12;
            if (Hash(her.Index, n, 1, 321) < risk * 1.2)
            {
                s.Mood = Math.Max(-1, s.Mood - .7);
                Chronicled("died", mother, "", Tongue.F($"{Name(mother)}的孩子没能活着生下来{(midwife == null ? Tongue.S("，镇上没人会接生") : "")}。"), t);
                Announce("death", mother, Tongue.F($"{Name(mother)}的孩子没能活下来。"), p.Home, t, .7);
                React(mother, Tongue.S("你的孩子没能活着生下来。"), father, p.Home, t);
                return;
            }
            string sex = Hash(her.Index, n, 2, 321) < .51 ? "m" : "f";
            var him = father.Length > 0 && _byId.TryGetValue(father, out var f) ? f : null;
            string id;
            do
                id = "born" + n++;
            while (_byId.ContainsKey(id));
            _born = n - 1;
            string family = FamilyName(him ?? her);
            var like = sex == "f" ? p : him?.State.Person ?? p;
            var kind = _town.Kinds.FirstOrDefault(k => k.Id == (sex == "f" ? "girl" : "boy")) ?? _town.Kinds.FirstOrDefault(k => k.Id == "child");
            var child = new LifePerson
            {
                Id = id, Name = NewName(family, sex, n), Family = family, Sex = sex, Home = p.Home, OfTheWorld = true, Money = 0,
                Kind = kind?.Id ?? like.Kind, Code = kind?.Code ?? like.Code, Variant = kind != null ? n : like.Variant + 41 * n, Who = kind?.Who ?? like.Who,
                Parents = new[] { mother, father }.Where(x => x.Length > 0).ToList(),
                Nature = NatureOf(her, him, n),
            };
            child.At = (double[])(_town.Place(p.Home)?.At ?? s.To).Clone();
            _town.People.Add(child);
            var r = Add(child, t);
            var c = r.State;
            c.Born = t;
            c.Sex = sex;
            c.Mother = mother;
            c.Father = father;
            c.Stage = _town.Ages.StageAt(0);
            Unlearnt(r);
            c.Health = Math.Max(.3, Math.Min(.8, .45 + .35 * Math.Min(1, s.Health + .12)));
            InArms(r);
            if (c.Stage != LifeAges.InArms)
                child.Habit = ChildsDay();
            // A family, from the first day: how close, by what they are to each other.
            void Tied(Resident x, double close, string why, double back, string whyBack)
            {
                if (x == null || x.Gone)
                    return;
                c.Bonds[x.State.Person.Id] = new LifeBond { Close = close, Base = close * .8, Why = why };
                x.State.Bonds[id] = new LifeBond { Close = back, Base = back * .8, Why = whyBack };
            }
            Tied(her, .85, sex == "f" ? Tongue.S("母女") : Tongue.S("母子"), .9, sex == "f" ? Tongue.S("母女") : Tongue.S("母子"));
            Tied(him, .75, sex == "f" ? Tongue.S("父女") : Tongue.S("父子"), .8, sex == "f" ? Tongue.S("父女") : Tongue.S("父子"));
            foreach (var x in _people.Where(x => !x.Gone && x != r && x != her && x != him && Blood(id, x.State.Person.Id)).ToList())
                Tied(x, .5, BloodUp(id, x.State.Person.Id) ? Tongue.S("祖孙") : Tongue.S("亲戚"), .5, Tongue.S("亲戚"));
            TradeChanged();
            Begin(r, t);
            s.Mood = Math.Min(1, s.Mood + .5);
            if (him != null)
                him.State.Mood = Math.Min(1, him.State.Mood + .5);
            string text = Tongue.F($"{Name(mother)}{(him != null ? Tongue.F($"和{Name(father)}") : "")}得了个{(sex == "f" ? Tongue.S("女儿") : Tongue.S("儿子"))}，叫{child.Name}。");
            Chronicled("born", id, mother, text, t);
            Announce("born", mother, text, p.Home, t, .8);
            React(mother, text, id, p.Home, t);
            if (him != null)
                React(father, text, id, p.Home, t);
            Joined?.Invoke(id);
            Comes("birth", () => new JObject { ["who"] = id, ["name"] = child.Name, ["mother"] = mother, ["father"] = father });
        }

        SortedDictionary<string, double> NatureOf(Resident her, Resident him, int n)
        {
            var nature = new SortedDictionary<string, double>(StringComparer.Ordinal);
            int i = 0;
            foreach (string trait in new[] { "social", "curious", "diligent", "warm", "proud", "temper", "talkative", "tact" })
            {
                ++i;
                double from = him == null || Hash(her.Index, n, i, 322) < .5 ? her.State.Person.Trait(trait) : him.State.Person.Trait(trait);
                nature[trait] = Math.Round(Math.Max(0, Math.Min(1, .5 * from + .5 * Hash(her.Index, n, i, 323))), 2);
            }
            return nature;
        }

        static bool Han(char c) => c >= 0x4E00 && c <= 0x9FFF;

        // The one character a family goes by (老周: 周; 王掌柜: 王; 阿福: 福); "" for names not written so.
        static string FamilyName(Resident r)
        {
            var p = r.State.Person;
            if (p.Family.Length > 0)
                return p.Family;
            string name = p.Name;
            if (Tongue.English && Names.Family(name) is string family)
                return family;
            if (name.Length < 2 || !Han(name[0]))
                return "";
            // (阿福, 石头, 秀英: what they are called, not a family.)
            return name[0] == '老' && name.Length == 2 ? name.Substring(1, 1) : FamilyEnds.Any(x => name.Length == x.Length + 1 && name.EndsWith(x, StringComparison.Ordinal)) ? name.Substring(0, 1) : "";
        }

        static readonly string[] FamilyEnds = { "掌柜", "先生", "老板", "嫂", "婶", "伯", "公", "叔", "师傅", "太太", "夫人" };

        const string BoysWords = "山海石松柱旺生田春江河林根宝平安成顺福贵全满仓虎龙牛树青明亮远", GirlsWords = "花莲梅兰秀英珠巧月云桂香凤燕杏桃菊芹翠玉珍霞春喜枝叶萍小妮红";
        static readonly string[] BoysNames = { "Tom", "Will", "Jack", "Ned", "Hugh", "Rafe", "Adam", "Simon", "Peter", "Giles" }, GirlsNames = { "Ann", "Joan", "Kate", "Meg", "Alice", "Rose", "Emma", "Nell", "Agnes", "Maud" };

        string NewName(string family, string sex, int n)
        {
            var used = new HashSet<string>(_people.Select(x => x.State.Person.Name), StringComparer.Ordinal);
            var given = sex == "f" ? _town.GirlsNames : _town.BoysNames;
            for (int i = 0; i < given.Count; ++i)
                if (given[(int)(Hash(n, 0, 0, 324) * given.Count + i) % given.Count] is string name && !used.Contains(name))
                    return name;
            if (Tongue.English)
            {
                // (By their family's name; all of these taken, with a second one between.)
                var names = sex == "f" ? GirlsNames : BoysNames;
                string after = family.Length > 0 ? " " + family : "";
                for (int i = 0; ; ++i)
                {
                    string one = names[((int)(Hash(n, 0, 1, 324) * names.Length) + i) % names.Length], name = (i < names.Length ? one : one + " " + names[(int)(Hash(n, i, 3, 324) * names.Length) % names.Length] + (i < 9 * names.Length ? "" : " " + (i / names.Length))) + after;
                    if (!used.Contains(name))
                        return name;
                }
            }
            if (family.Length == 0 && !_people.Any(x => x.State.Person.Name.Length > 0 && Han(x.State.Person.Name[0])))
            {
                var names = sex == "f" ? GirlsNames : BoysNames;
                for (int i = 0; ; ++i)
                {
                    string name = names[(int)(Hash(n, i, 1, 324) * names.Length) % names.Length] + (i < names.Length ? "" : " " + (i - names.Length + 2));
                    if (!used.Contains(name))
                        return name;
                }
            }
            string words = sex == "f" ? GirlsWords : BoysWords;
            for (int i = 0; ; ++i)
            {
                string one = words[(int)(Hash(n, i, 2, 324) * words.Length) % words.Length].ToString();
                if (family.Length == 0)
                {
                    // Of a family that goes by no name: called as the town calls its own (阿春, 小梅, 春生).
                    string two = words[(int)(Hash(n, i, 5, 324) * words.Length) % words.Length].ToString();
                    double way = Hash(n, i, 6, 324);
                    string called = way < .3 ? "阿" + one : way < .55 ? "小" + one : two != one ? two + one : one + "儿";
                    if (!used.Contains(called))
                        return called;
                    continue;
                }
                string name = family + (i > 12 || Hash(n, i, 3, 324) < .35 ? words[(int)(Hash(n, i, 4, 324) * words.Length) % words.Length].ToString() : "") + one;
                if (!used.Contains(name))
                    return name;
            }
        }

        /// <summary>What someone's mind has said of the great things of their life: how much they want a child (NaN not said), whom to marry ("none" nobody), whom to leave their work to. What names nobody here is left out.</summary>
        public void TakeWish(string id, double child, string marry, string heir)
        {
            if (!Aging || StateOf(id) is not LifeState s)
                return;
            bool Someone(string who) => who.Length > 0 && who != id && StateOf(who) != null;
            s.Wish = new LifeWish
            {
                Child = double.IsNaN(child) ? double.NaN : Math.Max(0, Math.Min(1, child)), Marry = marry == "none" ? "none" : Someone(marry ?? "") && !Kin(id, marry) ? marry : "", Heir = Someone(heir ?? "") ? heir : "", Said = Now,
            };
        }

        // ── growing into work ──

        // Whose footsteps they follow: the parent of their own sex for the most part, one with work before one without; none: whoever raised them.
        Resident After(Resident r)
        {
            var s = r.State;
            Resident Living(string id) => id.Length > 0 && _byId.TryGetValue(id, out var x) && !x.Gone && !x.State.Retired ? x : null;
            var same = Living(s.Sex == "f" ? s.Mother : s.Father);
            var other = Living(s.Sex == "f" ? s.Father : s.Mother);
            if (same != null && other != null)
                return (same.State.Person.Work.Length == 0 && other.State.Person.Work.Length > 0 ? .4 : .12) > Hash(r.Index, 1, 0, 325) ? other : same;
            return same ?? other ?? Household(r).Where(x => x != r && AdultNow(x) && !x.State.Retired && x.State.Person.Habit.Count > 0).OrderBy(x => x.State.Sex == s.Sex ? 0 : 1).ThenByDescending(x => x.State.Person.Work.Length > 0).ThenBy(x => x.Index).FirstOrDefault();
        }

        static List<LifeHabitStep> Sober(List<LifeHabitStep> day) => day.Select(x => new LifeHabitStep { From = x.From, At = x.Doing == "drink" ? "home" : x.At, Doing = x.Doing == "drink" ? "rest" : x.Doing }).ToList();

        bool KindRow(LifePerson p) => p.Kind.Length > 0 && _town.Makes.Any(m => m.Who.Length == 0 && m.Kind == p.Kind);

        // Half-grown: at the side of whoever they take after, helping and learning. In words, what they do.
        string HelpsAt(Resident r, double t)
        {
            var with = After(r);
            if (with == null)
            {
                NewDay(r, HomesDay());
                return "";
            }
            var p = r.State.Person;
            var of = with.State.Person;
            NewDay(r, Sober(of.Habit));
            if (of.Work.Length == 0)
                return with.State.Person.Id == r.State.Mother ? Tongue.S("跟着娘操持家里") : Tongue.S("帮着家里干活");
            p.Work = of.Work;
            p.Wage = of.Wage;
            if (Trading && (MakesOf(of).Count > 0 || _town.Mends.Any(m => m.By == of.Id) || HealSkill(with) > 0))
                r.State.Master = of.Id;
            TradeChanged();
            bool she = r.State.Sex == "f";
            string who = with.State.Person.Id == r.State.Father ? she ? Tongue.S("她爹") : Tongue.S("他爹") : with.State.Person.Id == r.State.Mother ? she ? Tongue.S("她娘") : Tongue.S("他娘") : Name(of.Id);
            return Tongue.F($"跟着{who}干活{(r.State.Master.Length > 0 && MakesOf(of).Count > 0 ? Tongue.F($"，学{CraftName(MakesOf(of)[0].Id)}") : "")}");
        }

        // Grown: what they learnt is theirs to live by; the shop's second child, or one with nothing learnt, looks for something.
        string ComesOfAge(Resident r, double t)
        {
            var s = r.State;
            var p = s.Person;
            if (s.Master.Length > 0 && _byId.TryGetValue(s.Master, out var master) && !master.Gone)
            {
                bool own = s.Mother == s.Master || s.Father == s.Master;
                foreach (var m in MakesOf(master.State.Person).ToList())
                    if (Skill(r, m.Id) >= .2)
                        TakeUp(r, m.Id);
                if (KindRow(master.State.Person))
                {
                    s.Master = "";
                    AsKind(r, master.State.Person);
                    NewDay(r, master.State.Person.Habit);
                    s.Takes.Clear();
                    TradeChanged();
                    return Tongue.F($"自己能干活了，跟{Name(master.State.Person.Id)}一样{(MakesOf(p).Count > 0 ? CraftName(MakesOf(p)[0].Id) : Tongue.S("过日子"))}");
                }
                if (own && Kept(s.Master) != null && !_people.Any(x => x != r && !x.Gone && x.State.Stage >= LifeAges.Grown && x.State.Master == s.Master && (x.State.Mother == s.Master || x.State.Father == s.Master)))
                {
                    NewDay(r, master.State.Person.Habit);
                    s.Graduated = MakesOf(master.State.Person).Any(m => Skill(r, m.Id) >= .5);
                    return Tongue.F($"在{PlaceName(p.Work)}给{Name(s.Master)}搭手");
                }
                if (!own)
                    return Tongue.F($"还在{Name(s.Master)}那儿学手艺");
                s.Master = "";
                p.Work = "";
            }
            else if (After(r) is Resident with && with.State.Person.Work == p.Work)
            {
                if (with.State.Sex == s.Sex)
                    AsKind(r, with.State.Person);
                if (p.Work.Length > 0 || s.Sex == "f")
                {
                    NewDay(r, with.State.Person.Habit);
                    return p.Work.Length > 0 ? Tongue.F($"在{PlaceName(p.Work)}干活") : "";
                }
            }
            return FindsWork(r, t);
        }

        // They look and dress as a kind of people does, and do what that kind does.
        void AsKind(Resident r, LifePerson like)
        {
            var p = r.State.Person;
            p.CodeHabit = p.CodeHabit ?? p.Habit;
            p.CodeLook = p.CodeLook ?? p.Code;
            p.Kind = like.Kind;
            p.Who = like.Who;
            p.Code = like.Code;
            // (Someone of no kind has a look made for them alone: another of a kind of their sex, only to look at.)
            if (p.Kind.Length == 0 && _people.Where(x => !x.Gone && x != r && x.State.Sex == r.State.Sex && x.State.Person.Kind.Length > 0 && x.State.Stage == LifeAges.Grown).GroupBy(x => x.State.Person.Kind).OrderByDescending(g => g.Count())
                    .ThenBy(g => g.Key, StringComparer.Ordinal).FirstOrDefault()?.Key is string look && _town.Kind(look) is LifeKind kind)
            {
                p.Code = kind.Code;
                p.Who = kind.Who;
            }
            p.Variant = 100 + r.Index;
            Unlearnt(r);
            if (like.Voice.Length > 0 && p.Voice.Length == 0)
                p.Voice = like.Voice;
        }

        // Being of a kind that makes something is not knowing how: what has not been learnt is all but nothing.
        void Unlearnt(Resident r)
        {
            foreach (var m in _town.Makes.Where(m => RowOf(m, r.State.Person)))
                if (!r.State.Knows.ContainsKey(m.Id))
                    r.State.Knows[m.Id] = new LifeKnow { Skill = .05, Peak = .05, Day = DayOf(Now) };
        }

        /// <summary>Someone grown with nothing to live by goes where there is a living: a shop nobody keeps, else the work whose people have most to live on.</summary>
        string FindsWork(Resident r, double t)
        {
            var s = r.State;
            var p = s.Person;
            bool lean = Lean();
            var vacant = Vacant().Where(x => !lean || SellsFood(x.Trade)).Where(x => x.Trade == null || Skill(r, x.Craft) >= .2 || t - x.Since > 3 * Day).OrderByDescending(x => Skill(r, x.Craft)).ThenBy(x => x.Since).FirstOrDefault();
            if (vacant.Place != null)
                return TakesOver(r, vacant.Place, vacant.Trade, t);
            // A living anyone can take up: what a kind of people does, or work by the hour that is not a keeper's; by what its people have a head.
            var best = _people.Where(x => !x.Gone && x != r && x.State.Stage >= LifeAges.Grown && !x.State.Retired && x.State.Sex == s.Sex && x.State.Person.Kind.Length > 0 && x.State.Person.Habit.Count > 0 && x.State.Employer.Length == 0 && x.State.Master.Length == 0
                    && x.State.Person.Work.Length > 0 && Kept(x.State.Person.Id) == null && (x.State.Person.Wage > 0 || KindRow(x.State.Person)) && !_town.Places.Any(pl => pl.Id == x.State.Person.Work && pl.Kind == "site"))
                .GroupBy(x => x.State.Person.Kind).OrderByDescending(g => g.Average(x => x.State.Money) + 4 * Hash(r.Index, g.Key.Length * 31 + g.Key[0], 0, 326)).FirstOrDefault();
            if (best == null)
            {
                NewDay(r, HomesDay());
                return "";
            }
            var like = best.OrderByDescending(x => x.State.Close(p.Id)).ThenBy(x => x.Index).First();
            AsKind(r, like.State.Person);
            p.Work = like.State.Person.Work;
            p.Wage = like.State.Person.Wage;
            NewDay(r, like.State.Person.Habit);
            // (Of a kind's own making one knows what one has learnt: from nothing, learnt by doing.)
            foreach (var m in _town.Makes.Where(m => m.Who.Length == 0 && m.Kind == p.Kind))
                if (s.Knows[m.Id].Skill < .25)
                    s.Knows[m.Id].Skill = s.Knows[m.Id].Peak = .25;
            TradeChanged();
            return Tongue.F($"跟着{Name(like.State.Person.Id)}他们去{PlaceName(p.Work)}讨生活");
        }

        // Whether what someone does brings in food out of nothing bought (fish, vegetables).
        bool Gathers(LifePerson p) => MakesOf(p).Any(m => m.Uses.Count == 0 && Goods(m.Makes)?.Food == true);

        // A lean time: of the households, one in seven or more with nothing to eat and nothing to buy it with.
        bool Lean()
        {
            if (!HungerTells)
                return false;
            var homes = _people.Where(x => !x.Gone && x.State.Person.Home.Length > 0 && x.State.Stage >= 0).GroupBy(x => x.State.Person.Home).ToList();
            return homes.Count(h => Meals(h.Key) < 1 && h.Sum(x => x.State.Money) < 3) * 7 >= Math.Max(1, homes.Count);
        }

        // Starving on what they do: it is left for what feeds (the boats, where a kind of people lives by fishing). What they kept goes to
        // one of their own, or stands empty till better days.
        void TurnsTo(Resident r, double t)
        {
            var s = r.State;
            var p = s.Person;
            if (s.Stage != LifeAges.Grown || s.Retired || !Starves(r) || Sick(r, t) || s.Health < .25 || p.Habit.Count == 0 || Gathers(p) || SiteOf(p.Id) != null)
                return;
            var like = _people.Where(x => x != r && x.State.Person.Work.Length > 0 && x.State.Person.Habit.Count > 0 && x.State.Stage == LifeAges.Grown && !x.State.Retired && KindRow(x.State.Person) && Gathers(x.State.Person))
                .OrderBy(x => x.Gone).ThenByDescending(x => x.State.Close(p.Id)).ThenBy(x => x.Index).FirstOrDefault();
            if (like == null)
                return;
            string left = p.Work.Length > 0 ? PlaceName(p.Work) : "";
            var own = _people.Where(x => !x.Gone && x != r && x.State.Stage >= LifeAges.HalfGrown && (x.State.Mother == p.Id || x.State.Father == p.Id)).ToList();
            ShopsPass(r, s.Spouse.Length > 0 && _byId.TryGetValue(s.Spouse, out var with) && !with.Gone && with.State.Person.Work.Length == 0 ? with : null, own, t);
            s.Employer = s.Master = "";
            s.WasWork = null;
            s.Takes.Clear();
            s.Living = false;
            AsKind(r, like.State.Person);
            p.Work = like.State.Person.Work;
            p.Wage = like.State.Person.Wage;
            NewDay(r, like.State.Person.Habit);
            foreach (var m in _town.Makes.Where(m => m.Who.Length == 0 && m.Kind == p.Kind))
                if (s.Knows[m.Id].Skill < .25)
                    s.Knows[m.Id].Skill = s.Knows[m.Id].Peak = .25;
            TradeChanged();
            string text = Tongue.F($"{Name(p.Id)}{(left.Length > 0 ? Tongue.F($"在{left}挣不到饭吃，") : Tongue.S("家里揭不开锅，"))}改去{PlaceName(p.Work)}讨生活了。");
            Chronicled("work", p.Id, "", text, t);
            Spread("ties", p.Id, text, p.Work, t, .6);
        }

        // ── shops passed on, shut, taken over ──

        /// <summary>Shops with nobody to keep them: since when, and whose trade was there (the trade's row still in the dead one's name).</summary>
        readonly SortedDictionary<string, LifeVacancy> _vacant = new SortedDictionary<string, LifeVacancy>(StringComparer.Ordinal);

        public sealed class LifeVacancy
        {
            public double Since;
            public string Who = "";
            /// <summary>Where it was done, for a living that had no shop of its own (a stall in the market): the key is then "@" and whose it was.</summary>
            public string At = "";
            /// <summary>The day of whoever did it (they may have grown old and live an old one's day since).</summary>
            public List<LifeHabitStep> Day;
        }

        bool SellsFood(LifeTrade trade) => trade != null && trade.Sells.Any(g => Goods(g)?.Food == true);

        IEnumerable<(LifePlace Place, LifeTrade Trade, string Craft, double Since)> Vacant()
        {
            foreach (var kv in _vacant)
                if (_town.Place(kv.Value.At.Length > 0 ? kv.Value.At : kv.Key) is LifePlace place && !place.Gone && (place.Keeper.Length == 0 || kv.Value.At.Length > 0))
                {
                    var trade = _town.Trades.FirstOrDefault(x => x.Who == kv.Value.Who);
                    yield return (place, trade, trade?.Sells.Select(g => _town.Makes.FirstOrDefault(m => m.Makes == g)?.Id).FirstOrDefault(x => x != null) ?? _town.Makes.FirstOrDefault(m => m.Who == kv.Value.Who)?.Id ?? "", kv.Value.Since);
                }
        }

        // Who has most right to what someone kept and can best do it: named by them, an heir of the trade working there, a grown child, a finished apprentice, the widow, a hand.
        Resident Successor(Resident r, Resident spouse, List<Resident> children)
        {
            string id = r.State.Person.Id;
            var crafts = MakesOf(r.State.Person).Select(m => m.Id).ToList();
            double Able(Resident x) => crafts.Count == 0 ? .5 : crafts.Max(c => Skill(x, c));
            string named = r.State.Wish?.Heir ?? "";
            Resident best = null;
            double top = 0;
            foreach (var x in _people)
            {
                if (x.Gone || x == r || !AdultNow(x) && x.State.Stage != LifeAges.HalfGrown || x.State.Retired || Kept(x.State.Person.Id) != null || TradeOf(x.State.Person.Id) != null)
                    continue;
                double score = x.State.Person.Id == named ? 5 : 0;
                bool child = children.Contains(x);
                if (child)
                    score += 1 + (x.State.Master == id ? 1 : 0);
                if (x.State.Master == id && !child)
                    score += .9 + (x.State.Graduated ? .3 : 0);
                if (x == spouse)
                    score += .8;
                if (x.State.Employer == id)
                    score += .3;
                if (score <= 0)
                    continue;
                score += 1.2 * Able(x) + .3 * x.State.Close(id) - (AdultNow(x) ? 0 : .8) - (x.State.Stage == LifeAges.AnOld && x != spouse ? .6 : 0);
                if (score > top)
                {
                    top = score;
                    best = x;
                }
            }
            return best;
        }

        void ShopsPass(Resident r, Resident spouse, List<Resident> children, double t)
        {
            string id = r.State.Person.Id;
            var kept = _town.Places.Where(x => x.Keeper == id && !x.Gone).ToList();
            foreach (var place in kept)
            {
                if (place.Kind == "home")
                {
                    place.Keeper = spouse?.State.Person.Id ?? children.FirstOrDefault()?.State.Person.Id ?? "";
                    continue;
                }
                var to = Successor(r, spouse, children);
                if (to == null)
                {
                    place.Keeper = "";
                    place.Shut = true;
                    _vacant[place.Id] = new LifeVacancy { Since = t, Who = id };
                    Chronicled("shop", id, "", Tongue.F($"{PlaceName(place.Id)}没人接，关了门。"), t);
                    continue;
                }
                PassShop(r, to, place, t);
                Chronicled("shop", to.State.Person.Id, id, Tongue.F($"{PlaceName(place.Id)}由{Name(to.State.Person.Id)}接了过去。"), t);
            }
            if (!kept.Any(x => x.Kind != "home"))
                LivingPasses(r, spouse, children, t);
            TradeChanged();
        }

        // A living with no shop to it (a stall, vegetables grown and sold): it goes to who comes after, as a shop does, or stands open.
        void LivingPasses(Resident r, Resident spouse, List<Resident> children, double t)
        {
            var p = r.State.Person;
            var place = _town.Place(p.Work);
            if (place == null || TradeOf(p.Id) == null)
                return;
            var to = Successor(r, spouse, children);
            string does = string.Join(Tongue.S("、"), TradeOf(p.Id).Sells.Select(g => Goods(g)?.Name ?? g));
            if (to == null)
            {
                _vacant["@" + p.Id] = new LifeVacancy { Since = t, Who = p.Id, At = place.Id, Day = p.Habit };
                Chronicled("shop", p.Id, "", Tongue.F($"{PlaceName(place.Id)}卖{does}的摊子没人接。"), t);
                return;
            }
            PassShop(r, to, place, t);
            Chronicled("shop", to.State.Person.Id, p.Id, Tongue.F($"{Name(p.Id)}在{PlaceName(place.Id)}卖{does}的摊子由{Name(to.State.Person.Id)}接了过去。"), t);
        }

        /// <summary>A shop goes from one to another: who keeps it, its trade and goods, its hands; what they can make of it they live by.</summary>
        void PassShop(Resident a, Resident b, LifePlace place, double t)
        {
            string by = a.State.Person.Id, to = b.State.Person.Id;
            var pb = b.State.Person;
            // (A living without a shop: only the trade goes over.)
            bool shop = place.Keeper == by || _vacant.ContainsKey(place.Id);
            if (shop)
                place.Keeper = to;
            if (b.State.Master == by || b.State.Employer == by)
            {
                b.State.Master = "";
                b.State.Employer = "";
                b.State.WasWork = null;
            }
            pb.Work = place.Id;
            // The trade and its goods go with the shop.
            foreach (var trade in _town.Trades.Where(x => x.Who == by))
            {
                trade.Who = to;
                foreach (string g in trade.Sells.Concat(trade.Buys).Distinct())
                    if (a.State.Stock.TryGetValue(g, out double n) && n > 0)
                    {
                        a.State.Stock[g] = 0;
                        b.State.Stock[g] = (b.State.Stock.TryGetValue(g, out double m) ? m : 0) + n;
                    }
            }
            foreach (var hand in _people.Where(x => x != b && x.State.Employer == by))
                hand.State.Employer = to;
            foreach (var pupil in _people.Where(x => x != b && x.State.Master == by))
                pupil.State.Master = to;
            foreach (string g in a.State.Offers.Where(g => !b.State.Offers.Contains(g)))
                b.State.Offers.Add(g);
            a.State.Offers.Clear();
            // (With a trade of their own before: what comes to them is on sale there too, as a save read back has it.)
            if (b.State.Offers.Count > 0)
            {
                b.State.Offers.Sort(StringComparer.Ordinal);
                OnSale(b);
                TradeChanged();
            }
            // Whoever comes to it knowing nothing of its craft learns it by doing.
            foreach (var m in _town.Makes.Where(m => m.Who == by || a.State.Takes.Contains(m.Id)).ToList())
            {
                KnowOf(b, m.Id, t);
                if (b.State.Knows[m.Id].Skill < .2)
                    b.State.Knows[m.Id].Skill = b.State.Knows[m.Id].Peak = .2;
                TakeUp(b, m.Id);
            }
            b.State.Living = b.State.Takes.Count > 0;
            if (pb.Wage > 0 && b.State.Living)
                pb.Wage = 0;
            // The hours of whoever kept it before (a shop has its hours, whoever has it).
            if (a.State.Person.Habit.Count > 0 && b.State.Person.Habit != a.State.Person.Habit)
                NewDay(b, a.State.Person.Habit);
            if (shop)
            {
                place.Shut = _shutTill.ContainsKey(place.Id);
                _vacant.Remove(place.Id);
            }
            _vacant.Remove("@" + by);
            TradeChanged();
        }

        // A shop that stood empty taken over by someone who has not kept it: what they do not know they learn.
        string TakesOver(Resident r, LifePlace place, LifeTrade trade, double t)
        {
            var was = trade != null && _byId.TryGetValue(trade.Who, out var x) ? x : _vacant.TryGetValue(place.Id, out var v) && _byId.TryGetValue(v.Who, out var y) ? y : null;
            bool stall = trade != null && _vacant.ContainsKey("@" + trade.Who);
            var day = stall ? _vacant["@" + trade.Who].Day : null;
            string does = stall ? string.Join(Tongue.S("、"), trade.Sells.Select(g => Goods(g)?.Name ?? g)) : "";
            if (was != null)
            {
                PassShop(was, r, place, t);
                if (day != null && day.Count > 0)
                    NewDay(r, day);
            }
            else
            {
                place.Keeper = r.State.Person.Id;
                place.Shut = _shutTill.ContainsKey(place.Id);
                r.State.Person.Work = place.Id;
                _vacant.Remove(place.Id);
                TradeChanged();
            }
            string text = stall ? Tongue.F($"{Name(r.State.Person.Id)}接着在{PlaceName(place.Id)}卖起了{does}。") : Tongue.F($"{Name(r.State.Person.Id)}把空着的{PlaceName(place.Id)}接了下来，重新开了门。");
            Chronicled("shop", r.State.Person.Id, was?.State.Person.Id ?? "", text, t);
            Spread("ties", r.State.Person.Id, text, place.Id, t, .7);
            return stall ? Tongue.F($"在{PlaceName(place.Id)}卖{does}") : Tongue.F($"接下了{PlaceName(place.Id)}");
        }

        // ── the generations, a night at a time ──

        /// <summary>Whether the rules decide who marries and the like now: nobody has a mind, or the years are going by with a mind asked once a year.</summary>
        bool RulesDecide => Minded == null || YearsRunning;

        /// <summary>The years are being gone through (LifeYears): what a mind would decide of a day is the rules', what it said of the year stands.</summary>
        [LifeNotSaved] public bool YearsRunning;

        void Generations(double t)
        {
            int day = DayOf(t);
            var people = _people.Where(x => !x.Gone).ToList();
            foreach (var r in people)
            {
                if (r.Gone || r.State.Stage < LifeAges.HalfGrown)
                    continue;
                var s = r.State;
                // Once a week or so each looks to the longer things of their life.
                if (Hash(r.Index, day, 0, 330) >= 1.0 / 7)
                    continue;
                Retires(r, t);
                if (RulesDecide && s.Stage >= LifeAges.Grown)
                    Courts(r, t);
                MovesOut(r, t);
                if (s.Stage >= LifeAges.Grown && !s.Retired && s.Sex != "f" && s.Person.Work.Length == 0 && s.Person.Habit.Count > 0 && s.Employer.Length == 0 && Kept(s.Person.Id) == null && SiteOf(s.Person.Id) == null && s.Person.CodeHabit != null)
                    LifeNote(t, Tongue.F($"{Name(s.Person.Id)}{FindsWork(r, t)}", "work"));
                TakesPupil(r, t);
                if (RulesDecide)
                    TurnsTo(r, t);
            }
            bool lean = _vacant.Count > 0 && Lean();
            // A shop long empty: whoever has least to live by takes it on (in a lean time only one that sells food: nobody leaves the boats to keep a clerk's desk).
            foreach (var x in Vacant().Where(x => t - x.Since > 4 * Day).ToList())
            {
                var by = people.Where(r => !r.Gone && AdultNow(r) && !r.State.Retired && r.State.Stage == LifeAges.Grown && Kept(r.State.Person.Id) == null && r.State.Employer.Length == 0 && r.State.Person.Habit.Count > 0 && !Sick(r, t)
                        && (!lean || SellsFood(x.Trade)))
                    .OrderByDescending(r => 2 * (x.Craft.Length > 0 ? Skill(r, x.Craft) : 0) + r.State.Short + .5 * r.State.Person.Trait("curious") + .3 * r.State.Person.Trait("diligent") - .02 * Math.Abs(AgeOf(r, t) / _town.Ages.Old * 55 - 28) + (r.State.Person.Work.Length == 0 ? .3 : 0)).ThenBy(r => r.Index).FirstOrDefault();
                if (by != null)
                    TakesOver(by, x.Place, x.Trade, t);
            }
            Supports(t);
            OldTabs(t);
            Forgets(t);
            WinterWood(t);
        }

        // Old, and past working: the shop to whoever comes after, or the work laid down.
        void Retires(Resident r, double t)
        {
            var s = r.State;
            if (s.Stage != LifeAges.AnOld || s.Retired || s.Person.Habit.Count == 0)
                return;
            // One whose day has no work in it has long stopped: their day stays as it is.
            if (s.Person.Work.Length == 0 && !s.Person.Habit.Any(h => h.Doing == "work") && TradeOf(s.Person.Id) == null && MakesOf(s.Person).Count == 0)
            {
                s.Retired = true;
                return;
            }
            double over = AgeOf(r, t) / _town.Ages.Old;
            if (over < 1.13 && s.Health > .35)
                return;
            var kept = _town.Places.Where(x => x.Keeper == s.Person.Id && !x.Gone && x.Kind != "home").ToList();
            if (kept.Count > 0)
            {
                var children = _people.Where(x => !x.Gone && x.State.Stage >= LifeAges.HalfGrown && (x.State.Mother == s.Person.Id || x.State.Father == s.Person.Id)).ToList();
                var to = Successor(r, null, children);
                if (to == null || !AdultNow(to) || !RulesDecide && to.State.Person.Id != s.Wish?.Heir)
                    return;
                foreach (var place in kept)
                {
                    PassShop(r, to, place, t);
                    string text = Tongue.F($"{Name(s.Person.Id)}老了，把{PlaceName(place.Id)}交给了{Name(to.State.Person.Id)}。");
                    Chronicled("shop", to.State.Person.Id, s.Person.Id, text, t);
                    Spread("ties", s.Person.Id, text, place.Id, t, .8);
                }
            }
            else if (over < 1.22 && s.Health > .35)
                return;
            else
                LivingPasses(r, null, _people.Where(x => !x.Gone && x.State.Stage >= LifeAges.HalfGrown && (x.State.Mother == s.Person.Id || x.State.Father == s.Person.Id)).ToList(), t);
            s.Retired = true;
            s.Takes.Clear();
            s.Living = false;
            s.Person.Work = "";
            s.Person.CodeHabit = s.Person.CodeHabit ?? s.Person.Habit;
            NewDay(r, OldsDay());
            TradeChanged();
            if (kept.Count == 0)
                Chronicled("work", s.Person.Id, "", Tongue.F($"{Name(s.Person.Id)}干不动了，歇了下来。"), t);
        }

        // By the rules: a man alone and grown looks round for someone he gets on with, near his age, not of his blood, who would have him.
        void Courts(Resident r, double t)
        {
            var s = r.State;
            if (s.Sex != "m" || s.Spouse.Length > 0 || s.Person.Home.Length == 0 || s.Wish?.Marry == "none" || Sick(r, t))
                return;
            double year = _town.Ages.Old / 55, age = AgeOf(r, t) / year;
            if (age > 50 && !(s.Wish?.Marry.Length > 0) || s.Lost.Length > 0 && _died.Any(d => d.Who == s.Lost && t - d.Time < YearDays * Day))
                return;
            Resident best = null;
            double top = .5;
            foreach (var x in _people)
            {
                var o = x.State;
                if (x.Gone || o.Sex != "f" || o.Spouse.Length > 0 || o.Stage < LifeAges.Grown || o.Person.Home.Length == 0 || o.Wish?.Marry == "none" || Kin(s.Person.Id, o.Person.Id)
                    || o.Lost.Length > 0 && _died.Any(d => d.Who == o.Lost && t - d.Time < YearDays * Day))
                    continue;
                double hers = AgeOf(x, t) / year;
                if (hers > 46)
                    continue;
                // Nobody marries a stranger, nor the week they first look round: they know each other, and it is a time she is minded to
                // (some four days of a year, by the week: one week in seven where a year is 28 days), unless one of them has set their heart on it.
                bool wished = s.Wish?.Marry == o.Person.Id || o.Wish?.Marry == s.Person.Id;
                if (!wished && (Math.Max(s.Close(o.Person.Id), o.Close(s.Person.Id)) < .1 || Hash(x.Index, DayOf(t) / 7, 0, 342) >= 4.2 / YearDays))
                    continue;
                double score = .5 * s.Close(o.Person.Id) + .5 * o.Close(s.Person.Id) + .55 - Math.Abs(age - 2 - hers) / 22 + .35 * Hash(r.Index, x.Index, 0, 331)
                    + (s.Wish?.Marry == o.Person.Id ? 1 : 0) + (o.Wish?.Marry == s.Person.Id ? 1 : 0) + .15 * (1 - s.Short);
                if (score > top)
                {
                    top = score;
                    best = x;
                }
            }
            if (best == null)
                return;
            var talk = new LifeTalk { Kind = "talk", A = s.Person.Id, B = best.State.Person.Id, Place = best.State.Person.Home, Time = t };
            Agree("marry", s.Person.Id, best.State.Person.Id, 0, talk, t);
        }

        /// <summary>Who of a couple moves goes: out of the shop they helped in, they are its hand for a wage; a house of their own when theirs is full and one stands empty.</summary>
        void MovesOut(Resident r, double t)
        {
            var s = r.State;
            var p = s.Person;
            // Helping at a parent's shop from another house: a hand of theirs, paid.
            if (s.Master.Length > 0 && (s.Mother == s.Master || s.Father == s.Master) && s.Stage >= LifeAges.Grown && _byId.TryGetValue(s.Master, out var parent) && !parent.Gone && parent.State.Person.Home != p.Home)
            {
                s.Employer = s.Master;
                s.Master = "";
                p.Wage = 6 / WorkingHours;
            }
            if (s.Spouse.Length == 0 || s.Stage < LifeAges.Grown || s.Sex != "m" || p.Home.Length == 0)
                return;
            var house = Household(r).ToList();
            if (house.Count(x => AdultNow(x) && x != r && x.State.Person.Id != s.Spouse) == 0 || house.Count < 5)
                return;
            // (The one who has the house, by their years there, stays.)
            if (house.Where(AdultNow).OrderBy(x => x.State.Born).First() is Resident eldest && (eldest == r || eldest.State.Person.Id == s.Spouse))
                return;
            var lived = new HashSet<string>(_people.Where(x => !x.Gone).Select(x => x.State.Person.Home), StringComparer.Ordinal);
            var empty = _town.Places.Where(x => !x.Gone && x.Kind == "home" && !lived.Contains(x.Id) && !Unlivable(x.Building)).OrderBy(x => Far(r.State.To, x)).ThenBy(x => x.Id, StringComparer.Ordinal).FirstOrDefault();
            if (empty != null)
            {
                MoveTo(r, empty, t);
                return;
            }
            // None empty: a house of their own on free land, when they have the means.
            var plot = FreePlots.FirstOrDefault();
            if (RulesDecide && plot != null && SiteOf(p.Id) == null && s.Money >= BuildCost + 15 && house.Count >= 6 && Build(r, plot.Id, Tongue.S("一家人住的房子"), t).Length == 0)
                Chronicled("house", p.Id, "", Tongue.F($"{Name(p.Id)}家里住不下了，在{(plot.Name.Length > 0 ? plot.Name : plot.Id)}动工盖房。"), t);
        }

        void MoveTo(Resident r, LifePlace home, double t)
        {
            var s = r.State;
            string was = s.Person.Home, id = s.Person.Id;
            foreach (var x in _people.Where(x => !x.Gone && x.State.Person.Home == was && (x == r || x.State.Person.Id == s.Spouse || x.State.Stage < LifeAges.Grown && (x.State.Mother == s.Spouse || x.State.Father == id))).ToList())
                x.State.Person.Home = home.Id;
            home.Keeper = home.Keeper.Length > 0 ? id : "";
            home.Name = Tongue.F($"{Name(id)}家");
            Chronicled("moved", id, s.Spouse, Tongue.F($"{Name(id)}{(s.Spouse.Length > 0 ? Tongue.F($"和{Name(s.Spouse)}") : "")}搬出来，住进了空着的一栋房子。"), t);
        }

        // Someone with a craft and nobody to leave it to, getting on in years, takes on a young one of another house.
        void TakesPupil(Resident r, double t)
        {
            var s = r.State;
            string id = s.Person.Id;
            if (!RulesDecide || !Trading || s.Retired || AgeOf(r, t) < _town.Ages.Old * .72 || Kept(id) == null || KindRow(s.Person))
                return;
            var makes = MakesOf(s.Person);
            if (makes.Count == 0 && !_town.Mends.Any(m => m.By == id) && HealSkill(r) <= 0)
                return;
            if (_people.Any(x => !x.Gone && x != r && (x.State.Master == id || x.State.Employer == id && makes.Any(m => Skill(x, m.Id) >= .3) || (x.State.Mother == id || x.State.Father == id) && x.State.Stage < LifeAges.HalfGrown)))
                return;
            var pupil = _people.Where(x => !x.Gone && x != r && x.State.Master.Length == 0 && x.State.Employer.Length == 0 && x.State.Spouse.Length == 0 && Kept(x.State.Person.Id) == null
                    && (x.State.Stage == LifeAges.HalfGrown || x.State.Stage == LifeAges.Grown && AgeOf(x, t) < _town.Ages.Adult * 1.5) && x.State.Person.CodeHabit != null)
                .OrderByDescending(x => x.State.Close(id) + s.Close(x.State.Person.Id) + .5 * Hash(x.Index, r.Index, 0, 332) + (x.State.Sex == s.Sex ? .3 : 0)).ThenBy(x => x.Index).FirstOrDefault();
            if (pupil == null)
                return;
            var talk = new LifeTalk { Kind = "talk", A = id, B = pupil.State.Person.Id, Place = Kept(id).Id, Time = t };
            if (Agree("apprentice", id, pupil.State.Person.Id, 0, talk, t).Length == 0)
                return;
            NewDay(pupil, Sober(s.Person.Habit));
            Chronicled("work", pupil.State.Person.Id, id, Tongue.F($"{Name(id)}收了{Name(pupil.State.Person.Id)}做徒弟。"), t);
        }

        // Those who live alone and have nothing: their children first; without any, the town (whoever has most to spare, through the church or not).
        // A house gone without for a day and a half, with nothing in it and next to nothing in anyone's purse: helped, whoever is in it could work.
        bool Starves(Resident r) => HungerTells && AdultNow(r) && r.State.Fasted > 36 && Meals(r.State.Person.Home) < 1 && Household(r).Sum(x => x.State.Money) < 3;

        void Supports(double t)
        {
            foreach (var r in _people.Where(x => !x.Gone && x.State.Stage >= 0 && x.State.Person.Habit.Count > 0).ToList())
            {
                var s = r.State;
                if (s.Money >= 3 || !Starves(r) && (!(s.Retired || s.Stage != LifeAges.Grown || s.Health < .4) || Household(r).Any(x => x != r && AdultNow(x) && !x.State.Retired)))
                    continue;
                string id = s.Person.Id;
                double wants = 6;
                foreach (var child in _people.Where(x => !x.Gone && x.State.Stage >= LifeAges.Grown && (x.State.Mother == id || x.State.Father == id) && x.State.Money > 6).OrderByDescending(x => x.State.Money).ToList())
                {
                    double give = Math.Min(wants, child.State.Money * .25);
                    child.State.Money -= give;
                    s.Money += give;
                    wants -= give;
                    if (wants <= 0)
                        break;
                }
                if (wants < 6)
                    continue;
                var rich = _people.Where(x => !x.Gone && x != r && x.State.Money > 40 && AdultNow(x)).OrderByDescending(x => x.State.Money * (.5 + x.State.Person.Trait("warm")) + 20 * x.State.Close(id)).ThenBy(x => x.Index).FirstOrDefault();
                if (rich == null)
                    continue;
                rich.State.Money -= 4;
                s.Money += 4;
                Nudge(r, rich.State.Person.Id, .03, Tongue.S("接济过我"));
                LifeNote(t, Tongue.F($"{Name(rich.State.Person.Id)}接济了{Name(id)}"));
            }
        }

        // ── one purse, shared among those who spend it ──

        // A day's living in a town with ages: a small one's (half as much) is paid by the grown of the house; and the purse is shared among those old enough to spend it.
        void AgedUpkeep()
        {
            foreach (var home in _people.Where(x => !x.Gone && x.State.Person.Home.Length > 0 && x.State.Stage >= 0).GroupBy(x => x.State.Person.Home))
            {
                var all = home.ToList();
                var spend = all.Where(x => !Small(x)).ToList();
                if (spend.Count == 0)
                    continue;
                double due = _town.Upkeep * (spend.Count(x => x.State.Person.Habit.Count > 0) + .4 * (all.Count - spend.Count));
                double purse = all.Sum(x => x.State.Money), pay = Math.Min(purse, due);
                foreach (var x in all)
                    x.State.Money = spend.Contains(x) ? (purse - pay) / spend.Count : 0;
                if (pay < due - 1e-9)
                    foreach (var x in spend)
                        x.State.Mood = Math.Max(-1, x.State.Mood - .1);
            }
        }
    }
}
