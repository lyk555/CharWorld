using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>A year of the town in numbers, as it stood at its end.</summary>
    public sealed class LifeYear
    {
        public int Year;
        public int People, InArms, Children, HalfGrown, Grown, Old, Born, Died, Wed, Came;
        /// <summary>The coins people have between them, what they owe one another, how many have less than three; the middle one's strength.</summary>
        public double Money, Owed, Health;
        public int Poor;
        /// <summary>The best anyone does each craft (how high the town stands in it).</summary>
        public SortedDictionary<string, double> Crafts = new SortedDictionary<string, double>(StringComparer.Ordinal);
    }

    public sealed partial class LifeWorld
    {
        readonly List<LifeYear> _years = new List<LifeYear>();

        /// <summary>The years gone by, each in numbers at its end (a town whose people age).</summary>
        public IReadOnlyList<LifeYear> Years => _years;

        // At the first night of a year: how the one before it ended.
        void YearEnds(double t)
        {
            int year = YearOf(t) - 1;
            if (year < 0 || _years.Count > 0 && _years[_years.Count - 1].Year >= year)
                return;
            _years.Add(YearNow(year));
        }

        /// <summary>The town in numbers now, as of a year (what happened in it so far).</summary>
        public LifeYear YearNow(int year)
        {
            var people = _people.Where(x => !x.Gone).ToList();
            int Stage(int s) => people.Count(x => x.State.Stage == s);
            int Of(string kind) => _chronicle.Count(x => x.Kind == kind && YearOf(x.Time) == year);
            var end = new LifeYear
            {
                Year = year, People = people.Count, InArms = Stage(0), Children = Stage(1), HalfGrown = Stage(2), Grown = Stage(3), Old = Stage(4),
                Born = Of("born"), Died = _died.Count(x => YearOf(x.Time) == year), Wed = Of("wed"), Came = Of("came"),
                Money = people.Sum(x => x.State.Money), Owed = _debts.Sum(d => d.Amount), Poor = people.Count(x => AdultNow(x) && x.State.Money < 3),
                Health = people.Count == 0 ? 0 : people.Select(x => x.State.Health).OrderBy(x => x).ElementAt(people.Count / 2),
            };
            foreach (string craft in people.SelectMany(x => x.State.Knows.Keys).Distinct())
                end.Crafts[craft] = people.Max(x => x.State.Knows.TryGetValue(craft, out var know) ? know.Skill : 0);
            return end;
        }
    }

    public sealed partial class LifeWorld
    {
        /// <summary>
        /// Where someone is in their life, as they would have it in mind: how old, whose children and whose parent, with child, ill, whom
        /// they lost, too old for work ("" where nobody ages). Said of someone by themself (or the mind that is theirs).
        /// </summary>
        public string LivesWords(string id, bool ids = true)
        {
            if (!Aging || id == PlayerId || !_byId.TryGetValue(id ?? "", out var r))
                return "";
            var s = r.State;
            var words = new List<string> { Tongue.F($"{(int)Math.Floor(AgeOf(r, Now))} 岁") };
            string Of(string x) => ids ? Tongue.F($"{Name(x)}（{x}）") : Name(x);
            foreach (var (word, who) in new[] { (Tongue.S("爹"), s.Father), (Tongue.S("娘"), s.Mother) })
                if (who.Length > 0)
                    words.Add(Tongue.F($"{word}{_s(who, Of(who))}", "kin"));
            var children = ChildrenOf(id).ToList();
            if (children.Count > 0)
                words.Add(Tongue.F($"孩子：{string.Join(Tongue.S("、"), children.Select(x => Tongue.F($"{Of(x)}，{(_byId[x].State.Sex == "f" ? Tongue.S("女儿") : Tongue.S("儿子"))}，{(int)Math.Floor(AgeOf(x))} 岁")))}"));
            var lost = _chronicle.Where(x => x.Kind == "died" && x.Other.Length == 0 && x.Who != id && Blood(id, x.Who) && Now - x.Time < 2 * YearDays * Day).Select(x => Name(x.Who)).Distinct().ToList();
            if (s.Lost.Length > 0 && s.Spouse.Length == 0)
                lost.Insert(0, Tongue.F($"老伴{Name(s.Lost)}"));
            if (lost.Count > 0)
                words.Add(Tongue.F($"没了的：{string.Join(Tongue.S("、"), lost)}"));
            if (!double.IsNaN(s.Due))
                words.Add(Tongue.F($"有身孕，还有约 {Math.Max(1, Math.Round((s.Due - Now) / Day))} 天生"));
            else if (s.Spouse.Length > 0 && _byId.TryGetValue(s.Spouse, out var with) && !double.IsNaN(with.State.Due))
                words.Add(Tongue.F($"{Name(s.Spouse)}有身孕，还有约 {Math.Max(1, Math.Round((with.State.Due - Now) / Day))} 天生"));
            string ill = IllWith(id);
            if (ill.Length > 0)
                words.Add(Tongue.F($"得了{(Illness(ill)?.Name ?? ill)}"));
            foreach (var x in Household(r).Where(x => x != r && IllWith(x.State.Person.Id).Length > 0))
                words.Add(Tongue.F($"家里{Name(x.State.Person.Id)}正病着（{(Illness(x.State.Ill.Id)?.Name ?? "")}{(x.State.Health < .35 ? Tongue.S("，怕是不好") : "")}）"));
            if (s.Health < .35)
                words.Add(Tongue.S("身子很弱，自己也觉得撑不久"));
            else if (s.Health < .6)
                words.Add(Tongue.S("身子大不如前"));
            if (s.Retired)
                words.Add(Tongue.S("老了，已经不干活了"));
            return string.Join(Tongue.S("；"), words);

            string _s(string who, string word) => _byId.TryGetValue(who, out var x) && x.Gone ? Tongue.F($"{word}已经没了") : word;
        }
    }

    /// <summary>
    /// The town's book of years (Docs/LifeCycle_Plan_20261222.md 8.3): a chapter a year of who was born, wed, died, who took what over;
    /// and the households as they are now. Written from what the world keeps for good, so it is all there however many years went by.
    /// </summary>
    public static class LifeAnnals
    {
        static readonly string[] Numbers = { Tongue.S("头一年"), Tongue.S("第二年"), Tongue.S("第三年"), Tongue.S("第四年"), Tongue.S("第五年"), Tongue.S("第六年"), Tongue.S("第七年"), Tongue.S("第八年"), Tongue.S("第九年"), Tongue.S("第十年") };

        public static string YearName(int year) => year < Numbers.Length ? Numbers[Math.Max(0, year)] : Tongue.F($"第 {(year + 1)} 年");

        static readonly string[] SeasonNames = { Tongue.S("春"), Tongue.S("夏"), Tongue.S("秋"), Tongue.S("冬") };

        /// <summary>Every year's chapter, the one going on last (`from` the first year wanted).</summary>
        public static string Write(LifeWorld world, int from = 0)
        {
            var text = new StringBuilder();
            int now = world.YearOf(world.Now);
            for (int year = Math.Max(0, from); year <= now; ++year)
                text.Append(Chapter(world, year)).Append('\n');
            return text.ToString();
        }

        public static string Chapter(LifeWorld world, int year)
        {
            var text = new StringBuilder();
            var end = world.Years.FirstOrDefault(y => y.Year == year);
            bool open = end == null;
            end = end ?? world.YearNow(year);
            text.Append(YearName(year)).Append(open ? Tongue.S("（还没过完）") : "").Append('\n');
            text.Append(Tongue.F($"  生了 {end.Born} 个，走了 {end.Died} 个，成了 {end.Wed} 对。{(open ? Tongue.S("现在") : Tongue.S("年底"))}镇上 {end.People} 口人：怀里抱着的 {end.InArms}，孩子 {end.Children}，半大的 {end.HalfGrown}，成年的 {end.Grown}，老人 {end.Old}；手头不到三文的 {end.Poor} 个。\n"));
            string season = null;
            foreach (var x in world.Chronicle.Where(x => world.YearOf(x.Time) == year).OrderBy(x => x.Time))
            {
                int s = world.SeasonOf(LifeWorld.DayOf(x.Time));
                string word = s >= 0 ? SeasonNames[s] : "";
                text.Append("  ").Append(word.Length > 0 && word != season ? Tongue.F($"{word}　") : Tongue.S("　　")).Append(x.Text).Append('\n');
                season = word;
            }
            return text.ToString();
        }

        /// <summary>The households as they are: who lives where, how old, what they are to one another, what they do, how they are.</summary>
        public static string Households(LifeWorld world)
        {
            var text = new StringBuilder();
            foreach (var home in world.People.Where(p => world.StageOf(p.Person.Id) >= 0).GroupBy(p => p.Person.Home).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                text.Append(home.Key.Length > 0 ? world.PlaceName(home.Key) : Tongue.S("没有家的")).Append('\n');
                var first = home.OrderBy(p => p.Born).First();
                foreach (var p in home.OrderBy(p => p.Born))
                {
                    string id = p.Person.Id, kin = p == first ? "" : world.KinWord(first.Person.Id, id), ill = world.IllWith(id);
                    text.Append(Tongue.F($"  {p.Person.Name}，{(p.Sex == "f" ? Tongue.S("女") : Tongue.S("男"))}，{(int)Math.Floor(world.AgeOf(id))} 岁{(kin.Length > 0 ? Tongue.F($"，{first.Person.Name}的{kin}") : "")}{(p.Spouse.Length > 0 ? Tongue.F($"，和{world.Name(p.Spouse)}是两口子") : "")}{(p.Person.Work.Length > 0 ? Tongue.F($"，在{world.PlaceName(p.Person.Work)}{(p.Master.Length > 0 ? Tongue.F($"跟{world.Name(p.Master)}学") : p.Employer.Length > 0 ? Tongue.F($"给{world.Name(p.Employer)}干活") : "")}") : p.Retired ? Tongue.S("，歇着了") : "")}{(double.IsNaN(p.Due) ? "" : Tongue.S("，有身孕"))}{(ill.Length > 0 ? Tongue.F($"，正病着（{(world.Illness(ill)?.Name ?? ill)}）") : "")}，身子 {p.Health.ToString("0.00")}，{p.Money.ToString("0")} 文\n"));
                }
            }
            return text.ToString();
        }

        /// <summary>The years in a table.</summary>
        public static string Table(LifeWorld world)
        {
            var text = new StringBuilder("year,people,in_arms,children,half_grown,grown,old,born,died,wed,money,owed,poor,health\n");
            foreach (var y in world.Years)
                text.Append(string.Join(",", new[] { y.Year + 1, y.People, y.InArms, y.Children, y.HalfGrown, y.Grown, y.Old, y.Born, y.Died, y.Wed })).Append(FormattableString.Invariant($",{y.Money:0},{y.Owed:0},{y.Poor},{y.Health:0.00}\n"));
            return text.ToString();
        }
    }
}
