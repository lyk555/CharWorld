using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// The player as a passenger of what comes by the clock: a line of the town (life.line), or the ship from outside. Standing at a stop it
    /// takes them on for its fare. Along the town they are put off at its last stop. Got on where it leaves the town from, they have a ticket
    /// out and back: they are out of town till it comes in again; or one to the next town of the land, where the line goes on there and
    /// somebody lives (LifeRails). What is done is the player's own deeds; where the vehicle is by when is the line's (LineNow), so nothing
    /// of the way is kept.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>The player gets on (Who: "line:" and its id, or "ship:"), gets off, is carried out of the town, is put off at the border (it cannot take them on).</summary>
        public const string BoardDeed = "board", AlightDeed = "alight", AwayDeed = "away", PutOffDeed = "putoff";

        const string Outside = "away";
        const double ShipFare = 3, LongestAway = 14 * Day;

        string _playerLine = "";
        bool _playerOutward;
        // What they paid for the ticket they ride on, and when they are where it is for (infinity: that is in the next town).
        double _playerPaid, _playerBroughtAt = double.PositiveInfinity;

        static bool LineDeed(string kind) => kind == BoardDeed || kind == AlightDeed || kind == AwayDeed || kind == PutOffDeed;

        /// <summary>What the player is a passenger of ("" of nothing).</summary>
        public string PlayerLine => _playerLine;
        /// <summary>The player's ticket is out of the town and back.</summary>
        public bool PlayerOutward => _playerOutward;
        /// <summary>The player is out of town, till it brings them back.</summary>
        public bool PlayerAway => _player.State.Doing == Outside;

        LifeRunLine LineOf(string id) => id != null && id.StartsWith("line:", StringComparison.Ordinal) ? _town.Lines.FirstOrDefault(l => l.Id == id.Substring(5)) : null;

        bool IsLine(string id) => LineOf(id) != null || id == "ship:" && _town.Ship != null;

        /// <summary>Where it is now (LineNow, ShipNow); null: not in the town.</summary>
        public (int Stop, double Toward, double Since)? LineIs(string id, double t) => LineOf(id) is LifeRunLine line ? LineNow(line, t) : id == "ship:" ? ShipNow(t) : null;

        public int LineStops(string id) => LineOf(id)?.Stops.Count ?? 1;

        /// <summary>What comes to trade, in a word: 船, or by its name where it comes by land (商队).</summary>
        public string ShipWord => VehicleKind(_town.Ship?.Vehicle) is LifeVehicleKind k && k.Goes != "water" ? k.Name : Tongue.S("船");

        public string LineName(string id)
        {
            if (LineOf(id) is LifeRunLine line)
                return line.Name.Length > 0 ? line.Name : VehicleKind(line.Vehicle)?.Name ?? Tongue.S("车");
            return VehicleKind(_town.Ship?.Vehicle)?.Name ?? Tongue.S("船");
        }

        double LineWait(string id) => id == "ship:" && VehicleKind(_town.Ship?.Vehicle)?.Goes == "water" ? 3 * LineApproach : LineOf(id) is LifeRunLine line ? LineComes(line) : LineApproach;

        /// <summary>When what it does now ends (it leaves the stop it stands at, comes to the next): game seconds.</summary>
        public double LineTill(string id, double t)
        {
            bool Same((int Stop, double Toward, double Since)? a, (int Stop, double Toward, double Since)? b) =>
                a.HasValue == b.HasValue && (!a.HasValue || a.Value.Stop == b.Value.Stop && a.Value.Toward > 0 == b.Value.Toward > 0);
            var now = LineIs(id, t);
            double lo = t, hi = t;
            while (hi < t + Day && Same(now, LineIs(id, hi)))
                (lo, hi) = (hi, hi + 5 * Minute);
            for (int i = 0; i < 10; ++i)
            {
                double mid = (lo + hi) / 2;
                if (Same(now, LineIs(id, mid)))
                    lo = mid;
                else
                    hi = mid;
            }
            return hi;
        }

        /// <summary>What a ticket is here and now (out and back, where to, what it costs); null: it does not stand at a stop, or goes no further.</summary>
        public (bool Outward, string To, double Fare)? Ticket(string id)
        {
            if (!IsLine(id) || !(LineIs(id, Now) is (int stop, double toward, double _)) || toward > 0 || stop < 0 || stop >= LineStops(id))
                return null;
            var line = LineOf(id);
            if (line != null && line.Railed && line.Goes == null)
                return null;
            if (line != null && line.Through)
                return (false, line.Onward.Name, Math.Round(line.Fare, 2));
            bool outward = stop == LineStops(id) - 1;
            double fare = line?.Fare ?? ShipFare;
            return (outward, outward ? "" : PlaceName(line.Stops[line.Stops.Count - 1]), Math.Round(outward ? fare * 2 : fare, 2));
        }

        // What they paid for and have not got: it has gone on without them, or takes them no further than the border.
        double Unridden(double t) => !_playerOutward && t < _playerBroughtAt && LineOf(_playerLine) is LifeRunLine line && line.Railed && (PlayerAtBorder || LineNow(line, t) == null) ? _playerPaid : 0;

        bool PlayerLines(LifeDeed deed, double t)
        {
            switch (deed.Kind)
            {
                case BoardDeed:
                {
                    if (_playerLine.Length > 0 || _playerRide.Length > 0 || !(Ticket(deed.Who) is (bool outward, string _, double fare)) || _player.State.Money < fare)
                        return true;
                    PlayerStir(t, "");
                    _player.State.Money -= fare;
                    _playerLine = deed.Who;
                    _playerOutward = outward;
                    (_playerPaid, _playerBroughtAt) = (fare, double.PositiveInfinity);
                    Beast(null, "boarded", Tongue.F($"{PlayerName}买票上了{LineName(deed.Who)}"), t);
                    return true;
                }
                case AlightDeed:
                {
                    if (_playerLine.Length == 0 || PlayerAway)
                        return true;
                    PlayerStir(t, "");
                    double back = Unridden(t);
                    _player.State.Money += back;
                    if (back > 0)
                        Beast(null, "putoff", Tongue.F($"{PlayerName}没坐到站就从{LineName(_playerLine)}上下来了，票钱退了"), t);
                    else
                        Beast(null, "alighted", Tongue.F($"{PlayerName}从{LineName(_playerLine)}上下来了"), t);
                    _playerLine = "";
                    _playerOutward = false;
                    return true;
                }
                case PutOffDeed:
                {
                    if (!PlayerAtBorder)
                        return true;
                    PlayerStir(t, "");
                    double back = Unridden(t);
                    _player.State.Money += back;
                    Beast(null, "putoff", Tongue.F($"{LineName(_playerLine)}过不去{LineOf(_playerLine).Onward.Name}那边，在界上放{PlayerName}下来了{(back > 0 ? Tongue.S("，票钱退了") : "")}"), t);
                    _playerLine = "";
                    return true;
                }
                case AwayDeed:
                {
                    if (_playerLine.Length == 0 || PlayerAway)
                        return true;
                    PlayerArrive("", t);
                    PlayerStir(t, "");
                    double next = LineOf(_playerLine) is LifeRunLine line ? NextOf(line, t) : NextShip(t);
                    // (Back in it before it stands at its stop: they see the town come nearer. None for long: back on foot.)
                    double back = next - LineWait(_playerLine) * .5;
                    PlayerRest(Outside, "", Math.Max(t + 10 * Minute, Math.Min(back, t + LongestAway)), t);
                    return true;
                }
            }
            return false;
        }

        // It brought them back: fed and slept out there, and glad of having been somewhere.
        void PlayerBack(double t)
        {
            var s = _player.State;
            s.Doing = "";
            s.Hunger = Math.Min(s.Hunger, .25);
            s.Tired = Math.Min(s.Tired, .25);
            s.Mood = Math.Min(1, s.Mood + .1);
            _playerWait = "";
            _playerUntil = double.PositiveInfinity;
            PlayerQueue(double.PositiveInfinity);
            _playerOutward = false;
            _playerWoke = Tongue.S("回来了");
            _playerWokeAt = t;
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Do, Time = t, Person = PlayerId, Place = "", Doing = "up", Other = Tongue.S("回来了") });
        }
    }
}
