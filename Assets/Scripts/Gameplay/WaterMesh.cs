using System.Collections.Generic;
using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>Finds the land's surface straight above or below a place. False where there is no land.</summary>
    delegate bool GroundProbe(float x, float z, out Vector3 point);

    /// <summary>
    /// Builds the mountain's water. The lake is a sheet cut along its real shore, in bands
    /// that darken with depth behind a rim of foam. The stream is a band laid on the ground
    /// from its spring down into the lake: it spreads as far as its banks let it, pale along
    /// its edges, and turns white where it falls from one pool to the next.
    /// Every face tells the water's material where it is in the flow: see the shader.
    /// </summary>
    static class WaterMesh
    {
        // ---------- Lake ----------

        // The lake's sheet is cut from a net of this mesh, in metres.
        const float LakeCell = 4.5f;
        // Water reaches this far under the shore, so no gap shows where the ground's facets differ from the net.
        const float UnderShore = 0.6f;
        // Where one band of the lake ends and the next begins, in metres of depth: foam, shallows, then deeper and deeper.
        static readonly (float depth, Swatch swatch, float shade)[] LakeBands =
        {
            (0.3f, Swatch.Foam, 0.85f),
            (1.2f, Swatch.Water, 1f),
            (2.4f, Swatch.Water, 0.6f),
            (float.MaxValue, Swatch.Water, 0.2f),
        };

        // ---------- Stream ----------

        // A point of the stream's band every so many metres: closer than the ground's facets, so none pokes through.
        const float StationSpacing = 1.5f;
        const float SpringHalfWidth = 2.4f;
        const float MouthHalfWidth = 9.5f;
        // Falls are narrower than the pools they join.
        const float FallNarrowing = 0.7f;
        // Water falling steeper than this, in metres down per metre along, is a fall.
        const float FallSlope = 0.5f;
        // The stream spreads until the ground rises this far above its bed, or drops this far below it.
        const float BankRise = 0.6f;
        const float BankDrop = 1.2f;
        const float NarrowestHalfWidth = 1.1f;
        // How far the stream sits above the ground it runs on, and how far its sides reach down into it.
        const float Lift = 0.22f;
        const float BankDepth = 2.2f;
        // White water boils for this many stations under a fall, then pales for as many again.
        const int Boil = 4;
        // Where the lanes of the stream begin and end, from one bank (-1) to the other (1).
        static readonly float[] Lanes = { -1f, -0.62f, 0f, 0.62f, 1f };

        const float Still = 0f;
        const float Running = 1f;
        const float Falling = 2f;

        /// <summary>Builds the water, and tells where the stream came to lie. No stream, no band.</summary>
        public static Mesh Build(MountainShape shape, GroundProbe ground, int seed, out StreamBand stream)
        {
            var mesh = new LowPolyMeshBuilder();
            var random = new System.Random(unchecked(seed * 486187739 + 5));
            if (shape.HasLake) AddLake(mesh, shape, ground, random);
            stream = shape.Stream.Count > 1 ? AddStream(mesh, shape.Stream, ground) : null;
            return mesh.ToMesh("Water");
        }

        static void AddLake(LowPolyMeshBuilder mesh, MountainShape shape, GroundProbe ground, System.Random random)
        {
            Vector3 centre = shape.Lake;
            float reach = shape.LakeReach;
            int cells = Mathf.CeilToInt(2f * reach / LakeCell);

            // A net of points over the lake, each knowing how deep the water is under it.
            var net = new Sounding[cells + 1, cells + 1];
            for (int j = 0; j <= cells; j++)
            {
                for (int i = 0; i <= cells; i++)
                {
                    float x = centre.x - reach + (i + Range(random, -0.3f, 0.3f)) * LakeCell;
                    float z = centre.z - reach + (j + Range(random, -0.3f, 0.3f)) * LakeCell;
                    float depth = ground(x, z, out Vector3 bed) ? centre.y - bed.y : -UnderShore;
                    net[i, j] = new Sounding(new Vector3(x, centre.y, z), depth);
                }
            }

            var face = new List<Sounding>(3);
            var kept = new List<Sounding>(8);
            var spare = new List<Sounding>(8);
            // Still water: it swells.
            var note = new Vector4(0f, 0f, 1f, Still);
            for (int j = 0; j < cells; j++)
            {
                for (int i = 0; i < cells; i++)
                {
                    Sounding a = net[i, j];
                    Sounding b = net[i, j + 1];
                    Sounding c = net[i + 1, j + 1];
                    Sounding d = net[i + 1, j];
                    // The diagonal turns from one cell to the next, so the net has no grain.
                    bool turned = ((i + j) & 1) == 0;
                    for (int half = 0; half < 2; half++)
                    {
                        face.Clear();
                        if (turned)
                        {
                            face.Add(a);
                            face.Add(half == 0 ? b : c);
                            face.Add(half == 0 ? c : d);
                        }
                        else
                        {
                            face.Add(half == 0 ? a : b);
                            face.Add(half == 0 ? b : c);
                            face.Add(d);
                        }

                        float shallowest = -UnderShore;
                        foreach ((float deepest, Swatch swatch, float shade) in LakeBands)
                        {
                            Slice(face, shallowest, deepest, kept, spare);
                            if (kept.Count >= 3)
                            {
                                Vector2 uv = PaletteAtlas.Uv(swatch, shade + Range(random, -0.07f, 0.07f));
                                for (int corner = 1; corner < kept.Count - 1; corner++)
                                {
                                    FaceUp(mesh, kept[0].Spot, kept[corner].Spot, kept[corner + 1].Spot, uv, note);
                                }
                            }

                            shallowest = deepest;
                        }
                    }
                }
            }
        }

        /// <summary>The part of a face whose water is between two depths.</summary>
        static void Slice(List<Sounding> face, float shallowest, float deepest, List<Sounding> kept, List<Sounding> spare)
        {
            Cut(face, spare, shallowest, keepDeeper: true);
            Cut(spare, kept, deepest, keepDeeper: false);
        }

        /// <summary>Cuts a face along the line where the water is a given depth, and keeps one side of it.</summary>
        static void Cut(List<Sounding> face, List<Sounding> kept, float depth, bool keepDeeper)
        {
            kept.Clear();
            if (depth == float.MaxValue)
            {
                kept.AddRange(face);
                return;
            }

            for (int corner = 0; corner < face.Count; corner++)
            {
                Sounding from = face[corner];
                Sounding to = face[(corner + 1) % face.Count];
                bool fromIn = from.Depth >= depth == keepDeeper;
                bool toIn = to.Depth >= depth == keepDeeper;
                if (fromIn) kept.Add(from);
                if (fromIn == toIn) continue;

                float along = (depth - from.Depth) / (to.Depth - from.Depth);
                kept.Add(new Sounding(Vector3.Lerp(from.Spot, to.Spot, along), depth));
            }
        }

        static StreamBand AddStream(LowPolyMeshBuilder mesh, IReadOnlyList<Vector3> course, GroundProbe ground)
        {
            List<Vector3> centres = Resample(course);

            // The bed under each point of the course. Water never climbs: where the ground does, the stream cuts through.
            var beds = new List<float>(centres.Count);
            foreach (Vector3 centre in centres)
            {
                float bed = OnGround(ground, centre).y;
                if (beds.Count > 0) bed = Mathf.Min(bed, beds[^1]);
                // The lake takes over from here.
                if (bed < MountainShape.WaterLevel - 0.1f) break;
                beds.Add(bed);
            }

            int count = beds.Count;
            if (count < 2) return null;

            var falling = new bool[count];
            for (int station = 0; station < count; station++)
            {
                int before = Mathf.Max(station - 1, 0);
                int after = Mathf.Min(station + 1, count - 1);
                falling[station] = beds[before] - beds[after] > FallSlope * (after - before) * StationSpacing;
            }

            // How far the water spreads to either side, between its banks.
            var sides = new Vector3[count];
            var lefts = new float[count];
            var rights = new float[count];
            for (int station = 0; station < count; station++)
            {
                Vector3 ahead = centres[Mathf.Min(station + 1, count - 1)] - centres[Mathf.Max(station - 1, 0)];
                sides[station] = new Vector3(-ahead.z, 0f, ahead.x).normalized;
                float widest = HalfWidth(station / (float)(count - 1), falling[station]);
                lefts[station] = Spread(ground, centres[station], sides[station], beds[station], widest);
                rights[station] = Spread(ground, centres[station], -sides[station], beds[station], widest);
            }

            Even(lefts);
            Even(rights);

            // The corners of every lane at every station. Water lies level from bank to bank, on the highest ground under it.
            var corners = new Vector3[count, Lanes.Length];
            var middles = new Vector3[count];
            float above = float.MaxValue;
            for (int station = 0; station < count; station++)
            {
                float surface = beds[station];
                for (int lane = 0; lane < Lanes.Length; lane++)
                {
                    float across = Lanes[lane] < 0f ? Lanes[lane] * rights[station] : Lanes[lane] * lefts[station];
                    Vector3 spot = centres[station] + sides[station] * across;
                    corners[station, lane] = spot;
                    // The banks themselves may stand above the water: that is what makes them banks.
                    if (Mathf.Abs(Lanes[lane]) < 0.99f) surface = Mathf.Max(surface, OnGround(ground, spot).y);
                }

                surface = Mathf.Min(surface + Lift, above);
                above = surface;
                for (int lane = 0; lane < Lanes.Length; lane++) corners[station, lane].y = surface;
                middles[station] = new Vector3(centres[station].x, surface, centres[station].z);
            }

            int sinceFall = int.MaxValue;
            Vector3 down = Vector3.down * BankDepth;
            for (int station = 0; station < count - 1; station++)
            {
                bool fall = falling[station] || falling[station + 1];
                sinceFall = fall ? 0 : sinceFall == int.MaxValue ? int.MaxValue : sinceFall + 1;
                bool lip = !fall && station + 2 < count && falling[station + 2];

                for (int lane = 0; lane < Lanes.Length - 1; lane++)
                {
                    bool edge = lane == 0 || lane == Lanes.Length - 2;
                    Vector2 uv;
                    float kind;
                    if (fall)
                    {
                        // Streaks down the fall: no two lanes the same white.
                        uv = PaletteAtlas.Uv(Swatch.Foam, edge ? 0.15f : 0.35f + 0.3f * lane);
                        kind = Falling;
                    }
                    else if (sinceFall <= Boil && !edge)
                    {
                        // White water boils where the fall lands.
                        uv = PaletteAtlas.Uv(Swatch.Foam, 0.4f + 0.5f * ((station + lane) & 1));
                        kind = Running;
                    }
                    else
                    {
                        // Pale shallows along the banks, at the lip of a fall and downstream of the boil; deeper water in the middle.
                        bool pale = edge || lip || sinceFall <= 2 * Boil;
                        float ripple = 0.5f + 0.5f * Mathf.Sin(station * 1.7f + lane * 2.1f);
                        uv = PaletteAtlas.Uv(Swatch.Water, pale ? 0.9f + 0.1f * ripple : 0.3f + 0.2f * ripple);
                        kind = Running;
                    }

                    var note = new Vector4(station, lane, 0f, kind);
                    Vector3 a = corners[station, lane];
                    Vector3 b = corners[station + 1, lane];
                    Vector3 c = corners[station + 1, lane + 1];
                    Vector3 d = corners[station, lane + 1];
                    FaceUp(mesh, a, b, c, uv, note);
                    FaceUp(mesh, a, c, d, uv, note);

                    // Sides, so the band never shows a gap where the ground falls away under an edge.
                    if (lane == 0) mesh.Quad(a, b, b + down, a + down, uv, note);
                    if (lane == Lanes.Length - 2) mesh.Quad(c, d, d + down, c + down, uv, note);
                }
            }

            return new StreamBand(middles, sides, lefts, rights);
        }

        /// <summary>
        /// How far the stream may spread to either side of its course, some share of the way
        /// from its spring (0) to the lake (1): a trickle up there, a proper stream down here.
        /// </summary>
        public static float HalfWidth(float along, bool falling)
        {
            float widest = Mathf.Lerp(SpringHalfWidth, MouthHalfWidth, Mathf.Sqrt(Mathf.Clamp01(along)));
            return falling ? widest * FallNarrowing : widest;
        }

        /// <summary>How far the stream spreads to one side before a bank stops it.</summary>
        static float Spread(GroundProbe ground, Vector3 centre, Vector3 side, float bed, float widest)
        {
            const float Step = 0.75f;
            float reach = NarrowestHalfWidth;
            for (float across = Step; across <= widest; across += Step)
            {
                if (!ground(centre.x + side.x * across, centre.z + side.z * across, out Vector3 point)) break;
                if (point.y > bed + BankRise || point.y < bed - BankDrop) break;
                reach = Mathf.Max(reach, across);
            }

            return reach;
        }

        /// <summary>Evens a bank out along the stream, so it runs in curves rather than in notches.</summary>
        static void Even(float[] reaches)
        {
            const int Window = 3;
            var raw = (float[])reaches.Clone();
            for (int station = 0; station < reaches.Length; station++)
            {
                float sum = 0f;
                int count = 0;
                for (int near = Mathf.Max(station - Window, 0); near <= Mathf.Min(station + Window, reaches.Length - 1); near++)
                {
                    sum += raw[near];
                    count++;
                }

                reaches[station] = sum / count;
            }
        }

        /// <summary>Adds a face the right way up, whichever way round its corners were given.</summary>
        static void FaceUp(LowPolyMeshBuilder mesh, Vector3 a, Vector3 b, Vector3 c, Vector2 uv, Vector4 note)
        {
            if (Vector3.Cross(b - a, c - a).y >= 0f) mesh.Triangle(a, b, c, uv, note);
            else mesh.Triangle(a, c, b, uv, note);
        }

        /// <summary>The same course with a point every few metres.</summary>
        static List<Vector3> Resample(IReadOnlyList<Vector3> course)
        {
            var points = new List<Vector3> { course[0] };
            for (int point = 1; point < course.Count; point++)
            {
                Vector3 from = course[point - 1];
                Vector3 to = course[point];
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / StationSpacing));
                for (int step = 1; step <= steps; step++) points.Add(Vector3.Lerp(from, to, step / (float)steps));
            }

            return points;
        }

        static Vector3 OnGround(GroundProbe ground, Vector3 spot) => ground(spot.x, spot.z, out Vector3 point) ? point : spot;

        static float Range(System.Random random, float min, float max) => min + (max - min) * (float)random.NextDouble();

        /// <summary>A place on the water and how deep the water is under it.</summary>
        readonly struct Sounding
        {
            public readonly Vector3 Spot;
            public readonly float Depth;

            public Sounding(Vector3 spot, float depth)
            {
                Spot = spot;
                Depth = depth;
            }
        }
    }
}
