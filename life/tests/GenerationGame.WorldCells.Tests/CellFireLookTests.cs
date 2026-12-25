using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldCells;
using NUnit.Framework;

namespace GenerationGame.WorldCells.Tests
{
    /// <summary>How a fire looks for the picture (Docs/WorldPhysics_Plan_20261210.md 7.9): each face what stood on it has become.</summary>
    public class CellFireLookTests
    {
        static (float[] Positions, uint[] Indices) Box(double x0, double y0, double z0, double x1, double y1, double z1)
        {
            var p = new List<float>();
            foreach (var (x, y, z) in new[] { (x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1) })
            {
                p.Add((float)x);
                p.Add((float)y);
                p.Add((float)z);
            }
            uint[] i = { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6, 1, 2, 6, 1, 6, 5, 3, 0, 4, 3, 4, 7 };
            return (p.ToArray(), i);
        }

        static void Add(CellCutter cutter, (float[] Positions, uint[] Indices) mesh, int material, int owner) =>
            cutter.Add(mesh.Positions, mesh.Indices, 0, mesh.Indices.Length, material, owner);

        [Test]
        public void AChimneySmokesOverTheRoof_DrawnAsAPlumeNotInTheFiresVolume()
        {
            var m = CellMaterials.Common();
            var cutter = new CellCutter();
            Add(cutter, Box(0, 0, 0, 16, 16, 1), m.IndexOf("earth"), 0);
            var grid = cutter.Cut(m, 0, 0, 0, 16, 16, 24);
            var heat = new CellHeat(grid);
            var fire = new CellFire(grid, heat, cutter.CutParts(grid, new List<CellRest>()), null, new List<CellRest>());
            fire.SetChimney("hearth.a", 8, 8, 5, .08);
            fire.SetChimney("hearth.b", 3, 3, 5, 0);
            fire.Step(1800, 10, 0);
            double at = fire.Smoke.At(8, 8, 5), up = fire.Smoke.At(8, 8, 10), cold = fire.Smoke.At(3, 3, 6);
            TestContext.Out.WriteLine($"half an hour: at the top {at:0.000}, five metres up {up:0.000}, the cold one {cold:0.000}");
            Assert.That(at, Is.GreaterThan(.015), "smoke where it comes out");
            Assert.That(up, Is.GreaterThan(.003).And.LessThan(at), "a column going up, thinner");
            Assert.That(cold, Is.EqualTo(0), "a hearth out gives none");
            Assert.That(CellFireLook.Field(fire, grid, heat), Is.Null, "no fire: no volume for it (the town's chimneys would make it the whole town)");
            var plumes = CellFireLook.Plumes(fire, grid);
            Assert.That(plumes.Count, Is.EqualTo(1));
            Assert.That(plumes.Corners[0], Is.EqualTo((8 - CellFireLook.PlumeWide / 2, 8 - CellFireLook.PlumeWide / 2, 4)), "still air: round the chimney");
            Assert.That(plumes.Cells.Length, Is.EqualTo((CellFireLook.PlumeWide + 1) * CellFireLook.PlumeWide * CellFireLook.PlumeHigh));
            Assert.That(plumes.Cells.Max(), Is.GreaterThan((byte)10));
        }

