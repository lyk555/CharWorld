using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    // Where the player lies while they sleep: in a bed of the house they have a bunk in, as those who live there do, else where they are.

    sealed partial class Bodies
    {
        // The bed the player is in: nobody else's meanwhile.
        Fitting _yours;
        public bool Abed => _yours != null;

        /// <summary>
        /// A bed of a building for the player, who is at a point (null: none is free): one nobody there has as their own if there is one,
        /// the one they stand by, else a narrow one (the wide one is the keeper's), from the end those who live there do not begin at.
        /// </summary>
        public Fitting LieDown(string building, double[] at)
        {
            GetUp();
            var beds = building.Length > 0 && _built.In.TryGetValue(building, out var there) ? Enumerable.Reverse(there) : new List<Fitting>();
            _yours = beds.Where(f => f.Kind == "bed" && Free(f, LifeWorld.PlayerId) && Stand(f) != null)
                .OrderBy(f => _beds.ContainsValue(f.Key) ? 1 : 0).ThenBy(f => at != null && Far(Stand(f), at) < 1.5 && Math.Abs(Stand(f)[2] - at[2]) < 1 ? 0 : 1).ThenBy(f => Math.Round(f.Width, 1)).FirstOrDefault();
            if (_yours != null)
                _taken[_yours.Key] = LifeWorld.PlayerId;
            return _yours;
        }

        public void GetUp()
        {
            if (_yours != null)
                _taken.Remove(_yours.Key);
            _yours = null;
        }

        /// <summary>For the picture: where their weight rests and which way they lie, and where they stand when they get up.</summary>
        public JObject Lies(Fitting bed) => new JObject { ["rest"] = P(bed.At), ["turn"] = Math.Round(Frame.Turn(bed.Face), 0), ["up"] = P(Stand(bed)) };
    }

    sealed partial class Session
    {
        bool _asleep;
        Fitting _bed;

        // Before the others there are given their beds: opened again while all sleep, one is the player's still (who lay in which is not kept).
        void Abed(LifeWorld world)
        {
            if (world.Player.Doing != "sleep")
                Bodies.GetUp();
            else if (!Bodies.Abed && !_asleep && world.PlayerSleepsWell)
                LieDown(world, _me ?? _stood);
        }

        Fitting LieDown(LifeWorld world, double[] at) => Bodies.LieDown(world.Town.Place(world.PlayerPlace)?.Building ?? "", at);

        /// <summary>The player lies down to sleep, or is up again: the picture is told where (nothing said of it: where they are; null: they are up).</summary>
        void Asleep(LifeWorld world, bool all)
        {
            // (Opened again while they slept, the picture first has to say where they are.)
            var at = _me ?? _stood;
            bool asleep = world.Player.Doing == "sleep" && !world.PlayerAway && at != null;
            if (!all && asleep == _asleep)
                return;
            if (asleep != _asleep)
                _bed = asleep && world.PlayerSleepsWell ? LieDown(world, at) : null;
            _asleep = asleep;
            Tell("lies", !asleep ? null : _bed == null ? new JObject() : Bodies.Lies(_bed));
        }
    }
}
