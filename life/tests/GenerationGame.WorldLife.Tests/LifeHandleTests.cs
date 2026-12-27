using System;
using System.IO;
using System.Linq;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GenerationGame.Tests
{
    /// <summary>
    /// Things one picks up (Docs/HandledThings_Plan_20261222.md 6, 7): what a kind is like (the common table, the town's code's words, the
    /// god's), the player taking, carrying, putting down, giving, breaking and breaking up for the fire, as deeds the world lived again
    /// does again, kept in the state that is saved; the scene's code is never told.
    /// </summary>
    public class LifeHandleTests
    {
        const string Square = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'h1', kind = 'home', at = {-40, 10, 15}, inside = true }
life.goods{ id = 'wood', name = '柴', price = .5, fuel = true }
life.person{ id = 'zhou', name = '老周', who = 'a baker', home = 'h1', money = 100 }
life.habit('zhou', { { from = 6, at = 'square', doing = 'chat' }, { from = 22, at = 'home', doing = 'sleep' } })
";

        static LifeTown Town(string more = "")
        {
            var town = LifeCode.Evaluate(Square + more, out string error);
            Assert.That(error, Is.Empty);
            return town;
        }

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        const string Mug = "mug@tavern@1.00,2.00,3.00", Crate = "crate@h1@4.00,5.00,6.00", Stool = "stool@h1@1.00,1.00,1.00";

        [Test]
        public void AKindIsTheCommonOneWithWhatTheTownAndTheGodSay()
        {
            var town = Town("life.handle{ id = 'crate', hold = 'none' }\nlife.handle{ id = 'anchor', like = 'barrel', name = '锚', weight = 300, matter = 'metal' }");
            Assert.That(town.HandleAs("mug").Hold, Is.EqualTo("hand"));
            Assert.That(town.HandleAs("mug").Uses, Does.Contain("drink"));
            Assert.That(town.HandleAs("crate").Hold, Is.EqualTo("none"), "the town's code says so");
            Assert.That(town.HandleAs("crate").Uses, Does.Contain("firewood"), "the rest as the common one");
            Assert.That(town.HandleAs("anchor").Hold, Is.EqualTo("drag"), "like a barrel");
            Assert.That(town.HandleAs("anchor").Weight, Is.EqualTo(300));
            Assert.That(town.HandleAs("cup").Breaks, Is.True, "clay");
            Assert.That(town.HandleAs("spoon").Uses, Is.EqualTo(new[] { "take", "put", "give" }), "a kind nobody wrote");
            // What the scene's eye said of a kind no table has: like a plate, called 面包; the town's code over it.
            town.HandlesSeen["bread"] = new JObject { ["like"] = "plate", ["name"] = "面包" };
            Assert.That(town.HandleAs("bread").Name, Is.EqualTo("面包"));
            Assert.That(town.HandleAs("bread").Uses, Does.Contain("eat"));
            // (The usual rules are shared by every town: the god's words go into a copy, as LifeHands.Change has them.)
            town.Rules = town.Rules.Copy();
            Assert.That(town.Rules.SetHandle("mug", new JObject { ["uses"] = new JArray("take", "put", "drink", "smash") }), Is.Empty);
            Assert.That(town.HandleAs("mug").Breaks, Is.True, "the god's word over the table");
            var back = LifeRules.Read(town.Rules.Write());
            Assert.That(back.Handles["mug"]["uses"].Count(), Is.EqualTo(4), "kept in rules.json");
            Assert.That(LifeCode.Evaluate(Square + "life.handle{ id = 'mug', hold = 'pocket' }", out string error), Is.Null);
            Assert.That(error, Does.Contain("hold is one of"));
        }

        [Test]
        public void ThePlayerTakesCarriesPutsDownAndGives()
        {
            var w = new LifeWorld(Town(), 1, At(1, 8));
            w.PlayerAt("square");
            w.Advance(At(1, 9));
            w.PlayerDo(LifeWorld.TakeThingDeed, Mug, "mug");
            Assert.That(w.HeldBy(LifeWorld.PlayerId)?.Id, Is.EqualTo(Mug));
            Assert.That(w.MayTake(LifeWorld.PlayerId, Crate, "crate", out string why), Is.False);
            Assert.That(why, Is.EqualTo("hands full"));
            w.PlayerDo(LifeWorld.PutThingDeed, Mug, "5,6,10,90,square");
            var mug = w.Moved[Mug];
            Assert.That(mug.Holder, Is.Empty);
            Assert.That(new[] { mug.X, mug.Y, mug.Z, mug.Face }, Is.EqualTo(new double[] { 5, 6, 10, 90 }));
            Assert.That(mug.Place, Is.EqualTo("square"));
            w.PlayerDo(LifeWorld.TakeThingDeed, Mug, "mug");
            w.PlayerDo(LifeWorld.GiveThingDeed, "zhou", Mug);
            Assert.That(w.HeldBy("zhou")?.Id, Is.EqualTo(Mug), "given");
            Assert.That(w.HeldBy(LifeWorld.PlayerId), Is.Null);
            Assert.That(w.MayTake(LifeWorld.PlayerId, Mug, "mug", out why), Is.False, "someone has it");
        }

        [Test]
        public void WhatIsTooHeavyIsNotTakenAndWhatBreaksIsBroken()
        {
            var w = new LifeWorld(Town("life.handle{ id = 'crate', hold = 'none' }"), 1, At(1, 8));
            w.PlayerAt("square");
            w.Advance(At(1, 9));
            w.PlayerDo(LifeWorld.TakeThingDeed, Crate, "crate");
            Assert.That(w.HeldBy(LifeWorld.PlayerId), Is.Null, "too heavy");
            Assert.That(w.Moved.ContainsKey(Crate), Is.False, "nothing of it changed");
            w.PlayerDo(LifeWorld.TakeThingDeed, Mug, "mug");
            w.PlayerDo(LifeWorld.BreakThingDeed, Mug, "mug,7,8,10,square");
            Assert.That(w.Moved[Mug].Broken, Is.True);
            Assert.That(w.HeldBy(LifeWorld.PlayerId), Is.Null);
            w.PlayerDo(LifeWorld.TakeThingDeed, Mug, "mug");
            Assert.That(w.HeldBy(LifeWorld.PlayerId), Is.Null, "broken: not taken again");
        }

        [Test]
        public void AStoolBrokenUpForTheFireIsWoodInThePlayersHands()
        {
            var w = new LifeWorld(Town("life.handle{ id = 'stool', weight = 10 }"), 1, At(1, 8));
            w.PlayerAt("square");
            w.Advance(At(1, 9));
            w.PlayerDo(LifeWorld.UseThingDeed, Stool, "firewood,stool,1,1,1,");
            Assert.That(w.Moved[Stool].Broken, Is.True);
            Assert.That(w.Player.Stock.TryGetValue("wood", out double wood) ? wood : 0, Is.EqualTo(2), "a bundle for every five kilograms");
            // What the program does not know is said in the log; nothing else is done without a referee.
            w.PlayerDo(LifeWorld.UseThingDeed, Mug, "垫脚,mug,1,2,3,");
            Assert.That(w.Moved.ContainsKey(Mug), Is.False);
        }

        [Test]
        public void LivedAgainFromTheStartTheThingsAreWhereTheyWere()
        {
            LifeWorld Live()
            {
                var w = new LifeWorld(Town(), 1, At(1, 4));
                w.PlayerAt("square", At(1, 8));
                w.PlayerDo(LifeWorld.TakeThingDeed, Mug, "mug", At(1, 9));
                w.PlayerDo(LifeWorld.PutThingDeed, Mug, "5,6,10,90,square", At(1, 9.5));
                w.PlayerDo(LifeWorld.TakeThingDeed, Crate, "crate", At(1, 10));
                w.Advance(At(1, 12));
                return w;
            }
            var once = Live();
            var again = Live();
            Assert.That(once.Moved.Keys, Is.EqualTo(new[] { Crate, Mug }));
            Assert.That(once.HeldBy(LifeWorld.PlayerId)?.Id, Is.EqualTo(Crate));
            Assert.That(again.Moved.Values.Select(m => $"{m.Id} {m.Holder} {m.X} {m.Y} {m.Z}"), Is.EqualTo(once.Moved.Values.Select(m => $"{m.Id} {m.Holder} {m.X} {m.Y} {m.Z}")));
            // Kept in the state that is saved, read back the same.
            var text = new StringWriter();
            once.SaveState(text, new MemoryStream());
            var back = LifeWorld.LoadState(Town(), new StringReader(text.ToString()));
            Assert.That(back.Moved[Mug].X, Is.EqualTo(5));
            Assert.That(back.HeldBy(LifeWorld.PlayerId)?.Id, Is.EqualTo(Crate));
        }

        [Test]
        public void AWorldWhoseThingsNobodyMovesIsAsItWas()
        {
            var plain = new LifeWorld(Town(), 1, At(1, 4));
            var told = new LifeWorld(Town("life.handle{ id = 'mug', weight = 1 }"), 1, At(1, 4));
            plain.Advance(At(3, 4));
            told.Advance(At(3, 4));
            Assert.That(told.Events.Select(e => $"{e.Time:R} {e.Kind} {e.Person} {e.Place}"), Is.EqualTo(plain.Events.Select(e => $"{e.Time:R} {e.Kind} {e.Person} {e.Place}")));
            Assert.That(plain.Moved, Is.Empty);
        }
    
        // ---- H5: residents and the scene's things ----

        const string Tavern = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {20, 0, 10}, open = {6, 23}, keeper = 'wang', building = 'tavern', inside = true }
