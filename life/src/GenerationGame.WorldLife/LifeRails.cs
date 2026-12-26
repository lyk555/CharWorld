using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>The rails a line comes in by, or goes off by (life.line comes, goes): from the border of its land to where it stands, or from there to the border.</summary>
    public sealed class LifeLineRails
    {
        public double[][] By;
        /// <summary>Minutes from the one end to the other.</summary>
        public double Takes = LifeWorld.LineApproach / LifeWorld.Minute;
    }

    /// <summary>What a line is when it has gone over the border (life.line onward): which land, which line of the town there, and what one says one goes to.</summary>
    public sealed class LifeLineOn
    {
        public string Land = "", Line = "", Name = "";
        /// <summary>Somebody lives there (whoever runs the town looks): it goes there all the same, but nobody can go with it.</summary>
        public bool Lives = true;
    }

    public sealed partial class LifeRunLine
    {
        /// <summary>The rails in and out. One of them only: it ends its run here, or begins it. Neither: straight in from outside, and off again the same way.</summary>
        public LifeLineRails Comes, Goes;
        public LifeLineOn Onward;
        /// <summary>Its rails lie on the ground of what is built (whoever shows it lays them, once).</summary>
        public bool Laid;

        public bool Railed => Comes != null || Goes != null;
        /// <summary>Where it stands, on its rails.</summary>
        public double[] Stands => Goes != null ? Goes.By[0] : Comes?.By[Comes.By.Length - 1];
        /// <summary>Whoever is on it is carried on into the next land.</summary>
        public bool Through => Goes != null && Onward != null && Onward.Lives;
    }

    /// <summary>
    /// A line on its rails, through one land after another. In each it is a line of its own town, with the hours of its station there; that
    /// it is the same train is that the minutes from the station to the border and from the border to the next are as long as the way is.
    /// Whoever sits in it is handed over at the border (LifeCrossing) and sits in the next town's.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>Game seconds a line takes from outside to its first stop, and off from its last.</summary>
        public static double LineComes(LifeRunLine line) => line.Railed ? (line.Comes?.Takes ?? 0) * Minute : LineApproach;
        public static double LineGoes(LifeRunLine line) => line.Railed ? (line.Goes?.Takes ?? 0) * Minute : LineApproach;

        // How much of its time it gathers way in: as fast at the border on both sides, where both take as long as their way is.
        const double GathersWay = .4;

        /// <summary>How much of the way out is behind it when so much of the time is: gathering way first, then at one pace over the border. (In: the same, backwards.)</summary>
        public static double LineRuns(double k) => (k < GathersWay ? k * k / (2 * GathersWay) : k - GathersWay / 2) / (1 - GathersWay / 2);

        /// <summary>Where a line on its rails is and which way its front points; null: not here, or it has none.</summary>
        public (double[] At, double Face)? LineAt(LifeRunLine line, double t) => line.Railed && LineNow(line, t) is (int stop, double toward, double _) ? LineOn(line, stop, toward) : null;

        /// <summary>The same by how it is with it (LineNow): on its way in, standing, on its way out.</summary>
        public (double[] At, double Face) LineOn(LifeRunLine line, int stop, double toward)
        {
            var way = (line.Comes?.By ?? Array.Empty<double[]>()).Concat(line.Goes == null ? Array.Empty<double[]>() : line.Comes == null ? line.Goes.By : line.Goes.By.Skip(1)).ToArray();
            var along = Flat(way);
            double stands = line.Comes == null ? 0 : along[line.Comes.By.Length - 1], whole = along[along.Length - 1];
            double at = stop < 0 ? stands * (1 - LineRuns(1 - toward)) : stop > 0 ? stands + (whole - stands) * LineRuns(toward) : stands;
            // (It stands on its rails with two of its axles, and is between them.)
            double half = VehicleKind(line.Vehicle).Long * .35;
            double[] back = OnRails(way, along, at - half), front = OnRails(way, along, at + half);
            return (new[] { (back[0] + front[0]) / 2, (back[1] + front[1]) / 2, (back[2] + front[2]) / 2 }, (Math.Atan2(front[1] - back[1], front[0] - back[0]) * 180 / Math.PI + 360) % 360);
        }

        static double[] Flat(double[][] way)
        {
            var along = new double[way.Length];
            for (int i = 1; i < way.Length; ++i)
                along[i] = along[i - 1] + Math.Sqrt(Math.Pow(way[i][0] - way[i - 1][0], 2) + Math.Pow(way[i][1] - way[i - 1][1], 2));
            return along;
        }

        // (Over the border straight on.)
        static double[] OnRails(double[][] way, double[] along, double d)
        {
            int i = Array.BinarySearch(along, d);
            i = Math.Max(1, Math.Min(way.Length - 1, i < 0 ? ~i : i));
            double far = along[i] - along[i - 1], k = far > 0 ? (d - along[i - 1]) / far : 0, up = Math.Max(0, Math.Min(1, k));
            return new[] { way[i - 1][0] + (way[i][0] - way[i - 1][0]) * k, way[i - 1][1] + (way[i][1] - way[i - 1][1]) * k, way[i - 1][2] + (way[i][2] - way[i - 1][2]) * up };
        }

        /// <summary>Where what the player sits in takes them on to (null: nowhere).</summary>
        public LifeLineOn PlayerNext => !_playerOutward && LineOf(_playerLine) is LifeRunLine line && line.Through ? line.Onward : null;

        /// <summary>When what the player sits in goes over the border with them (infinity: it does not). The clock stops there till they are over: whoever runs the town sees to it.</summary>
        public double PlayerOver => PlayerNext != null && LineOf(_playerLine) is LifeRunLine line && LineNow(line, Now) is (int _, double _, double since)
            ? Now - since + line.Stays * Minute + LineGoes(line) - .02 : double.PositiveInfinity;

        /// <summary>No further than this may the hours go at once: to the border with them, and to the minute they are woken at a station (it does not stand long).
        /// Out of it there and not known to be over, they may have to sit in it again: not on at all.</summary>
        public double PlayerTill => _playerLeft.Length > 0 ? Now : Math.Min(PlayerOver, _playerWait == LineWaits && _playerUntil > Now ? _playerUntil + .01 : double.PositiveInfinity);

        /// <summary>They sit in it at the border, and can be handed over.</summary>
        public bool PlayerAtBorder => !PlayerNowhere && Now >= PlayerOver - .001;

        /// <summary>What the player waits for (WaitDeed) who naps on the way.</summary>
        public const string LineWaits = "line";

        // How long before it comes over the border somebody can sit in it already: they were handed over a moment before.
        const double SitsBefore = 10 * Minute;

        /// <summary>What becomes of the player in what they sit in, now: AwayDeed, it takes them out of town; AlightDeed, it goes no further with them; "": nothing.</summary>
        public string PlayerCarried()
        {
            if (_playerLine.Length == 0 || PlayerAway)
                return "";
            var on = LineIs(_playerLine, Now);
            bool going = on is (int stop, double _, double _) && stop >= LineStops(_playerLine);
            if (_playerOutward)
                return on == null || going && on.Value.Toward >= .5 ? AwayDeed : "";
            if (!(LineOf(_playerLine) is LifeRunLine line && line.Railed))
                return on == null || going ? AlightDeed : "";
            return on == null ? (NextOf(line, Now) - Now < LineComes(line) + SitsBefore ? "" : AlightDeed) : on.Value.Stop < 0 || line.Through ? "" : AlightDeed;
        }

        // What of it goes into the parcel, and out of it: which line it is in the next town, and which here, should they come back at once
        // (whoever carries the parcel says which of them, and back: they are where they were).
        JObject PlayerSeat()
        {
            var line = LineOf(_playerLine);
            return new JObject { ["land"] = line.Onward.Land, ["line"] = line.Onward.Line, ["here"] = line.Id, ["naps"] = PlayerWaitsFor == LineWaits, ["paid"] = Now < _playerBroughtAt ? _playerPaid : 0 };
        }

        void PlayerSits(JToken seat)
        {
            if (!(seat is JObject))
                return;
            double paid = (double?)seat["paid"] ?? 0;
            // (No such line here, or one without rails: they stand at the border, and have their money back.)
            if (!(LineOf("line:" + seat["line"]) is LifeRunLine line && line.Railed))
            {
                _player.State.Money += paid;
                return;
            }
            bool stands = LineNow(line, Now) is (int stop, double _, double _) && stop == 0;
            _playerLine = "line:" + line.Id;
            _playerPaid = paid;
            _playerBroughtAt = (bool?)seat["back"] == true ? double.PositiveInfinity : stands ? Now : NextOf(line, Now);
            if ((bool?)seat["naps"] == true && !stands)
                PlayerWaits(LineWaits, Now);
        }

        // They had set out and are here after all.
        void PlayerSitsStill()
        {
            if (_playerLeft.Length == 0)
                return;
            var seat = JObject.Parse(_playerLeft);
            _playerLeft = "";
            PlayerSits(new JObject { ["line"] = seat["here"], ["naps"] = seat["naps"], ["paid"] = seat["paid"], ["back"] = true });
        }
    }
}
