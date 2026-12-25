using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>The god's own rules as code (LifeRuleBook): run at their moments, with the world's hands; stopped when they fail; saved with the world.</summary>
    public class LifeRuleBookTests
    {
        const string Town = @"
life.calendar{ week = 7, rest = 7, season = 2, starts = 'summer' }
life.place{ id = 'h.zhou', name = '老周家', kind = 'home', at = {0, 0, 0}, inside = true }
life.place{ id = 'h.lin', name = '林嫂家', kind = 'home', at = {20, 0, 0}, inside = true }
life.place{ id = 'church', name = '教堂', kind = 'church', at = {10, 40, 0} }
life.place{ id = 'square', name = '广场', kind = 'square', at = {10, 10, 0} }
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h.zhou', work = 'square', money = 5 }
life.habit('zhou', { { from = 7, at = 'square', doing = 'work' }, { from = 18, at = 'h.zhou', doing = 'rest' }, { from = 22, at = 'h.zhou', doing = 'sleep' } })
life.person{ id = 'lin', name = '林嫂', who = 'a woman in grey', home = 'h.lin', money = 50 }
life.habit('lin', { { from = 8, at = 'square', doing = 'chat' }, { from = 18, at = 'h.lin', doing = 'rest' }, { from = 22, at = 'h.lin', doing = 'sleep' } })
";

        static LifeWorld World(string rules)
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(town, Is.Not.Null, error);
            Assert.That(LifeRuleRun.Problem(rules), Is.Empty);
            town.Rules = new LifeRules { Code = rules };
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour);
        }

        static string State(LifeWorld w)
        {
            var text = new StringWriter();
            w.SaveState(text, null);
            return text.ToString();
        }

        // (The plan's own two: the dead come back as ghosts; on the day of rest the stone angel gives a poor one ten coins.)
        const string Two = @"
