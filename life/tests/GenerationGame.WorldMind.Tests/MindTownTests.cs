using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GenerationGame.WorldLife;
using GenerationGame.WorldMind;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GenerationGame.WorldMind.Tests
{
    /// <summary>The minds over a small town (Docs/SocialSim_Architecture_20261204.md, M1), with a model that answers from a script.</summary>
    public class MindTownTests
    {
        const string Town = @"
life.town{ about = '一座小港镇' }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24}, keeper = 'wang' }
life.spot{ id = 'tavern.t1', place = 'tavern', at = {28, 13, 10}, face = 30 }
life.place{ id = 'smithy', name = '铁匠铺', kind = 'yard', at = {110, -2, 2} }
for i = 1, 3 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h1', about = '年轻渔夫', nature = { social = .2, curious = 0, diligent = .9 } }
life.habit('boy', { { from = 7, at = 'square', doing = 'rest' }, { from = 13, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'smith', name = '老铁', code = 'people/smith', home = 'h2', work = 'smithy', money = 3, nature = { diligent = .9, social = .2, temper = .8 } }
life.habit('smith', { { from = 6, at = 'home', doing = 'eat' }, { from = 7, at = 'work', doing = 'work' }, { from = 19, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'wang', name = '王掌柜', code = 'people/wang', home = 'h3', work = 'tavern', nature = { social = .9 } }
life.habit('wang', { { from = 9, at = 'square', doing = 'walk' }, { from = 11, at = 'tavern.t1', doing = 'work' }, { from = 23.5, at = 'home', doing = 'sleep' } })
life.owes('smith', 'wang', 12, '酒钱')
";

        /// <summary>Answers by a function of the question; counts the calls.</summary>
        sealed class ScriptMind : IMindModel
        {
            public Func<MindAsk, string> Answer;
            public int Calls;
            public readonly List<MindAsk> Asked = new List<MindAsk>();
            public string Name => "script";

            public Task<MindReply> AskAsync(MindAsk ask, CancellationToken cancel)
            {
                lock (Asked)
                {
                    ++Calls;
                    Asked.Add(ask);
                }
                return Task.FromResult(new MindReply { Text = Answer(ask), Model = Name, InputTokens = 100, OutputTokens = 20 });
            }
        }

        // Two who keep to themselves and owe nobody: nothing that matters happens between them.
        const string Quiet = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'smithy', name = '铁匠铺', kind = 'yard', at = {110, -2, 2} }
for i = 1, 2 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h1', nature = { social = 0, curious = 0, diligent = .9 } }
life.habit('boy', { { from = 7, at = 'square', doing = 'rest' }, { from = 13, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'smith', name = '老铁', code = 'people/smith', home = 'h2', work = 'smithy', nature = { diligent = .9, social = 0 } }
life.habit('smith', { { from = 6, at = 'home', doing = 'eat' }, { from = 7, at = 'work', doing = 'work' }, { from = 19, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
";

        static LifeWorld World(ulong seed = 1, string code = Town)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, seed, 4 * LifeWorld.Hour);
        }

        static string Night(string self, string day = null, string views = null, string concerns = null) =>
            "{\"remember\":[],\"self\":\"" + self + "\",\"concerns\":[" + (concerns ?? "") + "],\"views\":[" + (views ?? "") + "],\"plan\":\"\",\"day\":[" + (day ?? "") + "]}";

        static string Said(LifeWorld w) => string.Join("\n", w.Events.Select(e => $"{e.Time:0.###} {e.Kind} {e.Person} {e.Other} {e.Place} {e.Doing} {e.Why}"));

        [Test]
        public async Task ANightsPlanIsTheDayTheWorldLives()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Who == "boy" && ask.Day == 1
                    ? Night("想去酒馆看看", "{\"from\":\"7:00\",\"at\":\"home\",\"doing\":\"rest\",\"why\":\"\"},{\"from\":\"12:00\",\"at\":\"tavern\",\"doing\":\"drink\",\"why\":\"听说那儿热闹\"},{\"from\":\"22:00\",\"at\":\"home\",\"doing\":\"sleep\",\"why\":\"\"}")
                    : Night("照常"),
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day + 12.75 * LifeWorld.Hour);
            Assert.That(world.StateOf("boy").Place, Is.EqualTo("tavern"), minds.Diary(1) + LifeLog.Write(world, 1, 1));
            Assert.That(world.DayPlan("boy", 1).Select(s => s.At), Is.EqualTo(new[] { "home", "tavern", "home" }));
            Assert.That(world.DayPlan("boy", 2), Is.SameAs(world.Town.Person("boy").Habit), "a day not planned goes by the habit");
            Assert.That(minds.Diary(1), Does.Contain("听说那儿热闹").And.Contain("想去酒馆看看"));

            // On the square on the first day (the habit), at the tavern on the second (the plan); the third is the habit again.
            await minds.LiveAsync(2 * LifeWorld.Day + 10 * LifeWorld.Hour);
            Assert.That(world.StateOf("boy").Place, Is.EqualTo("square"));
        }

        [Test]
        public async Task QuietNightsAreNotAskedAndConcernsKeepThemAsked()
        {
            var world = World(1, Quiet);
            var model = new ScriptMind { Answer = ask => ask.Who == "smith" ? Night("想着那块铁", concerns: "\"那块铁还没打好\"") : Night("照常") };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(4 * LifeWorld.Day);
            // The first night both; after that only the smith, who has something on his mind (nothing that matters happens here).
            var nights = model.Asked.Where(a => a.Kind == "night").GroupBy(a => a.Day).ToDictionary(g => g.Key, g => g.Select(a => a.Who).OrderBy(x => x).ToList());
            Assert.That(nights[1], Is.EqualTo(new[] { "boy", "smith" }));
            Assert.That(nights[2], Is.EqualTo(new[] { "smith" }));
            Assert.That(nights[3], Is.EqualTo(new[] { "smith" }));
            Assert.That(minds.Log.Skipped["night, quiet"], Is.EqualTo(2));
            Assert.That(minds.Diary(2), Does.Contain("没想").And.Contain("阿海"));
            Assert.That(minds.Log.CostTable(), Does.Contain("night").And.Contain("没问的"));
        }

        [Test]
        public async Task ANightWritesOnlyWhatIsNotAsUsualAndIsAskedWithoutThinkingFirst()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Who == "wang" ? Night("想去广场坐坐", "{\"from\":\"13:00\",\"to\":\"14:30\",\"at\":\"square\",\"doing\":\"chat\",\"why\":\"散散心\"}") : Night("照常"),
            };
            await new MindTown(world, model).LiveAsync(LifeWorld.Day + 4 * LifeWorld.Hour);
            // His usual day with the one change in it: the work before and after, as usual.
            Assert.That(world.DayPlan("wang", 1).Select(s => s.From + " " + s.At + " " + s.Doing),
                Is.EqualTo(new[] { "9 square walk", "11 tavern.t1 work", "13 square chat", "14.5 tavern.t1 work", "23.5 home sleep" }));
            var night = model.Asked.First(a => a.Kind == "night");
            Assert.That(night.Quick, Is.True, "the night is answered without thinking first");
            Assert.That(night.System, Does.Contain("只写和平常不一样的几段"));
            Assert.That(night.User, Does.Contain("平常的一天："));
        }

        [Test]
        public async Task ALeaningMovesThemALittleAndTheWorldLeavesOutWhatItCannotTake()
        {
            // The same day lived twice, once without a leaning: the night (the small hours, everyone asleep) is the only difference.
            var plain = World();
            await new MindTown(plain, new ScriptMind { Answer = ask => Night("照常") }).LiveAsync(LifeWorld.Day + 4 * LifeWorld.Hour);
            double before = plain.StateOf("wang").Close("smith");
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Who == "wang"
                    ? Night("老铁又赊账", "{\"from\":\"9:00\",\"at\":\"moon\",\"doing\":\"walk\",\"why\":\"\"},{\"from\":\"11:00\",\"at\":\"tavern.t1\",\"doing\":\"dance\",\"why\":\"\"},{\"from\":\"11:30\",\"at\":\"tavern.t1\",\"doing\":\"work\",\"why\":\"开张\"},{\"from\":\"23:30\",\"at\":\"home\",\"doing\":\"sleep\",\"why\":\"\"}",
                        "{\"who\":\"smith\",\"toward\":\"cooler\",\"words\":\"这人欠钱不还\"},{\"who\":\"nobody\",\"toward\":\"closer\",\"words\":\"\"}")
                    : Night("照常"),
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day + 4 * LifeWorld.Hour);
            var bond = world.StateOf("wang").Bonds["smith"];
            Assert.That(bond.Close, Is.EqualTo(before - LifeWorld.RegardStep).Within(1e-9), "one night's leaning moves them one step, however it was said");
            Assert.That(bond.Why, Is.EqualTo("这人欠钱不还"));
            // The walk to the moon left out: his morning before the work goes as usual (his habit's walk on the square).
            Assert.That(world.DayPlan("wang", 1).Select(s => s.At + " " + s.Doing), Is.EqualTo(new[] { "square walk", "tavern.t1 work", "home sleep" }));
            string diary = minds.Diary(1);
            Assert.That(diary, Does.Contain("世界没接的").And.Contain("moon").And.Contain("dance").And.Contain("nobody"));
            Assert.That(diary, Does.Contain("对老铁：远了"));
        }

        [Test]
        public async Task WhatWasAskedIsKeptAndAskedAgainItIsNotAsked()
        {
            int n = 0;
            string Answer(MindAsk ask) => ask.Who == "boy" && ask.Day == 2
                ? Night("第" + n++ + "回", "{\"from\":\"8:00\",\"at\":\"tavern\",\"doing\":\"drink\",\"why\":\"\"},{\"from\":\"22:00\",\"at\":\"home\",\"doing\":\"sleep\",\"why\":\"\"}", concerns: "\"想出海\"")
                : Night("照常", concerns: ask.Who == "boy" ? "\"想出海\"" : "");
            var first = new ScriptMind { Answer = Answer };
            var world1 = World();
            var minds1 = new MindTown(world1, first);
            await minds1.LiveAsync(4 * LifeWorld.Day);
            string folder = TestTemp.Folder("thoughts");
            minds1.Log.Save(folder);
            Assert.That(first.Calls, Is.GreaterThan(3));

            // Lived again with the kept thoughts: nothing asked, the same days, the same answers (the counter would have moved).
            var again = new ScriptMind { Answer = Answer };
            var world2 = World();
            var minds2 = new MindTown(world2, again, MindLog.Load(folder));
            await minds2.LiveAsync(4 * LifeWorld.Day);
            Assert.That(again.Calls, Is.EqualTo(0));
            Assert.That(Said(world2), Is.EqualTo(Said(world1)));
            Assert.That(minds2.Minds["boy"].DayOf(2).Self, Is.EqualTo("第0回"));
            Assert.That(minds2.Log.Thoughts.All(t => t.Reused), Is.True);
        }

        [Test]
        public async Task WhatHappensGoesIntoTheirMindsAndTheQuestionSaysTheWorldsFacts()
        {
            var world = World();
            var model = new ScriptMind { Answer = ask => Night("照常") };
            var minds = new MindTown(world, model);
            world.Advance(9.5 * LifeWorld.Hour);
            Assert.That(world.PlayerDo("chat", "boy", "", world.Now), Is.Not.Null);
            await minds.LiveAsync(LifeWorld.Day + 4 * LifeWorld.Hour);
            Assert.That(minds.Minds["boy"].Memories.Any(m => m.Kind == "talk" && m.Text.Contains("外乡人")), Is.True,
                string.Join("\n", minds.Minds["boy"].Memories.Select(m => m.Text)));

            var smith = model.Asked.First(a => a.Who == "smith" && a.Kind == "night");
            Assert.That(smith.User, Does.Contain("以下以这些为准").And.Contain("他欠 王掌柜（wang）").And.Contain("火气大").And.Contain("干活：铁匠铺"));
            Assert.That(smith.User, Does.Contain("王掌柜向老铁讨"), "what happened to him that day");
            var wang = model.Asked.First(a => a.Who == "wang" && a.Kind == "night");
            Assert.That(wang.User, Does.Contain("老铁（smith）欠他"));
            // The shared text is the same for everyone that night (so it is cached) and names the places and people by id.
            Assert.That(model.Asked.Where(a => a.Kind == "night" && a.Day == 1).Select(a => a.System).Distinct().Count(), Is.EqualTo(1));
            Assert.That(smith.System, Does.Contain("tavern：酒馆").And.Contain("tavern.t1").And.Contain("smith：老铁").And.Contain("一座小港镇"));
            Assert.That(smith.System, Does.Not.Contain("你是"), "the person is written, not played (3.4)");
        }

        [Test]
        public async Task TheMakingInterviewIsTheirVoiceAndTheExamAsksWhatTheRecordsKnow()
        {
            var world = World();
            var minds = new MindTown(world, new StandInMind());
            await minds.VoicesAsync();
            Assert.That(minds.Minds["smith"].Voice, Does.Contain("问：" + MindAsks.VoiceQuestions[0]));
            await minds.LiveAsync(2 * LifeWorld.Day);
            Assert.That(minds.Minds["smith"].Concerns, Is.EqualTo(new[] { "还欠王掌柜的钱" }));

            var items = await MindExam.TakeAsync(minds);
            Assert.That(items.Select(i => i.Who + ":" + i.Question), Is.SupersetOf(new[] { "smith:你现在欠谁的钱？", "wang:镇上谁欠你钱？" }));
            var owes = items.First(i => i.Who == "smith" && i.Question == "你现在欠谁的钱？");
            Assert.That(owes.Right, Is.True, owes.Answer);
            Assert.That(MindExam.Write(minds, items), Does.Contain("采访考试"));
            // An interview goes into no mind and changes nothing.
            int memories = minds.Minds["smith"].Memories.Count;
            string said = Said(world);
            await minds.InterviewAsync("smith", "你最近怎么样？");
            Assert.That(minds.Minds["smith"].Memories.Count, Is.EqualTo(memories));
            Assert.That(Said(world), Is.EqualTo(said));
        }

        [Test]
        public void APlanThatStopsInTheMorningIsFinishedByTheHabit()
        {
            var world = World();
            Assert.That(world.SetDay("boy", 1, new[] { new LifeHabitStep { From = 7, At = "home", Doing = "rest" }, new LifeHabitStep { From = 10, At = "tavern", Doing = "drink" } }, out var left), Is.True);
            Assert.That(left, Is.Empty);
            // The boy's habit after ten: home at 13, asleep at 22.
            Assert.That(world.DayPlan("boy", 1).Select(s => s.From + " " + s.At + " " + s.Doing), Is.EqualTo(new[] { "7 home rest", "10 tavern drink", "13 home rest", "22 home sleep" }));
            world.Advance(LifeWorld.Day + 23 * LifeWorld.Hour);
            Assert.That(world.StateOf("boy").Doing, Is.EqualTo("sleep"));
        }

        [Test]
        public void APlanWrittenFromTheAfternoonIsBegunByTheHabit()
        {
            var world = World();
            // Written from when the work is done (the morning taken as read): the morning goes as usual.
            Assert.That(world.SetDay("boy", 1, new[] { new LifeHabitStep { From = 13.5, At = "tavern", Doing = "drink" }, new LifeHabitStep { From = 21, At = "home", Doing = "sleep" } }, out _), Is.True);
            Assert.That(world.DayPlan("boy", 1).Select(s => s.From + " " + s.At + " " + s.Doing), Is.EqualTo(new[] { "7 square rest", "13.5 tavern drink", "21 home sleep" }));
            world.Advance(LifeWorld.Day + 10 * LifeWorld.Hour);
            Assert.That(world.StateOf("boy").Doing, Is.Not.EqualTo("sleep"), "up and out in the morning, not asleep until the first step");
            // Up a little after the habit: theirs, nothing put before it.
            Assert.That(world.SetDay("boy", 2, new[] { new LifeHabitStep { From = 7.5, At = "home", Doing = "eat" }, new LifeHabitStep { From = 21, At = "home", Doing = "sleep" } }, out _), Is.True);
            Assert.That(world.DayPlan("boy", 2).First().From, Is.EqualTo(7.5));
        }

        [Test]
        public void AnswersAreReadLeniently()
        {
            var a = MindAnswers.Night("好的：\n```json\n{\"self\":\"累\",\"remember\":[\"一件事\",{\"text\":\"两件\",\"weight\":\"0.9\"}],\"views\":[{\"who\":\"x\",\"toward\":\"Closer\"}],\"day\":[{\"from\":7,\"at\":\"a\",\"doing\":\"work\"},{\"from\":\"18:30\",\"at\":\"b\",\"doing\":\"rest\"}]}\n```");
            Assert.That(a.Self, Is.EqualTo("累"));
            Assert.That(a.Remember, Is.EqualTo(new[] { ("一件事", .6), ("两件", .9) }));
            Assert.That(a.Views.Single().Toward, Is.EqualTo(1));
            Assert.That(a.Day.Select(d => d.From), Is.EqualTo(new[] { 7.0, 18.5 }));
            Assert.That(MindAnswers.Night("没有 JSON"), Is.Null);
            Assert.That(MindAnswers.Night("{坏的"), Is.Null);
        }
    }
}
