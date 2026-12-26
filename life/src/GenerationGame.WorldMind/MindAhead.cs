using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GenerationGame.WorldLife;

namespace GenerationGame.WorldMind
{
    public sealed class MindAheadOptions
    {
        /// <summary>How far (game seconds) the lead world keeps ahead of the shown one.</summary>
        public double Ahead = 1.5 * LifeWorld.Hour;
        /// <summary>With less of a lead than this (game seconds) the shown clock slows; with none it stops.</summary>
        public double Slow = 20 * LifeWorld.Minute;
        /// <summary>How far (game seconds) the lead goes before it says again how far it is.</summary>
        public double Step = 10 * LifeWorld.Minute;
        /// <summary>
        /// How long (real seconds) the lead may go without an answer coming back before the shown world asks what it waits for itself
        /// (the lead is stuck). A lead that is getting answers is waited for however long it takes (52 people asked at once take minutes).
        /// </summary>
        public double Wait = 90;
        /// <summary>How many the lead asks at once.</summary>
        public int Parallel = 4;
        /// <summary>The talks are said by the minds (MindOptions.Talks).</summary>
        public bool Talks = true;
        /// <summary>The talks that are not the minds' are put into words by this: the lead asks for them ahead, the caller takes them for the shown world (MindWords.Take).</summary>
        public MindWords Words;
    }

    /// <summary>What watching cost in waiting (Docs/SocialSim_Architecture_20261204.md 27): counted while the clock runs.</summary>
    public sealed class MindAheadStats
    {
        /// <summary>Times the clock went slower than its pace (the lead running short), and times it stopped (no lead, or an answer awaited).</summary>
        public int Slowed, Stopped;
        /// <summary>Real seconds the clock stood while it should have run.</summary>
        public double StoppedSeconds;
        /// <summary>Questions the lead never asked (the two worlds went apart), asked by the shown world itself; all it asked itself (interviews too).</summary>
        public int Diverged, AskedHere;
        /// <summary>Times the lead began again (the player did something).</summary>
        public int Replans;
    }

    /// <summary>
    /// Watching a town whose minds are a model (Docs/SocialSim_Architecture_20261204.md 8, 27): two worlds, the lead a copy of the shown
    /// one (Docs/WorldSave_Plan_20261211.md 8). The shown one goes with the clock, on the caller's (main) thread, and is what the game
    /// shows; the lead goes ahead on a thread of its own, asking the model. They share one record of thoughts (MindLog): when the shown world comes to a question, the
    /// lead has asked it word for word already and the answer is taken from the record. What it has not (the lead is not there yet, or
    /// the two went apart) the shown world waits for: the lead's answer, or after a while its own. Answers are handed to the shown world
    /// in Step, on the caller's thread, so the shown world only ever moves there. The clock slows as the lead runs short and stops at
    /// none. When the player does something the lead is begun again, from a copy of the shown world as it is then.
    /// </summary>
    public sealed class MindAhead : IDisposable
    {
        readonly IMindModel _model;
        readonly double _wakeAt;
        readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        public readonly MindLog Log;
        public readonly MindAheadOptions Options;
        public readonly MindAheadStats Stats = new MindAheadStats();

        /// <summary>The world shown (the clock's), and its minds.</summary>
        public LifeWorld Shown { get; }
        public MindTown ShownMinds { get; }

        /// <summary>What went wrong on the lead's thread or in an answer (said in Step, on the caller's thread).</summary>
        public event Action<string> Problem;

        /// <param name="shown">The world shown, as it is (read back from where it was left, or new): it goes on with the clock here.</param>
        /// <param name="mindsState">Its minds as they were (MindTown.SaveState), or null for new minds.</param>
        /// <param name="model">Asked by the lead (and by the shown world when it must).</param>
        /// <param name="log">The thoughts kept so far (the scene's), added to by both worlds.</param>
        /// <param name="wakeAt">Until this moment the town lives by the rules alone, the minds only listening (a warm-up); then they wake.</param>
        /// <param name="goal">Where the shown world is to be now (where the clock is): beyond where it is, it catches up.</param>
        public MindAhead(LifeWorld shown, string mindsState, IMindModel model, MindLog log, double wakeAt, double goal, MindAheadOptions options = null)
        {
            _model = model;
            _wakeAt = wakeAt;
            Log = log ?? new MindLog();
            Options = options ?? new MindAheadOptions();
            Shown = shown;
            // Never held at the gate: every answer the shown world waits for comes back in Step, on the caller's thread.
            var shownOptions = new MindOptions { Parallel = int.MaxValue, Talks = Options.Talks };
            ShownMinds = mindsState == null ? new MindTown(Shown, new Behind(this), Log, shownOptions)
                : MindTown.LoadState(Shown, new StringReader(mindsState), new Behind(this), Log, shownOptions);
            _goal = goal;
            _want = goal + Options.Ahead;
            _lead = double.NegativeInfinity;
            // The shown world first, as far as it goes on the record at once (its answers kept: at once); then the lead, from a copy
            // of it as it stands.
            Drive(goal);
            StartLead(Shown.Now);
        }

        // ── the lead ──

