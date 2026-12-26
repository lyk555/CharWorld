using System;
using System.Collections.Generic;
using GenerationGame.Text;
using GenerationGame.WorldCells;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// What one can pick up burns where it lies (Docs/HandledThings_Plan_20261222.md 24): a thing of the scene that burns (a crate, a
    /// basket), once it has been moved from where it was built, is a part of its own in the town's fire (CellFire.AddLoose): in the cell
    /// it lies in, out of every cell while someone holds it, rained on out under the sky. What it weighs is taken out of the part it was
    /// built into, so the house it was carried out of has that much less to burn. Burnt away it is broken (shown no more), and when its
    /// place gets a new one the part is made new. Looked at as each step of the heat begins (the fire is nobody's then); a world with
    /// nothing moved, or no fire, is as it was.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>The town's material a thing's matter (LifeHandleKind.Matter) is, or null for one that is no part of a fire.</summary>
        static string CellMatterOf(string matter)
        {
            switch (matter)
            {
                case "wood": return "wood";
                case "cloth": case "leather": return "cloth";
                case "straw": return "plant_dead";
                default: return null;
            }
        }

        // Its loose part's id, by its name ("thing:" and its id) among the fire's: the same thing keeps the same part, kept and read back.
        [LifeNotSaved] CellFire _looseOf;
        [LifeNotSaved] Dictionary<string, CellPart> _loose;

        const string LooseName = "thing:";

        // The things that burnt away, and when: broken till their place gets a new one, whose part is made new then.
        readonly SortedDictionary<string, double> _burntAway = new SortedDictionary<string, double>(StringComparer.Ordinal);

        Dictionary<string, CellPart> LooseParts()
        {
            if (_looseOf == _fire && _loose != null)
                return _loose;
            _looseOf = _fire;
            _loose = new Dictionary<string, CellPart>(StringComparer.Ordinal);
            foreach (var p in _fire.Parts)
                if (CellFire.IsLoose(p) && p.Name.StartsWith(LooseName, StringComparison.Ordinal))
                    _loose[p.Name.Substring(LooseName.Length)] = p;
            return _loose;
        }

        void SettleThings()
        {
            if (_fire == null || _sceneThings.Count == 0 || Moved.Count == 0 && (_looseOf != _fire ? !HasLoose() : _loose.Count == 0))
                return;
            var loose = LooseParts();
            var ids = new SortedSet<string>(Moved.Keys, StringComparer.Ordinal);
            ids.UnionWith(loose.Keys);
            foreach (string id in ids)
            {
                if (!_sceneThings.TryGetValue(id, out var built))
                    continue;
                Moved.TryGetValue(id, out var m);
                var kind = Town.HandleAs(m?.Kind ?? built.Kind);
                int material = _cellGrid.Materials.IndexOf(CellMatterOf(kind.Matter));
                if (material < 0 || !_cellGrid.Materials[material].Burns)
                    continue;
                loose.TryGetValue(id, out var part);
                if (part == null)
                {
                    // Never moved: it burns as part of where it was built.
                    if (m == null)
                        continue;
                    part = NewLoose(id, built, kind, material, loose);
                    if (part == null)
                        continue;
                }
                TakeFromHome(part);
                if (m != null && m.Holder.Length > 0)
                {
                    _fire.LiftLoose(part.Id);
                    continue;
                }
                // Got anew where it was built after it burnt away (the place's people, H5): whole again.
                if (m == null && _burntAway.Remove(id))
                    _fire.RenewLoose(part.Id, material, Math.Max(.2, kind.Weight));
                double x = m?.X ?? built.X, y = m?.Y ?? built.Y, z = (m?.Z ?? built.Z) + .1;
                if (_cellGrid.CellAt(x, y, z, out int cx, out int cy, out int cz))
                    _fire.MoveLoose(part.Id, cx, cy, cz, (float)x, (float)y, (float)z, _cellGrid.SkyOver(cx, cy, cz) ? .6 : 0);
                // Burnt away where it lay: broken, shown no more (got anew in two days by its place's people).
                // (Burnt into what its material turns into, charcoal, ash: it is not what it was.)
                if ((part.Through || part.Left <= .02 || part.Material != material) && !double.IsNaN(part.Caught) && !_burntAway.ContainsKey(id))
                {
                    _burntAway[id] = Now;
                    if (m == null)
                        Moved[id] = m = new LifeMovedThing { Id = id, Kind = built.Kind, X = built.X, Y = built.Y, Z = built.Z, Place = HomeOf(id)?.Id ?? "" };
                    m.Holder = "";
                    m.Broken = true;
                    m.Since = Now;
                    Note(Now, Tongue.F($"{kind.Name}烧没了"));
                }
            }
        }

        /// <summary>Whether a thing of the scene is alight where it lies (its own part burning).</summary>
        public bool Alight(string id) => _fire != null && _looseOf == _fire && _loose != null && _loose.TryGetValue(id, out var p) && p.Burning;

        bool HasLoose()
        {
            foreach (var p in _fire.Parts)
                if (CellFire.IsLoose(p))
                    return true;
            return false;
        }

        // Its part, the first time it is moved: as much of the part it was built into as it weighs (as wet, as burnt), taken from that.
        CellPart NewLoose(string id, LifeSceneThing built, LifeHandleKind kind, int material, Dictionary<string, CellPart> loose)
        {
            int number = CellFire.LooseIds;
            foreach (var p in loose.Values)
                number = Math.Max(number, p.Id + 1);
            foreach (var p in _fire.Parts)
                if (CellFire.IsLoose(p))
                    number = Math.Max(number, p.Id + 1);
            var home = HomePart(built, material);
            double kilograms = Math.Max(.2, kind.Weight);
            var part = new CellPart
            {
                Id = number, Name = LooseName + id, Material = material, Kilograms = kilograms, Lifted = true,
                Owner = home?.Owner ?? 0, From = home?.Id ?? -1, Mx = (float)built.X, My = (float)built.Y, Mz = (float)built.Z,
            };
            if (home != null)
            {
                part.Took = Math.Min(kilograms, home.Kilograms * .9);
                part.Wet = home.Wet;
                // (Charred with the house it was in.)
                part.Left = Math.Max(0, Math.Min(1, home.Left));
                if (!double.IsNaN(home.Caught))
                    part.Caught = home.Caught;
            }
            _fire.AddLoose(part);
            loose[id] = part;
            return part;
        }

        // The part cut from the town that it was built into: of its object, of its material, in its cell or the nearest beside it; the heaviest.
        CellPart HomePart(LifeSceneThing built, int material)
        {
            if (_cut == null || !_cellGrid.CellAt(built.X, built.Y, built.Z + .1, out int x, out int y, out int z))
                return null;
            CellPart best = null;
            for (int ring = 0; ring <= 1 && best == null; ++ring)
                for (int dz = -ring; dz <= ring; ++dz)
                    for (int dy = -ring; dy <= ring; ++dy)
                        for (int dx = -ring; dx <= ring; ++dx)
                        {
                            if (Math.Max(Math.Abs(dx), Math.Max(Math.Abs(dy), Math.Abs(dz))) != ring || !_cellGrid.Inside(x + dx, y + dy, z + dz))
                                continue;
                            foreach (var p in _fire.In(x + dx, y + dy, z + dz))
                                if (!CellFire.IsLoose(p) && !p.Across && p.Material == material && _cut.OwnerOf(_cut.Parts[p.Id]) == built.Object
                                    && (best == null || p.Kilograms > best.Kilograms || p.Kilograms == best.Kilograms && p.Id < best.Id))
                                    best = p;
                        }
            return best;
        }

        // What it took out of the part it was built into, taken out of that again when that is as it was cut (a world read back, the part
        // cut anew, a house repaired as it was): never twice.
        void TakeFromHome(CellPart part)
        {
            if (part.From < 0 || part.Took <= 0 || part.From >= _cut.Parts.Count)
                return;
            var home = _fire.Part(part.From);
            var cut = _cut.Parts[part.From];
            if (home == null || home.Kilograms != cut.Kilograms || home.Material != cut.Material || !double.IsNaN(home.Caught) || home.Through)
                return;
            home.Kilograms = Math.Max(0, cut.Kilograms - part.Took);
        }
    }
}
