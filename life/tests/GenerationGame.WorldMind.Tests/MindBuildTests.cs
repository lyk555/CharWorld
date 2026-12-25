using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GenerationGame.WorldLife;
using GenerationGame.WorldMind;
using NUnit.Framework;

namespace GenerationGame.WorldMind.Tests
{
    /// <summary>A resident builds a house: a plot claimed with a deed, built stage by stage, moved into (Docs/SocialSim_Architecture_20261204.md 32).</summary>
    public class MindBuildTests
    {
        const string Town = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.plot{ id = 'plot.east', name = '东头空地', at = {30, 20, 10}, size = {8, 6} }
for i = 1, 3 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'shi', name = '小石', code = 'people/shi', home = 'h1', money = 60 }
life.habit('shi', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'wang', name = '王掌柜', code = 'people/wang', home = 'h2', money = 30 }
life.habit('wang', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'lan', name = '阿兰', code = 'people/lan', home = 'h3', money = 5 }
life.habit('lan', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.bond('shi', 'wang', .4, '常见')
";

        const string Quiet = "{\"self\":\"照常\",\"concerns\":[],\"views\":[],\"day\":[]}";

        sealed class ScriptMind : IMindModel
        {
            public Func<MindAsk, string> Answer;
            public readonly List<MindAsk> Asked = new List<MindAsk>();
            public string Name => "script";

            public Task<MindReply> AskAsync(MindAsk ask, CancellationToken cancel)
            {
                lock (Asked)
                    Asked.Add(ask);
                return Task.FromResult(new MindReply { Text = Answer(ask), Model = Name });
            }
        }

        static LifeWorld World(string extra = "")
        {
            var town = LifeCode.Evaluate(Town + extra, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour);
        }

        const string Claim = "{\"ok\":true,\"why\":\"空地是空的，钱够料钱\",\"minutes\":30,\"ops\":[{\"op\":\"build\",\"who\":\"shi\",\"what\":\"plot.east\",\"text\":\"一间石头小屋\"},{\"op\":\"seen\",\"text\":\"小石在东头空地上钉下木桩\"}]}";

        /// <summary>The lad's nights: the first, he means to build; once it is begun, a day of work at the site. He names the plot, as a model does.</summary>
        static string Nights(MindAsk ask, LifeWorld world, string who = "shi")
        {
            if (ask.Who != who)
                return Quiet;
            if (ask.Day == 1)
                return "{\"self\":\"想有个自己的家\",\"concerns\":[\"想盖房\"],\"day\":[],\"deeds\":[{\"what\":\"在东头空地上动工盖间小屋\",\"who\":\"\",\"at\":\"plot.east\",\"from\":\"8:00\"}]}";
            return world.SiteOf(who) is LifeSite site
                ? "{\"self\":\"盖房\",\"concerns\":[\"房子还没盖好\"],\"day\":[{\"from\":\"7:00\",\"at\":\"" + site.Plot + "\",\"doing\":\"work\",\"why\":\"盖房\"},{\"from\":\"17:00\",\"at\":\"home\",\"doing\":\"rest\",\"why\":\"\"},{\"from\":\"22:00\",\"at\":\"home\",\"doing\":\"sleep\",\"why\":\"\"}]}"
                : Quiet;
        }

        [Test]
        public async Task AHouseBegunWithADeedGoesUpStageByStageAndTheyMoveIn()
        {
            var world = World();
            // The house as the scene will have it (the host's naming) and its door, as the scene's code said it.
            world.Town.HousePrefix = "resident.";
            world.Town.WaysInto["resident.plot.east"] = new List<LifeWayIn> { new LifeWayIn { Outside = new[] { 71.0, 15.0, 2.2 }, Inside = new[] { 71.0, 17.0, 2.5 }, Width = 2 } };
            var model = new ScriptMind();
            model.Answer = ask => ask.Kind == "night" ? Nights(ask, world) : ask.Kind == "referee" ? Claim : "{\"think\":\"\",\"act\":\"none\"}";
            var minds = new MindTown(world, model);
            await minds.LiveAsync(2 * LifeWorld.Day + 4 * LifeWorld.Hour);
            var site = world.Sites.Single();
            Assert.That((site.Owner, site.Plot, site.What), Is.EqualTo(("shi", "plot.east", "一间石头小屋")));
            Assert.That(world.StateOf("shi").Money, Is.LessThanOrEqualTo(60 - LifeWorld.BuildCost + 1e-6), "the materials paid for");
            Assert.That(world.Town.Place(site.Place).Kind, Is.EqualTo("site"));
            Assert.That(world.FreePlots, Is.Empty);
            Assert.That(model.Asked.Last(a => a.Kind == "night" && a.Who == "shi").User, Does.Contain("盖房，在打地基"));
            await minds.LiveAsync(12 * LifeWorld.Day);
            Assert.That(site.Finished, Is.True, "four stages of sixteen hours, ten hours a day");
            Assert.That(world.Town.Person("shi").Home, Is.EqualTo(site.Place));
            Assert.That(world.Town.Place(site.Place).Kind, Is.EqualTo("home"));
            Assert.That(world.Town.Place(site.Place).Building, Is.EqualTo("resident.plot.east"), "the house as the scene has it");
            Assert.That(world.Town.Place(site.Place).At, Is.EqualTo(new[] { 71.0, 15.0, 2.2 }), "gone into by its door");
            Assert.That(world.StateOf("wang").Heard.Any(h => h.News.Text.Contains("小石在东头空地动工盖房")) || world.StateOf("lan").Heard.Any(h => h.News.Text.Contains("小石在东头空地动工盖房")), Is.True);
            Assert.That(world.StateOf("shi").Heard.Any(h => h.News.Text.Contains("新房盖好了")), Is.True);
            string log = LifeLog.Threads(world);
            Assert.That(log, Does.Contain("盖房：").And.Contain("小石在 plot.east：盖好了").And.Contain("打地基完了，在起墙"), "the town's log says how the house went up");
        }

        [Test]
        public async Task TalkedIntoItByThePlayerTheySettleOnItAndBeginTheHouse()
        {
            var world = World();
            var model = new ScriptMind { Answer = ask => ask.Kind == "night" ? Quiet : ask.Kind == "referee" ? Claim : "{\"think\":\"\",\"act\":\"none\"}" };
            var minds = new MindTown(world, model);
            world.PlayerAt("square", 10 * LifeWorld.Hour);
            await minds.LiveAsync(10.5 * LifeWorld.Hour);
            var ask = world.SayAsk("shi", "东头那块空地没主，你自己盖一间？");
            Assert.That(ask.System, Does.Contain("\"act\": \"do\"").And.Contain("能盖房的空地").And.Contain("40 文"));
            // Only asking about it is no deed.
            world.PlayerSays("shi", "东头那块空地没主，你自己盖一间？", LifeSaid.Read("{\"say\":\"那地是谁的？\"}"), ask);
            Assert.That(world.StateOf("shi").Plans.Any(p => p.Kind == "deed"), Is.False);
            const string Reply = "{\"say\":\"成，我这就动工。\",\"me\":[{\"act\":\"do\",\"what\":\"付料钱，在东头空地上动工盖间小屋\",\"at\":\"plot.east\",\"days\":0}]}";
            Assert.That(LifeSaid.Read(LifeSaid.Read(Reply).ToJson()).Acts.Single().At, Is.EqualTo("plot.east"), "kept as it was");
            for (int k = 0; k < 2; ++k)
            {
                var talk = world.PlayerSays("shi", "动不动工？", LifeSaid.Read(Reply), world.SayAsk("shi", "动不动工？"));
                Assert.That(talk.Problems, Is.Empty);
                if (k == 0)
                    Assert.That(talk.Agreements.Single(), Does.Contain("小石拿定了主意，这就去付料钱，在东头空地上动工盖间小屋"));
            }
            Assert.That(world.StateOf("shi").Plans.Count(p => p.Kind == "deed"), Is.EqualTo(1), "said twice, one thing");
            Assert.That(world.SayAsk("shi", "想好了？").System, Does.Contain("你心里打算：这就付料钱"));
            await minds.LiveAsync(14 * LifeWorld.Hour);
            Assert.That(model.Asked.Count(a => a.Kind == "referee"), Is.EqualTo(1), "the referee rules on it as on any deed");
            var site = world.Sites.Single();
            Assert.That((site.Owner, site.Plot), Is.EqualTo(("shi", "plot.east")));
            Assert.That(world.StateOf("shi").Money, Is.LessThanOrEqualTo(60 - LifeWorld.BuildCost + 1e-6));
        }

        [Test]
        public async Task RainStopsTheWork()
        {
            var world = World("life.weather{ clear = 0, cloudy = 0, rain = 1, storm = 0 }\n");
            var model = new ScriptMind();
            model.Answer = ask => ask.Kind == "night" ? Nights(ask, world) : ask.Kind == "referee" ? Claim : "{\"think\":\"\",\"act\":\"none\"}";
            await new MindTown(world, model).LiveAsync(6 * LifeWorld.Day);
            var site = world.Sites.Single();
            Assert.That(site.Stage, Is.EqualTo(1));
            Assert.That(site.Done, Is.Zero, "nothing done in the rain");
        }

        [Test]
        public async Task NoHouseWithoutTheMoneyOrOnTakenLand()
        {
            // Too little for the materials.
            var poor = World();
            var model = new ScriptMind();
            model.Answer = ask => ask.Kind == "night" ? Nights(ask, poor, "lan") : ask.Kind == "referee"
                ? "{\"ok\":true,\"why\":\"\",\"ops\":[{\"op\":\"build\",\"who\":\"lan\",\"what\":\"plot.east\",\"text\":\"一间小屋\"}]}" : "{\"think\":\"\",\"act\":\"none\"}";
            await new MindTown(poor, model).LiveAsync(2 * LifeWorld.Day);
            Assert.That(poor.Sites, Is.Empty);
            Assert.That(poor.Talks.Single(t => t.Kind == "deed").Problems.Single(), Does.Contain("materials cost 40"));
            // A plot already built on.
            var taken = World();
            var first = new ScriptMind();
            first.Answer = ask => ask.Kind == "night" ? Nights(ask, taken) : ask.Kind == "referee" ? Claim : "{\"think\":\"\",\"act\":\"none\"}";
            await new MindTown(taken, first).LiveAsync(2 * LifeWorld.Day);
            Assert.That(taken.FreePlots, Is.Empty);
            taken.BlockedPlots.Add("plot.east");
            Assert.That(taken.FreePlots, Is.Empty);
        }

        [Test]
        public async Task WhenThePlayerBuildsOverAPlotTheHouseThereStopsAndItsOwnerHasSomethingToSay()
        {
            var world = World();
            var model = new ScriptMind();
            model.Answer = ask => ask.Kind == "night" ? Nights(ask, world) : ask.Kind == "referee" ? Claim : "{\"think\":\"白干了\",\"act\":\"none\"}";
            var minds = new MindTown(world, model);
            await minds.LiveAsync(3 * LifeWorld.Day + 10 * LifeWorld.Hour);
            var site = world.Sites.Single();
            Assert.That(site.Stage, Is.GreaterThanOrEqualTo(1));
            var plot = world.Town.Plots.Single();
            Assert.That(world.Happen("plot", new LifeHappening { Who = "plot.east", Text = "玩家在那儿搭了座仓库" }, out _), Is.True);
            await minds.LiveAsync(3 * LifeWorld.Day + 12 * LifeWorld.Hour);
            Assert.That(site.Cancelled, Is.True);
            Assert.That(world.FreePlots, Is.Empty);
            Assert.That(world.SiteOf("shi"), Is.Null, "no house going up any more");
            var react = model.Asked.Last(a => a.Kind == "react" && a.Who == "shi");
            Assert.That(react.User, Does.Contain("盖的房子盖不成了").And.Contain("玩家在那儿搭了座仓库"));
            Assert.That(world.StateOf("shi").Heard.Any(h => h.News.Text.Contains("盖不成了")), Is.True, "told");
            await minds.LiveAsync(8 * LifeWorld.Day);
            Assert.That(world.Town.Person("shi").Home, Is.EqualTo("h1"), "still at home");
        }

        [Test]
        public async Task AHandHiredByABuilderWorksAtTheSite()
        {
            var world = World();
            var model = new ScriptMind();
            model.Answer = ask => ask.Kind == "night"
                    ? (ask.Who == "shi" && ask.Day == 2 && world.SiteOf("shi") != null ? "{\"self\":\"\",\"talks\":[{\"who\":\"wang\",\"about\":\"请他来帮工\",\"alone\":false}],\"day\":[]}" : Nights(ask, world))
                : ask.Kind == "referee" ? Claim
                : ask.Kind == "talk" ? (ask.Who == "shi" ? (ask.Turn == 0 ? "{\"think\":\"\",\"say\":\"来帮我盖房，一天两文？\",\"anger\":0,\"act\":{\"kind\":\"propose\",\"what\":\"hire\",\"amount\":2},\"end\":false}" : "{\"think\":\"\",\"say\":\"好。\",\"anger\":0,\"act\":{\"kind\":\"none\"},\"end\":true}")
                    : "{\"think\":\"\",\"say\":\"成。\",\"anger\":0,\"act\":{\"kind\":\"accept\"},\"end\":false}")
                : "{\"think\":\"\",\"act\":\"none\"}";
            await new MindTown(world, model).LiveAsync(3 * LifeWorld.Day + 20 * LifeWorld.Hour);
            var site = world.Sites.Single();
            Assert.That(world.EmployerOf("wang"), Is.EqualTo("shi"));
            Assert.That(world.Town.Person("wang").Work, Is.EqualTo(site.Place), "hired for the site");
        }
    }
}
