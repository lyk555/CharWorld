using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using GenerationGame.Lua;
using GenerationGame.Text;
using GenerationGame.WorldLife;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>
    /// A town among others of one land, each a process and a ledger of its own. One of them leads: the one the player is in, whose clock is
    /// the land's. The others go on to what they are told of it and no further (follow), and leave to it all that is told to the player.
    /// The player goes over in a parcel (leave, left, arrive: LifeCrossing), on foot or in what goes over the border itself (LifeRails):
    /// the clock stops there till they are over. The sky is the first town's (LifeSkyOver). A town nobody was
    /// near stands still, and lives what it missed when it is opened again, without its cells: a day in a quarter of a second (CatchUp).
    /// </summary>
    sealed partial class Session
    {
        /// <summary>Where it lies in the land.</summary>
        public Realm Realm = new Realm();
        /// <summary>The moment to live on to before anything is shown of it; it is all there is to do.</summary>
        public double To = double.NaN;
        public bool Passes;

        // (By its name: the player who asks for sun here has to learn where to go for it.)
        string SkyElsewhere
        {
            get
            {
                string name = "";
                try
                {
                    name = (string)JObject.Parse(File.ReadAllText(Path.Combine(Home, "about.json"), Encoding.UTF8))["title"] ?? "";
                }
                catch (Exception)
                {
                }
                return "the weather, the seasons and the light over this town are those of the first place of its land" + (name.Length > 0 ? Tongue.F($", 「{name}」") : "") + ": the player gets them by asking while they stand there; tell them so";
            }
        }
        // Behind by less than this it catches up as it goes, with everything in it; with a fire, by so much that its smoke stands over it again.
        const double Little = 30 * LifeWorld.Minute, Smokes = 5 * LifeWorld.Minute;
        // How long a fire is gone through that nobody sees: of the town's time, and (seconds) of somebody's who waits at its border.
        const double LongestFire = 3 * LifeWorld.Hour, Patience = 8;

        /// <summary>The folder of the first town, of a world that stands beside it (worlds/w/regions/id); null: it is the first.</summary>
        public static string HomeOf(string world) => Path.GetDirectoryName(world.TrimEnd('/', '\\')) is string beside && Path.GetFileName(beside) == "regions" ? Path.GetDirectoryName(beside) : null;
        string Home => HomeOf(Path.GetDirectoryName(_folder));

        // ── the clock ──

        bool _leads = true, _toLead, _anew, _cameTold;
        double _till = double.NaN;
        readonly Stopwatch _cameSaid = Stopwatch.StartNew();

        /// <summary>[t, speed]: on to t with the town that leads; null: this one leads, from the last moment it was told on.</summary>
        void Follow(JToken said)
        {
            if (said is JArray to)
            {
                _till = (double)to[0];
                _toLead = _cameTold = false;
                if (_leads && World != null)
                    Minds(false);
                _leads = false;
                Words();
                _passTo = double.NaN;
            }
            else if (!_leads)
                _toLead = true;
        }

        // Not yet where it was told to go on to: it does not wait for more to be told.
        bool Hurries => !_leads && World != null && double.IsNaN(_yearsDone) && World.Now < _till - 1e-6;

        /// <summary>On after the town that leads, a tenth of a second of work at most.</summary>
        double Behind()
        {
            // (While years go by on a copy, this one stands.)
            if (!double.IsNaN(_yearsDone))
                return 0;
            Me();
            Stay();
            Bodies.You = _me ?? _stood;
            double before = World.Now, began = _clock.Elapsed.TotalSeconds;
            while (World.Now < _till - 1e-6 && (World.Now == before || _clock.Elapsed.TotalSeconds - began < .1))
                World.Advance(Math.Min(_till, World.Now + LifeWorld.Minute));
            if (Morning(World.Now) != _morning)
            {
                _morning = Morning(World.Now);
                Keep(false, true);
            }
            bool there = World.Now >= _till - 1e-6;
            if (there ? !_cameTold : _cameSaid.Elapsed.TotalSeconds >= 1)
            {
                Tell("came", Math.Round(World.Now, 2));
                _cameSaid.Restart();
            }
            _cameTold = there;
            if (!there || !_toLead)
                return 0;
            Lead();
            // (Its first word of the clock is how it goes from here on.)
            return _running ? Pace * _rate : 0;
        }

        void Lead()
        {
            (_leads, _toLead, _anew) = (true, false, true);
            _went.Clear();
            Collect();
            _fresh.Clear();
            Words();
            if (_mindsOn)
                Minds(true);
        }

        // Of the clock, by somebody's hand: only where it is kept.
        void Leads()
        {
            if (!_leads)
                throw new LuaSandbox.HostError("the clock of this land is kept by the town the player is in: it is run on there");
        }

        // ── the player, from town to town ──

        // How often they came or went: what was asked before is answered to nobody.
        int _crossings;
        // (Years go by on a copy, which is this town when they have: what was done to it meanwhile is done to that. And who came or went
        // before anybody lived here, or while its code could not be read, did so when it begins.)
        readonly List<Action> _meanwhile = new List<Action>();

        bool Later(Action what)
        {
            if (World != null && double.IsNaN(_yearsDone))
                return false;
            _meanwhile.Add(what);
            return true;
        }

        void Meanwhile()
        {
            var all = _meanwhile.ToList();
            _meanwhile.Clear();
            foreach (var what in all)
                what();
        }

        /// <summary>The player goes over by crossing n: what is theirs is told; it stays here till it is said to be kept (Left).</summary>
        void Leave(long n)
        {
            string why = World == null ? Tongue.S("这儿没有人住") : !double.IsNaN(_yearsDone) ? Tongue.S("那几年还没有过完") : World.PlayerNowhere ? "" : World.PlayerBound;
            if (why.Length == 0 && !World.PlayerNowhere && n > World.PlayerCrossed)
            {
                With("");
                GetDown();
                if (World.HeldBy(LifeWorld.PlayerId) is LifeMovedThing held && (_me ?? _stood) is double[] at)
                    World.PlayerDo(LifeWorld.PutThingDeed, held.Id, string.Join(",", at.Select(Num)) + ",0," + PlaceAt(at));
            }
            Parted(n, why.Length > 0 ? null : World.PlayerCrosses(n, out why), why);
        }

        void Parted(long n, JObject parcel, string why)
        {
            _out.WriteLine((parcel != null ? new JObject { ["parcel"] = parcel } : new JObject { ["parcel"] = null, ["n"] = n, ["why"] = why }).ToString(Formatting.None));
            if (parcel != null)
                Away();
        }

        // Nobody here to say where they are, what they touch and whom they talk to.
        void Away()
        {
            ++_crossings;
            _with = _place = _told = "";
            // (Come back at once in what they sat in, it is said anew.)
            _aboardSaid = null;
            _me = _stood = _riding = null;
            _touch = new JObject();
            _nearNew = true;
            _thinking = false;
            _passTo = double.NaN;
        }

        void Left(long n)
        {
            if (Later(() => Left(n)))
                return;
            bool here = !World.PlayerNowhere;
            if (!World.PlayerGone(n))
                return;
            if (here)
                Away();
            Keep(false);
        }

        void Arrive(JObject parcel)
        {
            if (Later(() => Arrive(parcel)))
                return;
            // (Kept before it is said: whoever hears it need not say it again.)
            if (World.PlayerArrives(parcel))
            {
                _place = _told = "";
                _nearNew = true;
                Keep(true);
                if (parcel["line"] is JObject seat && World.PlayerLine.Length == 0)
                    using (Tongue.Shown())
                        Tell("note", Tongue.F($"车到了界上就不往前开了，只好下来{((double?)seat["paid"] > 0 ? Tongue.S("，票钱退了") : "")}"));
            }
            Tell("arrived", parcel["n"]);
        }

        /// <summary>What they say, ask and do while they are in another town (sent before it was known here): nobody's.</summary>
        bool Nobodys(string what, JToken said)
        {
            switch (what)
            {
                case "me": case "do": case "touch": case "with": case "idea": case "hour": return true;
                case "say": Tell("answer", new JObject { ["who"] = said["who"], ["none"] = "gone" }); return true;
                case "choices": Tell("choices", new JObject { ["who"] = said, ["all"] = new JArray() }); return true;
                default: return false;
            }
        }

        /// <summary>life.exe folder --parcel n: what the player has in a town that is not running, as it was kept. Nothing is changed; it is told what became of it when it runs again (left).</summary>
        public int Parcel(long n)
        {
            _town = Read();
            if (_town != null)
            {
                Load(new StraightRoutes(), false, out _);
                if (World == null && Home == null)
                    World = new LifeWorld(_town, Seed, Begins, new StraightRoutes(), Pace);
            }
            string why = Tongue.S("这儿没有人住");
            Parted(n, World?.PlayerCrosses(n, out why, true), why);
            return 0;
        }

        // Where a line goes on to: the folder of that land; null: it is this one, where it cannot.
        string OnwardTo(LifeRunLine line)
        {
            string here = Path.GetDirectoryName(_folder), land = Home ?? here;
            string to = line.Onward.Land.Length > 0 ? Path.Combine(land, "regions", line.Onward.Land) : land;
            return string.Equals(Path.GetFullPath(to), Path.GetFullPath(here), StringComparison.OrdinalIgnoreCase) ? null : to;
        }

        // Whether somebody lives where the lines go on: with those alone one can go there.
        void Onward(LifeTown town)
        {
            foreach (var line in town.Lines.Where(l => l.Onward != null))
                line.Onward.Lives = OnwardTo(line) is string to && File.Exists(Path.Combine(to, "life", LifeCode.FileName));
        }

        // ── the sky ──

        LifeSkyOver _sky;
        DateTime _skyRead;
        string _skyKept;

        string SkyFile => Path.Combine(Home ?? Path.GetDirectoryName(_folder), "life", LifeSkyOver.FileName);

        // The first town's sky over a town's code just read (none written yet: its own).
        void SkyFrom(LifeTown town)
        {
            if (Home == null)
                return;
            NewSky();
            _sky?.Into(town);
        }

        bool NewSky()
        {
            string file = SkyFile;
            if (!File.Exists(file) || File.GetLastWriteTimeUtc(file) == _skyRead)
                return false;
            try
            {
                var written = File.GetLastWriteTimeUtc(file);
                string text = File.ReadAllText(file, Encoding.UTF8);
                // (Not before: one that somebody holds shut is looked at again.)
                _skyRead = written;
                _sky = LifeSkyOver.Read(text);
                return true;
            }
            catch (Exception e)
            {
                Log("the sky of the first town cannot be read: " + e.Message);
                return false;
            }
        }

        /// <summary>The first town of several writes its sky down when it is another; the others look whether it is.</summary>
        void SkyLook()
        {
            if (World == null || _quiet && !Passes)
                return;
            if (Home == null)
            {
                if (!File.Exists(Path.Combine(Path.GetDirectoryName(_folder), "regions.json")))
                    return;
                var sky = World.SkyOver();
                string text = sky.Text(false);
                try
                {
                    _skyKept ??= File.Exists(SkyFile) ? LifeSkyOver.Read(File.ReadAllText(SkyFile, Encoding.UTF8)).Text(false) : "";
                }
                catch (Exception e)
                {
                    Log("the sky is written anew: " + e.Message);
                }
                if (text == _skyKept)
                    return;
                try
                {
                    Put(SkyFile, sky.Text(true));
                    _skyKept = text;
                }
                // (Another town is reading it just now: a second later.)
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    Log("the sky cannot be written yet: " + e.Message);
                }
                return;
            }
            if (!NewSky())
                return;
            string was = _town.Rules.Physics();
            _sky.Into(_town);
            World.TakeRules(_town.Rules);
            World.TakeSky(_sky);
            if (World.HadCells && _town.Rules.Physics() != was && Cells.Of(Built, _town, CellsFolder) is Cells cells)
                Refit(cells, Hearths());
            _ahead?.Replan();
        }

        // ── what it missed ──

        // When a town that never was begins: its first morning; beside others, the one it is there.
        double Begins => DayBegins * LifeWorld.Hour + (double.IsNaN(To) ? 0 : Math.Max(0, Morning(To)) * LifeWorld.Day);

        // The heat a state goes with that is not beside it when it is kept (gone back to an earlier morning).
        byte[] _warm;
        bool _lived;

        void CatchUp(string from)
        {
            if (Passes && from != null && from != StateFolder && File.Exists(Path.Combine(from, "heat.bin")))
                _warm = File.ReadAllBytes(Path.Combine(from, "heat.bin"));
            // (A fire wants its cells first: Burns.)
            if (double.IsNaN(To) || To - World.Now < (Passes ? 1e-6 : Little) || World.StillAlight)
                return;
            LiveOn();
        }

        void LiveOn()
        {
            var clock = Stopwatch.StartNew();
            double from = World.Now;
            World.WithoutMinds();
            World.UseRoutes(new StraightRoutes());
            World.LiveWithoutCells(To);
            World.UseRoutes(Built.Ways);
            _lived = true;
            Log($"lived on by {(World.Now - from) / LifeWorld.Hour:0.0} h in {clock.Elapsed.TotalSeconds:0.00} s");
        }

        // Alight, and too far behind for all of it to be seen.
        bool Burnt => World.StillAlight && To - (Passes ? 1e-6 : Smokes) > World.Now;

        // It was alight when it was left: that is lived through to its end with all there is to a fire but the smoke, which is nine tenths of the work
        // and changes next to nothing of what burns. One that takes longer than that (LongestFire, Patience) burns out where it has got to. What it missed after it goes by as ever.
        void Burns()
        {
            if (!Burnt || !World.HasFire)
                return;
            double from = World.Now, end = To - (Passes ? 0 : Smokes), till = Math.Min(end, from + LongestFire);
            _lived = true;
            World.WithoutMinds();
            World.Unseen = true;
            var clock = Stopwatch.StartNew();
            while (World.StillAlight && World.Now < till - 1e-6 && (Passes || clock.Elapsed.TotalSeconds < Patience))
                World.Advance(Math.Min(till, World.Now + LifeWorld.Minute));
            bool on = World.StillAlight && World.Now < end - 1e-6;
            if (on)
                World.BurnOut();
            World.Unseen = false;
            Log($"the fire was gone through for {(World.Now - from) / LifeWorld.Minute:0} minutes in {clock.Elapsed.TotalSeconds:0.00} s{(on ? ", and burnt out there" : "")}");
            if (To - World.Now < (Passes ? 1e-6 : Little))
                return;
            LiveOn();
            if (Built.Stand(World))
                _town.TakeFurniture(Built.Furniture());
            World.EcoFromNow();
            World.WindFromNow();
            if (Cells.Of(Built, _town, CellsFolder) is Cells cells)
                Refit(cells, Hearths(), true);
            World.GroundAsItWas();
        }

        /// <summary>life.exe folder --pass t: on to t and kept.</summary>
        public int Pass()
        {
            _quiet = true;
            Open();
            if (World == null)
                throw new InvalidOperationException(Problem == "none" ? "nobody lives here" : Problem);
            if (_lived)
                Keep(true);
            SkyLook();
            Tell("lived", World.Now);
            return 0;
        }

        // Opened: what the picture does not ask for.
        void Opened()
        {
            Meanwhile();
            if (!_quiet)
                World.PlayerStayed();
            // (Where they were said to be before there was a town.)
            if (World.PlayerNowhere)
                Away();
            SkyLook();
        }
    }
}
