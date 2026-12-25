using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GenerationGame.WorldLife;
using GenerationGame.WorldMind;
using NUnit.Framework;

namespace GenerationGame.WorldMind.Tests
{
    /// <summary>Minds in a town whose people age (Docs/LifeCycle_Plan_20261222.md 8): who has one, and the years gone through with one question a year.</summary>
    public class MindYearTests
    {
        const string Town = @"
life.calendar{ week = 7, season = 2 }
life.ages{}
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'h1', name = '林家', kind = 'home', at = {-40, 10, 15}, inside = true }
life.person{ id = 'lin', name = '老林', code = 'people/lin', home = 'h1', age = 28, sex = 'm', nature = { warm = .8 } }
life.person{ id = 'mei', name = '阿梅', code = 'people/mei', home = 'h1', age = 25, sex = 'f', nature = { warm = .9 } }
life.person{ id = 'dou', name = '豆豆', code = 'people/dou', home = 'h1', age = 11.8, sex = 'm', parents = { 'lin', 'mei' } }
for _, id in ipairs{ 'lin', 'mei' } do life.habit(id, { { from = 7, at = 'square', doing = 'rest' }, { from = 13, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } }) end
life.bond('lin', 'mei', .8, '两口子')
";

        sealed class Script : IMindModel
        {
            public string Child = "0";
            public readonly List<MindAsk> Asked = new List<MindAsk>();
            public string Name => "script";

            public Task<MindReply> AskAsync(MindAsk ask, CancellationToken cancel)
            {
                lock (Asked)
                    Asked.Add(ask);
                return Task.FromResult(new MindReply { Text = "{\"self\":\"这一年过得去\",\"concerns\":[\"屋顶漏\"],\"child\":" + Child + "}", Model = Name });
            }
        }

        static async Task<(LifeWorld World, MindTown Minds, Script Model)> Lived(string child, double years)
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            var model = new Script { Child = child };
            var minds = new MindTown(world, model);
            Assert.That(minds.Minds.Keys, Is.EquivalentTo(new[] { "lin", "mei" }), "a child has no mind that is asked");
            await minds.LiveYearsAsync(world.YearsOn(years));
            return (world, minds, model);
        }

        [Test]
        public async Task AYearAsksEveryGrownOneOnceAndWhatTheyWishCounts()
        {
            var (world, minds, model) = await Lived("0", 3);
            var years = model.Asked.Where(a => a.Kind == "year").ToList();
            Assert.That(model.Asked.All(a => a.Kind == "year"), "nothing else is asked while the years go by");
            Assert.That(years.Count, Is.InRange(6, 8));
            Assert.That(years.All(a => a.Who != "dou"), "half-grown: not asked for the year");
            Assert.That(years[0].User, Does.Contain("老林").Or.Contain("阿梅"));
            Assert.That(minds.Minds.ContainsKey("dou"), "he has come to an age to have one");
            Assert.That(minds.Minds["lin"].Self, Is.EqualTo("这一年过得去"));
            Assert.That(world.Chronicle.Count(x => x.Kind == "born"), Is.Zero, "they wish for none");
            var (more, _, _) = await Lived("1", 6);
            Assert.That(more.Chronicle.Count(x => x.Kind == "born"), Is.GreaterThan(0));
        }
    }
}