life.place{ id = 'h1', kind = 'home', at = {-40, 10, 15}, inside = true }
life.person{ id = 'wang', name = '王掌柜', who = 'an innkeeper', home = 'h1', work = 'tavern', money = 100 }
life.habit('wang', { { from = 6, at = 'work', doing = 'work' }, { from = 23, at = 'home', doing = 'sleep' } })
";

        const string TavernMug = "mug@tavern@20.00,1.00,10.80", TavernMug2 = "mug@tavern@20.50,1.00,10.80";

        static LifeWorld AtTheTavern(double from)
        {
            var town = LifeCode.Evaluate(Tavern, out string error);
            Assert.That(error, Is.Empty);
            var w = new LifeWorld(town, 1, from);
            w.TakeSceneThings(new[]
            {
                new LifeSceneThing { Id = TavernMug, Kind = "mug", Object = "tavern", X = 20, Y = 1, Z = 10.8 },
                new LifeSceneThing { Id = TavernMug2, Kind = "mug", Object = "tavern", X = 20.5, Y = 1, Z = 10.8 },
            });
            return w;
        }

        [Test]
        public void TheWorldThatGoesAheadHasTheSameThingsToPickUp()
        {
            var w = AtTheTavern(At(1, 8));
            Assert.That(w.ThingsAt("tavern"), Is.Not.Empty);
            Assert.That(w.Snapshot().World().ThingsAt("tavern"), Is.EqualTo(w.ThingsAt("tavern")), "or the referee is asked twice about one deed");
        }

        [Test]
        public void TheKeeperSeesTheMugGoAndPutsItBackInTheMorning()
        {
            var w = AtTheTavern(At(1, 8));
            w.PlayerAt("tavern");
            w.Advance(At(1, 10));
            Assert.That(w.StateOf("wang").Place, Is.EqualTo("tavern"));
            Assert.That(w.HomeOf(TavernMug)?.Id, Is.EqualTo("tavern"));
            w.PlayerDo(LifeWorld.TakeThingDeed, TavernMug, "mug");
            w.PlayerAt("square");
            w.PlayerDo(LifeWorld.PutThingDeed, TavernMug, "1,2,10,0,square");
            Assert.That(w.Moved[TavernMug].Place, Is.EqualTo("square"));
            Assert.That(w.StateOf("wang").Memories.Any(m => m.Kind == "took" && m.With == LifeWorld.PlayerId), Is.True, "the keeper saw it go");
            // The other one broken in the tavern.
            w.PlayerAt("tavern");
            w.PlayerDo(LifeWorld.TakeThingDeed, TavernMug2, "mug");
            w.PlayerDo(LifeWorld.BreakThingDeed, TavernMug2, "mug,20,1,10,tavern");
            w.Advance(At(2, 8));
            Assert.That(w.Moved.ContainsKey(TavernMug), Is.False, "put back the next morning");
            Assert.That(w.Moved[TavernMug2].Broken, Is.True, "a new one only two days on");
            w.Advance(At(4, 8));
            Assert.That(w.Moved, Is.Empty, "a new one got");
        }

        [Test]
        public void TheRefereeHasTheKeeperBreakAMugAndTakeAnother()
        {
            var w = AtTheTavern(At(1, 8));
            w.MindDeeds = true;
            w.Advance(At(1, 10));
            Assert.That(w.PlanDeed("wang", "", "tavern", w.Now, "把一只酒杯摔了出气", out string problem), Is.True, problem);
            double to = At(1, 10);
            while (w.PendingDeed == null && to < At(1, 22))
                w.Advance(to += 600);
            Assert.That(w.PendingDeed, Is.Not.Null);
            w.FinishDeed(new LifeRuling
            {
                Ok = true, Why = "他自己的酒馆", Minutes = 5,
                Ops = { new LifeOp { Op = "thing", Who = "wang", What = "酒杯", Text = "break" }, new LifeOp { Op = "thing", Who = "wang", What = "mug", Text = "take" } },
            });
            Assert.That(w.Moved.Values.Count(m => m.Broken), Is.EqualTo(1));
            Assert.That(w.HeldBy("wang")?.Kind, Is.EqualTo("mug"), "the other one in hand");
        }
    }
}