        double _lead, _want;
        int _generation;
        readonly object _leadLock = new object();
        CancellationTokenSource _leadCancel;
        MindTown _leadMinds;

        /// <summary>How far the lead world has gone (game seconds; minus infinity while it is beginning).</summary>
        public double Lead
        {
            get
            {
                lock (_leadLock)
                    return _lead;
            }
        }

        /// <summary>The lead's minds: how many it asked and took from the record since it last began (MindTown.Asked, Reused).</summary>
        public MindTown LeadMinds => Volatile.Read(ref _leadMinds);

        // A lead begins from a copy of the shown world as it stands, minds and all (Docs/WorldSave_Plan_20261211.md 8): written and read
        // back here, on the shown world's thread (it stands: between two things happening, or waiting for an answer); it goes on alone.
        void StartLead(double countFrom)
        {
            _leadCancel?.Cancel();
            var cancel = _leadCancel = CancellationTokenSource.CreateLinkedTokenSource(_cancel.Token);
            var world = Shown.Snapshot();
            string minds = ShownMinds.State();
            int generation;
            lock (_leadLock)
            {
                generation = ++_generation;
                _lead = double.NegativeInfinity;
            }
            Task.Run(() => LeadAsync(world, minds, countFrom, generation, cancel.Token));
        }

        /// <summary>How far this lead has gone, unless a newer one has begun since.</summary>
        void Reached(int generation, double now)
        {
            lock (_leadLock)
                if (generation == _generation)
                    _lead = now;
        }

