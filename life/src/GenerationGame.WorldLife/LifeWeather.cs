using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>The sky over the town: clear, overcast, rain, or a storm (wind and rain hard enough that nobody works out of doors).</summary>
    public enum LifeSky
    {
        Clear, Cloudy, Rain, Storm,
    }

    /// <summary>
    /// What the weather is like in the town (life.weather): how much of the time each sky is (the shares need not add up to 1), how
    /// many hours a sky lasts before it may change, and spells the code fixes (a storm on the third day from six to eight in the evening).
    /// </summary>
    public sealed class LifeClimate
    {
        public double Clear = 1, Cloudy, Rain, Storm;
        /// <summary>About how long a sky goes on before the weather turns again, hours.</summary>
        public double Lasts = 8;
        public readonly List<LifeSpell> Spells = new List<LifeSpell>();
        /// <summary>A season's own shares (spring, summer, autumn, winter; life.weather{ autumn = { storm = .15, ... } }), null for the
        /// year's (the ones above). Only in a town whose calendar has seasons.</summary>
        public readonly LifeShares[] BySeason = new LifeShares[4];
        /// <summary>
        /// How warm a season's day is on the whole, degrees (spring, summer, autumn, winter; life.weather{ warmth = { winter = 1, ... } });
        /// NaN where the code leaves one out (the default then). Only in a town whose calendar has seasons: elsewhere it is never cold
        /// or hot (Docs/WorldPhysics_Plan_20261210.md 7.6).
        /// </summary>
        public readonly double[] Warmth = { double.NaN, double.NaN, double.NaN, double.NaN };
        /// <summary>How much warmer the afternoon is than the season's mean, and the small hours colder, degrees (life.weather{ swing }).</summary>
        public double Swing = 4;

        /// <summary>
        /// Where the wind mostly blows from, compass degrees (0 north, 90 east; life.weather{ wind_from = 'sw' }); NaN: from anywhere
        /// as often. A stretch's wind is from near it most of the time, now and then from anywhere.
        /// </summary>
        public double WindFrom = double.NaN;

        /// <summary>The compass's eight points, as life.weather's wind_from names them, from north round by east.</summary>
        public static readonly string[] Compass = { "n", "ne", "e", "se", "s", "sw", "w", "nw" };

        /// <summary>A mild coast's seasons: spring, summer, autumn, winter.</summary>
        public static readonly double[] MildWarmth = { 12, 21, 13, 2 };
    }

    /// <summary>How much of a season's time each sky is.</summary>
    public sealed class LifeShares
    {
        public double Clear, Cloudy, Rain, Storm;
    }

    /// <summary>A sky the code fixes: on a day (0 is the first), from one hour to another (past 24 runs into the next day).</summary>
    public sealed class LifeSpell
    {
        public int Day;
        public double From, To;
        public LifeSky Sky;
        /// <summary>What falls is snow whatever the season (the god's: world.happen sky = "snow").</summary>
        public bool Snow;
    }

    /// <summary>The weather at a moment and the stretch it is part of: how hard it rains, how hard the wind blows and how much of the
    /// sky is cloud (each 0 to 1).</summary>
    public sealed class LifeWeather
    {
        public LifeSky Sky;
        public double Rain, Wind, Cloud;
        /// <summary>What falls is snow (rain and storms in winter).</summary>
        public bool Snow;
        /// <summary>It is snow because the god sent it: cold enough for it while it falls, whatever the season (OutdoorsAt).</summary>
        public bool Sent;
        /// <summary>Where the wind blows from, compass degrees (0 north, 90 east: scene +y is north, +x east).</summary>
        public double WindFrom;
        /// <summary>The way the wind blows, level, in the scene's frame (x east, y north; a unit vector).</summary>
        public double WindX => -Math.Sin(WindFrom * Math.PI / 180);
        public double WindY => -Math.Cos(WindFrom * Math.PI / 180);
        /// <summary>How fast the wind blows, metres a second (Wind 1 is a storm's gale).</summary>
        public double WindSpeed => Wind * LifeWorld.GaleSpeed;
        /// <summary>When this stretch began and when it ends (game seconds).</summary>
        public double Since, Until;

        public bool Wet => Sky == LifeSky.Rain || Sky == LifeSky.Storm;

        /// <summary>In words, for the town log and for what a resident is told: 晴, 阴, 下着小雨, 下着大雨, 起了大风浪 (in winter 下着小雪, 下着大雪, 起了大风雪).</summary>
        public string Words => Sky == LifeSky.Clear ? Tongue.S("晴") : Sky == LifeSky.Cloudy ? Tongue.S("阴")
            : Snow ? (Sky == LifeSky.Storm ? Tongue.S("起了大风雪") : Rain < .6 ? Tongue.S("下着小雪") : Tongue.S("下着大雪"))
            : Sky == LifeSky.Storm ? Tongue.S("起了大风浪，下着暴雨") : Rain < .6 ? Tongue.S("下着小雨") : Tongue.S("下着大雨");
    }

    /// <summary>The weather as it shows (for the picture): drifting from the stretch before into this one over an hour, the ground
    /// staying wet for a while after rain. Each 0 to 1.</summary>
    public struct LifeSkyShown
    {
        public double Cloud, Rain, Wind, Wet;
        /// <summary>What falls is snow.</summary>
        public bool Snow;
        /// <summary>Snow the season does not bring lies on the ground (sent by the god, or in a world made that cold), 0 to 1: how much it may show, where it lies being the water's to say.</summary>
        public double Lying;
        /// <summary>Where the wind blows from, compass degrees (LifeWeather.WindFrom).</summary>
        public double WindFrom;
    }

    /// <summary>
    /// The weather on the ledger (Docs/LivingWorld_Plan_20261128.md 25): a chain of two-hour stretches from the first midnight, each
    /// either going on as it was or drawn again from the climate's shares; the spells in the code are laid over it. A function of the
    /// seed alone: the same seed gives the same weather whoever lives in the town and whatever the player does, and a ledger begun at
    /// another hour sees the same sky. A town without life.weather is always clear.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>The weather's stretches are this long.</summary>
        public const double WeatherStretch = 2 * Hour;

        /// <summary>The due index of the weather's turns on the queue (places are -1 - place, the player's deeds -100001 - deed, the fire's turns -99999).</summary>
        const int WeatherDue = -100000;

        readonly List<LifeSky> _skies = new List<LifeSky>();
        LifeWeather _lastWeather;

        /// <summary>Weather put in by the god (an experiment's storm or calm, M7): over the town's own, the latest first.</summary>
        readonly List<LifeSpell> _godSkies = new List<LifeSpell>();

        IEnumerable<LifeSpell> Spells => Enumerable.Reverse(_godSkies).Concat(_town.Climate?.Spells ?? Enumerable.Empty<LifeSpell>());

        /// <summary>Whether this world has weather of its own: the town's (life.weather), or what the god has sent.</summary>
        public bool HasWeather => _town.Climate != null || _godSkies.Count > 0;

        /// <summary>How many skies the god has sent (the picture is played again when there is a new one, the clock standing or not).</summary>
        public int SkiesSent => _godSkies.Count;

        /// <summary>A sky by its name (storm, rain, cloudy, clear; snow and snowstorm are rain and a storm that fall as snow, SnowNamed; or the Chinese word), or null.</summary>
        public static LifeSky? SkyNamed(string name)
        {
            switch ((name ?? "").Trim().ToLowerInvariant())
            {
                case "storm": case "风浪": case "snowstorm": case "暴风雪": return LifeSky.Storm;
                case "rain": case "雨": case "snow": case "雪": return LifeSky.Rain;
                case "cloudy": case "阴": return LifeSky.Cloudy;
                case "clear": case "晴": return LifeSky.Clear;
                default: return null;
            }
        }

        /// <summary>Whether a sky's name says that it snows.</summary>
        public static bool SnowNamed(string name) => new[] { "snow", "snowstorm", "雪", "暴风雪" }.Contains((name ?? "").Trim().ToLowerInvariant());

        /// <summary>The god sets the sky from now for so many days; whoever it catches out of doors thinks again.</summary>
        void SetSky(LifeSky sky, bool snow, double t, double days)
        {
            if (_skyGiven)
                return;
            int day = DayOf(t);
            _godSkies.Add(new LifeSpell { Day = day, From = (t - day * Day) / Hour, To = (t - day * Day) / Hour + days * 24, Sky = sky, Snow = snow });
            _lastWeather = null;
            WeatherTurns(t);
        }

        /// <summary>The weather at this moment.</summary>
        public LifeWeather WeatherAt(double t)
        {
            if (!HasWeather)
                return new LifeWeather { Sky = LifeSky.Clear, Wind = .2, Cloud = .15, Since = double.NegativeInfinity, Until = double.PositiveInfinity };
            if (_lastWeather != null && t >= _lastWeather.Since && t < _lastWeather.Until)
                return _lastWeather;
            var over = new List<LifeSpell>();
            foreach (var spell in Spells)
            {
                double from = spell.Day * Day + spell.From * Hour, to = spell.Day * Day + spell.To * Hour;
                if (t >= from && t < to)
                {
                    long at = (long)Math.Floor(from / WeatherStretch);
                    // (Cut short by a spell laid over it: three fine days the god sent, and snow in the middle of them, never came while
                    // the fine days were taken to last to their end.)
                    foreach (var later in over)
                    {
                        double begins = later.Day * Day + later.From * Hour, ends = later.Day * Day + later.To * Hour;
                        if (begins > t && begins < to)
                            to = begins;
                        if (ends <= t && ends > from)
                            from = ends;
                    }
                    _lastWeather = Make(spell.Sky, at, from, to);
                    _lastWeather.Sent = spell.Snow;
                    _lastWeather.Snow |= spell.Snow;
                    return _lastWeather;
                }
                over.Add(spell);
            }
            long block = Math.Max(0, (long)Math.Floor(t / WeatherStretch));
            var sky = SkyOf(block);
            // The stretch runs on while the chain keeps the sky, and stops at a spell.
            long first = block, last = block;
            while (first > 0 && SkyOf(first - 1) == sky && first > block - 48)
                --first;
            while (SkyOf(last + 1) == sky && last < block + 48)
                ++last;
            double since = first == 0 ? double.NegativeInfinity : first * WeatherStretch, until = (last + 1) * WeatherStretch;
            foreach (var spell in Spells)
            {
                double from = spell.Day * Day + spell.From * Hour, to = spell.Day * Day + spell.To * Hour;
                if (to <= t && to > since)
                    since = to;
                if (from > t && from < until)
                    until = from;
            }
            return _lastWeather = Make(sky, first, since, until);
        }

        LifeWeather Make(LifeSky sky, long block, double since, double until)
        {
            double n = Hash(0x5EA, block, 0, 501);
            return new LifeWeather
            {
                Sky = sky, Since = since, Until = until,
                Rain = sky == LifeSky.Rain ? .3 + .6 * n : sky == LifeSky.Storm ? .85 + .15 * n : 0,
                Wind = sky == LifeSky.Storm ? .85 + .15 * n : sky == LifeSky.Rain ? .35 + .2 * n : sky == LifeSky.Cloudy ? .3 + .15 * n : .1 + .15 * n,
                Cloud = sky == LifeSky.Clear ? .1 + .2 * n : sky == LifeSky.Cloudy ? .65 + .25 * n : 1,
                Snow = _town.Rules[LifeRules.Warmer] != 0 ? SeasonWarmthAt(Math.Max(0, block * WeatherStretch)) <= SnowsAt
                    : SeasonOf((long)Math.Floor(Math.Max(0, block * WeatherStretch) / Day)) == 3 && !WarmWinter,
                WindFrom = WindFromAt(block),
            };
        }

        /// <summary>A town that says its winter is warmer than snow falls in (a southern harbour at twelve degrees) has rain in it.</summary>
        bool WarmWinter => _town.Climate?.Warmth[3] > SnowsAt;

        /// <summary>In a world made warmer or colder than its seasons, rain falls as snow when the season is on the whole no warmer than this (degrees).</summary>
        public const double SnowsAt = 4;

        /// <summary>Metres a second the wind blows at its hardest (a storm's gale; the weather's wind 1).</summary>
        public const double GaleSpeed = 14;

        // A stretch's wind's direction, from a draw of its own (the weather's sky and strength are drawn as they always were): near the
        // town's usual wind most of the time (within forty-five degrees either way), else from anywhere.
        double WindFromAt(long block)
        {
            double from = _town.Climate?.WindFrom ?? double.NaN;
            double a = Hash(0x3D17, block, 0, 503), b = Hash(0x3D17, block, 1, 504);
            double degrees = !double.IsNaN(from) && a < .7 ? from + (b - .5) * 90 : b * 360;
            return (degrees % 360 + 360) % 360;
        }

        /// <summary>
        /// The temperature outdoors at a moment, degrees (Docs/WorldPhysics_Plan_20261210.md 7.6): the season's warmth (blending into the
        /// next over its last days, as the picture does), warmest at three in the afternoon and coldest before dawn by the swing, the
        /// swing wider under a clear sky and narrower under cloud, a little colder in rain and colder still in a storm's wind. NaN in a
        /// town without seasons: there it is never cold or hot, and nothing warms or chills anyone.
        /// </summary>
        public double OutdoorsAt(double t)
        {
            double mean = SeasonWarmthAt(t);
            var now = WeatherAt(t);
            // (Snow the god sent into a summer: a degree or two under freezing till it stops, else it fell as slush and was gone.)
            if (now.Sent)
                return double.IsNaN(mean) ? SnowCold : Math.Min(SnowCold, mean + (_town.Climate ?? new LifeClimate()).Swing * Math.Cos(((t % Day + Day) % Day / Hour - 15) / 24 * 2 * Math.PI) - 1.5);
            if (double.IsNaN(mean))
                return double.NaN;
            var climate = _town.Climate ?? new LifeClimate();
            double hour = (t % Day + Day) % Day / Hour;
            double swing = climate.Swing * (1.3 - .7 * now.Cloud);
            double day = Math.Cos((hour - 15) / 24 * 2 * Math.PI);
            double wet = now.Sky == LifeSky.Rain ? -1.5 : now.Sky == LifeSky.Storm ? -3 : 0;
            return mean + swing * day + wet - 2 * Math.Max(0, now.Wind - .5);
        }

        /// <summary>No warmer than this out of doors while snow the god sent falls, degrees.</summary>
        public const double SnowCold = -1.5;

        /// <summary>How warm the season is on the whole at a moment (degrees; blending into the next over its last days); NaN without seasons.</summary>
        public double SeasonWarmthAt(double t)
        {
            double season = SeasonShown(t), warmer = _town.Rules[LifeRules.Warmer];
            // (A place without seasons is never cold or hot, unless its god has made it so.)
            if (double.IsNaN(season))
                return warmer != 0 ? Mild + warmer : double.NaN;
            var climate = _town.Climate ?? new LifeClimate();
            double Warmth(int s) => double.IsNaN(climate.Warmth[s]) ? LifeClimate.MildWarmth[s] : climate.Warmth[s];
            int from = (int)Math.Floor(season) % 4;
            double into = season - Math.Floor(season);
            return Warmth(from) + (Warmth((from + 1) % 4) - Warmth(from)) * into + warmer;
        }

        /// <summary>The seasons' ids, as life.calendar and life.weather name them.</summary>
        public static readonly string[] SeasonIds = { "spring", "summer", "autumn", "winter" };

        /// <summary>How many days a season has where the god sets the year turning in a town whose calendar has none.</summary>
        public const int UsualSeason = 7;

        // Which season a day is in (0 spring .. 3 winter), how many of its days are gone, and how many it has; (-1, 0, 0) without seasons.
        (int Season, double Into, int Days) SeasonAt(double days)
        {
            // The season the god has made it, from the day he did (world.time).
            var said = _town.Rules.Time;
            if (said.Season >= 0 && days >= said.SeasonFrom)
            {
                double gone = days - said.SeasonFrom;
                if (said.SeasonStays)
                    return (said.Season, gone, int.MaxValue);
                int Each(int s) => said.SeasonDays > 0 ? said.SeasonDays : _town.Calendar?.Days?[s] ?? (_town.Calendar?.Season > 0 ? _town.Calendar.Season : UsualSeason);
                gone %= Enumerable.Range(0, 4).Sum(Each);
                int now = said.Season;
                while (gone >= Each(now))
                {
                    gone -= Each(now);
                    now = (now + 1) % 4;
                }
                return (now, gone, Each(now));
            }
            if (!(_town.Calendar is LifeCalendar c) || c.Season <= 0)
                return (-1, 0, 0);
            days = Math.Max(0, days);
            if (c.Days == null)
                return ((int)(((c.Starts + Math.Floor(days / c.Season)) % 4 + 4) % 4), days % c.Season, c.Season);
            days %= c.Days.Sum();
            int season = c.Starts;
            while (days >= c.Days[season])
            {
                days -= c.Days[season];
                season = (season + 1) % 4;
            }
            return (season, days, c.Days[season]);
        }

        /// <summary>The season of a day (0 the first): 0 spring, 1 summer, 2 autumn, 3 winter; -1 in a town without seasons.</summary>
        public int SeasonOf(long day) => SeasonAt(day).Season;

        /// <summary>The season in words (春天, 夏天, 秋天, 冬天); "" in a town without seasons.</summary>
        public string SeasonName(long day) => SeasonOf(day) switch { 0 => Tongue.S("春天"), 1 => Tongue.S("夏天"), 2 => Tongue.S("秋天"), 3 => Tongue.S("冬天"), _ => "" };

        /// <summary>How far into its season a day is: 1 the first day, up to the season's days; 0 without seasons.</summary>
        public int DayOfSeason(long day) => SeasonAt(day) is var at && at.Season >= 0 ? (int)at.Into + 1 : 0;

        /// <summary>
        /// The season as the picture shows it at a moment (0 spring, 1 summer, 2 autumn, 3 winter; fractions blend, past 3 toward
        /// spring): the day's season, turning to the next over the season's last days (a quarter of it, three days at most); NaN in a
        /// town without seasons.
        /// </summary>
        public double SeasonShown(double t)
        {
            var (season, into, length) = SeasonAt(Math.Max(0, t) / Day);
            if (season < 0)
                return double.NaN;
            double turning = Math.Min(3, length / 4.0);
            double x = Math.Max(0, Math.Min(1, (into - (length - turning)) / turning));
            return (season + x * x * (3 - 2 * x)) % 4;
        }

        /// <summary>The weather as the picture shows it at a moment (LifeSkyShown); a town without life.weather shows its own sky (null)
        /// but while a sky the god sent lasts, and for three hours after (it clears, the ground dries).</summary>
        public LifeSkyShown? SkyShown(double t)
        {
            if (_town.Climate == null && !_godSkies.Any(s => t >= s.Day * Day + s.From * Hour && t < s.Day * Day + s.To * Hour + (s.Snow ? 24 : 3) * Hour))
                return null;
            var now = WeatherAt(t);
            double into = t - now.Since;
            var shown = new LifeSkyShown { Cloud = now.Cloud, Rain = now.Rain, Wind = now.Wind, Wet = now.Rain > 0 ? Math.Max(.4, now.Rain) : 0, Snow = now.Snow, WindFrom = now.WindFrom, Lying = LyingAt(t) };
            if (double.IsInfinity(now.Since) || into >= 3 * Hour)
                return shown;
            var before = WeatherAt(now.Since - 1);
            _lastWeather = now;
            // (A sky the god sends is there when it is said: the clock mostly stands then, and the old rain went on falling.)
            if (into < Hour && !_godSkies.Any(s => Math.Abs(s.Day * Day + s.From * Hour - now.Since) < 1))
            {
                double x = into / Hour;
                x = x * x * (3 - 2 * x);
                shown.Cloud = before.Cloud + (now.Cloud - before.Cloud) * x;
                shown.Rain = before.Rain + (now.Rain - before.Rain) * x;
                shown.Wind = before.Wind + (now.Wind - before.Wind) * x;
                // The wind comes round the shorter way.
                double turn = ((now.WindFrom - before.WindFrom) % 360 + 540) % 360 - 180;
                shown.WindFrom = ((before.WindFrom + turn * x) % 360 + 360) % 360;
                shown.Snow = x < .5 ? before.Snow : now.Snow;
            }
            // The ground dries over three hours after it stops.
            if (before.Rain > 0)
                shown.Wet = Math.Max(shown.Wet, Math.Max(.4, before.Rain) * (1 - into / (3 * Hour)));
            return shown;
        }

        // As it falls, coming over an hour; gone from the picture a day after it stopped (it has long melted, or the season shows it).
        double LyingAt(double t)
        {
            double lying = _town.Rules[LifeRules.Warmer] != 0 && _water != null && SeasonWarmthAt(t) <= SnowsAt ? 1 : 0;
            foreach (var s in _godSkies.Where(s => s.Snow))
            {
                double from = s.Day * Day + s.From * Hour, to = s.Day * Day + s.To * Hour;
                if (t >= from)
                    lying = Math.Max(lying, t < to ? Math.Min(1, (t - from) / Hour) : Math.Max(0, 1 - (t - to) / Day));
            }
            return lying;
        }

        /// <summary>The chain's sky for a stretch: the first drawn from the shares (the stretch's season's, when it has its own); each
        /// next one kept, or drawn again.</summary>
        LifeSky SkyOf(long block)
        {
            var climate = _town.Climate;
            if (climate == null)
                return LifeSky.Clear;
            double keep = Math.Max(0, Math.Min(.97, 1 - WeatherStretch / Hour / Math.Max(climate.Lasts, .5)));
            while (_skies.Count <= block)
            {
                int i = _skies.Count;
                int season = SeasonOf((long)Math.Floor(i * WeatherStretch / Day));
                var own = season >= 0 ? climate.BySeason[season] : null;
                var shares = own ?? new LifeShares { Clear = climate.Clear, Cloudy = climate.Cloudy, Rain = climate.Rain, Storm = climate.Storm };
                _skies.Add(i > 0 && Hash(0x5EA, i, 0, 502) < keep ? _skies[i - 1] : Draw(shares, Hash(0x5EA, i, 0, 503)));
            }
            return _skies[(int)block];
        }

        static LifeSky Draw(LifeShares c, double x)
        {
            double total = c.Clear + c.Cloudy + c.Rain + c.Storm;
            x *= total;
            if ((x -= c.Clear) < 0)
                return LifeSky.Clear;
            if ((x -= c.Cloudy) < 0)
                return LifeSky.Cloudy;
            if ((x -= c.Rain) < 0)
                return LifeSky.Rain;
            return c.Storm > 0 ? LifeSky.Storm : c.Rain > 0 ? LifeSky.Rain : c.Cloudy > 0 ? LifeSky.Cloudy : LifeSky.Clear;
        }

        /// <summary>A roof over it: gone into, a home, a building one can go into out of the wet (the tavern), or under cover (a
        /// gallery, a shed: life.place{ shelter = true }).</summary>
        public static bool Sheltered(LifePlace place) => place == null || place.Inside || place.Shelter || place.Kind == "home" || place.Building.Length > 0;

        /// <summary>Only an awning or a gallery over it, nothing to go into: rain does not reach there, a storm drives in under it.</summary>
        static bool OnlyCover(LifePlace place) => place != null && place.Shelter && !place.Inside && place.Kind != "home" && place.Building.Length == 0;

        // A roof that is enough in this weather.
        static bool Dry(LifePlace place, LifeWeather w) => Sheltered(place) && !(w.Sky == LifeSky.Storm && OnlyCover(place));

        /// <summary>Whether someone at this place (at this spot of it, or none) is in out of sight: a place gone into without a spot, or,
        /// in the wet, any place with a building to go into (the tavern's tables out front, the counter at the bakery's door).</summary>
        static bool GoesIn(LifePlace place, string spot, LifeWeather w, string doing) =>
            place != null && doing != "water" && doing != "watch" && (place.Inside && spot.Length == 0 || w.Wet && place.Building.Length > 0 && !place.Shelter);

        /// <summary>
        /// How much less they want to be at this place doing this in this weather, as score: rain keeps people from standing about
        /// out of doors (not from their work), a storm from going out at all, work out of doors included.
        /// </summary>
        double Exposed(LifePlace place, string doing, LifeWeather w) => Exposed(place, doing, w, null, "");

        /// <summary>Two places under one roof (a tavern and the rooms over it): from one to the other nobody goes out of doors.</summary>
        static bool UnderOne(LifePlace a, LifePlace b) => a != null && b != null && a.Inside && b.Inside && a.Building.Length > 0 && a.Building == b.Building;

        /// <summary>As Exposed, and in a storm going anywhere but home from under a roof is worse too: a walk through it.</summary>
        double Exposed(LifePlace place, string doing, LifeWeather w, Resident r, string home)
        {
            if (w.Sky == LifeSky.Storm && r != null && r.Present && place != null && place.Id != r.State.Place && place.Id != home && Dry(_town.Place(r.State.Place), w) && !UnderOne(_town.Place(r.State.Place), place))
                return .7 + Exposed(place, doing, w);
            if (!w.Wet || Dry(place, w))
                return 0;
            // (Whoever has a stall there stays by it.)
            if (OnlyCover(place))
                return doing == "work" ? 0 : 1.1;
            if (w.Sky == LifeSky.Storm)
                return doing == "work" ? 2.2 : 1.8;
            return doing == "work" ? 0 : .5 + .7 * w.Rain;
        }

        /// <summary>Somewhere with a roof instead of the habit's open place in the wet: home, or a sheltered place with people or the
        /// same kind of business (a covered shop for the market).</summary>
        void Shelter(Resident r, double t, List<Choice> options, Choice habit, LifeWeather w)
        {
            var s = r.State;
            var p = s.Person;
            if (habit.Place == null || habit.Doing == "sleep")
                return;
            var why = w.Sky == LifeSky.Storm ? LifeWhy.Storm : LifeWhy.Rain;
            double hour = HourOf(t);
            // A storm outside and a roof over them: they stay where they are rather than go where the habit says.
            var here = r.Present ? _town.Place(s.Place) : null;
            if (w.Sky == LifeSky.Storm && here != null && here.Id != habit.Place.Id && Dry(here, w) && !UnderOne(here, habit.Place))
            {
                bool eat = habit.Doing == "eat" && (here.Id == p.Home || Feeds(here));
                options.Add(new Choice
                {
                    Place = here, Spot = _town.Spot(s.Spot), Doing = eat ? "eat" : s.Doing == "work" && here.Id == p.Work ? "work" : "rest", Why = why, Until = habit.Until, Score = .8,
                });
                return;
            }
            if (Exposed(habit.Place, habit.Doing, w) <= 0)
                return;
            if (p.Home.Length > 0)
                options.Add(new Choice { Place = _town.Place(p.Home), Doing = habit.Doing == "eat" ? "eat" : "rest", Why = why, Until = habit.Until, Score = .8 });
            // In a storm nobody goes about: home it is.
            if (habit.Doing == "work" || w.Sky == LifeSky.Storm || hour >= 21.5 || hour < 6.5)
                return;
            bool shopping = habit.Doing == "shop";
            foreach (var place in _town.Places)
            {
                if (place.Kind == "home" || !Sheltered(place) || !place.OpenAt(hour) || place.Id == habit.Place.Id)
                    continue;
                if (shopping ? !(place.Kind == "shop" || place.Kind == "bakery" || place.Kind == "market") : !Social(place))
                    continue;
                options.Add(new Choice
                {
                    Place = place, Doing = shopping ? "shop" : place.Kind == "tavern" && s.Short < .4 ? "drink" : "chat", Why = why, Until = habit.Until,
                    Score = .7 + .3 * p.Trait("social") + .08 * Math.Min(5, Here(place.Id)) - Far(s.To, place) - (shopping ? 0 : .3 * s.Short),
                });
            }
        }

        // It came down all at once (the god sent it), not by and by over an hour as the land's own rain does.
        bool Sudden(double t, LifeWeather w) => _godSkies.Any(s => Math.Abs(s.Day * Day + s.From * Hour - w.Since) < 1 && t - w.Since < 10 * Minute);

        /// <summary>How much faster than at a walk somebody goes out in this: at a run home out of a storm, quicker in any rain they go in
        /// from; the old and the ill as well as they can; snow hurries nobody but in a storm.</summary>
        double Hurries(Resident r, LifeWeather w, LifeWhy why)
        {
            if (!w.Wet || w.Snow && w.Sky != LifeSky.Storm)
                return 1;
            bool from = why == LifeWhy.Rain || why == LifeWhy.Storm;
            double k = w.Sky == LifeSky.Storm ? from ? 2.4 : 1.8 : from ? 1.7 : 1.2;
            return r.State.Health < .5 || Aging && r.State.Stage == LifeAges.AnOld ? Math.Min(k, 1.3) : k;
        }

        // Whoever is on their way on foot goes the rest of it faster: from where they are, by the way they were going.
        void Hastens(Resident r, double t, LifeWeather w)
        {
            var s = r.State;
            double k = Hurries(r, w, s.Why), whole = s.Arrive - s.Leave;
            if (k <= 1 || s.Ride.Length > 0 || s.Arrive <= t || whole <= 0)
                return;
            s.Arrive = t + (s.Arrive - t) / k;
            s.Leave = s.Arrive - whole / k;
            Queue(r, s.Arrive);
        }

        /// <summary>The weather turns: whoever it catches out of doors where it now matters thinks again soon; whoever went in out of
        /// it thinks again when it clears. The next turn is put on the queue.</summary>
        void WeatherTurns(double t)
        {
            if (!HasWeather)
                return;
            var w = WeatherAt(t);
            bool sudden = w.Wet && Sudden(t, w);
            Comes("weather", () => new Newtonsoft.Json.Linq.JObject { ["sky"] = w.Sky.ToString().ToLowerInvariant(), ["weather"] = w.Words });
            foreach (var r in _people)
            {
                if (sudden && r != _player && !r.Gone && r.State.Walking)
                    Hastens(r, t, w);
                if (r.Gone || r.State.Walking || !r.Present)
                    continue;
                // Under a building's roof in the wet, out again when it clears.
                r.State.Inside = GoesIn(_town.Place(r.State.Place), r.State.Spot, w, r.State.Doing);
                bool talks = r.State.Talk != null && r.State.Talk.On(t);
                if (r.State.Doing == "sleep" || talks && !sudden)
                    continue;
                bool caught = Exposed(_town.Place(r.State.Place), r.State.Doing, w) > 0;
                bool cleared = !w.Wet && (r.State.Why == LifeWhy.Rain || r.State.Why == LifeWhy.Storm);
                if (!caught && !cleared)
                    continue;
                double chance = Hash(r.Index, (long)Math.Floor(t / Minute), 0, 504);
                double at = t + (2 + (caught ? 8 : 25) * chance) * Minute;
                // (Nobody thinks it over for minutes when it comes down on them all at once: a breath or two, as one sees it, and off.
                // Who is saying something says that.)
                if (caught && sudden)
                    at = Math.Max(t + (1 + (w.Sky == LifeSky.Storm ? 8 : 20) * chance) * Pace, talks ? r.State.Talk.Time + r.State.Talk.Seconds : 0);
                if (at < r.Next)
                    Queue(r, at);
            }
            if (!double.IsInfinity(w.Until))
                _queue.Add((w.Until, WeatherDue));
        }
    }
}
