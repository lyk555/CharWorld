using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GenerationGame.Text;
using GenerationGame.WorldLife;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldMind
{
    public sealed class MindOptions
    {
        /// <summary>How many are asked at once.</summary>
        public int Parallel = 4;
        /// <summary>The hour of the night they think (look back on the day before, plan the coming one).</summary>
        public double NightHour = 3;
        /// <summary>Quiet nights are not asked (3.2): nothing happened to them that mattered and nothing is on their mind.</summary>
        public bool SkipQuiet = true;
        /// <summary>How much a thing must matter (0 to 1) to make a night not quiet.</summary>
        public double Matters = .5;
        /// <summary>Older memories shown with the night's question (the weightiest).</summary>
        public int Older = 6;
        /// <summary>The talks of 5 (collect, confront, apologise, makeup, a talk someone meant to have) are said by the two minds.</summary>
        public bool Talks = true;
        /// <summary>Puts the other talks into words, ahead of the world that is shown (MindAhead's lead); null: nobody does here.</summary>
        public MindWords Words;
    }

    /// <summary>
    /// The town's minds over its world (Docs/SocialSim_Architecture_20261204.md, M1): every resident with a day of their own has a mind;
    /// what happens in the world goes into the minds of those it happened to or who saw it; each night, in the small hours, those with
    /// something to think about are asked (3.2) what they make of the day and how they mean to spend the next, and the world takes the
    /// answers: the plan of the day in place of the habit, a leaning toward or away from someone (how far it moves them is the world's).
    /// Nobody asked, or no answer the world can take, and the day goes by the habit, as without minds. Everything asked is kept (MindLog):
    /// a question asked again word for word is answered from the record, so the same seed and the same records live the same days.
    /// </summary>
    public sealed partial class MindTown
    {
        // The world they live in, the record of their thoughts, how they are asked and by whom: given, not their state.
        [LifeNotSaved] public readonly LifeWorld World;
        [LifeNotSaved] public readonly MindLog Log;
        [LifeNotSaved] public readonly MindOptions Options;
        [LifeNotSaved] readonly IMindModel _model;
        public readonly SortedDictionary<string, Mind> Minds = new SortedDictionary<string, Mind>(StringComparer.Ordinal);
        double _collected;
        // Counted for the cost (since CountFrom), not their state: a town read back counts afresh.
        [LifeNotSaved] int _asked, _reused;
        // The last night they thought over (its day): a town read back at the night hour, before they had, thinks it then.
        int _lastNight;

        /// <summary>Questions put to the model and taken from the record, from CountFrom on (world time): what a lead begun again re-asked.</summary>
        public int Asked => Volatile.Read(ref _asked);
        public int Reused => Volatile.Read(ref _reused);
        public double CountFrom = double.NegativeInfinity;

        public MindTown(LifeWorld world, IMindModel model, MindLog log = null, MindOptions options = null)
        {
            World = world;
            _model = model;
            Log = log ?? new MindLog();
            Options = options ?? new MindOptions();
            foreach (var p in world.Town.People.Where(p => p.Habit.Count > 0 && world.Thinks(p.Id)))
                Minds[p.Id] = new Mind { Id = p.Id };
            _collected = world.Now;
            _lastNight = LifeWorld.DayOf(world.Now - Options.NightHour * LifeWorld.Hour);
            world.Happened += Took;
            // Someone came to live here (M6): a mind of their own from now on.
            world.Joined += id =>
            {
                var p = world.Town.Person(id);
                if (p != null && p.Habit.Count > 0 && world.Thinks(id) && !Minds.ContainsKey(id))
                    Minds[id] = new Mind { Id = id };
            };
            // A child half grown thinks for itself from then on.
            world.GrewUp += id =>
            {
                if (world.Thinks(id) && !Minds.ContainsKey(id))
                    Minds[id] = new Mind { Id = id };
            };
        }

        /// <summary>Whether the minds have taken over (LiveAsync wakes them): before, they only take in what happens.</summary>
        public bool Awake { get; private set; }

        /// <summary>
        /// The minds take over from the rules (the first LiveAsync does it): talks are theirs to say, the world keeps grudges. Until then
        /// the world lives by its rules alone (a warm-up: Advance the world by itself) and the minds only remember what they see and hear,
        /// so they wake knowing the weeks before.
        /// </summary>
        public void Wake()
        {
            if (Awake)
                return;
            Awake = true;
            if (Options.Words != null)
                World.Worded = true;
            if (Options.Talks)
                World.Minded = (kind, a, b) => Minds.ContainsKey(a) && Minds.ContainsKey(b);
            // With minds, the world keeps grudges and the pace of making up (LifeFeelings), and the deeds they plan go to the referee.
            World.Feelings = true;
            World.MindDeeds = true;
            World.TheirsToSettle();
        }

        // ── what happens, taken in ──

        /// <summary>A talk, into the minds of the two in it (all but greetings) and of those who saw it (the ones worth a line).</summary>
        void Took(LifeEvent e)
        {
            if (e.Kind != LifeEvent.Kinds.Talk || e.Talk == null)
                return;
            var talk = e.Talk;
            if (Awake && LifeWorld.Wordless(talk))
                Options.Words?.Prepare(World, talk, Minds);
            // Said by the minds: taken in with its words when the world has finished it (Spoken).
            // (A bunk for the night is the player buying something, as a meal is.)
            if (talk.Spoken || talk.Kind == "greet" || (talk.Kind == "buy" || talk.Kind == "lodge" || talk.Kind == "door" || talk.Kind == "knock") && !talk.Notable)
                return;
            // A chat is a line of its own (the log has none for it): who talked, and what was passed on, if anything.
            string text = talk.Kind == "chat" ? Tongue.F($"{World.Name(talk.A)}和{World.Name(talk.B)}聊了一阵{(talk.News != null ? Tongue.F($"，说起：{LifeLines.Tell(talk.News, World, talk.A, talk.B)}") : "")}")
                : LifeLog.Describe(talk, World);
            // The player's words, and what they answered (P3, P4).
            if (talk.Kind == "say" && talk.Lines.Count > 0)
                text += Tongue.F($"，{World.Name(talk.B)}回：“{talk.Lines[0].Text}”");
            if (talk.Agreements.Count > 0)
                text += Tongue.F($"；{string.Join(Tongue.S("，"), talk.Agreements)}");
            var with = new List<string> { talk.A };
            if (talk.B.Length > 0)
                with.Add(talk.B);
            foreach (var id in with)
                if (Minds.TryGetValue(id, out var mind))
                    mind.Remember(new MindMemory { Time = talk.Time, Kind = "talk", Text = text, Place = World.PlaceName(talk.Place), With = with, Weight = talk.Notable ? .8 : .3 });
            if (talk.Notable)
                foreach (var id in talk.Saw)
                    if (Minds.TryGetValue(id, out var mind))
                        mind.Remember(new MindMemory { Time = talk.Time, Kind = "saw", Text = Tongue.F($"看见{text}"), Place = World.PlaceName(talk.Place), With = with, Weight = .35 + .4 * Cares(id, with) });
        }

        /// <summary>How much someone cares about what happens to these people (0 to 1): how close, or how set against, they are to the
        /// nearest of them. A quarrel between strangers seen across the tavern matters less than one involving a friend or an enemy.</summary>
        double Cares(string id, List<string> people)
        {
            var state = World.StateOf(id);
            return state == null ? 0 : people.Where(p => p != id).Select(p => Math.Min(1, Math.Abs(state.Close(p)) / .6)).DefaultIfEmpty(0).Max();
        }

        /// <summary>What each heard (not saw) since the last time, into their minds.</summary>
        void Heard(double to)
        {
            foreach (var mind in Minds.Values)
            {
                var state = World.StateOf(mind.Id);
                if (state == null)
                    continue;
                foreach (var h in state.Heard.Where(h => !h.Saw && h.Time > _collected && h.Time <= to))
                {
                    var with = new[] { h.News.A, h.News.B }.Where(x => x.Length > 0).ToList();
                    bool mine = with.Contains(mind.Id);
                    mind.Remember(new MindMemory
                    {
                        Time = h.Time, Kind = "heard", From = h.From, With = with,
                        Text = (h.From.Length > 0 ? Tongue.F($"听{World.Name(h.From)}说：") : "") + LifeLines.Tell(h.News, World, h.From, mind.Id),
                        Weight = mine ? .8 : .2 + .2 * h.News.Weight + .4 * Cares(mind.Id, with),
                    });
                }
            }
            _collected = to;
        }

        // ── living ──

        /// <summary>The making interview (3.1): everyone not yet asked is asked a few questions once; their answers are how they talk.</summary>
        public async Task VoicesAsync(CancellationToken cancel = default)
        {
            var asks = Minds.Values.Where(m => m.Voice.Length == 0 && World.StateOf(m.Id) != null).Select(m => MindAsks.Voice(World, m, Facts(m, 0))).ToList();
            foreach (var (ask, thought) in await AskAllAsync(asks, cancel).ConfigureAwait(false))
            {
                var answers = MindAnswers.Voice(thought.Answer);
                if (answers.Count > 0)
                    Minds[ask.Who].Voice = string.Join("\n", MindAsks.VoiceQuestions.Zip(answers, (q, a) => Tongue.F($"问：{q} 答：{a}")));
            }
        }

        /// <summary>Lives the town up to `until`, stopping each night for the minds to think.</summary>
        public async Task LiveAsync(double until, CancellationToken cancel = default)
        {
            Wake();
            // Read back at the night hour, before they thought it over: they do now.
            int due = LifeWorld.DayOf(World.Now - Options.NightHour * LifeWorld.Hour);
            if (due > _lastNight)
                await NightAsync(due, cancel).ConfigureAwait(false);
            while (true)
            {
                int day = LifeWorld.DayOf(World.Now - Options.NightHour * LifeWorld.Hour) + 1;
                double night = day * LifeWorld.Day + Options.NightHour * LifeWorld.Hour;
                if (night > until)
                {
                    await AdvanceAsync(until, cancel).ConfigureAwait(false);
                    return;
                }
                await AdvanceAsync(night, cancel).ConfigureAwait(false);
                await NightAsync(day, cancel).ConfigureAwait(false);
            }
        }

        /// <summary>The night of `day` (its small hours): each looks back on the day before and plans this one.</summary>
        public async Task NightAsync(int day, CancellationToken cancel = default)
        {
            Heard(World.Now);
            Tried();
            var asks = new List<MindAsk>();
            foreach (var mind in Minds.Values)
            {
                if (World.StateOf(mind.Id) == null)
                    continue;
                var f = Facts(mind, day);
                bool first = mind.Thought == 0 && !mind.Days.Any(d => !d.Quiet);
                // (Something wanting in what they live by is thought over too, though not every night.)
                bool wants = (day + mind.Id.Length) % 4 == 0 && World.Trading && World.Town.Makes.Count > 0 && World.TroublesOf(mind.Id).Count > 0;
                if (Options.SkipQuiet && !first && !wants && mind.Concerns.Count == 0 && World.StateOf(mind.Id).Aim == null && !f.Today.Any(m => m.Weight >= Options.Matters))
                {
                    mind.Days.Add(new MindDay { Day = day, Quiet = true });
                    Log.Skip("night, quiet");
                    continue;
                }
                asks.Add(MindAsks.Night(World, mind, f, day));
            }
            // Asked together, taken in the order of the people, so the world is the same whichever answer came first.
            foreach (var (ask, thought) in await AskAllAsync(asks, cancel).ConfigureAwait(false))
                Take(Minds[ask.Who], day, thought);
            _lastNight = Math.Max(_lastNight, day);
        }

        // ── years at once ──

        /// <summary>
        /// The years gone through (LifeWorld.LiveYears) with their minds: the days go by the rules, and at the start of each year every
        /// grown one is asked once what they make of the year and how they mean to settle the great things of their life (whether they want
        /// a child, whom to marry, whom to leave their work to), which goes before the rules' own guess. For a world and minds of their own.
        /// </summary>
        public Task LiveYearsAsync(double until, Action<double> day = null, CancellationToken cancel = default) => Task.Run(() =>
        {
            bool awake = Awake;
            if (awake)
                Sleep();
            World.LiveYears(until, day, year => YearAsync(year, cancel).GetAwaiter().GetResult(), cancel);
            _collected = World.Now;
            _lastNight = LifeWorld.DayOf(World.Now - Options.NightHour * LifeWorld.Hour);
            if (awake)
                Wake();
        }, cancel);

        public async Task YearAsync(int year, CancellationToken cancel = default)
        {
            Heard(World.Now);
            int day = LifeWorld.DayOf(World.Now);
            var asks = Minds.Values.Where(m => World.StateOf(m.Id) != null && World.StageOf(m.Id) >= LifeAges.Grown).Select(m => MindAsks.Year(World, m, Facts(m, day), year)).ToList();
            foreach (var (ask, thought) in await AskAllAsync(asks, cancel).ConfigureAwait(false))
            {
                var mind = Minds[ask.Who];
                var o = thought.Error.Length > 0 ? null : MindAnswers.Object(thought.Answer);
                if (o == null)
                    continue;
                ++mind.Thought;
                var a = MindAnswers.Night(thought.Answer);
                foreach (var (text, weight) in a.Remember.Take(2))
                    mind.Remember(new MindMemory { Time = World.Now, Kind = "thought", Text = text, Weight = weight });
                if (a.Self.Length > 0)
                    mind.Self = a.Self;
                mind.Concerns = a.Concerns;
                foreach (var (who, toward, words) in a.Views.Take(3))
                    if (who != mind.Id && World.Knows(who))
                    {
                        World.Regard(mind.Id, who, toward, words);
                        if (words.Length > 0)
                            mind.Views[who] = words;
                    }
                World.TakeWish(mind.Id, MindAnswers.Number(o["child"], double.NaN), MindAnswers.Words(o["marry"]), MindAnswers.Words(o["heir"]));
            }
        }

        /// <summary>
        /// The minds give the town back to the rules, from now (Docs/WorldSave_Plan_20261211.md 9): what waits for them is finished with
        /// nothing said or done (a talk ends without words, a deed is not ruled on, a reaction is to go on as before), and the world is
        /// no longer told to wait for them.
        /// </summary>
        public void Sleep()
        {
            World.WithoutMinds();
            Awake = false;
        }

        /// <summary>The minds as they are now, for minds of a copy of the world (LifeWorld.Copy) to go on from.</summary>
        public string State()
        {
            var text = new StringWriter();
            SaveState(text, false);
            return text.ToString();
        }

        /// <summary>
        /// Writes the minds' state (Docs/WorldSave_Plan_20261211.md 4): each mind (who they are to themselves, what weighs on them, how
        /// they see the others, what they remember, how they talk, the days they planned), what they have taken in, whether they have
        /// taken over and the last night they thought over. Their world is written by itself (LifeWorld.SaveState).
        /// </summary>
        public void SaveState(TextWriter writer, bool indented = true) => LifeStateJson.Serializer(indented).Serialize(writer, this);

        /// <summary>The minds of a world read back (LifeWorld.LoadState), as SaveState wrote them, asked by this model from now on.</summary>
        public static MindTown LoadState(LifeWorld world, TextReader reader, IMindModel model, MindLog log = null, MindOptions options = null)
        {
            var town = new MindTown(world, model, log, options);
            town.Minds.Clear();
            using (var json = new JsonTextReader(reader) { FloatParseHandling = FloatParseHandling.Double, CloseInput = false })
                LifeStateJson.Serializer().Populate(json, town);
            // Taken over: the world is told again (what it is told is not its state).
            if (town.Awake)
            {
                town.Awake = false;
                town.Wake();
            }
            return town;
        }

        async Task<List<(MindAsk Ask, MindThought Thought)>> AskAllAsync(List<MindAsk> asks, CancellationToken cancel)
        {
            var results = new MindThought[asks.Count];
            using (var gate = new SemaphoreSlim(Math.Max(1, Options.Parallel)))
            {
                var tasks = asks.Select(async (ask, i) =>
                {
                    bool counted = World.Now >= CountFrom;
                    if (Log.TryReuse(ask, out var old))
                    {
                        results[i] = old;
                        if (counted)
                            Interlocked.Increment(ref _reused);
                        return;
                    }
                    if (counted)
                        Interlocked.Increment(ref _asked);
                    await gate.WaitAsync(cancel).ConfigureAwait(false);
                    try
                    {
                        results[i] = Log.Add(ask, await _model.AskAsync(ask, cancel).ConfigureAwait(false));
                    }
                    finally
                    {
                        gate.Release();
                    }
                }).ToList();
                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            return asks.Select((a, i) => (a, results[i])).ToList();
        }

        /// <summary>A night's answer into the mind and the world; whatever the world cannot take is left out and said.</summary>
        void Take(Mind mind, int day, MindThought thought)
        {
            var d = new MindDay { Day = day };
            mind.Days.Add(d);
            if (thought.Error.Length > 0)
            {
                d.Failed = thought.Error;
                return;
            }
            var a = MindAnswers.Night(thought.Answer);
            if (a == null)
            {
                d.Failed = Tongue.S("读不出回答");
                return;
            }
            ++mind.Thought;
            foreach (var (text, weight) in a.Remember)
                mind.Remember(new MindMemory { Time = World.Now, Kind = "thought", Text = text, Weight = weight });
            if (a.Self.Length > 0)
                mind.Self = d.Self = a.Self;
            mind.Concerns = a.Concerns;
            d.Plan = a.Plan;
            foreach (var (who, toward, words) in a.Views)
            {
                // (The player too, once they live here: P4.)
                if (who == mind.Id || !World.Knows(who))
                {
                    d.Left.Add("no one \"" + who + "\"");
                    continue;
                }
                World.Regard(mind.Id, who, toward, words);
                if (words.Length > 0)
                    mind.Views[who] = words;
                d.Views.Add((who, toward, words));
            }
            // What they have a mind to for longer than a day: thought over again every night (nothing said of it: it stays as it is).
            if ((a.Aim != null || World.StateOf(mind.Id).Aim != null) && (!World.TakeAim(mind.Id, a.Aim ?? new LifeAimSaid { Do = "keep" }, out string amiss) || amiss.Length > 0))
                d.Left.Add("aim: " + amiss);
            // Someone they mean to go and talk to about something (one a night): the world has them look for that one.
            foreach (var (who, about, alone) in a.Talks.Take(1))
            {
                if (World.Intend(mind.Id, who, about, alone))
                {
                    d.Talks.Add((who, about));
                    if (a.AimTalk)
                        World.ForTheAim(mind.Id);
                }
                else
                    d.Left.Add("no talk with \"" + who + "\"");
            }
            // What they mean to do with their own hands (one a night at most): the world has them go and do it, the referee rules (M3).
            foreach (var (what, who, at, from, said, steps, cover) in a.Deeds.Take(1))
            {
                // In the night, at a certain place of somebody's: not to go and find them there, but to be there while they sleep.
                bool alone = said || !double.IsNaN(from) && LifeWorld.Night(from * LifeWorld.Hour) && who.Length > 0 && at.Length > 0;
                double hour = double.IsNaN(from) ? 8 : Math.Max(0, Math.Min(alone ? 23.9 : 21, from));
                // (An hour of the small hours that is past tonight: the night to come.)
                double after = day * LifeWorld.Day + hour * LifeWorld.Hour;
                if ((alone || steps != null) && LifeWorld.Night(after) && after <= World.Now)
                    after += LifeWorld.Day;
                if (World.PlanDeed(mind.Id, who, at, after, what, out string problem, "night", alone, steps, cover))
                {
                    d.Deeds.Add((what, who, at, hour));
                    if (a.AimDeed)
                        World.ForTheAim(mind.Id);
                }
                else
                    d.Left.Add("deed \"" + what + "\": " + problem);
            }
            // What they mean to do about a craft: fit for it or not is the world's to say; something new goes on to the referee.
            if (a.Craft != null)
            {
                string what = a.Craft.Do + " " + (a.Craft.What.Length > 0 ? a.Craft.What : World.UseName(a.Craft.Of)) + (a.Craft.Who.Length > 0 ? " " + World.Name(a.Craft.Who) : "");
                if (World.TakeIdea(mind.Id, a.Craft, out string problem))
                    d.Crafts.Add(what + (a.Craft.Why.Length > 0 ? Tongue.F($"（{a.Craft.Why}）") : ""));
                else
                {
                    d.Left.Add("craft \"" + what + "\": " + problem);
                    if (problem.Length > 0 && (a.Craft.Do == "try" || a.Craft.Do == "join" || a.Craft.Do == "look"))
                        mind.Remember(new MindMemory { Time = World.Now, Kind = "thought", Text = (a.Craft.Do == "join" ? Tongue.F($"想把几样接成{(a.Craft.What.Length > 0 ? a.Craft.What : Tongue.S("一台机器"))}，没成：") : a.Craft.Do == "look" ? Tongue.S("想拿料试试，没试成：") : Tongue.F($"想{a.Craft.What}，眼下试不了：")) + problem, Weight = .55 });
                }
            }
            if (a.Day.Count > 0)
            {
                var steps = a.Day.Select(s => new LifeHabitStep { From = s.From, At = s.At, Doing = s.Doing }).ToList();
                // Only what is not as usual, each from one hour to another (the night asks for that): laid over the day's habit.
                // A whole day without "to" (as a mind may still write it) is taken as it is.
                if (a.Until.Any(u => !double.IsNaN(u)))
                    steps = LifeWorld.Overlay(World.HabitOn(World.StateOf(mind.Id).Person, day), steps.Select((s, i) => (s, i < a.Until.Count ? a.Until[i] : double.NaN)));
                bool set = World.SetDay(mind.Id, day, steps, out var left);
                d.Left.AddRange(left);
                if (set)
                    d.Steps.AddRange(a.Day.Where(s => World.StepProblem(mind.Id, new LifeHabitStep { From = s.From, At = s.At, Doing = s.Doing }).Length == 0).OrderBy(s => s.From));
            }
        }

        // ── what a question is made of ──

        /// <summary>The facts for a question about this mind's person now (`day`: the night of that day, looking back on the one before).</summary>
        public MindFacts Facts(Mind mind, int day)
        {
            var state = World.StateOf(mind.Id);
            var p = state.Person;
            // The usual day is the day they plan's (a day of rest's own): what the world does at the hours they leave out.
            var f = new MindFacts { Id = p.Id, Name = p.Name.Length > 0 ? p.Name : p.Id, Money = state.Money, Habit = World.HabitOn(p, day).ToList() };
            foreach (var debt in World.Debts.Where(x => x.Amount > 0))
            {
                if (debt.Debtor == p.Id)
                    f.Owes.Add((debt.Creditor, World.Name(debt.Creditor), debt.Amount, debt.Why));
                else if (debt.Creditor == p.Id)
                    f.Owed.Add((debt.Debtor, World.Name(debt.Debtor), debt.Amount, debt.Why));
            }
            if (day > 0)
            {
                double from = (day - 1) * LifeWorld.Day + Options.NightHour * LifeWorld.Hour;
                f.Lived = LifeLog.DayOf(World, p.Id, day - 1).Select(s => LifeLog.Clock(s.Time) + " " + (s.Place == p.Home ? Tongue.S("家") : World.PlaceName(s.Place)) + (s.Doing.Length > 0 ? " " + LifeLog.Doing(s.Doing) : "")).ToList();
                f.Today = mind.Memories.Where(m => m.Time >= from && m.Time <= World.Now).OrderBy(m => m.Time).ToList();
                f.Older = mind.Memories.Where(m => m.Time < from && m.Weight >= .5).OrderByDescending(m => m.Weight - (World.Now - m.Time) / (30 * LifeWorld.Day))
                    .Take(Options.Older).OrderBy(m => m.Time).ToList();
            }
            else
                f.Older = mind.Memories.Where(m => m.Weight >= .5).OrderByDescending(m => m.Weight).Take(Options.Older).OrderBy(m => m.Time).ToList();
            return f;
        }

        // ── asking someone aside ──

        /// <summary>Someone pulled aside and asked (10.1): their answer; it goes into no mind and changes nothing in the world.</summary>
        public async Task<string> InterviewAsync(string id, string question, CancellationToken cancel = default)
        {
            if (!Minds.TryGetValue(id, out var mind) || World.StateOf(id) == null)
                return "";
            var ask = MindAsks.Interview(World, mind, Facts(mind, LifeWorld.DayOf(World.Now) + 1), question);
            var (_, thought) = (await AskAllAsync(new List<MindAsk> { ask }, cancel).ConfigureAwait(false))[0];
            return thought.Error.Length > 0 ? "" : thought.Answer.Trim();
        }

        // ── the diary of the minds, for the town log ──

        /// <summary>What the minds made of the night of `day`: each one asked, a few lines; those not asked, by name.</summary>
        public string Diary(int day)
        {
            var text = new StringBuilder();
            text.Append(Tongue.F($"第 {day + 1} 天前夜，各人想的：\n"));
            var quiet = new List<string>();
            foreach (var mind in Minds.Values)
            {
                var d = mind.DayOf(day);
                if (d == null)
                    continue;
                string name = World.Name(mind.Id);
                if (d.Quiet)
                {
                    quiet.Add(name);
                    continue;
                }
                text.Append(Tongue.F($"  {name}："));
                if (d.Failed.Length > 0)
                {
                    text.Append(Tongue.F($"（没想成：{d.Failed}，照习惯）\n"));
                    continue;
                }
                text.Append(d.Self).Append('\n');
                if (d.Plan.Length > 0)
                    text.Append(Tongue.F($"    明天：{d.Plan}\n"));
                if (d.Steps.Count > 0)
                    text.Append(Tongue.F($"    安排：{string.Join(" · ", d.Steps.Select(s => MindAsks.Clock(s.From) + " " + Where(s.At, mind.Id) + " " + LifeLog.Doing(s.Doing) + (s.Why.Length > 0 ? Tongue.F($"（{s.Why}）") : "")))}\n"));
                foreach (var (who, about) in d.Talks)
                    text.Append(Tongue.F($"    想找{World.Name(who)}谈：{about}\n"));
                foreach (var (what, who, at, from) in d.Deeds)
                    text.Append(Tongue.F($"    要做：{what}{(who.Length > 0 ? Tongue.F($"（对{World.Name(who)}）") : "")}{(at.Length > 0 ? Tongue.F($"，在{Where(at, mind.Id)}") : "")}，{MindAsks.Clock(from)} 以后\n"));
                foreach (string craft in d.Crafts)
                    text.Append(Tongue.F($"    手艺：{craft}\n"));
                foreach (var (who, toward, words) in d.Views)
                    text.Append(Tongue.F($"    对{World.Name(who)}：{(toward > 0 ? Tongue.S("近了") : toward < 0 ? Tongue.S("远了") : "")}{(toward != 0 && words.Length > 0 ? Tongue.S("，") : "")}{words}\n"));
                if (d.Left.Count > 0)
                    text.Append(Tongue.F($"    世界没接的：{string.Join(Tongue.S("；"), d.Left)}\n"));
            }
            if (quiet.Count > 0)
                text.Append(Tongue.F($"  没出事、心里也没搁着事，没想（照习惯）：{string.Join(Tongue.S("、"), quiet)}\n"));
            // The day's reactions (3.2): what happened, what they thought, what they did about it.
            foreach (var (time, who, what, think, act) in Reacted.Where(x => LifeWorld.DayOf(x.Time) == day))
                text.Append(Tongue.F($"  当场 {LifeLog.Clock(time)} {World.Name(who)}：{what} → {think}{(act.Act == "talk" ? Tongue.F($"；去找{World.Name(act.Who)}谈：{act.About}") : act.Act == "deed" ? Tongue.F($"；去做：{act.What}") : "")}\n"));
            foreach (var (time, who, what, making, why) in Ideas.Where(x => LifeWorld.DayOf(x.Time) == day))
                text.Append(Tongue.F($"  念头 {LifeLog.Clock(time)} {World.Name(who)}：{what}{(making.Length > 0 ? Tongue.F($" → 开始琢磨{making}") : Tongue.F($" → 做不成：{why}"))}\n"));
            return text.ToString();
        }

        string Where(string at, string id)
        {
            var p = World.Town.Person(id);
            string place = at == "home" ? p.Home : at == "work" ? p.Work : at;
            return World.Town.Spot(place) is LifeSpot s ? World.PlaceName(s.Place) : World.PlaceName(place);
        }

        /// <summary>Each mind as it is now, as JSON (for reading after a run).</summary>
        public JObject ToJson() => new JObject
        {
            ["minds"] = new JArray(Minds.Values.Select(m => new JObject
            {
                ["id"] = m.Id, ["name"] = World.Name(m.Id), ["self"] = m.Self, ["concerns"] = new JArray(m.Concerns), ["voice"] = m.Voice,
                ["views"] = new JObject(m.Views.Select(kv => new JProperty(kv.Key, kv.Value))), ["thought"] = m.Thought,
                ["memories"] = new JArray(m.Memories.Select(x => new JObject
                {
                    ["day"] = LifeWorld.DayOf(x.Time) + 1, ["at"] = LifeLog.Clock(x.Time), ["kind"] = x.Kind, ["text"] = x.Text,
                    ["weight"] = Math.Round(x.Weight, 2),
                })),
            })),
        };
    }
}
