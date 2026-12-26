using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>Someone come up to the player with something to say (what about), waiting a while for them to answer; answered or not.</summary>
    public sealed class LifeCall
    {
        public string Who = "", About = "";
        /// <summary>"" come up to say something; "door": came to the door the player knocked at (LifeDoors).</summary>
        public string Kind = "";
        public double Since, Until;
        public bool Answered;
        /// <summary>The talk of their coming up (its outcome says how it ended: answered, ignored, left).</summary>
        public LifeTalk Talk;
    }

    /// <summary>Word left for the player with someone (Via), by someone who looked for them and did not find them.</summary>
    public sealed class LifeWord
    {
        public string From = "", Via = "", About = "";
        public double Since;
    }

    /// <summary>
    /// People coming to the player (Docs/PlayerInWorld_Plan_20261210.md 8, P4): whoever means to deal with them (a talk their mind meant
    /// to have, an apology, a debt to ask for or pay back) goes and finds them where they are, as they find anyone; there, at the place's
    /// turn, they pay back what they owe, pass on word left for them, or come up and say they have something to say and wait a while for
    /// an answer: the player talking to them is the answer (what it was about goes into what the model is told), walking off or not
    /// answering is not (they mind, and remember it). Someone who looked for them till their meaning ran out, without finding them,
    /// leaves word with the tavern's keeper (or whoever they are closest to), who tells the player when they meet.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>How long someone who came up to the player waits for an answer (game seconds).</summary>
        public const double CallWait = 20 * Minute;

        readonly List<LifeCall> _calls = new List<LifeCall>();
        readonly List<LifeWord> _words = new List<LifeWord>();

        /// <summary>Whether the player lives in the town (they have been somewhere in it): people think of them, go to find them.</summary>
        public bool PlayerLives => _playerLives;

        /// <summary>Those come up to the player waiting for an answer now.</summary>
        public IEnumerable<LifeCall> PlayerCalls => _calls.Where(c => !c.Answered && Now < c.Until);

        /// <summary>Word left for the player and not yet passed on.</summary>
        public IReadOnlyList<LifeWord> PlayerMessages => _words;

        /// <summary>Whether someone of this id can be thought of by a mind: a resident, or the player once they live here.</summary>
        public bool Knows(string id) => StateOf(id) != null || id == PlayerId && _playerLives;

        /// <summary>What someone came to the player about, while it is fresh (an hour after they came): for the model when the player answers.</summary>
        string CalledAbout(string id) => _calls.LastOrDefault(c => c.Who == id && c.Kind.Length == 0 && Now < c.Until + Hour)?.About ?? "";

        /// <summary>The player in a few words, for a mind (MindAsks): how long here, where they work, where they sleep.</summary>
        public string PlayerAbout()
        {
            // Whole days since they came (the night after their first day: one).
            int days = _playerDays.Count > 0 ? DayOf(Now) - _playerDays.Keys.First() : 0;
            var me = _player.State;
            // Carrying off the quay these last days is their living, though nobody hired them.
            bool carries = _playerDays.Where(kv => kv.Key >= DayOf(Now) - 3).Any(kv => kv.Value.Trips > 0);
            return Tongue.F($"{PlayerName}（{PlayerId}），{(days <= 0 ? Tongue.S("今天刚来") : Tongue.F($"来了 {days} 天"))}{(me.Employer.Length > 0 ? Tongue.F($"，在{Name(me.Employer)}那儿干活") : carries ? Tongue.S("，在码头扛零活") : Tongue.S("，没有活计"))}{(PlayerBed.Length > 0 ? Tongue.F($"，住在{PlaceName(PlayerBed)}的铺位") : Tongue.S("，没处住"))}");
        }

        /// <summary>
        /// At a place's turn with the player there and awake: one who owes them and has it pays it back; one with word left for them
        /// passes it on; one who means to talk to them (or say sorry) comes up and waits for an answer. True when someone did.
        /// </summary>
        bool PlayerApproached(LifePlace place, List<Resident> awake, HashSet<Resident> busy, double t)
        {
            if (!_playerLives || !awake.Contains(_player) || busy.Contains(_player) || _player.State.Doing == "sleep")
                return false;
            foreach (var x in awake)
            {
                if (x == _player || busy.Contains(x))
                    continue;
                string id = x.State.Person.Id;
                LifeTalk talk = null;
                var owed = Debt(id, PlayerId);
                var word = _words.FirstOrDefault(w => w.Via == id);
                var plan = x.State.Plans.FirstOrDefault(p => (p.Kind == "talk" || p.Kind == "apologise") && p.Who == PlayerId && t >= p.After && t <= p.Before);
                // (When it was to be paid: not the hour after borrowing it.)
                if (owed != null && owed.Amount >= 1 && x.State.Money >= Math.Min(owed.Amount, 3) + 2 && t >= owed.Promised - 12 * Hour)
                {
                    // Paying back what they owe (as they would anyone).
                    double pay = Math.Min(owed.Amount, Math.Floor(x.State.Money - 2));
                    talk = new LifeTalk { Kind = "repay", A = id, B = PlayerId, Place = place.Id, Time = t, Seconds = 1.5 * Minute, Amount = pay, Notable = true };
                    Pay(x, _player, owed, pay);
                    talk.Outcome = owed.Amount <= 1e-9 ? "paid" : "part";
                    PlayerDayOf(t).Earned += pay;
                }
                else if (word != null)
                {
                    _words.Remove(word);
                    talk = new LifeTalk { Kind = "message", A = id, B = PlayerId, Place = place.Id, Time = t, Seconds = Minute, Outcome = "told", Detail = word.From, About = word.About, Notable = true };
                }
                else if (plan != null)
                {
                    // Come up to them with it: waiting a while for an answer.
                    x.State.Plans.Remove(plan);
                    talk = new LifeTalk { Kind = "approach", A = id, B = PlayerId, Place = place.Id, Time = t, Seconds = 1.5 * Minute, Outcome = "waiting", About = plan.Why, Detail = plan.Kind, Notable = true };
                    _calls.Add(new LifeCall { Who = id, About = plan.Kind == "apologise" ? Tongue.F($"给你赔个不是{(plan.Why.Length > 0 ? Tongue.F($"（{plan.Why}）") : "")}") : plan.Why, Since = t, Until = t + CallWait, Talk = talk });
                    // They stand there that long (and no longer: what they were doing waits, or is taken up again after).
                    Queue(x, t + CallWait);
                }
                if (talk == null)
                    continue;
                talk.Saw.AddRange(awake.Where(y => y != x && y != _player).Select(y => y.State.Person.Id));
                busy.Add(x);
                busy.Add(_player);
                Record(talk, x, _player, t);
                return true;
            }
            return false;
        }

        /// <summary>Whether someone is standing by the player waiting for an answer (not to be drawn into other talk meanwhile).</summary>
        bool WaitsOnPlayer(Resident x, double t) => _calls.Count > 0 && _calls.Any(c => c.Who == x.State.Person.Id && !c.Answered && t < c.Until);

        /// <summary>The player dealt with someone: if they had come up to them, this is the answer.</summary>
        void PlayerAnswers(string id, double t)
        {
            foreach (var c in _calls.Where(c => c.Who == id && !c.Answered && t < c.Until))
            {
                c.Answered = true;
                c.Until = t;
                if (c.Talk != null && c.Kind.Length == 0)
                    c.Talk.Outcome = "answered";
            }
        }

        /// <summary>
        /// Someone who came up to the player was not answered (the wait ran out), or the player walked off: they mind it and remember it;
        /// what they meant is left (they may come again another day, as their mind has it).
        /// </summary>
        void PlayerCallsEnd(double t, bool walkedOff)
        {
            // (One at a door they knocked at waits there whatever the player does meanwhile.)
            foreach (var c in _calls.Where(c => !c.Answered && (walkedOff && c.Kind.Length == 0 || t >= c.Until)).ToList())
            {
                c.Answered = true;
                if (!_byId.TryGetValue(c.Who, out var r) || r.Gone)
                    continue;
                if (c.Kind == "door")
                {
                    DoorNotAnswered(c, r, t);
                    continue;
                }
                Nudge(r, PlayerId, -.08, walkedOff ? Tongue.S("找他说话他走开了") : Tongue.S("找他说话他不理"));
                r.State.Mood = Math.Max(-1, r.State.Mood - .1);
                Remember(r, walkedOff ? "walked.off" : "ignored", PlayerId, c.Talk?.Place ?? "", -.4, t);
                // A talk of its own (into their mind, and the player's day).
                var end = new LifeTalk { Kind = "approach", Outcome = walkedOff ? "left" : "ignored", A = c.Who, B = PlayerId, Place = c.Talk?.Place ?? r.State.Place, Time = t, Seconds = .5 * Minute, About = c.About, Notable = true };
                Record(end, r, _player, t);
            }
            _calls.RemoveAll(c => c.Answered && t > c.Until + Hour);
        }

        // Someone's call ran out at their next fork (Fork).
        void PlayerCallsAt(Resident r, double t)
        {
            if (_calls.Count > 0 && _calls.Any(c => c.Who == r.State.Person.Id && !c.Answered && t >= c.Until))
                PlayerCallsEnd(t, false);
        }

        /// <summary>
        /// At night (Reflect): what someone meant to talk to the player about, its days run out without their finding them, is left as
        /// word with the tavern's keeper (or, keeping it themselves, whoever they are closest to), to tell the player when they meet.
        /// </summary>
        void LeaveWord(Resident r, double t)
        {
            if (!_playerLives)
                return;
            foreach (var plan in r.State.Plans.Where(p => (p.Kind == "talk" || p.Kind == "apologise") && p.Who == PlayerId && t > p.Before).ToList())
            {
                string id = r.State.Person.Id;
                string via = _town.Places.FirstOrDefault(p => p.Kind == "tavern" && !p.Gone && p.Keeper.Length > 0 && p.Keeper != id && _byId.ContainsKey(p.Keeper))?.Keeper
                             ?? r.State.Bonds.Where(b => b.Key != PlayerId && _byId.TryGetValue(b.Key, out var y) && !y.Gone).OrderByDescending(b => b.Value.Close).Select(b => b.Key).FirstOrDefault();
                if (via == null || _words.Any(w => w.From == id))
                    continue;
                _words.Add(new LifeWord { From = id, Via = via, About = plan.Kind == "apologise" ? Tongue.S("想给你赔个不是") : plan.Why, Since = t });
                Remember(r, "left.word", PlayerId, "", .1, t);
            }
        }
    }
}
