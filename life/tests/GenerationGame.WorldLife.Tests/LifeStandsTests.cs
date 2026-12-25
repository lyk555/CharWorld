using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>The player had something built, pulled down or moved: those who live there see it, talk of it, go and look, and mind it.</summary>
    public class LifeStandsTests
    {
        const string Town = @"
life.weather{ clear = 1 }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'shop', name = '面包铺', kind = 'shop', at = {12, 0, 10}, open = {8, 18}, keeper = 'zhou', building = '面包铺' }
life.place{ id = 'far', name = '远码头', kind = 'quay', at = {900, 0, 10} }
life.place{ id = 'h1', name = '周家', kind = 'home', at = {-30, 10, 10}, inside = true, building = '周家' }
life.place{ id = 'h2', name = '后街', kind = 'home', at = {-300, 10, 10}, inside = true }
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', work = 'shop', money = 50 }
life.habit('zhou', { { from = 7, at = 'shop', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'away', name = '阿远', code = 'people/away', home = 'far', money = 5 }
life.habit('away', { { from = 0, at = 'far', doing = 'rest' } })
for i = 1, 20 do
  life.person{ id = 'p' .. i, name = '街坊' .. i, code = 'people/p', home = 'h2', money = 5, nature = { curious = .9 } }
  life.habit('p' .. i, { { from = 6, at = 'square', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
end
";

        static LifeTown Read(string code)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return town;
        }

        static LifeWorld At(double hour)
        {
            var world = new LifeWorld(Read(Town), 1, 4 * LifeWorld.Hour);
            world.Advance(LifeWorld.Day + hour * LifeWorld.Hour);
            return world;
        }

        static LifeStood Tower(string how = LifeStood.New, string name = "观星塔") => new LifeStood
        {
            Name = name, How = how, At = new double[] { 20, 5, 10 }, Wide = 6, High = 20,
            Round = Enumerable.Range(0, 12).Select(k => new[] { 20 + 8 * System.Math.Cos(k * .5236), 5 + 8 * System.Math.Sin(k * .5236), 10 }).ToList(),
        };

        static bool Knows(LifeWorld w, string id, string of) => w.StateOf(id).Heard.Any(h => h.News.Text.Contains(of));

        [Test]
        public void WhoeverIsOutOfDoorsNearbySeesItAndTheCuriousGoAndLook()
        {
            var world = At(11);
            world.StandsNow(new[] { Tower() });
            var news = world.News.Last();
            Assert.That(news.Text, Is.EqualTo("面包铺那边新起了观星塔。"));
            Assert.That(LifeLines.Tell(news, world), Does.Contain("观星塔"), "the journal and whoever tells it on say it so");
            var near = world.People.Where(p => p.Place == "square" && !p.Walking).ToList();
            Assert.That(near.Count, Is.GreaterThan(6));
            Assert.That(near.All(p => Knows(world, p.Person.Id, "观星塔")), Is.True, "all who are on the square see it");
            Assert.That(world.People.Where(p => p.Inside && !p.Walking && p.Person.Id != "zhou").Any(p => Knows(world, p.Person.Id, "观星塔")), Is.False, "whoever is indoors does not");
            Assert.That(Knows(world, "away", "观星塔"), Is.False, "from nine hundred metres off nobody sees it");
            world.Advance(world.Now + 12 * LifeWorld.Minute);
            var look = world.People.Where(p => p.Doing == "look").ToList();
            Assert.That(look.Count, Is.InRange(4, 12), "most of the curious, no more than there is room for");
            Assert.That(look.Select(p => (p.To[0], p.To[1])).Distinct().Count(), Is.EqualTo(look.Count), "each has a spot of their own");
            world.Advance(world.Now + 2 * LifeWorld.Hour);
            Assert.That(world.People.Any(p => p.Doing == "look"), Is.False, "they have seen enough and go on with their day");
        }

        [Test]
        public void TheyStandInKnotsOnTheSideTheyComeFrom()
        {
            var world = At(11);
            var tower = Tower();
            tower.Round = Enumerable.Range(0, 3).SelectMany(row => Enumerable.Range(0, 40).Select(k => (R: 8 + 1.5 * row, A: (k + .5 * row) * System.Math.PI / 20)))
                .Select(q => new[] { 20 + q.R * System.Math.Cos(q.A), 5 + q.R * System.Math.Sin(q.A), 10 }).ToList();
            world.StandsNow(new[] { tower });
            world.Advance(world.Now + 12 * LifeWorld.Minute);
            var look = world.People.Where(p => p.Doing == "look").ToList();
            Assert.That(look.Count, Is.GreaterThan(4));
            double Off(LifeState p, LifeState q) => System.Math.Sqrt((p.To[0] - q.To[0]) * (p.To[0] - q.To[0]) + (p.To[1] - q.To[1]) * (p.To[1] - q.To[1]));
            Assert.That(look.Count(p => look.Any(q => q != p && Off(p, q) < 2.2)), Is.GreaterThanOrEqualTo(look.Count - 1), "hardly anyone stands alone");
            Assert.That(look.SelectMany(p => look.Where(q => q != p).Select(q => Off(p, q))).Min(), Is.GreaterThan(.85), "nobody stands in another");
            Assert.That(look.Average(p => p.To[0]), Is.LessThan(20), "the square they come from is west of it");
        }

        [Test]
        public void AtNightNobodySeesItTillTheyAreTold()
        {
            var world = At(26);
            world.StandsNow(new[] { Tower() });
            Assert.That(world.People.Where(p => p.Person.Id.StartsWith("p")).Any(p => Knows(world, p.Person.Id, "观星塔")), Is.False);
        }

        [Test]
        public void WhoeverHasItBesideTheirShopIsAskedOnceThereAreMinds()
        {
            var world = At(11);
            world.StandsNow(new[] { Tower() });
            world.Advance(world.Now + LifeWorld.Minute);
            Assert.That(world.PendingReaction, Is.Null, "nobody to ask yet");
            // Kept and read back meanwhile: it is still to be asked.
            var text = new StringWriter();
            world.SaveState(text);
            world = LifeWorld.LoadState(Read(Town), new StringReader(text.ToString()));
            world.MindDeeds = true;
            world.Advance(world.Now + LifeWorld.Minute);
            Assert.That(world.PendingReaction?.Who, Is.EqualTo("zhou"));
            Assert.That(world.PendingReaction.What, Is.EqualTo("你的面包铺边上一转眼立起了观星塔，原先没有的。"));
            world.FinishReaction(new LifeReaction());
            world.Advance(world.Now + LifeWorld.Minute);
            Assert.That(world.PendingReaction, Is.Null, "once");
        }

        [Test]
        public void WhoseHouseIsGoneIsHitByItAndKnowsWhatWasTheirs()
        {
            var world = At(11);
            double mood = world.StateOf("zhou").Mood;
            var gone = Tower(LifeStood.Gone, "周家");
            gone.At = new double[] { -30, 14, 10 };
            world.StandsNow(new[] { gone });
            Assert.That(world.StateOf("zhou").Mood, Is.LessThan(mood - .3));
            Assert.That(Knows(world, "zhou", "周家没了"), Is.True, "wherever they are, they hear of it");
            world.MindDeeds = true;
            world.Advance(world.Now + LifeWorld.Minute);
            Assert.That(world.PendingReaction.What, Does.StartWith("你的家没了"));
        }

        [Test]
        public void WhatWasDoneInOneSpotIsOnePieceOfNews()
        {
            var world = At(11);
            int before = world.News.Count;
            world.StandsNow(Enumerable.Range(1, 5).Select(i => Tower(name: "木屋" + (i > 1 ? " " + i : ""))).ToList());
            Assert.That(world.News.Skip(before).Select(n => n.Text), Is.EqualTo(new[] { "面包铺那边新起了木屋。" }));
        }
    }
}
