using System.Collections.Generic;

namespace GenerationGame.WorldLife
{
    /// <summary>How one person stands with another (Docs/LivingWorld_Plan_20261128.md 7.1): close, from -1 (can't stand them) to 1, and
    /// why, as the code said or the last thing that changed it.</summary>
    public sealed class LifeBond
    {
        public double Close;
        /// <summary>How the code had it (0 for someone met since): old grudges cool back to this, not past it.</summary>
        public double Base;
        public string Why = "";
    }

    /// <summary>
    /// Something that happened between people, as it goes round the town: a quarrel, a refused tab, a debt paid, an apology, someone
    /// making it up between two others, or what someone said of someone (a rumour from the code). A is the one who did it (asked,
    /// apologised, paid), B the other; Origin is who first told it (a rumour's teller), Text the rumour itself.
    /// </summary>
    public sealed class LifeNews
    {
        public int Id;
        public string Kind = "", A = "", B = "", Place = "", Origin = "", Text = "";
        /// <summary>The goods it is news of ("" none: LifeInvent).</summary>
        public string Goods = "";
        public double Time, Amount;
        /// <summary>How worth telling it is (0 to 1): a quarrel more than a debt paid.</summary>
        public double Weight;
        /// <summary>It does B no credit (a rumour said of B).</summary>
        public bool Bad;
        /// <summary>The wrong it is news of (LifeWrong.Id; 0 none).</summary>
        public int Wrong;
    }

    /// <summary>Someone's own copy of a piece of news: who told them (or that they saw it), when, and whom they blame for it.</summary>
    public sealed class LifeHeard
    {
        public LifeNews News;
        public string From = "", Blames = "";
        public double Time;
        public bool Saw;
        /// <summary>How many people they have told it to.</summary>
        public int Told;
        /// <summary>The player has let the one it is about know that they know (LifeWrongs).</summary>
        public bool Player;
    }

    /// <summary>Something someone remembers: when, what (a talk's kind and how it went, or "saw ..."), with whom, where, how it felt (-1 to 1).</summary>
    public sealed class LifeMemory
    {
        public double Time, Feel;
        public string Kind = "", With = "", Place = "";
    }

    /// <summary>
    /// Something someone means to do (7.1): collect a debt from Who, avoid Who (and a place, until Before), apologise to Who, make it up
    /// between Who and Other; not before After, given up after Before.
    /// </summary>
    public sealed class LifePlan
    {
        public string Kind = "", Who = "", Other = "", Place = "", Why = "";
        public double After, Before = double.PositiveInfinity;
        public int Tries;
        /// <summary>The wrong it is over (LifeWrong.Id; 0 none).</summary>
        public int Wrong;
        /// <summary>A talk (kind "talk": Why is what about) they would rather have with nobody else by; a deed (kind "deed") to be done behind the back of whom it touches, when nobody is about.</summary>
        public bool Alone;
        /// <summary>Where a mind's plan came from: "night" (thought over at night) or "react" (on the spot), "said" (settled on while the player talked with them); "" the rules'.</summary>
        public string From = "";
        /// <summary>A deed thought out step by step (LifeSteps; null: only in words), whether it is what is left of one, and what they would say if they were come upon at it.</summary>
        public List<LifeAct> Steps;
        public bool Part;
        /// <summary>They would rather not be seen at it, though somebody may be about (kept watch, hidden).</summary>
        public bool Unseen;
        public string Cover = "";
        /// <summary>What they thought to themselves when they settled on it (a mind's own words; "" not kept).</summary>
        public string Think = "";
        /// <summary>A step of what they have a mind to these days (LifeAim.Id; 0 none).</summary>
        public int Aim;
    }

    /// <summary>One line said in a talk: by whom, what, from when into the talk (game seconds) and for how long, with which motion.</summary>
    public sealed class LifeLine
    {
        public string Who = "", Text = "", Motion = "talk";
        public double At, Seconds;
    }

    /// <summary>
    /// Two people (or the player and one) dealing with each other for a few minutes (7.3): A began it, B answered; the kind (greet,
    /// snub, chat, buy, credit, collect, repay, apologise, makeup, payfor, bump) and how it went (Outcome: ok, refused, paid, part,
    /// begged, quarrel, accepted ...). Who else was there saw it; News is what went round after (made by it, or passed on in a chat).
    /// </summary>
    public sealed class LifeTalk
    {
        public string Kind = "", Outcome = "", A = "", B = "", Place = "";
        /// <summary>Making it up: the other one, spoken for.</summary>
        public string Detail = "";
        public double Time, Seconds, Amount;
        public List<string> Saw = new List<string>();
        public List<LifeLine> Lines = new List<LifeLine>();
        public LifeNews News;
        /// <summary>Worth a line in the town log (not a greeting, a purchase, a chat that passed nothing on).</summary>
        public bool Notable;
        /// <summary>Said by the two minds, their own words in Lines (Docs/SocialSim_Architecture_20261204.md 5), not the program's.</summary>
        public bool Spoken;
        /// <summary>A talk someone meant to have (kind "talk"): what about, in their words. A deed (kind "deed"): what was done.</summary>
        public string About = "";
        /// <summary>A deed: the referee's why (whether done or not); what of its consequences the world could not do; who it kept busy.</summary>
        public string Ruling = "";
        /// <summary>A deed done to somebody who does not know of it (LifeLedger): the doer's alone to remember, told to nobody as it happens.</summary>
        public bool Secret;
        /// <summary>Where it came from, for a talk or deed a mind meant: "night" or "react" (LifePlan.From); "" the rules'.</summary>
        public string Origin = "";
        public List<string> Problems = new List<string>(), Busy = new List<string>();
        /// <summary>Ties agreed in it (M5), in the log's words: 定了亲, 雇了, 收了徒弟, 出师, 交了铺子, 辞工.</summary>
        public List<string> Agreements = new List<string>();
        /// <summary>They parted on bad terms: it went round and round, heated, and they left it there (the world's call: LifeWorld.Soured).</summary>
        public bool Soured;
        /// <summary>The player has the box open to them: they stay (LifeSay.PlayerStays) until then or until the player goes; 0 not.</summary>
        public double Stays;
        /// <summary>What they were at ended while they stayed: they go on to the next as soon as they are let go.</summary>
        public bool Overdue;

        public bool On(double t) => t >= Time && t < Time + Seconds;
        public string Partner(string id) => id == A ? B : A;
    }

    /// <summary>What the player can do with someone now (pressing E near them): the kind, the words on the menu, and a detail (whose debt).</summary>
    public sealed class LifeChoice
    {
        public string Kind = "", Label = "", Detail = "";
        /// <summary>What it costs the player (buy, payfor), coins.</summary>
        public double Amount;
    }

    /// <summary>Something the player did, at a time, with someone; kept so the ledger can be lived again the same way.</summary>
    public sealed class LifeDeed
    {
        public double Time;
        public string Kind = "", Who = "", Detail = "";
        /// <summary>Saying something freely ("say", Detail the words): their answer as the model gave it (LifeSaid.ToJson).</summary>
        public string Reply = "";
        /// <summary>Done only if, when it comes, this holds of the player: "hungry", "nofood" (hungry with nothing to eat on them), "empty" (nothing to eat on them), "flush" (eight coins on them at least) (a player's script, LifeTool -player); empty always.</summary>
        public string If = "";
    }
}
