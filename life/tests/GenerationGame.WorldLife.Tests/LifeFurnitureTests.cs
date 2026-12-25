using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// The furniture the scene's code says (Docs/WorldPhysics_Plan_20261210.md 4.3; LifeFurniture): read from a kept answer, a place's
    /// pieces (its building's, or the stalls round a market), and where the goods lie on them: what is sold on the counter, the rest
    /// kept, what does not fit on the floor, sacks on the floor, firewood by the hearth.
    /// </summary>
    public class LifeFurnitureTests
    {
        // The carrying town's bakery and homes, with a market where two sell.
        const string Town = LifeCarryTests.Town + @"
life.place{ id = 'market', name = '市场', kind = 'market', at = {30, 0, 5} }
life.spot{ id = 'market.a', place = 'market', at = {24, 0, 5}, face = 0 }
life.spot{ id = 'market.b', place = 'market', at = {36, 0, 5}, face = 180 }
life.goods{ id = 'veg', name = '菜', price = 1, food = true }
life.person{ id = 'cai', name = '菜婆', code = 'people/cai', home = 'h2', work = 'market', money = 10 }
life.habit('cai', { { from = 6, at = 'market.b', doing = 'work' }, { from = 13, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'xiu', name = '阿秀', code = 'people/xiu', home = 'h3', work = 'market', money = 10 }
life.habit('xiu', { { from = 6, at = 'market.a', doing = 'work' }, { from = 13, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.trade{ who = 'cai', sells = { 'veg' }, keep = { veg = 20 } }
life.trade{ who = 'xiu', sells = { 'fish' }, keep = { fish = 20 } }
life.goods{ id = 'wood', name = '柴', price = .5, fuel = true, size = 'armful', per = 2 }
life.larder('h1', { bread = 4, wood = 10 })
";

        // The bakery (in house.baker), a home (house.h1), a stall at each end of the market, one in the bakery's building that is outside.
        const string Answer = @"{ ""words"": ""..."", ""answer"": [
  { ""building"": ""house.baker"", ""kind"": ""counter"", ""at"": [0, -40.5, 6], ""facing"": -90, ""size"": [2, 1, 0.95] },
  { ""building"": ""house.baker"", ""kind"": ""shelf"", ""at"": [2, -38, 6], ""facing"": 180, ""size"": [1.2, 0.32, 1.8] },
  { ""building"": ""house.baker"", ""kind"": ""barrel"", ""at"": [0, -43, 6], ""facing"": 0, ""size"": [0.6, 0.6, 0.85], ""outside"": true },
  { ""building"": ""house.h1"", ""kind"": ""chest"", ""at"": [-50, 11, 15], ""facing"": 0, ""size"": [0.9, 0.5, 0.5] },
  { ""building"": ""house.h1"", ""kind"": ""hearth"", ""at"": [-52, 11, 15], ""facing"": 0, ""size"": [0.9, 0.6, 1] },
  { ""building"": ""house.h1"", ""kind"": ""bed"", ""at"": [-51, 13, 18], ""facing"": 90, ""size"": [1, 2, 0.55] },
  { ""building"": ""market.stalls.1"", ""kind"": ""stall"", ""at"": [23, 1, 5], ""facing"": 0, ""size"": [3, 1.5, 0.88] },
  { ""building"": ""market.stalls.2"", ""kind"": ""stall"", ""at"": [37, 1, 5], ""facing"": 180, ""size"": [3, 1.5, 0.88] },
  { ""building"": ""market.stalls.3"", ""kind"": ""stall"", ""at"": [80, 1, 5], ""facing"": 180, ""size"": [3, 1.5, 0.88] },
  { ""building"": ""house.baker"", ""kind"": ""throne"", ""at"": [1, -40, 6] },
  { ""building"": ""house.baker"", ""kind"": ""shelf"" }
] }";

        static LifeWorld World()
        {
            string code = Town.Replace("life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {0, -40, 6}, open = {5, 20}, keeper = 'zhou' }",
                    "life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {0, -40, 6}, open = {5, 20}, keeper = 'zhou', building = 'house.baker' }")
                .Replace("for i = 1, 3 do life.place{ id = 'h' .. i, name = '家' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end",
                    "for i = 1, 3 do life.place{ id = 'h' .. i, name = '家' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true, building = 'house.h' .. i } end");
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            town.TakeFurniture(LifeFurniture.Read(Answer));
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour);
        }

        [Test]
        public void TheAnswerIsReadAndEachPlaceHasItsPieces()
        {
            var pieces = LifeFurniture.Read(Answer);
            Assert.That(pieces.Count, Is.EqualTo(9), "a kind the program does not know, a piece with no point: passed over");
            Assert.That(pieces.Single(p => p.Kind == "barrel").Outside, Is.True);
            Assert.That(LifeFurniture.Read("not json"), Is.Empty);
            var world = World();
            var town = world.Town;
            Assert.That(town.FurnitureOf(town.Place("bakery")).Select(p => p.Kind), Is.EquivalentTo(new[] { "counter", "shelf", "barrel" }), "its building's");
            Assert.That(town.FurnitureOf(town.Place("market")).Select(p => p.Building), Is.EquivalentTo(new[] { "market.stalls.1", "market.stalls.2" }),
                "the stalls within 15 m of an open place");
            Assert.That(town.FurnitureOf(town.Place("quay")), Is.Empty);
        }

        [Test]
        public void WhatIsSoldLiesOnTheCounterTheRestIsKeptOrOnTheFloor()
        {
            var world = World();
            string Of(string place, string goods) => string.Join(", ", world.Laid(place).Where(x => x.Goods == goods)
                .Select(x => $"{x.Piece?.Kind ?? "floor"} {x.Count:0}"));
            // The baker's bread on the counter (inside, not the barrel by the door); his flour, sacks, on the floor.
            Assert.That(Of("bakery", "bread"), Does.StartWith("counter"), world.LaidWords("bakery"));
            Assert.That(Of("bakery", "flour"), Is.EqualTo("floor 42"), world.LaidWords("bakery"));
            // A home: food in the chest, firewood by the hearth.
            Assert.That(Of("h1", "bread"), Is.EqualTo("chest 4"));
            Assert.That(Of("h1", "wood"), Is.EqualTo("hearth 10"));
            // Two at the market, each at the stall nearest where they stand.
            var market = world.Laid("market");
            Assert.That(market.Single(x => x.Owner == "xiu").Piece.Building, Is.EqualTo("market.stalls.1"), world.LaidWords("market"));
            Assert.That(market.Single(x => x.Owner == "cai").Piece.Building, Is.EqualTo("market.stalls.2"));
            Assert.That(world.LaidWords("bakery"), Does.Contain("柜台：面包").And.Contain("地上：面粉"));
        }

        [Test]
        public void MoreThanACounterHoldsGoesOnTheShelfThenTheFloor()
        {
            var world = World();
            world.StateOf("zhou").Stock["bread"] = 400;
            var bread = world.Laid("bakery").Where(x => x.Goods == "bread").ToList();
            // A counter of 2 × 1 m holds 0.6 m³ (150 loaves at 4 litres), the shelf 0.35 m³ (86), the rest on the floor.
            Assert.That(bread.Select(x => x.Piece?.Kind ?? "floor"), Is.EqualTo(new[] { "counter", "shelf", "floor" }), world.LaidWords("bakery"));
            Assert.That(bread.Sum(x => x.Count), Is.EqualTo(400).Within(1e-6));
            Assert.That(bread[0].Count, Is.EqualTo(150).Within(1));
        }
    }
}