        [Test]
        public void WhatBurntIsCharredThenGoneOnTheFaceItStoodOn_AndFallenRoofsAreGone()
        {
            var m = CellMaterials.Common();
            var cutter = new CellCutter();
            Add(cutter, Box(0, 0, 0, 12, 8, 1), m.IndexOf("earth"), 0);                         // the ground
            Add(cutter, Box(3.99, 2, 1, 4.01, 4, 3), m.IndexOf("wood"), 1);                      // a board on the faces between x 3 and 4
            Add(cutter, Box(7.85, 0, 1, 8.15, 8, 4), m.IndexOf("stone"), 2);                     // a stone wall between x 7 and 8
            Add(cutter, Box(6.2, 5.4, 2.3, 7.85, 5.6, 2.5), m.IndexOf("wood"), 3);              // a beam's end in it, from the west
            Add(cutter, Box(9, 2, 3.9, 11, 4, 3.95), m.IndexOf("ceramic"), 4);                   // tiles between z 3 and 4
            for (int i = 0; i < 2; ++i)
                Add(cutter, Box(9.4 + i, 2, 3.75, 9.6 + i, 4, 3.9), m.IndexOf("wood"), 5 + i);    // on rafters
            var grid = cutter.Cut(m, 0, 0, 0, 12, 8, 6);
            var rests = new List<CellRest>();
            var parts = cutter.CutParts(grid, rests);
            var heat = new CellHeat(grid);
            var fire = new CellFire(grid, heat, parts, null, rests);
            Assert.That(CellFireLook.Of(fire, grid, heat), Is.Null, "nothing has burnt: nothing to show");
            Assert.That(rests, Is.Not.Empty);

            foreach (var p in fire.Parts.Where(p => p.Owner == 1 || p.Owner == 3 || p.Owner >= 5))
                fire.Light(p.Id);
            fire.Step(60, 10, 0);
            var early = CellFireLook.Of(fire, grid, heat);
            byte board = early.FaceOf(3, 2, 1, CellFace.East);
            TestContext.Out.WriteLine($"a minute in: board {board}, soot {early.SootOf(3, 2, 1)}, glow {early.GlowOf(3, 2, 1)}; {CellFireLook.Flames(fire, grid, heat).Count} flames");
            Assert.That(board, Is.InRange((int)(.4 * CellFireLook.Charred), (int)CellFireLook.Charred), "caught: charred, not gone");
            Assert.That(early.FaceOf(3, 2, 1, CellFace.North), Is.EqualTo(CellFireLook.Untouched), "only the face it stands on");
            Assert.That(early.SootOf(3, 2, 1), Is.GreaterThan(0));
            Assert.That(early.SootOf(4, 2, 1), Is.GreaterThan(0), "a wall's both sides");
            var flames = CellFireLook.Flames(fire, grid, heat);
            Assert.That(flames, Is.Not.Empty);
            Assert.That(flames.All(f => f.Power > 0), Is.True);
            Assert.That(flames.Any(f => f.X > 3.9 && f.X < 4.1 && f.Y > 2 && f.Y < 4), Is.True, "a flame on the board");
            Assert.That(flames.Where(f => f.X < 5).All(f => f.Room > 2), Is.True, "nothing over the board: room to rise");
            // Under the tiles the rafters' flames have no room; at their ends, on the roof's edge, they lick up outside.
            var underTiles = flames.Where(f => f.X > 9 && f.X < 11 && f.Y > 2.1 && f.Y < 3.9).ToList();
            Assert.That(underTiles, Is.Not.Empty);
            Assert.That(underTiles.All(f => f.Room < 1), Is.True, "under the tiles: no room over the rafters' flames");
            Assert.That(flames.Where(f => f.X > 9 && f.X < 11 && f.Y > 3.95).All(f => f.Room > 2), Is.True, "out at the eaves there is");

            // The volume the picture marches through: flame on the half cells where the board burns (both sides of it, no further),
            // carried up into the open air over it, less each half metre, and none over the tiles (still shut); smoke where there is
            // smoke; the box round them both.
            var v = CellFireLook.Field(fire, grid, heat);
            Assert.That(v, Is.Not.Null);
            Assert.That(v.Flame, Is.Not.Empty);
            int Half(double metres, double origin) => (int)Math.Floor((metres - origin) / (grid.Size / 2));
            byte F(int hx, int hy, int hz, int k) =>
                hx < v.FX0 || hy < v.FY0 || hz < v.FZ0 || hx >= v.FX0 + v.FNx || hy >= v.FY0 + v.FNy || hz >= v.FZ0 + v.FNz ? (byte)0
                    : v.Flame[(((hz - v.FZ0) * v.FNy + (hy - v.FY0)) * v.FNx + (hx - v.FX0)) * 2 + k];
            var boardFlame = flames.First(f => f.X > 3.9 && f.X < 4.1);
            int bx = Half(boardFlame.X, grid.X0), by = Half(boardFlame.Y, grid.Y0), bz = Half(boardFlame.Z, grid.Z0);
            TestContext.Out.WriteLine($"flame {v.FNx}×{v.FNy}×{v.FNz} at {v.FX0},{v.FY0},{v.FZ0}; across the board: {string.Join(" ", Enumerable.Range(bx - 3, 7).Select(x => F(x, by, bz, 0)))}; over it: {string.Join(" ", Enumerable.Range(bz, 8).Select(z => F(bx, by, z, 0)))}");
            Assert.That(F(bx, by, bz, 0), Is.GreaterThan(0), "flame where the board burns");
            // (A metre off, a little: the board's slivers either side of the face are cut as parts of their own cells.)
            Assert.That(F(bx - 2, by, bz, 0), Is.LessThan(F(bx, by, bz, 0) / 4), "little a metre off the board");
            Assert.That(F(bx + 2, by, bz, 0), Is.LessThan(F(bx, by, bz, 0) / 4), "on either side");
            Assert.That(F(bx - 3, by, bz, 0) + F(bx + 3, by, bz, 0), Is.EqualTo(0), "none a metre and a half off");
            int top = bz;
            while (F(bx, by, top + 1, 1) == 0 && F(bx, by, top + 1, 0) > 0)
                ++top;
            Assert.That(F(bx, by, top, 1), Is.EqualTo(0), "where the board burns is the flame's foot");
            Assert.That(F(bx, by, top + 1, 0), Is.InRange(1, (int)F(bx, by, top, 0) - 1), "and over it, less");
            Assert.That(F(bx, by, top + 1, 1), Is.InRange(1, 254), "half a metre over the board's top, higher over it");
            var tiled = flames.First(f => f.X > 9 && f.X < 11 && f.Y > 2.1 && f.Y < 3.9);
            int tz = (int)(tiled.Cell / ((long)grid.Nx * grid.Ny));
            Assert.That(F(Half(tiled.X, grid.X0), Half(tiled.Y, grid.Y0), 2 * (tz + 1) + 1, 0), Is.EqualTo(0), "none through the tiles");
            byte Byte(int x, int y, int z, int k) => v.Cells[(((z - v.Z0) * v.Ny + (y - v.Y0)) * v.Nx + (x - v.X0)) * 2 + k];
            int cx = (int)(boardFlame.Cell % grid.Nx), cy = (int)(boardFlame.Cell / grid.Nx % grid.Ny);
            Assert.That(Byte(cx, cy, 1, 1), Is.LessThan(Byte(cx, cy, 3, 1)), "higher over the ground further up");
            int smoky = 0;
            for (int i = 0; i < v.Nx * v.Ny * v.Nz; ++i)
                smoky += v.Cells[i * 2] > 0 ? 1 : 0;
            Assert.That(smoky, Is.GreaterThan(0), "the smoke of a minute's burning");

            fire.Step(4 * 3600, 10, 0);
            var late = CellFireLook.Of(fire, grid, heat);
            Assert.That(late.FaceOf(3, 2, 1, CellFace.East), Is.EqualTo(CellFireLook.BurntThrough), "burnt through: what burns there is gone");
            Assert.That(late.FaceOf(7, 5, 2, CellFace.East), Is.EqualTo(CellFireLook.BurntThrough), "the beam's end stood against the stone, on its own side");
            var r = rests[0];
            Assert.That(late.FaceOf(r.X, r.Y, r.Z, r.Face), Is.EqualTo(CellFireLook.FallenIn), "the tiles fell in with their rafters");
            Assert.That(late.Through, Is.GreaterThan(0));
            Assert.That(CellFireLook.Flames(fire, grid, heat), Is.Empty, "burnt out");

            // Mended: nothing to show again, and the picture is told (the fire's version moves).
            int version = fire.Version;
            fire.Restore(parts);
            Assert.That(fire.Version, Is.GreaterThan(version));
            Assert.That(fire.Touched, Is.Empty);
            Assert.That(CellFireLook.Of(fire, grid, heat), Is.Null, "mended as it was cut: drawn as before");
        }
    }
}
