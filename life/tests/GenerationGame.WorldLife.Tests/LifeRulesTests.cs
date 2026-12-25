using System.Linq;
using GenerationGame.WorldCells;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>A world's own rules as numbers (LifeRules): read, written, held to their ranges; what they mean to the physics.</summary>
    public class LifeRulesTests
    {
        [Test]
        public void OnlyWhatDiffersIsKeptAndItReadsBack()
        {
            Assert.That(JObject.Parse(LifeRules.Usual.Write()).Count, Is.EqualTo(0));
            var rules = LifeRules.Read("{ laws: { flame: 1200, heat_rises: -1, rain_mm: 4 }, matters: [ { id: 'wood', ignites: 5001 }, { id: 'reed', like: 'plant', name: '芦苇', becomes: [ { when: 'night', into: 'ash' }, { when: 'beside', beside: 'water', into: '' } ] } ] }");
            Assert.That(rules.Notes, Is.Empty);
            Assert.That((rules[LifeRules.Flame], rules.Changed(LifeRules.RainMm), rules.Same), Is.EqualTo((1200, false, false)));
            var again = LifeRules.Read(rules.Write());
            Assert.That(again.Write(), Is.EqualTo(rules.Write()));
            Assert.That(JObject.Parse(again.Write())["laws"]["rain_mm"], Is.Null, "as usual: not said");
            var table = again.Materials("[ { \"id\": \"reed\", \"name\": \"苇子\", \"like\": \"cloth\" }, { \"id\": \"glowstone\", \"like\": \"stone\", \"about\": \"发光的石头\" } ]");
            Assert.That((table.Of("wood").Burns, table.Of("plant").Burns), Is.EqualTo((false, true)));
            Assert.That((table.Of("reed").Name, table.Of("reed").Turns, table.Of("glowstone").Turns), Is.EqualTo(("芦苇", true, false)));
            Assert.That(table.CutBy, Is.Not.Empty);
            Assert.That(LifeRules.Usual.Materials("").CutBy, Is.Empty, "cells cut without rules stay good");
        }

        [Test]
        public void WhatMakesNoSenseIsHeldAndSaid()
        {
            var rules = LifeRules.Read("{ laws: { flame: 99999, luck: 2, dries: 'fast' }, matters: [ { id: 'wood', colour: 3, becomes: [ { when: 'never', into: 'ash' } ] }, { like: 'wood' } ] }");
            Assert.That(rules[LifeRules.Flame], Is.EqualTo(3000));
            Assert.That(rules[LifeRules.Dries], Is.EqualTo(1));
            Assert.That(rules.Notes, Has.Count.EqualTo(6).And.Some.Contains("luck").And.Some.Contains("0..3000".Substring(3)).And.Some.Contains("colour").And.Some.Contains("never"));
            rules.SetLaw("flame", "usual");
            Assert.That(rules.Changed(LifeRules.Flame), Is.False);
        }

        [Test]
        public void TheUsualRulesAreThePhysicsAsItWas()
        {
            // (Each number through the rules comes out the very number the physics has by itself.)
            var rules = LifeRules.Usual;
            Assert.That(JToken.DeepEquals(JObject.FromObject(rules.Into(new CellFireOptions())), JObject.FromObject(new CellFireOptions())));
            Assert.That(JToken.DeepEquals(JObject.FromObject(rules.Into(new CellSmokeOptions())), JObject.FromObject(new CellSmokeOptions())));
            Assert.That(JToken.DeepEquals(JObject.FromObject(rules.Into(new CellWaterOptions())), JObject.FromObject(new CellWaterOptions())));
            Assert.That(JToken.DeepEquals(JObject.FromObject(rules.Into(new CellHeatOptions())), JObject.FromObject(new CellHeatOptions())));
        }
    }
}
