using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// The ground, the fire and the laws of nature in a town (Docs/Machines_Plan_20261223.md P2 to P6): dug deeper and wetter, felled and
    /// grown back, smelted; seen, told, joined into machines that do the work; kept in a world's state.
    /// </summary>
    public class LifeNatureTests
    {
        // The trading town (LifeCraftTests) with a coal pit and somebody who digs in it.
        const string Pit = LifeCraftTests.Town + @"
life.place{ id = 'pit', name = '煤坑', kind = 'mine', at = {60, 40, 20} }
life.place{ id = 'h9', kind = 'home', at = {60, 60, 20}, inside = true }
life.person{ id = 'mo', name = '老莫', code = 'people/mo', home = 'h9', work = 'pit', money = 400, nature = { diligent = .9, curious = 1 } }
life.habit('mo', { { from = 7, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.goods{ id = 'coal', name = '煤', price = .3, fuel = true }
";
        const string Dig = "life.make{ who = 'mo', makes = 'coal', per_hour = 5, ground = 'seam' }\n";
        static string Seam(string more = "") => "life.ground{ id = 'seam', name = '煤坑', goods = 'coal', at = 'pit', holds = 100000, metre = 60" + more + " }\n";

        static LifeWorld World(string code, ulong seed = 1)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, seed, 4 * LifeWorld.Hour);
        }

        static double Coal(LifeWorld w) => w.Stock("mo").TryGetValue("coal", out double n) ? n : 0;
        static double Dug(LifeWorld w) => w.Grounds.Single(g => g.Ground.Id == "seam").Now.Taken;
        static LifeHands Hands(LifeWorld w) => new LifeHands(() => w) { SetRules = r => w.TakeRules(r) };

        static double DugInADay(string code)
        {
            var w = World(code);
            w.Advance(w.Now + 24 * LifeWorld.Hour);
            return Dug(w);
        }

        [Test]
        public void DeeperIsHarder()
        {
            double top = DugInADay(Pit + Seam(", deep = 1, wet = 0") + Dig), deep = DugInADay(Pit + Seam(", deep = 60, wet = 0") + Dig);
            Assert.That(top, Is.GreaterThan(20));
            Assert.That(deep / top, Is.InRange(.2, .75));
        }

        [Test]
        public void WaterGathersAndAPumpTakesItOut()
        {
            const string wet = ", deep = 25, wet = .5";
            const string pump = "life.machine{ id = 'pump', name = '泵', owner = 'mo', at = 'pit', drive = 'horse', animals = { 'dun' }, parts = { 'gin', 'cam', 'pump' }, fit = .5 }\n";
            const string horse = "life.animal{ id = 'dun', name = '黄马', species = 'horse', home = 'pit', owner = 'mo' }\n";
            double wetly = DugInADay(Pit + Seam(wet) + Dig), dry = DugInADay(Pit + Seam(", deep = 25, wet = 0") + Dig), pumped = DugInADay(Pit + horse + Seam(wet) + Dig + pump);
            Assert.That(wetly, Is.LessThan(dry * .8));
            Assert.That(pumped, Is.GreaterThan(wetly * 1.1));
        }

        [Test]
        public void ReadsGrounds()
        {
            void Wrong(string line, string said)
            {
                Assert.That(LifeCode.Evaluate(Pit + line, out string error), Is.Null);
                Assert.That(error, Does.Contain(said));
            }
            Wrong("life.ground{ id = 'x', goods = 'gold', at = 'pit' }", "no \"gold\"");
            Wrong("life.ground{ id = 'x', goods = 'coal' }", "point");
            Wrong("life.ground{ id = 'x', goods = 'coal', at = 'pit', wide = 3 }", "no such field");
            Wrong("life.make{ who = 'mo', makes = 'coal', per_hour = 5, ground = 'seam' }", "ground is a life.ground");
            Wrong("life.nature{ laws = { bang = { takes = 'nothing' } } }", "life.nature");
        }

        [Test]
        public void AWoodFelledGrowsBack()
        {
            var w = World(Pit + "life.goods{ id = 'timber', name = '木头', price = 1, stuff = 'wood' }\nlife.ground{ id = 'wood', name = '林子', goods = 'timber', at = 'pit', holds = 1000, per_hour = 40, grows = 3 }\nlife.make{ who = 'mo', makes = 'timber', per_hour = 40, ground = 'wood' }\n");
            w.Advance(w.Now + 10 * 24 * LifeWorld.Hour);
            var g = w.Grounds.Single();
            Assert.That(g.Now.Taken, Is.GreaterThan(100));
            Assert.That(w.HarderNow("timber"), Is.GreaterThan(1.05));
            Assert.That(g.Now.Taken, Is.LessThan(1000));
        }

        [Test]
        public void HiddenGroundIsComeUpon()
        {
            var w = World(Pit + "life.goods{ id = 'copper_ore', name = '绿石头', price = 1, stuff = 'copper_ore', kg = 5 }\n" + Seam(", wet = 0") + "life.ground{ id = 'under', name = '铜脉', goods = 'copper_ore', at = 'pit', hidden = true, under = 'seam', deep = 3, holds = 900 }\n" + Dig);
            Assert.That(w.Grounds.Single(g => g.Ground.Id == "under").Now.Found, Is.False);
            w.Advance(w.Now + 6 * 24 * LifeWorld.Hour);
            Assert.That(w.Grounds.Single(g => g.Ground.Id == "under").Now.Found, Is.True);
        }

        [Test]
        public void OreInAHotFireIsSeenToTurn()
        {
            var w = World(Pit + "life.nature{}\nlife.goods{ id = 'copper_ore', name = '绿石头', price = 1, stuff = 'copper_ore', kg = 5 }\n");
            var idea = new LifeIdea { Do = "look", Stuff = new List<string> { "copper_ore", "coal" }, Heat = 1150 };
            LifeCraftTests.Who(w, "tie").Stock["copper_ore"] = 50;
            LifeCraftTests.Who(w, "tie").Stock["coal"] = 50;
            for (int i = 0; i < 12 && !w.SmeltSeen("copper"); ++i)
            {
                Assert.That(w.TakeIdea("tie", idea, out string problem), Is.True, problem);
                w.Advance(w.Now + 24 * LifeWorld.Hour);
            }
            Assert.That(w.SmeltSeen("copper"), Is.True);
            Assert.That(w.Town.Goods.Any(g => g.Id == "copper"), Is.True);
        }

        [Test]
        public void NobodyJoinsWhatTheyHaveNotSeen()
        {
            var w = World(Pit + Seam(", deep = 30, wet = .5") + Dig);
            var idea = new LifeIdea { Do = "join", Work = "pump", What = "抽水的", Drive = "coal", Parts = new List<string> { "grate", "boiler", "cylinder", "pump" } };
            Assert.That(w.TakeIdea("mo", idea, out string problem), Is.False);
            Assert.That(problem, Does.Contain("还不知道"));
            Assert.That(w.ShowLaw("mo", "cylinder"), Is.Empty);
            Assert.That(w.NatureWordsOf("mo"), Does.Contain("cylinder"));
            Assert.That(w.ShowLaw("mo", "nonsense"), Does.Contain("nothing people here"));
        }

        [Test]
        public void ASeenLawJoinedPumpsThePit()
        {
            var w = World(Pit + Seam(", deep = 40, wet = 2") + Dig);
            w.ShowLaw("mo", "cylinder");
            LifeCraftTests.Who(w, "mo").Stock["coal"] = 3000;
            LifeCraftTests.Who(w, "mo").Money += 20000;
            w.Advance(w.Now + 2 * 24 * LifeWorld.Hour);
            var idea = new LifeIdea { Do = "join", Work = "pump", What = "抽水的", Drive = "coal", Parts = new List<string> { "grate", "boiler", "cylinder", "pump" } };
            Assert.That(w.TakeIdea("mo", idea, out string problem), Is.True, problem);
            for (int i = 0; i < 120 && !w.Machines.Any(); ++i)
                w.Advance(w.Now + 24 * LifeWorld.Hour);
            var made = w.Machines.Single();
            Assert.That(made.Maker, Is.EqualTo("mo"));
            Assert.That(made.Machine.Burns, Is.GreaterThan(0));
            w.Advance(w.Now + 3 * 24 * LifeWorld.Hour);
            Assert.That(w.MachineWords(made), Is.Not.Empty);
            Assert.That(w.Grounds.Single().Now.Water, Is.LessThan(40));
        }

        [Test]
        public void TheGodPutsOneThereAndItIsKept()
        {
            const string code = Pit + "life.nature{}\n";
            var w = World(code);
            var said = Hands(w).Run("local m = world.machine{ who = 'mo', work = 'go', drive = 'coal', parts = { 'grate', 'boiler', 'cylinder', 'crank', 'wheels' }, name = '自己走的车' }; print(m.id, m.carries_kg)");
            Assert.That(said.Ok, Is.True, said.Error);
            var x = w.Machines.Single();
            Assert.That(x.Vehicle, Is.True);
            Assert.That(x.Machine.Speed, Is.GreaterThan(.3));
            Assert.That(w.VehicleKind(x.Kind).By, Is.EqualTo("engine"));
            var look = LifeMachineLook.Of(x.Machine, w);
            Assert.That(look.Moves.Count(m => m.Name.StartsWith("wheel")), Is.EqualTo(4));
            Assert.That(look.Lua, Does.Contain("function T.build(ID)"));
            File.WriteAllText(Path.Combine(TestTemp.Folder("looks"), "car.lua"), look.Lua);
            string Written(LifeWorld world)
            {
                var text = new StringWriter();
                world.SaveState(text);
                return text.ToString();
            }
            var kept = LifeWorld.LoadState(LifeCode.Evaluate(code, out _), new StringReader(Written(w)));
            Assert.That(kept.Machines.Single().Machine.Parts, Is.EqualTo(x.Machine.Parts));
            Assert.That(Written(kept), Is.EqualTo(Written(w)));
        }

        [Test]
        public void TheGodMakesUpANature()
        {
            var w = World(Pit + Seam() + Dig);
            var hands = Hands(w);
            var said = hands.Run("local n = world.nature{ made_up = 7 }; print(n.made_up, #n.laws)");
            Assert.That(said.Ok, Is.True, said.Error);
            Assert.That(w.Town.Nature.Laws.Any(l => l.Own), Is.True);
            Assert.That(hands.Run("world.nature{ laws = { bang = { takes = 'nothing' } } }").Ok, Is.False);
            Assert.That(hands.Run("world.ground{ id = 'seam', wet = 2 }").Ok, Is.True);
            Assert.That(w.Grounds.Single().Ground.Wet, Is.EqualTo(2));
            Assert.That(hands.Run("world.law{ gravity = .2 }").Ok, Is.True);
            Assert.That(hands.Run("world.usual()").Ok, Is.True);
        }

        [Test]
        public void WhatASeenThingIsIsTold()
        {
            var w = World(Pit + "life.nature{}\n", 3);
            w.ShowLaw("bao", "flywheel");
            w.Advance(w.Now + 40 * 24 * LifeWorld.Hour);
            Assert.That(w.People.Count(p => p.Seen.ContainsKey("flywheel")), Is.GreaterThan(1));
        }

        [Test]
        public void AMachineTheGodPutUpIsThereAgainWhenTheWorldIsLivedAgain()
        {
            const string Windy = Pit + "life.weather{ clear = .3, cloudy = .5, rain = .2, storm = 0 }\n";
            var w = World(Windy);
            w.Advance(w.Now + 30 * LifeWorld.Hour);
            string id = w.PutMachine("mo", new LifeIdea { Work = "go", Drive = "wind", Parts = new List<string> { "sailcart" }, Called = "风车子" }, out string problem);
            Assert.That(id, Is.Not.Null, problem);
            w.PlayerDo(LifeWorld.StandDeed, id, "3,4,0,90");
            Assert.That(w.Thing(id).Point, Is.EqualTo(new[] { 3.0, 4, 0 }));
            var again = World(Windy);
            foreach (var d in w.Deeds)
                again.PlayerDo(d.Kind, d.Who, d.Detail, d.Time);
            again.Advance(w.Now + LifeWorld.Hour);
            Assert.That(again.Thing(id)?.Point, Is.EqualTo(new[] { 3.0, 4, 0 }));
            Assert.That(again.Vehicle(id).Body.To, Is.EqualTo(new[] { 3.0, 4, 0 }));
        }

        [Test]
        public void ThePlayersOwnMachineIsWorkedOutByTheWorld()
        {
            var w = World(Pit + "life.nature{}\nlife.weather{ clear = .3, cloudy = .5, rain = .2, storm = 0 }\n");
            w.Advance(w.Now + 30 * LifeWorld.Hour);
            Assert.That(w.Teach(LifeWorld.PlayerId, w.Town.Makes[0].Id, .7, w.Now), Is.Empty);
            w.Player.Money = 4000;
            JObject Said(string parts) => JObject.Parse("{ can: true, why: 'x', join: { work: 'go', drive: 'wind', parts: [" + parts + "], lift: [], at: 'pit' } }");
            Assert.That(w.PlayerTries("a cart the wind turns the wheels of", Said("'sails'")), Is.Null);
            Assert.That(w.LastIdea.Why, Does.Contain("不是走"), "the world says what is wrong with it, not the referee");
            Assert.That(w.PlayerTries("a pump the wind works", JObject.Parse("{ can: true, why: 'x', join: { work: 'pump', drive: 'wind', parts: ['sails', 'cam', 'pump'], lift: [], at: 'pit' } }"))?.Machine != null || w.LastIdea.Why.Contains("活儿"), Is.True, w.LastIdea.Why);
        }

        [Test]
        public void TheMachineOfSomeonePastWorkIsSeenToAsWell()
        {
            var w = World(Pit + "life.nature{}\nlife.weather{ clear = .3, cloudy = .5, rain = .2, storm = 0 }\n");
            w.Advance(w.Now + 30 * LifeWorld.Hour);
            string id = w.PutMachine("mo", new LifeIdea { Work = "pump", Drive = "wind", Parts = new List<string> { "sails", "cam", "pump" }, At = "pit", Called = "泵" }, out string problem);
            Assert.That(id, Is.Not.Null, problem);
            var mo = LifeCraftTests.Who(w, "mo");
            mo.Person.Habit = mo.Person.Habit.Where(h => h.Doing != "work").ToList();
            Assert.That(w.Happen("break", new LifeHappening { Who = id }, out problem), Is.True, problem);
            w.Advance(w.Now + 20 * 24 * LifeWorld.Hour);
            Assert.That(w.ThingState(id), Is.EqualTo("good"));
        }

        [Test]
        public void WithNobodyLeftWhoKnowsMachinesTheirOwnersMendThem()
        {
            var w = World(Pit + "life.nature{}\nlife.weather{ clear = .3, cloudy = .5, rain = .2, storm = 0 }\n");
            w.Advance(w.Now + 30 * LifeWorld.Hour);
            string id = w.PutMachine("mo", new LifeIdea { Work = "pump", Drive = "wind", Parts = new List<string> { "sails", "cam", "pump" }, At = "pit", Called = "泵" }, out string problem);
            Assert.That(id, Is.Not.Null, problem);
            w.Thing(id).Maker = "nobody";
            LifeCraftTests.Who(w, "mo").Knows.Remove("mend.machine");
            Assert.That(w.Happen("break", new LifeHappening { Who = id }, out problem), Is.True, problem);
            w.Advance(w.Now + 25 * 24 * LifeWorld.Hour);
            Assert.That(w.ThingState(id), Is.EqualTo("good"));
            Assert.That(LifeCraftTests.Who(w, "mo").Knows.ContainsKey("mend.machine"), Is.True);
        }

        [Test]
        public void WithNobodyThinkingMachinesStillCome()
        {
            var w = World(Pit + "life.weather{ clear = .3, cloudy = .5, rain = .2, storm = 0 }\n" + Seam(", deep = 30, wet = 1") + Dig);
            LifeCraftTests.Who(w, "mo").Money += 5000;
            w.Wonder = 1;
            w.Advance(w.Now + 120 * 24 * LifeWorld.Hour);
            Assert.That(w.Joins, Is.GreaterThan(20));
            Assert.That(w.JoinsDone, Is.GreaterThan(0));
            Assert.That(w.Machines.Any(), Is.True);
        }
    }
}