        async Task LeadAsync(LifeSnapshot snapshot, string mindsState, double countFrom, int generation, CancellationToken cancel)
        {
            try
            {
                var world = snapshot.World();
                var minds = MindTown.LoadState(world, new StringReader(mindsState), _model, Log, new MindOptions { Parallel = Options.Parallel, Talks = Options.Talks, Words = Options.Words });
                minds.CountFrom = countFrom;
                if (cancel.IsCancellationRequested)
                    return;
                Volatile.Write(ref _leadMinds, minds);
                if (world.Now < _wakeAt)
                    world.Advance(_wakeAt);
                await minds.VoicesAsync(cancel).ConfigureAwait(false);
                while (true)
                {
                    cancel.ThrowIfCancellationRequested();
                    Reached(generation, world.Now);
                    double want;
                    lock (_leadLock)
                        want = _want;
                    double to = Math.Min(want, world.Now + Options.Step);
                    if (to <= world.Now + 1)
                    {
                        await Task.Delay(100, cancel).ConfigureAwait(false);
                        continue;
                    }
                    await minds.LiveAsync(to, cancel).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception e)
            {
                if (!cancel.IsCancellationRequested)
                    _problems.Enqueue("the lead world stopped: " + e);
            }
        }

        /// <summary>The player did something in the shown world: the lead begins again with it.</summary>
        public void Replan()
        {
            Stats.Replans++;
            // While the new lead lives the days again, the old one's answers are still in the record: whoever the deed did not touch
            // asks the same questions, so the shown world goes on as far as the old lead had gone (what it lacks, it waits for).
            _carry = Math.Max(_carry, Lead);
            StartLead(Shown.Now);
        }

        double _carry = double.NegativeInfinity;

        /// <summary>How far the shown world may go on the record: the lead, or while a new one catches up, the old one's reach.</summary>
        double Reach()
        {
            double lead = Lead;
            if (lead >= Shown.Now)
            {
                _carry = double.NegativeInfinity;
                return lead;
            }
            return Math.Max(lead, _carry);
        }

        // ── the shown world ──

        sealed class Waiting
        {
            public MindAsk Ask;
            public double At;
            public TaskCompletionSource<MindReply> Done;
            public Stopwatch Since;
            public bool Asked;
        }

        /// <summary>The shown world's model: the record, or wait.</summary>
        sealed class Behind : IMindModel
        {
            readonly MindAhead _ahead;
            public Behind(MindAhead ahead) => _ahead = ahead;
            public string Name => "ahead";
            public Task<MindReply> AskAsync(MindAsk ask, CancellationToken cancel) => _ahead.Awaited(ask);
        }

        readonly List<Waiting> _waiting = new List<Waiting>();
        readonly ConcurrentQueue<(Waiting, MindReply)> _answered = new ConcurrentQueue<(Waiting, MindReply)>();
        readonly ConcurrentQueue<string> _problems = new ConcurrentQueue<string>();
        Task _run = Task.CompletedTask;
        bool _voiced;
        double _goal;

        /// <summary>
        /// Where the shown world is going (the clock): ahead of where it is while it catches up (opening the scene, it lives again to
        /// where the clock was, waiting for answers the lead has yet to give).
        /// </summary>
        public double Goal => Math.Max(_goal, Shown.Now);

        static MindReply FromRecord(MindThought t) => new MindReply { Text = t.Answer, Model = t.Model, Reused = true };

        Task<MindReply> Awaited(MindAsk ask)
        {
            if (Log.TryFind(ask, out var found))
                return Task.FromResult(FromRecord(found));
            var w = new Waiting { Ask = ask, At = Shown.Now, Done = new TaskCompletionSource<MindReply>(), Since = Stopwatch.StartNew() };
            _waiting.Add(w);
            return w.Done.Task;
        }

        /// <summary>Whether the shown world is held, waiting for an answer.</summary>
        public bool Waits => !_run.IsCompleted;

        /// <summary>Questions the shown world is waiting on.</summary>
        public int Awaiting => _waiting.Count;

        void Drive(double to)
        {
            _goal = Math.Max(_goal, to);
            if (!_run.IsCompleted || to <= Shown.Now && _voiced && Shown.Now >= _wakeAt)
                return;
            if (_run.IsFaulted)
                _problems.Enqueue("the shown world stopped: " + _run.Exception?.GetBaseException());
            _run = Go(to);
        }

        async Task Go(double to)
        {
            if (Shown.Now < _wakeAt)
            {
                Shown.Advance(Math.Min(to, _wakeAt));
                if (Shown.Now < _wakeAt)
                    return;
            }
            if (!_voiced)
            {
                _voiced = true;
                await ShownMinds.VoicesAsync().ConfigureAwait(false);
            }
            if (to > Shown.Now)
                await ShownMinds.LiveAsync(to).ConfigureAwait(false);
        }

        /// <summary>
        /// Hands the shown world what came back (on this thread: its world moves on here), and asks for itself what the lead will not
        /// give it: an interview (never the world's), or a question the lead has gone past, or has kept it waiting too long for.
        /// </summary>
        int _recorded = -1;
        readonly Stopwatch _quiet = Stopwatch.StartNew();

        public void Pump()
        {
            while (_problems.TryDequeue(out var problem))
                Problem?.Invoke(problem);
            while (_answered.TryDequeue(out var answered))
            {
                _waiting.Remove(answered.Item1);
                answered.Item1.Done.TrySetResult(answered.Item2);
            }
            double lead = Lead;
            // The lead is alive while answers keep coming into the record.
            int recorded = Log.Count;
            if (recorded != _recorded)
            {
                _recorded = recorded;
                _quiet.Restart();
            }
            bool stuck = _quiet.Elapsed.TotalSeconds >= Options.Wait;
            foreach (var w in _waiting.ToList())
            {
                if (w.Asked)
                    continue;
                if (Log.TryFind(w.Ask, out var found))
                {
                    _waiting.Remove(w);
                    w.Done.TrySetResult(FromRecord(found));
                    continue;
                }
                bool own = w.Ask.Kind == "interview";
                // Asked for itself only when the lead went past this moment without asking it (the two went apart), or is stuck.
                if (!own && lead <= w.At + 1 && !(stuck && w.Since.Elapsed.TotalSeconds >= Options.Wait))
                    continue;
                w.Asked = true;
                Stats.AskedHere++;
                if (!own && lead > w.At + 1)
                {
                    Stats.Diverged++;
                    // The lead went another way (the player is somewhere it does not have them: Docs/PlayerInWorld_Plan_20261210.md 13):
                    // it begins again from the shown world once this answer is in, so what comes after is asked once.
                    _wentApart = true;
                }
                var cancel = _cancel.Token;
                Task.Run(async () =>
                {
                    MindReply reply;
                    try
                    {
                        reply = await _model.AskAsync(w.Ask, cancel).ConfigureAwait(false);
                    }
                    catch (Exception e)
                    {
                        reply = new MindReply { Error = e.Message };
                    }
                    _answered.Enqueue((w, reply));
                });
            }
        }

        double _speed = 1;
        bool _stopped;

        /// <summary>
        /// Once a frame, on the thread the shown world lives on: hands it its answers, and with the clock running (`running`) moves it on
        /// by `realSeconds` at `pace` (game seconds a real second), slowed by how little the lead is ahead. The speed it went (0 to 1:
        /// 0 it stood).
        /// </summary>
        public double Step(double realSeconds, double pace, bool running)
        {
            Pump();
            if (_wentApart && !Waits)
            {
                _wentApart = false;
                Replan();
            }
            double reach = Reach();
            double speed = Math.Max(0, Math.Min(1, (reach - Shown.Now) / Options.Slow));
            if (running)
            {
                bool stopped = speed <= 0 || Waits;
                if (speed < 1 && _speed >= 1 && !stopped)
                    Stats.Slowed++;
                if (stopped && !_stopped)
                    Stats.Stopped++;
                if (stopped)
                    StoppedSeconds(realSeconds);
                _stopped = stopped;
                _speed = speed;
            }
            // Ahead of where the shown world is going, not only of where it is (catching up, it waits on the lead).
            lock (_leadLock)
                _want = Goal + Options.Ahead;
            // Never past the lead: what it has not thought through yet is not in the record.
            if (running && speed > 0)
                Drive(Math.Min(Shown.Now + realSeconds * pace * speed, reach));
            else
                Drive(Shown.Now);
            return Waits ? 0 : running ? speed : 0;
        }

        void StoppedSeconds(double s) => Stats.StoppedSeconds += s;

        bool _wentApart;

        public void Dispose()
        {
            _cancel.Cancel();
            _leadCancel?.Cancel();
        }
    }
}
