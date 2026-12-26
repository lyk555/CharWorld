using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// Doors (Docs/WorldPhysics_Plan_20261210.md 6.5, W4). The scene's door leaves swing in the picture; the world says whom a building's
    /// door lets through. Residents go where the world sends them, and their door opens for them. The player gets through a building's
    /// door when it stands open to people now (a place in it with open hours, open), when it is where they sleep or work, when someone
    /// in it has let them in a while ago, or from inside; else it is shut to them, and they can knock (KnockDeed, its detail the
    /// building): whoever is up in there comes to the door (one who keeps the place or lives there before a guest; all asleep, the
    /// knocking wakes one, who minds it); they open and let the player in for a while, and stand there a few minutes for them to say what
    /// they came for (their talking to them is the answer; not answering, they mind it a little); one who has no time for the player,
    /// or is woken in the night by one they hardly know, answers through the door and does not open. Nobody in, nobody answers.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>The player knocks at a building's door (the deed's detail: the building).</summary>
        public const string KnockDeed = "knock";
        /// <summary>How long one who opened the door to the player stands there for them to say something (game seconds).</summary>
        public const double DoorWait = 5 * Minute;
        /// <summary>How long a door opened to the player lets them in.</summary>
        const double LetIn = 30 * Minute;

        // Buildings whose door someone opened to the player, till when.
        readonly SortedDictionary<string, double> _letIn = new SortedDictionary<string, double>(StringComparer.Ordinal);

        IEnumerable<LifePlace> PlacesIn(string building) => _town.Places.Where(p => !p.Gone && p.Building == building);

        /// <summary>
        /// Whether the door of a building lets the player through now: open to people, where they sleep or work, opened to them a while
        /// ago, or they are in there. A building of no place of the world's is nobody's, and open.
        /// </summary>
        public bool PlayerMayPass(string building)
        {
            if (string.IsNullOrEmpty(building))
                return true;
            var places = PlacesIn(building).ToList();
            if (places.Count == 0)
                return true;
            if (StandsOpen(building))
                return true;
            if (places.Any(p => p.Id == PlayerBed || p.Id == PlayerPlace || _player.State.Employer.Length > 0 && p.Id == _player.State.Person.Work))
                return true;
            return _letIn.TryGetValue(building, out double until) && until > Now;
        }

        /// <summary>Whether a building's door stands open now: a place in it open to people, in its hours (as the cells have it, LifeElements).</summary>
        public bool StandsOpen(string building)
        {
            double hour = HourOf(Now);
            return !string.IsNullOrEmpty(building) && PlacesIn(building).Any(p => p.Open != null && p.OpenAt(hour));
        }

        /// <summary>Someone come to a door to answer the player's knocking: the building (the picture puts them there), or "".</summary>
        public string AtDoor(string id)
        {
            var call = _calls.LastOrDefault(c => c.Who == id && c.Kind == "door" && !c.Answered && Now < c.Until);
            return call?.Talk?.Detail ?? "";
        }

        void PlayerKnocks(string building, double t)
        {
            PlayerStir(t, "");
            var places = PlacesIn(building ?? "").ToList();
            if (places.Count == 0)
                return;
            var inside = places.SelectMany(p => _present.TryGetValue(p.Id, out var here) ? here : Enumerable.Empty<Resident>())
                .Where(x => x != _player && !x.Gone && !x.State.Walking).ToList();
            bool Keeps(Resident x) => places.Any(p => p.Keeper == x.State.Person.Id || x.State.Person.Home == p.Id);
            // Who comes: one up before one asleep; who keeps the place or lives there before a guest; then as the town lists them.
            var who = inside.OrderBy(x => x.State.Doing == "sleep" ? 1 : 0).ThenBy(x => Keeps(x) ? 0 : 1).ThenBy(x => x.Index).FirstOrDefault();
            if (who == null)
            {
                var none = new LifeTalk { Kind = KnockDeed, A = PlayerId, B = "", Place = places[0].Id, Time = t, Seconds = .5 * Minute, Outcome = "nobody", Detail = building };
                Record(none, _player, null, t);
                return;
            }
            var s = who.State;
            string id = s.Person.Id;
            var talk = new LifeTalk { Kind = "door", A = id, B = PlayerId, Place = s.Place, Time = t, Seconds = Minute, Detail = building };
            if (_present.TryGetValue(s.Place, out var with))
                talk.Saw.AddRange(with.Where(x => x != who && x != _player && Awake(x)).Select(x => x.State.Person.Id));
            double hour = HourOf(t);
            bool night = hour >= 21.5 || hour < 6;
            bool woken = s.Doing == "sleep";
            if (woken)
            {
                // Woken by it: they mind it, more in the night.
                s.Doing = "";
                Nudge(who, PlayerId, night ? -.08 : -.03, night ? Tongue.S("半夜敲门把我吵醒") : Tongue.S("敲门把我吵醒"));
                s.Mood = Math.Max(-1, s.Mood - (night ? .15 : .05));
            }
            double close = s.Close(PlayerId);
            if (close <= -.35 || woken && night && close < .2)
            {
                // Through the door, and back to bed.
                talk.Outcome = "refused";
                talk.About = night ? Tongue.S("太晚了") : "";
                if (woken)
                    s.Doing = "sleep";
                Record(talk, who, _player, t);
                return;
            }
            talk.Outcome = woken ? "woke" : "opened";
            _letIn[building] = t + LetIn;
            // They stand at the door a few minutes for the player to say what they came for.
            _calls.Add(new LifeCall { Who = id, Kind = "door", About = "", Since = t, Until = t + DoorWait, Talk = talk });
            Queue(who, t + DoorWait);
            Record(talk, who, _player, t);
        }

        // One who opened the door to the player was not answered: shut it again, minding it a little (not a grudge: they came to the door).
        void DoorNotAnswered(LifeCall c, Resident r, double t)
        {
            Nudge(r, PlayerId, -.03, Tongue.S("敲了门又不说话"));
            var end = new LifeTalk { Kind = "door", Outcome = "ignored", A = c.Who, B = PlayerId, Place = c.Talk?.Place ?? r.State.Place, Time = t, Seconds = .5 * Minute, Detail = c.Talk?.Detail ?? "" };
            Record(end, r, _player, t);
        }

        /// <summary>Whose door a knock was at, in words: the place in the building it was at (a home: whose).</summary>
        internal string DoorOf(LifeTalk x) => PlaceName(x.Place);

        /// <summary>What the model is told of a door the player knocked at, for the one who opened it ("" if they did not).</summary>
        string OpenedTo(string id)
        {
            var call = _calls.LastOrDefault(c => c.Who == id && c.Kind == "door" && Now < c.Until + Hour);
            if (call == null)
                return "";
            var place = _town.Place(call.Talk?.Place ?? "");
            bool home = place != null && Find(id)?.State.Person.Home == place.Id;
            return Tongue.F($"{(home ? Tongue.S("他刚才敲你家的门") : Tongue.F($"他刚才敲{PlaceName(place?.Id ?? "")}的门"))}{(call.Talk?.Outcome == "woke" ? Tongue.S("，把你吵醒了") : "")}，你来开的门。");
        }
    }
}
