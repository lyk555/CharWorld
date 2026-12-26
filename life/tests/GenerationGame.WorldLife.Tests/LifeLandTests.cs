using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CharWorld.Life;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// Towns beside each other in one land: what a town tells moved to where it lies and named for it, and what it is told taken back
    /// (Realm); the player going over from one ledger into another (LifeCrossing); one sky over them all (LifeSkyOver).
    /// </summary>
    public class LifeLandTests
    {
        static readonly Realm East = Realm.Of("e1,320,-48");

        static string Out(Realm realm, string what, string value) => realm.Out(what, JToken.Parse(value)).ToString(Newtonsoft.Json.Formatting.None);

        [TestCase("gone", "'p1'", "{'gone':'e1/p1'}")]
        [TestCase("nothing", "'ship'", "{'nothing':'e1/ship'}")]
        [TestCase("person", "{'id':'p1','name':'a','work':'码头'}", "{'person':{'id':'e1/p1','name':'a','work':'码头'}}")]
        [TestCase("body", "{'id':'p1','way':[[1.25,0.0,-2.5],[0.5,1.0,48.0]],'t':[1.0,2.0],'rest':[1.0,.5,2.0],'aboard':'cart','ride':['mare',3.0,4.0]}",
                  "{'body':{'id':'e1/p1','way':[[321.25,0.0,-50.5],[320.5,1.0,0.0]],'t':[1.0,2.0],'rest':[321.0,0.5,-46.0],'aboard':'e1/cart','ride':['e1/mare',3.0,4.0]}}")]
        [TestCase("body", "{'id':'player','way':[],'rest':null}", "{'body':{'id':'player','way':[],'rest':null}}")]
        [TestCase("thing", "{'id':'cup','holder':'player','kind':'cup'}", "{'thing':{'id':'e1/cup','holder':'player','kind':'cup'}}")]
        [TestCase("thing", "{'id':'site:1','raise':{'x':-30.5,'y':1.0,'z':8.0,'fits':[{'kind':'bed','at':[1.0,0.0,2.0]}]}}", "{'thing':{'id':'e1/site:1','raise':{'x':289.5,'y':1.0,'z':-40.0,'fits':[{'kind':'bed','at':[1.0,0.0,2.0]}]}}}")]
        [TestCase("put", "{'id':'cart','way':[[1.0,0.0,1.0]],'t':[5.0],'driver':'p1','rider':'','team':['ox','player']}", "{'put':{'id':'e1/cart','way':[[321.0,0.0,-47.0]],'t':[5.0],'driver':'e1/p1','rider':'','team':['e1/ox','player']}}")]
        [TestCase("talk", "{'a':'p1','b':'player','at':14.5,'lines':[['p1','我在 1,2',14.5,2.0]]}", "{'talk':{'a':'e1/p1','b':'player','at':14.5,'lines':[['e1/p1','我在 1,2',14.5,2.0]]}}")]
        [TestCase("talk", "{'a':'p1','b':'','at':14.5,'lines':[]}", "{'talk':{'a':'e1/p1','b':'','at':14.5,'lines':[]}}")]
        [TestCase("answer", "{'who':'p1','say':'x'}", "{'answer':{'who':'e1/p1','say':'x'}}")]
        [TestCase("choices", "{'who':'p1','all':[{'kind':'buy','detail':'p1'}]}", "{'choices':{'who':'e1/p1','all':[{'kind':'buy','detail':'p1'}]}}")]
        [TestCase("near", "{'at':'在 p1 边上','now':[{'label':'l','do':{'kind':'takething','who':'cup','detail':'cup'}},{'label':'m','stage':'up'}],'more':[{'label':'n','do':{'kind':'sleep','who':'','detail':'1,2,3'}}]}",
                  "{'near':{'at':'在 p1 边上','now':[{'label':'l','do':{'kind':'takething','who':'e1/cup','detail':'cup'}},{'label':'m','stage':'up'}],'more':[{'label':'n','do':{'kind':'sleep','who':'','detail':'1,2,3'}}]}}")]
        [TestCase("aboard", "{'id':'line:1','away':false}", "{'aboard':{'id':'e1/line:1','away':false}}")]
        [TestCase("aboard", "null", "{'aboard':null}")]
        [TestCase("lies", "{'rest':[1.0,.5,2.0],'turn':90.0,'up':[2.0,0.0,-2.5]}", "{'lies':{'rest':[321.0,0.5,-46.0],'turn':90.0,'up':[322.0,0.0,-50.5]}}")]
        [TestCase("lies", "{}", "{'lies':{}}")]
        [TestCase("wild", "[{'species':'deer','x':1.5,'z':2.5}]", "{'wild':[{'species':'deer','x':321.5,'z':-45.5}]}")]
        [TestCase("event", "{'n':1,'who':['p1','player'],'place':'quay','at':[1.0,2.0,3.0],'text':'x'}", "{'event':{'n':1,'who':['e1/p1','player'],'place':'e1/quay','at':[321.0,2.0,-45.0],'text':'x'}}")]
        [TestCase("event", "{'n':1,'who':[],'place':'','at':null}", "{'event':{'n':1,'who':[],'place':'','at':null}}")]
        [TestCase("journal", "{'group':'','all':[{'n':1,'who':['p1'],'place':'','at':null}]}", "{'journal':{'group':'','all':[{'n':1,'who':['e1/p1'],'place':'','at':null}]}}")]
        [TestCase("folk", "[{'id':'p1','at':[1.0,0.0,1.0]},{'id':'p2','at':null}]", "{'folk':[{'id':'e1/p1','at':[321.0,0.0,-47.0]},{'id':'e1/p2','at':null}]}")]
        [TestCase("card", "{'id':'p1','at':[1.0,0.0,1.0],'rows':[['a','b']],'last':[{'who':['p1'],'place':'quay','at':null}]}", "{'card':{'id':'e1/p1','at':[321.0,0.0,-47.0],'rows':[['a','b']],'last':[{'who':['e1/p1'],'place':'e1/quay','at':null}]}}")]
        [TestCase("card", "{'id':'p1','gone':true}", "{'card':{'id':'e1/p1','gone':true}}")]
        // (x, y = -z, up: 48 less of z is 48 more of y.)
        [TestCase("cells", "{'at':[-88,-88,-3],'n':[176,176,40]}", "{'cells':{'at':[232,-40,-3],'n':[176,176,40]},'of':'e1'}")]
        [TestCase("smoke", "{'at':[1,2,3],'lights':[[1.0,2.0,3.0,9.0]]}", "{'smoke':{'at':[1,2,3],'lights':[[321.0,2.0,-45.0,9.0]]},'of':'e1'}")]
        [TestCase("smoke", "null", "{'smoke':null,'of':'e1'}")]
        [TestCase("hearths", "[[1.0,2.0,3.0,.5]]", "{'hearths':[[321.0,2.0,-45.0,0.5]],'of':'e1'}")]
        [TestCase("blazes", "['老锚酒馆']", "{'blazes':['老锚酒馆'],'of':'e1'}")]
        [TestCase("ground", "[[3,'AAAA']]", "{'ground':[[3,'AAAA']],'of':'e1'}")]
        [TestCase("burnt", "{'at':[1,2,3]}", "{'burnt':{'at':[1,2,3]},'of':'e1'}")]
        [TestCase("open", "{'title':'x','now':5.0}", "{'open':{'title':'x','now':5.0},'of':'e1'}")]
        [TestCase("clock", "[1.0,6.0,0]", "{'clock':[1.0,6.0,0]}")]
        [TestCase("came", "5.25", "{'came':5.25}")]
        [TestCase("sheet", "{'place':'quay','rows':[]}", "{'sheet':{'place':'quay','rows':[]}}")]
        public void WhatATownTellsIsMovedAndNamedForTheLand(string what, string value, string told)
        {
            string plain = JToken.Parse(value).ToString(Newtonsoft.Json.Formatting.None);
            var v = JToken.Parse(value);
            Assert.That(East.Out(what, v).ToString(Newtonsoft.Json.Formatting.None), Is.EqualTo(JToken.Parse(told).ToString(Newtonsoft.Json.Formatting.None)));
            Assert.That(v.ToString(Newtonsoft.Json.Formatting.None), Is.EqualTo(plain), "what it was told from is as it was: some of it is kept, and told again");
            Assert.That(Out(new Realm(), what, value), Is.EqualTo("{\"" + what + "\":" + plain + "}"), "the first town's as ever");
        }

        [TestCase("me", "[321.5,0.25,-46.0]", "[1.5,0.25,2.0]")]
        [TestCase("me", "[321.5,0.25,-46.0,1.5,12.0,2]", "[1.5,0.25,2.0,1.5,12.0,2]")]
        [TestCase("me", "null", "null")]
        [TestCase("with", "'e1/p1'", "'p1'")]
        [TestCase("with", "'n1/p1'", "null")]
        [TestCase("with", "'p1'", "null")]
        [TestCase("with", "null", "null")]
        [TestCase("choices", "'e1/p1'", "'p1'")]
        [TestCase("choices", "'n1/p1'", null)]
        [TestCase("card", "'player'", "'player'")]
        [TestCase("say", "{'who':'e1/p1','words':'e1/p1'}", "{'who':'p1','words':'e1/p1'}")]
        [TestCase("say", "{'who':'p1','words':'x'}", null)]
        [TestCase("touch", "{'by':'e1/p1','ride':'w1/cart','beast':'mare','good':{'id':'e1/cup','kind':'cup'},'seat':true}", "{'by':'p1','good':{'id':'cup','kind':'cup'},'seat':true}")]
        [TestCase("touch", "{'held':'e1/cup','good':{'id':'cup','kind':'cup'},'sitting':true}", "{'held':'cup','sitting':true}")]
        [TestCase("do", "{'kind':'sleep','who':'','detail':'320,5,1'}", "{'kind':'sleep','who':'','detail':'320,5,1'}")]
        [TestCase("do", "{'kind':'putthing','who':'e1/cup','detail':'321.50,47.25,0.30,90,'}", "{'kind':'putthing','who':'cup','detail':'1.50,-0.75,0.30,90,'}")]
        [TestCase("do", "{'kind':'breakthing','who':'e1/cup','detail':'cup,321.50,47.25,0.30,'}", "{'kind':'breakthing','who':'cup','detail':'cup,1.50,-0.75,0.30,'}")]
        [TestCase("do", "{'kind':'getdown','who':'','detail':''}", "{'kind':'getdown','who':'','detail':''}")]
        [TestCase("do", "{'kind':'getdown','who':'','detail':'321.5,47,0,90,12'}", "{'kind':'getdown','who':'','detail':'1.5,-1,0,90,12'}")]
        [TestCase("do", "{'kind':'takething','who':'n1/cup','detail':'cup'}", null)]
        [TestCase("do", "{'kind':'usething','who':'e1/cup','detail':'smash,cup,1,2,3,quay'}", "{'kind':'usething','who':'cup','detail':'smash,cup,1,2,3,quay'}")]
        [TestCase("beside", "[[-160,-84,160,84]]", "[[-480,-36,-160,132]]")]
        [TestCase("house", "{'plot':'e1/a','owner':'e1/p1','done':true}", "{'plot':'a','owner':'p1','done':true}")]
        [TestCase("house", "{'plot':'a','owner':'p1'}", null)]
        [TestCase("rate", "2.0", "2.0")]
        [TestCase("follow", "[320.0,6.0]", "[320.0,6.0]")]
        public void WhatItIsToldIsTakenBack(string what, string said, string has)
        {
            Assert.That(East.In(what, JToken.Parse(said))?.ToString(Newtonsoft.Json.Formatting.None), Is.EqualTo(has == null ? null : JToken.Parse(has).ToString(Newtonsoft.Json.Formatting.None)));
        }

        [Test]
        public void NamesOfOtherTownsAreNobodysInTheFirst()
        {
            var home = new Realm();
            string In(string what, string said) => home.In(what, JToken.Parse(said))?.ToString(Newtonsoft.Json.Formatting.None);
            Assert.That(In("do", "{\"kind\":\"putthing\",\"who\":\"cup\",\"detail\":\"321.50,47.25,0.30,90,\"}"), Is.EqualTo("{\"kind\":\"putthing\",\"who\":\"cup\",\"detail\":\"321.50,47.25,0.30,90,\"}"));
            Assert.That(In("do", "{\"kind\":\"takething\",\"who\":\"e1/cup\",\"detail\":\"cup\"}"), Is.Null);
            Assert.That(In("with", "\"e1/p1\""), Is.EqualTo("null"));
            Assert.That(In("say", "{\"who\":\"e1/p1\",\"words\":\"x\"}"), Is.Null);
            Assert.That(In("touch", "{\"by\":\"p1\",\"good\":{\"id\":\"e1/cup\",\"kind\":\"cup\"}}"), Is.EqualTo("{\"by\":\"p1\"}"));
            Assert.That(In("me", "[1.5,0.0,2.0]"), Is.EqualTo("[1.5,0.0,2.0]"));
        }

        // ── the player going over ──

        const string There = @"
life.place{ id = 'inn', name = '客栈', kind = 'tavern', at = {0, 0, 0}, keeper = 'mo' }
life.person{ id = 'mo', name = '阿墨', code = 'people/mo', home = 'inn', work = 'inn', money = 40 }
life.habit('mo', { { from = 0, at = 'work', doing = 'work' } })
life.goods{ id = 'loaf', name = '面包', price = 3, food = true }
life.goods{ id = 'fish', name = '鱼皮', price = 1 }
life.goods{ id = 'salt', name = '盐', price = 1 }
life.make{ who = 'mo', makes = 'salt', per_hour = 1 }
";

        static LifeTown Town(string code)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return town;
        }

        static LifeWorld World(string code) => new LifeWorld(Town(code), 1, 4 * LifeWorld.Hour);

        static string Kept(LifeWorld world)
        {
            var text = new StringWriter();
            world.SaveState(text, null);
            return text.ToString();
        }

        static LifeWorld Again(string code, string kept)
        {
            var town = Town(code);
            var world = LifeWorld.LoadState(town, new StringReader(kept));
            world.TakeTown(town);
            return world;
        }

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        static JObject Carrying(double money, params (string Id, double N)[] stock) => new JObject
        {
            ["n"] = 1, ["money"] = money, ["stock"] = new JObject(stock.Select(s => new JProperty(s.Id, s.N))),
            ["goods"] = new JObject { ["bread"] = new JObject { ["Id"] = "bread", ["Name"] = "面包", ["Price"] = 1.0, ["Food"] = true }, ["fish"] = new JObject { ["Id"] = "fish", ["Name"] = "鱼", ["Price"] = 2.0, ["Food"] = true }, ["salt"] = new JObject { ["Id"] = "salt", ["Name"] = "盐" } },
            ["own"] = new JObject(), ["knows"] = new JObject(), ["body"] = new JObject { ["hunger"] = .4, ["health"] = .9 },
        };

        /// <summary>Lines said twice, late or never, and towns that broke off and are opened as they were last kept: what the player has is in one town, and all there.</summary>
        [Test]
        public void WhatThePlayerHasIsInOneTownWhateverBecomesOfTheLines()
        {
            for (int seed = 1; seed <= 40; ++seed)
            {
                var random = new Random(seed);
                bool Maybe(double p) => random.NextDouble() < p;
                string[] code = { LifeCarryTests.Town, There };
                var town = new[] { World(code[0]), World(code[1]) };
                town[1].PlayerElsewhere();
                town[0].PlayerAt("bakery");
                town[0].PlayerArrives(Carrying(100, ("bread", 3), ("salt", 2)));
                town[1].PlayerGone(1);
                var kept = town.Select(Kept).ToArray();
                long n = 1;
                int at = 0;
                JObject parcel = null;
                var late = new List<(int Town, Action Say)>();
                void Broke(int i) => town[i] = Again(code[i], kept[i]);
                void Said(int i, Action what)
                {
                    what();
                    if (Maybe(.3))
                        what();
                    late.Add((i, what));
                }
                for (int k = 0; k < 12; ++k)
                {
                    int from = at, to = 1 - at;
                    if (Maybe(.2))
                    {
                        // It broke off before its parcel was kept: nothing has happened. (Whatever is told at every opening is told.)
                        town[from].PlayerCrosses(n + 1, out _);
                        if (Maybe(.5))
                            kept[from] = Kept(town[from]);
                        Broke(from);
                        if (parcel != null)
                            town[from].PlayerArrives((JObject)parcel.DeepClone());
                        town[from].PlayerStayed();
                    }
                    ++n;
                    long now = n;
                    var made = town[from].PlayerCrosses(now, out string why, Maybe(.3));
                    Assert.That(why, Is.Empty);
                    if (Maybe(.3))
                        Assert.That(town[from].PlayerCrosses(now, out _).ToString(), Is.EqualTo(made.ToString()), "said again, the same");
                    // (From here on it is so: it has been written down.)
                    parcel = (JObject)made.DeepClone();
                    var told = parcel;
                    at = to;
                    if (Maybe(.3))
                        Broke(from);
                    Said(from, () => { if (town[from].PlayerGone(now)) kept[from] = Kept(town[from]); });
                    Said(to, () => { if (town[to].PlayerArrives((JObject)told.DeepClone())) kept[to] = Kept(town[to]); });
                    if (Maybe(.3))
                    {
                        Broke(to);
                        town[to].PlayerArrives((JObject)told.DeepClone());
                    }
                    foreach (var (_, say) in late.Where(_ => Maybe(.3)).ToList())
                        say();
                    string where = $"seed {seed}, crossing {n}";
                    Assert.That(town[at].Player.Money, Is.EqualTo(100), where);
                    Assert.That(town[at].Player.Stock.Values.Sum(), Is.EqualTo(5), where);
                    Assert.That((town[1 - at].Player.Money, town[1 - at].Player.Stock.Count), Is.EqualTo((0, 0)), where);
                    Assert.That((town[at].PlayerNowhere, town[1 - at].PlayerNowhere), Is.EqualTo((false, true)), where);
                    Assert.That((town[at].PlayerCrossed, town[1 - at].PlayerCrossed), Is.EqualTo((n, n)), where);
                }
            }
        }

        [Test]
        public void WhatTheyCarryIsTheSameGoodsThereOrComesToBeThere()
        {
            var world = World(There);
            world.PlayerElsewhere();
            Assert.That(world.PlayerArrives(Carrying(7.5, ("bread", 2), ("fish", 3), ("salt", 1), ("moon", 4))), Is.True);
            var stock = world.Player.Stock;
            Assert.That(stock["loaf"], Is.EqualTo(2), "bread by another id");
            Assert.That(stock["salt"], Is.EqualTo(1));
            Assert.That(stock.Keys.Single(k => world.Goods(k)?.Name == "鱼"), Is.EqualTo("fish.2"), "their fish is skins");
            Assert.That(world.Goods("moon").Name, Is.EqualTo("moon"), "nobody said what it is");
            Assert.That((world.Player.Money, Math.Round(world.PlayerHunger, 3), world.Player.Health), Is.EqualTo((7.5, .4, .9)));
            // It is food there too, and nothing there stumbles over goods that nobody said the uses of; so after it was kept.
            world = Again(There, Kept(world));
            world.PlayerAt("inn");
            Assert.That(world.PlayerChoices("mo"), Is.Not.Empty);
            world.PlayerDo(LifeWorld.EatDeed, "");
            Assert.That(world.PlayerHunger, Is.LessThan(.1));
            Assert.DoesNotThrow(() => world.Advance(At(3, 12)));
            Assert.That(world.PlayerCrosses(2, out _)["goods"]["fish.2"]["Name"].ToString(), Is.EqualTo("鱼"));
        }

        [Test]
        public void WhileTheyAreInAnotherTownNobodyReckonsWithThem()
        {
            var world = World(LifeCarryTests.Town);
            world.PlayerAt("bakery");
            world.Advance(At(1, 9));
            world.PlayerDo(LifeWorld.SleepDeed, "");
            Assert.That(world.PlayerResting, Is.True);
            double hunger = world.PlayerHunger, money = world.Player.Money;
            var parcel = world.PlayerCrosses(1, out string why);
            Assert.That(why, Is.Empty);
            Assert.That(((double)parcel["money"], (double)parcel["body"]["hunger"]), Is.EqualTo((money, hunger)));
            Assert.That((world.PlayerResting, world.PlayerPlace, world.PlayerLives), Is.EqualTo((false, "", false)));
            // Days go by before it is said that they arrived: a day's living is not paid here.
            world.Advance(At(4, 9));
            Assert.That(world.Player.Money, Is.EqualTo(money));
            Assert.That(JToken.DeepEquals(world.PlayerCrosses(1, out _), parcel), Is.True);
            Assert.That(world.PlayerGone(1), Is.True);
            Assert.That(world.PlayerCrosses(2, out why), Is.Null);
            Assert.That(why, Is.Not.Empty);
            world.Advance(At(6, 9));
            parcel["n"] = 2;
            Assert.That(world.PlayerArrives(parcel), Is.True);
            Assert.That((world.Player.Money, world.PlayerHunger), Is.EqualTo((money, hunger)), "as they left: the days here were not theirs");
        }

        [Test]
        public void ADayIsPaidForOnceThoughItEndsInTheOneTownAfterTheOther()
        {
            LifeWorld here = World(LifeCarryTests.Town), there = World(LifeCarryTests.Town);
            here.PlayerAt("bakery");
            there.PlayerElsewhere();
            double money = here.Player.Money, midnight = At(3, 0);
            here.Advance(midnight + 2);
            there.Advance(midnight - 5);
            double paid = money - here.Player.Money;
            Assert.That(paid, Is.GreaterThan(0));
            there.PlayerArrives(here.PlayerCrosses(1, out _));
            there.Advance(At(3, 12));
            Assert.That(there.Player.Money, Is.EqualTo(money - paid), "two days, paid where they were");
            there.Advance(At(4, 1));
            Assert.That(there.Player.Money, Is.EqualTo(money - paid * 1.5), "and the third here");
        }

        [Test]
        public void OnATramTheyCannotGoOverAndWithATownThatStandsStillTheyLeaveItAll()
        {
            var world = World(@"
life.place{ id = 'a', name = '东站', kind = 'square', at = {0, 0, 0} }
life.place{ id = 'b', name = '西站', kind = 'square', at = {300, 0, 0} }
life.place{ id = 'h1', name = '王家', kind = 'home', at = {10, 20, 0}, inside = true }
life.person{ id = 'wang', name = '老王', code = 'people/wang', home = 'h1' }
life.habit('wang', { { from = 0, at = 'home', doing = 'home' } })
life.line{ id = 'tram', vehicle = 'tram', name = '电车', stops = {'a', 'b'}, hours = {8}, stays = 5, fare = 1 }
");
            world.PlayerAt("a");
            world.Advance(8 * LifeWorld.Hour + LifeWorld.Minute);
            world.PlayerDo(LifeWorld.TakeThingDeed, "cup@1", "cup");
            Assert.That(world.HeldBy(LifeWorld.PlayerId), Is.Not.Null);
            world.PlayerDo(LifeWorld.BoardDeed, "line:tram");
            string before = Kept(world);
            Assert.That(world.PlayerCrosses(1, out string why), Is.Null);
            Assert.That(why, Does.Contain("电车"));
            Assert.That(Kept(world), Is.EqualTo(before), "nothing has changed");
            world = Again(LifeCarryTests.Town, Kept(World(LifeCarryTests.Town)));
            world.PlayerDo(LifeWorld.TakeThingDeed, "cup@1", "cup");
            Assert.That(world.PlayerCrosses(1, out why, true), Is.Not.Null);
            Assert.That((world.HeldBy(LifeWorld.PlayerId), world.Moved["cup@1"].Holder), Is.EqualTo(((LifeMovedThing)null, "")), "it lies there");
        }

        [Test]
        public void ATownNobodyWentOverFromIsKeptAsEver()
        {
            var world = World(LifeCarryTests.Town);
            world.PlayerAt("bakery");
            world.Advance(At(2, 9));
            Assert.That(Kept(world), Does.Not.Contain("crossed").And.Not.Contain("nowhere"));
        }

        // ── the sky ──

        [Test]
        public void TheSkyIsTheFirstTowns()
        {
            string Sky(string more) => LifeCarryTests.Town + "life.calendar{ week = 7, rest = 7, season = 7, starts = 'autumn' }\nlife.weather{ clear = .3, cloudy = .3, rain = .3, storm = .1, lasts = 6, warmth = { spring = 6, winter = -3 }, winter = { clear = .2, cloudy = .4, rain = .3, storm = .1 }" + more + " }";
            var home = World(Sky(""));
            home.Advance(At(5, 12));
            // Its climate was another before; what was drawn stays drawn.
            home.TakeTown(Town(Sky("").Replace("rain = .3, storm = .1, lasts = 6", "rain = .6, storm = .3, lasts = 9")));
            home.Happen("weather", new LifeHappening { Who = "storm", Days = 1 }, out string problem);
            Assert.That(problem, Is.Empty);
            home.Advance(At(5, 14));
            string text = home.SkyOver().Text(true);
            var sky = LifeSkyOver.Read(text);
            Assert.That(sky.Text(true), Is.EqualTo(text), "read and written again, the same");
            var town = Town(There + "life.weather{ clear = 1 }");
            sky.Into(town);
            var region = new LifeWorld(town, 1, At(5, 4));
            region.TakeSky(sky);
            for (double t = home.Now; t < At(40, 0); t += 3 * LifeWorld.Hour)
            {
                home.Advance(t);
                region.Advance(t);
                Assert.That(Newtonsoft.Json.JsonConvert.SerializeObject((region.WeatherAt(t), region.SkyShown(t), region.SeasonShown(t))), Is.EqualTo(Newtonsoft.Json.JsonConvert.SerializeObject((home.WeatherAt(t), home.SkyShown(t), home.SeasonShown(t)))), LifeLog.Clock(t));
            }
        }
    }
}
