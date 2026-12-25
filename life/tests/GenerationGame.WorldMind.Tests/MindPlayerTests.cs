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
    /// <summary>
    /// The minds thinking of the player (Docs/PlayerInWorld_Plan_20261210.md 8, P4): once they have come across them, the night's
    /// question has them; what they think of the player is kept, and a talk they mean to have with them sends them to find them.
    /// </summary>
    public class MindPlayerTests
    {
        const string Town = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {0, -40, 6}, open = {6, 14}, keeper = 'zhou' }
for i = 1, 2 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', work = 'bakery', money = 40 }
life.habit('zhou', { { from = 6, at = 'work', doing = 'work' }, { from = 14, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'li', name = '李伯', code = 'people/li', home = 'h2', money = 10 }
life.habit('li', { { from = 7, at = 'square', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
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

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        [Test]
        public async Task TheyThinkOfThePlayerAtNightAndGoToFindThem()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" && ask.Who == "zhou" && ask.Day == 1
                    ? "{\"self\":\"想着那个外乡人\",\"concerns\":[],\"views\":[{\"who\":\"player\",\"toward\":\"closer\",\"words\":\"说话实在，像是肯干活的\"}],\"day\":[]," +
                      "\"talks\":[{\"who\":\"player\",\"about\":\"想问问他愿不愿意来铺子帮忙\",\"alone\":false}]}"
                    : Quiet,
            };
            var minds = new MindTown(world, model);
            // The player at the bakery in the morning, greeting the baker; then on the square for two days.
            world.PlayerAt("bakery", At(1, 7));
            world.PlayerDo("greet", "zhou", "", At(1, 7.1));
            world.PlayerAt("square", At(1, 8));
            await minds.LiveAsync(At(2, 23));
            var night = model.Asked.First(a => a.Kind == "night" && a.Who == "zhou" && a.Day == 1);
            Assert.That(night.User + night.System, Does.Contain("镇上新来的：外乡人（player）"), "the night's question has the player");
            // What he thinks of them is kept (the world's closeness moved too; nobody answering him later moves it back).
            Assert.That(minds.Minds["zhou"].Views[LifeWorld.PlayerId], Is.EqualTo("说话实在，像是肯干活的"));
            Assert.That(minds.Minds["zhou"].DayOf(1).Views.Any(v => v.Who == LifeWorld.PlayerId), Is.True);
            var came = world.Talks.FirstOrDefault(t => t.Kind == "approach" && t.A == "zhou");
            Assert.That(came, Is.Not.Null, "he went to find them\n" + string.Join("\n", world.Talks.Where(t => t.A == "zhou" || t.B == "zhou").Select(t => $"{LifeLog.Clock(t.Time)} d{LifeWorld.DayOf(t.Time) + 1} {t.Kind} {t.Outcome} {t.B} {t.Place}")));
            Assert.That(came.About, Is.EqualTo("想问问他愿不愿意来铺子帮忙"));
            Assert.That(minds.Minds["zhou"].Memories.Any(m => m.Text.Contains("老周去找外乡人")), Is.True, "and remembers it");
            // Nobody answered him (the player stood there): he minds it.
            Assert.That(world.Talks.Any(t => t.Kind == "approach" && t.A == "zhou" && t.Outcome == "ignored"), Is.True);
            Assert.That(minds.Minds["zhou"].Memories.Any(m => m.Text.Contains("外乡人不理")), Is.True);
        }

        [Test]
        public async Task InATalkWithThePlayerTheyKnowWhatIsOnTheirMind()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" && ask.Who == "zhou" && ask.Day == 1
                    ? "{\"self\":\"惦记着答应下来的事\",\"concerns\":[\"李伯托我打听空地，应了这两天给他准信。\"],\"plan\":\"去街口问问空地有没有主\",\"views\":[{\"who\":\"li\",\"toward\":\"closer\",\"words\":\"他是真急着要个准信\"}],\"day\":[]}"
                    : Quiet,
            };
            var minds = new MindTown(world, model);
            world.PlayerAt("bakery", At(1, 7));
            world.PlayerDo("greet", "zhou", "", At(1, 7.1));
            await minds.LiveAsync(At(2, 8));
            string Asked(string words) => world.SayAsk("zhou", words, MindAsks.Inside(world, minds.Minds["zhou"], words)).System;
            string asked = Asked("李伯托你打听的事，有准信了吗？");
            Assert.That(asked, Does.Contain("你心里搁着的事：李伯托我打听空地，应了这两天给他准信。"));
            Assert.That(asked, Does.Contain("你今天的打算：去街口问问空地有没有主。"));
            Assert.That(asked, Does.Contain("你对李伯的看法：他是真急着要个准信。"), "he is named, so what is thought of him comes to mind");
            Assert.That(Asked("今天的面包香不香？"), Does.Not.Contain("你对李伯的看法"), "and not when he is not");
            Assert.That(world.SayAsk("zhou", "早").System, Does.Not.Contain("你心里搁着的事"), "without minds a talk is as it was");
        }

        [Test]
        public async Task ADeedMeantForThePlayerFindsThemAndTheWorldDoesIt()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" && ask.Who == "zhou" && ask.Day == 1
                    ? "{\"self\":\"那外乡人帮过我\",\"concerns\":[],\"views\":[],\"day\":[],\"deeds\":[{\"what\":\"塞给外乡人三文钱，谢他帮忙\",\"who\":\"player\",\"at\":\"\",\"from\":\"8:00\"}]}"
                    : ask.Kind == "referee"
                        ? "{\"ok\":true,\"why\":\"钱在他身上\",\"minutes\":5,\"ops\":[{\"op\":\"money\",\"who\":\"zhou\",\"to\":\"player\",\"amount\":3},{\"op\":\"seen\",\"who\":\"player\",\"text\":\"老周把三文钱塞到外乡人手里\"}]}"
                        : Quiet,
            };
            var minds = new MindTown(world, model);
            world.PlayerAt("bakery", At(1, 7));
            world.PlayerDo("greet", "zhou", "", At(1, 7.1));
            world.PlayerAt("square", At(1, 8));
            double before = world.Player.Money;
            await minds.LiveAsync(At(2, 23));
            // The referee is told who the player is and what they have on them.
            var asked = model.Asked.SingleOrDefault(a => a.Kind == "referee");
            Assert.That(asked, Is.Not.Null, "the deed was handed to the referee\n" + string.Join("\n", world.Talks.Where(t => t.A == "zhou").Select(t => $"{LifeLog.Clock(t.Time)} d{LifeWorld.DayOf(t.Time) + 1} {t.Kind} {t.Outcome} {t.B} {t.Place}")));
            Assert.That(asked.User, Does.Contain("对方：外乡人（player）").And.Contain("就在这儿"));
            var deed = world.Talks.Single(t => t.Kind == "deed" && t.A == "zhou");
            Assert.That(deed.B, Is.EqualTo(LifeWorld.PlayerId));
            Assert.That(deed.Problems, Is.Empty, string.Join("；", deed.Problems));
            Assert.That(world.Player.Money, Is.EqualTo(before + 3).Within(.01), "the money is theirs (the day's living aside)");
            // In the player's day, as they tell it.
            Assert.That(world.PlayerDay(1).Any(n => n.Text.Contains("老周塞给我三文钱")), Is.True, string.Join("\n", world.PlayerDay(1).Select(n => n.Text)));
        }
    }
}