rule.when('died', function(w, e)
  w.happen{ kind = 'newcomer', like = e.who, name = e.name .. '的鬼', text = '半透明的鬼魂，白天不出门', at = e.home }
end)
rule.when('dawn', function(w, e)
  if e.day % 7 == 0 then
    local poor = w.people{ poorest = 1 }[1]
    w.happen{ kind = 'money', who = poor.id, amount = 10 }
    w.note(poor.name .. '在教堂门口捡到十文钱')
    rule.keep.given = (rule.keep.given or 0) + 10
  end
end)
";

        [Test]
        public void TheDeadComeBackAndThePoorFindCoins()
        {
            var world = World(Two);
            world.Advance(10 * LifeWorld.Hour);
            Assert.That(new LifeHands(() => world).Run("world.dies{ who = '老周', why = '摔了一跤' }").Ok, Is.True);
            world.Advance(11 * LifeWorld.Hour);
            Assert.That(world.People.Select(p => p.Person.Name), Is.EquivalentTo(new[] { "林嫂", "老周的鬼" }));
            Assert.That(world.People.Single(p => p.Person.Name == "老周的鬼").Person.Home, Is.EqualTo("h.zhou"));
            world.Advance(6 * LifeWorld.Day + 5.9 * LifeWorld.Hour);
            double poorest = world.People.Min(p => p.Money);
            world.Advance(6 * LifeWorld.Day + 6.1 * LifeWorld.Hour);
            Assert.That(world.People.Count(p => p.Money >= poorest + 9), Is.GreaterThan(0));
            Assert.That(LifeLog.Write(world, 6, 1), Does.Contain("在教堂门口捡到十文钱"));
            Assert.That(world.RulesNow().Select(r => (r.When, r.Ran, r.Stopped)), Is.EqualTo(new[] { ("died", 1, ""), ("dawn", 7, "") }));
        }

        [Test]
        public void ARuleGoneWrongStopsAloneAndSaysWhy()
        {
            var world = World("rule.when('hour', function(w) w.happen{ kind = 'money', who = '王五', amount = 1 } end)\nrule.when('hour', function(w) while true do end end)\nrule.when('hour', function(w) rule.keep.n = (rule.keep.n or 0) + 1 end)");
            world.Advance(10.5 * LifeWorld.Hour);
            var now = world.RulesNow();
            Assert.That((now[0].Ran, now[1].Ran, now[2].Ran), Is.EqualTo((1, 1, 6)));
            Assert.That(now[0].Stopped, Does.Contain("rules.lua:1").And.Contain("王五"));
            Assert.That(now[1].Stopped, Does.Contain("rules.lua:2").And.Contain("steps"));
            Assert.That(now[2].Stopped, Is.Empty);
            // One that sets itself off without end is held.
            world = World("rule.when('came', function(w, e) w.happen{ kind = 'newcomer', like = e.who } end)");
            new LifeHands(() => world).Run("world.happen{ kind = 'newcomer', like = 'lin' }");
            world.Advance(5 * LifeWorld.Hour);
            Assert.That(world.People.Count(), Is.LessThan(12));
        }

        [Test]
        public void RulesWrittenWrongAreNotTaken()
        {
            Assert.That(LifeRuleRun.Problem("rule.when('midnight', function() end)"), Does.Contain("there are arrives"));
            Assert.That(LifeRuleRun.Problem("rule.when('hour', function(w)"), Does.Contain("rules.lua:1"));
            Assert.That(LifeRuleRun.Problem("local x = 1"), Does.Contain("nothing would ever run"));
            var world = World("");
            var hands = new LifeHands(() => world) { SetRules = r => world.TakeRules(r) };
            Assert.That(hands.Run("world.rules([[rule.when('hour', 3)]])").Error, Does.Contain("function(w, e)"));
            var (ok, error, receipt) = hands.Run("return world.rules([[\nrule.when('dusk', function(w) w.go{ who = '老周', to = '教堂', doing = 'pray', hours = 1 } w.need{ who = 'lin', mood = .9 } end)\n]]).rules");
            Assert.That(ok, Is.True, error);
            Assert.That((string)receipt["printed"], Is.EqualTo("{{ran=0, rule=1, when=\"dusk\"}}"));
            Assert.That((string)hands.Run("local t = world.try{ days = 1 } return t.rules[1].ran").Receipt["printed"], Is.EqualTo("1"));
            world.Advance(20.5 * LifeWorld.Hour);
            Assert.That((world.StateOf("zhou").Place, world.StateOf("zhou").Doing), Is.EqualTo(("church", "pray")));
            Assert.That(world.StateOf("lin").Mood, Is.GreaterThan(.8));
            world.Advance(21.9 * LifeWorld.Hour);
            Assert.That(world.StateOf("zhou").Place, Is.EqualTo("h.zhou"), "his own day again");
        }

        [Test]
        public void AWorldWithRulesGoesOnTheSameReadBack()
        {
            var world = World(Two + @"
rule.when('arrives', function(w, e)
  if math.random() < .3 then w.feel{ who = e.who, about = e.who == 'lin' and 'zhou' or 'lin', by = .05 } end
  rule.keep.seen = rule.keep.seen or {}
  rule.keep.seen[#rule.keep.seen + 1] = e.place
end)
rule.when('season', function(w, e) w.happen{ kind = 'money', who = 'lin', amount = math.random(3, 9), time = '12:00' } end)
");
            world.Advance(2 * LifeWorld.Day + 9 * LifeWorld.Hour);
            for (int i = 0; i < 3; ++i)
            {
                var copy = LifeWorld.LoadState(world.Town, new StringReader(State(world)));
                world.Advance(world.Now + 17 * LifeWorld.Hour);
                copy.Advance(world.Now);
                Assert.That(State(copy), Is.EqualTo(State(world)));
            }
            Assert.That(world.RulesNow().Select(r => r.Stopped), Is.All.Empty);
            Assert.That(world.RulesNow()[3].Ran, Is.GreaterThan(0));
        }

        [Test]
        public void TheRulesAsTheyWereMayBeGivenBack()
        {
            var world = World("");
            var hands = new LifeHands(() => world) { SetRules = r => world.TakeRules(r) };
            Assert.That(hands.Run("world.rules([[rule.when('dawn', function(w, e) w.note('a') end)]])").Ok, Is.True);
            string was = world.Town.Rules.Code;
            var (ok, error, _) = hands.Run("local before = world.rules()\nworld.rules('')\nworld.rules(before)");
            Assert.That(ok, Is.True, error);
            Assert.That(world.Town.Rules.Code, Is.EqualTo(was));
        }
    }
}
