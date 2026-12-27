using System.Collections.Generic;
using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The shape of the resort's land, as a height you can ask for at any point. A seed and
    /// the player's settings lay it out: a base station on flat ground in the south-west, a
    /// main summit up the view from it with a crown of rock behind its top, lesser summits
    /// joined to it by ridges, spurs and gullies running down from each, cliffs, and a stream
    /// that falls from pool to pool down to a lake.
    /// The land is a square centred on the origin. The same seed and settings always give the
    /// same mountain, and whatever they are, the slope from the main summit down to the base
    /// station is kept open: no cliff, no other summit in the way.
    /// </summary>
    public sealed class MountainShape
    {
        /// <summary>Height of the low land around the mountain, in metres.</summary>
        public const float GroundLevel = 6f;
        public const float WaterLevel = 1f;

        const float LakeDepth = 4f;
        // The base station's ground is flat out to the first distance and back to the land's own shape by the second, in metres.
        const float PadFlat = 42f;
        const float PadReach = 100f;
        // Half the width of the slope kept open below the main summit, and where it has faded out, in metres.
        const float OpenSlopeCore = 60f;
        const float OpenSlopeEdge = 130f;
        const float StreamClearance = 12f;
        // The stream's bed comes down in steps this high, in metres: a pool, a fall, a pool.
        const float CascadeStep = 14f;
        const float ClearingCell = 4f;
        // A layout that turns out unplayable is drawn again, this many times at most.
        const int Attempts = 24;

        readonly Vector2[] noiseOrigins = new Vector2[12];
        readonly List<Peak> peaks = new();
        readonly List<Spine> spines = new();
        readonly List<Rib> ribs = new();
        readonly List<Vector3> summits = new();
        readonly List<Vector3> openSlope = new();
        readonly List<Vector3> stream = new();
        readonly HashSet<Vector2Int> streamCells = new();
        readonly float relief;
        readonly float forest;

        // Where things are on the land itself, and where the main summit and the base sit in
        // the mountain's own plan, before the plan is bent into shape.
        Vector2 baseSpot;
        Vector2 basePlan;
        Vector2 mainPlan;
        float mainHeight;
        Peak crown;
        float crownRadius;
        Vector2 lakeSpot;
        float lakeRadius;
        // The straight line the stream winds along, in the mountain's plan.
        bool hasStream;
        Vector2 streamFrom;
        Vector2 streamTo;

        /// <summary>
        /// Lays out a mountain. Layouts that would not play well are drawn again from the same
        /// seed: a steep or blocked slope down to the base, or water that found no place.
        /// </summary>
        public static MountainShape Generate(float size, int seed, MountainSettings settings)
        {
            MountainShape shape = null;
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                shape = new MountainShape(size, new System.Random(unchecked(seed * 7919 + attempt * 104729)), settings) { Draws = attempt + 1 };
                if (shape.IsPlayable) break;
            }

            return shape;
        }

        MountainShape(float size, System.Random random, MountainSettings settings)
        {
            Size = size;
            Settings = settings;
            relief = Mathf.Clamp01(settings.Relief);
            forest = Mathf.Clamp01(settings.Forest);
            // Far from zero: Perlin noise mirrors around the origin.
            for (int layer = 0; layer < noiseOrigins.Length; layer++)
            {
                noiseOrigins[layer] = new Vector2(Range(random, 1000f, 9000f), Range(random, 1000f, 9000f));
            }

            bool summitsPlaced = PlaceSummits(random, Mathf.Clamp(settings.Summits, 1, 3));
            RaiseSpurs(random);
            bool waterPlaced = settings.Water == WaterFeatures.None || PlaceWater(random, settings.Water == WaterFeatures.LakeAndStream);
            Survey();

            if (!summitsPlaced) Shortcoming = "a summit found no room";
            else if (!waterPlaced) Shortcoming = "the water found no place";
            else if (!OpenSlopeRidesWell(out string trouble)) Shortcoming = $"the slope down to the base station {trouble}";
            else if (!StreamRunsDownhill()) Shortcoming = "the stream would run uphill";
        }

        /// <summary>Side of the square of land, in metres.</summary>
        public float Size { get; }
        public float HalfSize => Size * 0.5f;
        public MountainSettings Settings { get; }
        /// <summary>
        /// Whether the layout keeps its promises: every summit asked for, an open slope that
        /// goes down all the way from the main summit to the base, and the water asked for.
        /// </summary>
        public bool IsPlayable => Shortcoming == null;
        /// <summary>What is wrong with a layout that is not playable. Null when nothing is.</summary>
        public string Shortcoming { get; }
        /// <summary>How many layouts were drawn before this one was kept.</summary>
        public int Draws { get; private set; }
        /// <summary>Height of the highest point of the land, in metres.</summary>
        public float PeakHeight { get; private set; }

        /// <summary>
        /// The top of the main summit: the highest place the open slope starts from. The
        /// crown stands above it.
        /// </summary>
        public Vector3 Summit => summits[0];
        /// <summary>The top of the crown of rock behind the main summit: about the highest point of the land.</summary>
        public Vector3 Crown { get; private set; }
        /// <summary>The top of every summit, the main one first.</summary>
        public IReadOnlyList<Vector3> Summits => summits;
        public Vector3 BaseStation => OnGround(baseSpot);
        /// <summary>The line down the open slope, from the main summit to the base station, a point every few metres.</summary>
        public IReadOnlyList<Vector3> OpenSlope => openSlope;

        public bool HasLake { get; private set; }
        /// <summary>The middle of the lake, on its surface.</summary>
        public Vector3 Lake => new(lakeSpot.x, WaterLevel, lakeSpot.y);
        /// <summary>How far the lake can reach from its middle, in metres.</summary>
        public float LakeReach => lakeRadius * 1.6f;
        /// <summary>The stream's course from its spring down into the lake. Empty when there is none.</summary>
        public IReadOnlyList<Vector3> Stream => stream;

        public bool Contains(float x, float z) => Mathf.Abs(x) <= HalfSize && Mathf.Abs(z) <= HalfSize;

        public float Height(float x, float z)
        {
            var spot = new Vector2(x, z);
            float height = NaturalHeight(x, z);

            float pad = 1f - Smooth(PadFlat, PadReach, Vector2.Distance(spot, baseSpot));
            height = Mathf.Lerp(height, GroundLevel + 0.5f, pad);

            if (HasLake)
            {
                // The shore wanders in and out, so the lake is not a disc.
                float wander = 1f + 0.5f * (Noise(x, z, 1f / 90f, 11) - 0.5f);
                float basin = 1f - Smooth(0.5f, 1.2f, Vector2.Distance(spot, lakeSpot) / lakeRadius * wander);
                // Dug down to its bed rather than by a set depth: the lake holds water even where it bites into the mountain's foot.
                height = Mathf.Lerp(height, WaterLevel - LakeDepth, basin);
            }

            return height;
        }

        /// <summary>The direction the ground faces. Its y is 1 on flat land and drops as the slope steepens.</summary>
        public Vector3 Normal(float x, float z)
        {
            const float Step = 1.5f;
            float dx = Height(x + Step, z) - Height(x - Step, z);
            float dz = Height(x, z + Step) - Height(x, z - Step);
            return new Vector3(-dx, 2f * Step, -dz).normalized;
        }

        /// <summary>How wooded a place is, from 0 for open ground to 1 for thick woods. The player's forest setting is in it.</summary>
        public float Woodland(float x, float z)
        {
            float density = 0.75f * Noise(x, z, 1f / 105f, 3) + 0.25f * Noise(x, z, 1f / 24f, 4);
            return Mathf.Clamp01((density - Mathf.Lerp(0.72f, 0.3f, forest)) * 6f);
        }

        /// <summary>A slow drift from 0 to 1 across the land, to vary the tone of the ground.</summary>
        public float Tone(float x, float z) => Noise(x, z, 1f / 60f, 5);

        /// <summary>Ground where nothing grows: around the base station, the lake's shore and the stream.</summary>
        public bool IsKeptOpen(float x, float z)
        {
            var spot = new Vector2(x, z);
            if (Vector2.Distance(spot, baseSpot) < PadReach * 0.75f) return true;
            if (HasLake && Vector2.Distance(spot, lakeSpot) < lakeRadius * 1.1f) return true;
            return IsStreamBed(x, z);
        }

        /// <summary>Whether a place is in the stream or on its banks.</summary>
        public bool IsStreamBed(float x, float z) => streamCells.Contains(ClearingCellAt(x, z));

        // ---------- Layout ----------

        /// <summary>Puts the base station, the main summit up the view from it, and the lesser summits beside and behind.</summary>
        bool PlaceSummits(System.Random random, int count)
        {
            float half = HalfSize;
            basePlan = new Vector2(-half * Range(random, 0.5f, 0.68f), -half * Range(random, 0.5f, 0.68f));

            // The game starts looking north-east: the main summit stands that way from the base.
            float bearing = (45f + Range(random, -24f, 24f)) * Mathf.Deg2Rad;
            mainPlan = basePlan + Direction(bearing) * (Size * Range(random, 0.56f, 0.68f));
            mainPlan.x = Mathf.Clamp(mainPlan.x, -0.25f * half, 0.42f * half);
            mainPlan.y = Mathf.Clamp(mainPlan.y, -0.25f * half, 0.42f * half);

            float reach = Vector2.Distance(mainPlan, basePlan);
            mainHeight = Mathf.Lerp(150f, 230f, relief) * Range(random, 0.93f, 1.07f);
            // The main summit's slopes run out just short of the base station. Its back is
            // steeper, the more so the craggier the mountain: it comes down well inside the land.
            float front = reach * Range(random, 0.88f, 1f);
            float back = front * Mathf.Lerp(0.74f, 0.52f, relief) * Range(random, 0.92f, 1.08f);
            Vector2 facing = (basePlan - mainPlan).normalized;
            peaks.Add(new Peak(mainPlan, mainHeight, front, back, facing));

            // A crown of rock stands behind the top, steep all around: the open slope starts at its foot.
            crownRadius = Range(random, 205f, 250f);
            float crownHeight = mainHeight * Mathf.Lerp(1.32f, 1.58f, relief) * Range(random, 0.96f, 1.04f);
            crown = new Peak(mainPlan - facing * (crownRadius * 0.56f), crownHeight, crownRadius, crownRadius, facing);

            float away = Mathf.Atan2(mainPlan.y - basePlan.y, mainPlan.x - basePlan.x);
            for (int summit = 1; summit < count; summit++)
            {
                bool placed = false;
                for (int attempt = 0; attempt < 60 && !placed; attempt++)
                {
                    // Beside or behind the main summit, never between it and the base.
                    float angle = away + Range(random, -125f, 125f) * Mathf.Deg2Rad;
                    Vector2 spot = mainPlan + Direction(angle) * Range(random, 250f, 430f);
                    float height = mainHeight * Range(random, 0.55f, 0.85f);
                    float radius = Mathf.Min(Range(random, 230f, 340f), Vector2.Distance(spot, basePlan) - 60f);
                    float sag = Range(random, 0.3f, 0.55f);
                    float spineRadius = Range(random, 150f, 230f);

                    if (Mathf.Abs(spot.x) > 0.72f * half || Mathf.Abs(spot.y) > 0.72f * half || radius < 200f) continue;
                    bool crowded = false;
                    for (int other = 1; other < peaks.Count; other++) crowded |= Vector2.Distance(spot, peaks[other].Spot) < 260f;
                    if (crowded) continue;

                    peaks.Add(new Peak(spot, height, radius, radius, Vector2.right));
                    // A ridge to the main summit, dipping to a saddle on the way. It joins both
                    // below their tops, so each summit stands clear of it, and well below the
                    // main one's: ridges must not sharpen the top of the open slope.
                    spines.Add(new Spine(mainPlan, spot, mainHeight * 0.7f, height * 0.85f, sag * height, spineRadius));
                    placed = true;
                }

                if (!placed) return false;
            }

            return true;
        }

        /// <summary>Spurs run down from every summit, with a gully between some of them. None crosses the open slope.</summary>
        void RaiseSpurs(System.Random random)
        {
            float towardsBase = Mathf.Atan2(basePlan.y - mainPlan.y, basePlan.x - mainPlan.x);
            for (int index = 0; index < peaks.Count; index++)
            {
                Peak peak = peaks[index];
                bool main = index == 0;
                int count = (main ? 4 : 2) + Mathf.RoundToInt(relief * (main ? 3f : 2f)) + random.Next(0, 2);
                float start = Range(random, 0f, Mathf.PI * 2f);
                float step = Mathf.PI * 2f / count;
                for (int spur = 0; spur < count; spur++)
                {
                    float angle = start + (spur + Range(random, -0.3f, 0.3f)) * step;
                    float radius = peak.RadiusTowards(Direction(angle));
                    float length = radius * Range(random, 0.6f, 0.95f);
                    float amplitude = (12f + 24f * relief) * Range(random, 0.6f, 1.25f);
                    float width = Range(random, 50f, 90f);
                    bool gully = random.NextDouble() < 0.5;
                    float gullyDepth = (5f + 9f * relief) * Range(random, 0.7f, 1.2f);
                    float gullyWidth = Range(random, 40f, 60f);

                    if (!main || Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, towardsBase * Mathf.Rad2Deg)) > 26f)
                    {
                        ribs.Add(new Rib(peak.Spot + Direction(angle) * (radius * 0.07f), peak.Spot + Direction(angle) * length, amplitude, width));
                    }

                    float between = angle + step * 0.5f;
                    if (gully && (!main || Mathf.Abs(Mathf.DeltaAngle(between * Mathf.Rad2Deg, towardsBase * Mathf.Rad2Deg)) > 26f))
                    {
                        ribs.Add(new Rib(peak.Spot + Direction(between) * (radius * 0.1f), peak.Spot + Direction(between) * (radius * 0.75f), -gullyDepth, gullyWidth));
                    }
                }
            }
        }

        /// <summary>
        /// Looks all around every summit for a line straight down that reaches low ground
        /// inside the land, away from the base station and from the open slope. The lake goes
        /// at the foot of one of them, and the stream down a gully along it.
        /// </summary>
        bool PlaceWater(System.Random random, bool withStream)
        {
            const int Bearings = 72;
            float turn = Range(random, 0f, 360f);
            float firstPhase = Range(random, 0f, Mathf.PI * 2f);
            float secondPhase = Range(random, 0f, Mathf.PI * 2f);
            float pick = (float)random.NextDouble();

            var courses = new List<WaterCourse>();
            // A smaller lake when a big one fits nowhere.
            foreach (float radius in new[] { Range(random, 60f, 95f), 45f })
            {
                foreach (Peak peak in peaks)
                {
                    for (int bearing = 0; bearing < Bearings; bearing++)
                    {
                        Vector2 direction = Direction((turn + bearing * 360f / Bearings) * Mathf.Deg2Rad);
                        if (TryRunWater(peak, direction, radius, withStream, out float foot)) courses.Add(new WaterCourse(peak, direction, foot, radius));
                    }
                }

                if (courses.Count > 0) break;
            }

            if (courses.Count == 0) return false;

            WaterCourse course = courses[Mathf.Min(Mathf.FloorToInt(pick * courses.Count), courses.Count - 1)];
            HasLake = true;
            lakeRadius = course.LakeRadius;
            lakeSpot = ToLand(course.Peak.Spot + course.Direction * (course.Foot + lakeRadius * 0.75f));
            if (!withStream) return true;

            float slope = course.Peak.RadiusTowards(course.Direction);
            float spring = slope * 0.3f;
            streamFrom = course.Peak.Spot + course.Direction * spring;
            streamTo = course.Peak.Spot + course.Direction * (course.Foot + lakeRadius * 0.7f);
            hasStream = true;
            ribs.Add(new Rib(course.Peak.Spot + course.Direction * (slope * 0.18f), course.Peak.Spot + course.Direction * (course.Foot + 25f), -(7f + 9f * relief), 48f));

            var side = new Vector2(-course.Direction.y, course.Direction.x);
            float length = Vector2.Distance(streamFrom, streamTo);
            for (float along = 0f; along < length; along += 5f)
            {
                // The stream winds a little on its way down, between a straight start and a straight run into the lake.
                float winding = (9f * Mathf.Sin(along / 48f + firstPhase) + 5f * Mathf.Sin(along / 19f + secondPhase)) * Smooth(0f, 60f, along) * Smooth(0f, 50f, length - along);
                Vector2 spot = ToLand(streamFrom + course.Direction * along + side * winding);
                // Heights come once the whole layout is known.
                stream.Add(new Vector3(spot.x, 0f, spot.y));
            }

            return true;
        }

        /// <summary>
        /// Whether water could run down from a summit in a direction and gather in a lake at
        /// the foot of the slope, and how far out that foot is.
        /// </summary>
        bool TryRunWater(Peak peak, Vector2 direction, float lakeRadius, bool withStream, out float foot)
        {
            foot = -1f;
            float slope = peak.RadiusTowards(direction);
            float lowest = float.MaxValue;
            for (float along = slope * 0.2f; along < slope * 1.8f; along += 10f)
            {
                float body = Body(peak.Spot + direction * along);
                // Rising again: another summit or a ridge is in the way.
                if (body > lowest + 0.75f) return false;
                lowest = Mathf.Min(lowest, body);
                if (body < 2f)
                {
                    foot = along;
                    break;
                }
            }

            if (foot < 0f || (withStream && foot - slope * 0.3f < 150f)) return false;

            Vector2 lakePlan = peak.Spot + direction * (foot + lakeRadius * 0.75f);
            if (Body(lakePlan) > 5f) return false;
            // Neither the lake nor the stream in the way of the ride down to the base station.
            Vector2 end = peak.Spot + direction * (foot + lakeRadius * 2f);
            if (DistanceTo(lakePlan, mainPlan, basePlan, out _) < OpenSlopeEdge + lakeRadius * 1.6f || Cross(peak.Spot + direction * (slope * 0.15f), end, mainPlan, basePlan)) return false;

            Vector2 lake = ToLand(lakePlan);
            float room = HalfSize - lakeRadius * 1.6f - 20f;
            if (Mathf.Abs(lake.x) > room || Mathf.Abs(lake.y) > room) return false;
            return Vector2.Distance(lake, ToLand(basePlan)) > PadReach + lakeRadius * 1.6f + 20f;
        }

        /// <summary>Measures the finished layout: its landmarks, its highest point, its open slope.</summary>
        void Survey()
        {
            baseSpot = ToLand(basePlan);
            foreach (Peak peak in peaks) summits.Add(OnGround(ToLand(peak.Spot)));
            Crown = OnGround(ToLand(crown.Spot));

            PeakHeight = 0f;
            for (float z = -HalfSize; z <= HalfSize; z += 20f)
            {
                for (float x = -HalfSize; x <= HalfSize; x += 20f) PeakHeight = Mathf.Max(PeakHeight, Height(x, z));
            }

            float length = Vector2.Distance(mainPlan, basePlan);
            int steps = Mathf.CeilToInt(length / 8f);
            for (int step = 0; step <= steps; step++)
            {
                openSlope.Add(OnGround(ToLand(Vector2.Lerp(mainPlan, basePlan, step / (float)steps))));
            }

            for (int point = 0; point < stream.Count; point++)
            {
                Vector3 spot = stream[point];
                stream[point] = new Vector3(spot.x, Height(spot.x, spot.z), spot.z);

                int reach = Mathf.CeilToInt(StreamClearance / ClearingCell);
                Vector2Int centre = ClearingCellAt(spot.x, spot.z);
                for (int dz = -reach; dz <= reach; dz++)
                {
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        if (new Vector2(dx, dz).magnitude * ClearingCell <= StreamClearance) streamCells.Add(centre + new Vector2Int(dx, dz));
                    }
                }
            }
        }

        /// <summary>The open slope goes down all the way, never too steep to ride, and drops enough to be worth a lift.</summary>
        bool OpenSlopeRidesWell(out string trouble)
        {
            const float SteepestRide = 0.8f;
            float lowest = openSlope[0].y;
            for (int point = 1; point < openSlope.Count; point++)
            {
                Vector3 from = openSlope[point - 1];
                Vector3 to = openSlope[point];
                float run = Vector2.Distance(new Vector2(from.x, from.z), new Vector2(to.x, to.z));
                trouble = "is too steep";
                if (Mathf.Abs(to.y - from.y) > SteepestRide * run) return false;
                // A dip is fine, a real climb is not.
                trouble = "climbs on the way";
                if (to.y > lowest + 3f) return false;
                lowest = Mathf.Min(lowest, to.y);
            }

            trouble = "drops too little";
            return openSlope[0].y - openSlope[^1].y > 80f;
        }

        bool StreamRunsDownhill()
        {
            if (stream.Count == 0) return true;
            float lowest = stream[0].y;
            foreach (Vector3 point in stream)
            {
                if (point.y > lowest + 1.5f) return false;
                lowest = Mathf.Min(lowest, point.y);
            }

            return true;
        }

        // ---------- Height ----------

        /// <summary>The land before the resort and the water reshape it: no flat ground for the base, no lake.</summary>
        float NaturalHeight(float x, float z)
        {
            Vector2 plan = ToPlan(x, z);
            float open = 1f - Smooth(OpenSlopeCore, OpenSlopeEdge, DistanceTo(plan, mainPlan, basePlan, out _));
            float massif = Massif(plan, open);
            // How far up the mountain this is, from 0 on the low land to 1 at the main summit.
            float share = Mathf.Clamp01(massif / mainHeight);
            // The open slope is smoother than the rest of the mountain, and so is the stream's
            // bed: water has to keep running down.
            float calm = open;
            if (hasStream) calm = Mathf.Max(calm, 1f - Smooth(20f, 65f, DistanceTo(plan, streamFrom, streamTo, out _)));
            float rough = 1f - 0.8f * calm;

            float broad = (Noise(x, z, 1f / 260f, 0) - 0.5f) * 2f * (0.5f + 0.085f * massif) * (0.55f + 0.9f * relief) * rough;
            float crest = 1f - Mathf.Abs(2f * Noise(x, z, 1f / 115f, 1) - 1f);
            float craggy = crest * crest * share * (3f + 15f * relief) * rough;
            float detail = (Noise(x, z, 1f / 36f, 2) - 0.5f) * 2f * (0.7f + 1.8f * relief * share * rough);
            float rolling = (Noise(x, z, 1f / 230f, 9) - 0.5f) * 4f * (1f - share);

            float height = GroundLevel + massif + broad + craggy + detail + rolling;
            // The heart of the crown, well clear of the top of the open slope.
            float crownRock = 1f - Smooth(0.3f, 0.5f, Vector2.Distance(plan, crown.Spot) / crownRadius);
            height = Cliffs(height, x, z, share, calm, crownRock);
            return hasStream ? Cascades(height, plan) : height;
        }

        /// <summary>Cuts the stream's bed into steps: level pools with a fall between each and the next.</summary>
        float Cascades(float height, Vector2 plan)
        {
            // Dead level where the water lies, easing back into the slope on either side.
            float bed = 1f - Smooth(16f, 50f, DistanceTo(plan, streamFrom, streamTo, out _));
            if (bed <= 0.001f) return height;

            float level = height / CascadeStep;
            float whole = Mathf.Floor(level);
            float stepped = (whole + Smooth(0.62f, 0.8f, level - whole)) * CascadeStep;
            // Not below the lowland: the last pool is the lake.
            return Mathf.Lerp(height, Mathf.Max(stepped, Mathf.Min(height, GroundLevel)), bed);
        }

        /// <summary>
        /// Cuts rock bands into the mountain's flanks: here and there the slope turns into
        /// level benches with steep faces between them. The steeper the relief asked for, the more of them.
        /// </summary>
        float Cliffs(float height, float x, float z, float share, float calm, float crownRock)
        {
            float amount = Smooth(0.1f, 0.7f, relief);
            float patch = Smooth(0.5f, 0.62f, Noise(x, z, 1f / 190f, 10));
            // Neither on the low land nor on the main summit itself.
            float zone = Smooth(0.16f, 0.3f, share) * (1f - Smooth(0.82f, 0.97f, share));
            float band = patch * zone * amount * (1f - calm);
            // The crown is rock all over, whatever the relief asked for: blocks stacked up to its top.
            band = Mathf.Max(band, 0.8f * crownRock);
            if (band <= 0.001f) return height;

            float step = 20f + 10f * relief;
            // The benches rise and fall along the mountain instead of following one altitude.
            // On the crown they break up into blocks, no two ledges at the same height.
            float drift = (Noise(x, z, 1f / 95f, 8) - 0.5f) * step * 1.2f + (Noise(x, z, 1f / 34f, 3) - 0.5f) * step * 1.3f * crownRock;
            float level = (height + drift) / step;
            float whole = Mathf.Floor(level);
            float stepped = (whole + Smooth(0.4f, 0.6f, level - whole)) * step - drift;
            return Mathf.Lerp(height, stepped, band * 0.9f);
        }

        /// <summary>The mountain's height above the low land: summits, the ridges between them, spurs and gullies.</summary>
        float Massif(Vector2 plan, float open)
        {
            float body = Body(plan);
            // Spurs and gullies fade out as the mountain meets the low land.
            // Nor do they cross the open slope, whichever summit they come down from.
            float hold = Mathf.Clamp01(body / 28f) * (1f - open);
            if (hold <= 0f) return body;

            float height = body;
            foreach (Rib rib in ribs)
            {
                float distance = DistanceTo(plan, rib.From, rib.To, out float along) / rib.Width;
                if (distance > 2.6f) continue;
                // A spur stands proudest a third of the way down, and dies away at both ends.
                float crest = Mathf.Sin(Mathf.PI * Mathf.Pow(along, 0.75f));
                height += rib.Amplitude * crest * Mathf.Exp(-distance * distance) * hold;
            }

            return Mathf.Max(height, 0f);
        }

        /// <summary>The mountain's bulk: its summits and the ridges between them, merged into one.</summary>
        float Body(Vector2 plan)
        {
            // The highest of them wins, and where two are level they swell into each other.
            float sum = Fifth(crown.Height * Profile(Vector2.Distance(plan, crown.Spot) / crownRadius));
            foreach (Peak peak in peaks)
            {
                Vector2 offset = plan - peak.Spot;
                sum += Fifth(peak.Height * Profile(offset.magnitude / peak.RadiusTowards(offset)));
            }

            foreach (Spine spine in spines)
            {
                float distance = DistanceTo(plan, spine.From, spine.To, out float along);
                float crest = Mathf.Lerp(spine.HeightFrom, spine.HeightTo, along) - spine.Sag * 4f * along * (1f - along);
                sum += Fifth(crest * Profile(distance / spine.Radius));
            }

            return Mathf.Pow(sum, 0.2f);
        }

        /// <summary>A summit's side, from 1 at the top to 0 at its foot: rounded on top, steep below it, easing out at the bottom.</summary>
        static float Profile(float distance)
        {
            if (distance >= 1f) return 0f;
            const float Rounding = 0.07f;
            float rounded = (Mathf.Sqrt(distance * distance + Rounding * Rounding) - Rounding) / (Mathf.Sqrt(1f + Rounding * Rounding) - Rounding);
            return Mathf.Pow(1f - rounded, 1.3f);
        }

        static float Fifth(float value) => value * value * value * value * value;

        // ---------- Plan and land ----------

        /// <summary>
        /// The mountain is laid out on a plan of straight lines and round feet, then bent:
        /// every place on the land reads the plan a little to one side. This is where.
        /// </summary>
        Vector2 ToPlan(float x, float z)
        {
            const float Bend = 55f;
            return new Vector2(
                x + (Noise(x, z, 1f / 420f, 6) - 0.5f) * 2f * Bend,
                z + (Noise(x, z, 1f / 420f, 7) - 0.5f) * 2f * Bend);
        }

        /// <summary>Where a place of the plan ends up on the land.</summary>
        Vector2 ToLand(Vector2 plan)
        {
            // The bend is gentle: stepping back by it a few times lands on the spot.
            Vector2 land = plan;
            for (int step = 0; step < 8; step++) land -= ToPlan(land.x, land.y) - plan;
            return land;
        }

        Vector3 OnGround(Vector2 spot) => new(spot.x, Height(spot.x, spot.y), spot.y);

        float Noise(float x, float z, float frequency, int layer)
        {
            return Mathf.PerlinNoise(noiseOrigins[layer].x + x * frequency, noiseOrigins[layer].y + z * frequency);
        }

        static Vector2Int ClearingCellAt(float x, float z) => new(Mathf.FloorToInt(x / ClearingCell), Mathf.FloorToInt(z / ClearingCell));

        static Vector2 Direction(float radians) => new(Mathf.Cos(radians), Mathf.Sin(radians));

        /// <summary>Whether two stretches cross.</summary>
        static bool Cross(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            static float Side(Vector2 from, Vector2 to, Vector2 point) => (to.x - from.x) * (point.y - from.y) - (to.y - from.y) * (point.x - from.x);
            return Side(a, b, c) * Side(a, b, d) < 0f && Side(c, d, a) * Side(c, d, b) < 0f;
        }

        static float DistanceTo(Vector2 point, Vector2 from, Vector2 to, out float along)
        {
            Vector2 line = to - from;
            float length = line.sqrMagnitude;
            along = length > 0f ? Mathf.Clamp01(Vector2.Dot(point - from, line) / length) : 0f;
            return Vector2.Distance(point, from + line * along);
        }

        /// <summary>0 up to the first edge, 1 from the second, easing between them.</summary>
        static float Smooth(float from, float to, float value)
        {
            float t = Mathf.Clamp01((value - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        static float Range(System.Random random, float min, float max) => min + (max - min) * (float)random.NextDouble();

        /// <summary>A summit. Its foot is further out on the side it faces than behind it.</summary>
        readonly struct Peak
        {
            public readonly Vector2 Spot;
            public readonly float Height;
            readonly float front;
            readonly float back;
            readonly Vector2 facing;

            public Peak(Vector2 spot, float height, float front, float back, Vector2 facing)
            {
                Spot = spot;
                Height = height;
                this.front = front;
                this.back = back;
                this.facing = facing;
            }

            /// <summary>How far out the summit's foot is in a direction, in metres.</summary>
            public float RadiusTowards(Vector2 direction)
            {
                if (front == back || direction.sqrMagnitude < 0.0001f) return front;
                // The whole front, a third of a turn wide, is as gentle as the line it faces.
                return Mathf.Lerp(back, front, Smooth(-0.6f, 0.5f, Vector2.Dot(direction.normalized, facing)));
            }
        }

        /// <summary>A way down for water: from a summit, in a direction, to a lake at the foot of the slope.</summary>
        readonly struct WaterCourse
        {
            public readonly Peak Peak;
            public readonly Vector2 Direction;
            public readonly float Foot;
            public readonly float LakeRadius;

            public WaterCourse(Peak peak, Vector2 direction, float foot, float lakeRadius)
            {
                Peak = peak;
                Direction = direction;
                Foot = foot;
                LakeRadius = lakeRadius;
            }
        }

        /// <summary>A ridge from one summit to another.</summary>
        readonly struct Spine
        {
            public readonly Vector2 From;
            public readonly Vector2 To;
            public readonly float HeightFrom;
            public readonly float HeightTo;
            public readonly float Sag;
            public readonly float Radius;

            public Spine(Vector2 from, Vector2 to, float heightFrom, float heightTo, float sag, float radius)
            {
                From = from;
                To = to;
                HeightFrom = heightFrom;
                HeightTo = heightTo;
                Sag = sag;
                Radius = radius;
            }
        }

        /// <summary>A spur running down from a summit, or a gully when its amplitude is negative.</summary>
        readonly struct Rib
        {
            public readonly Vector2 From;
            public readonly Vector2 To;
            public readonly float Amplitude;
            public readonly float Width;

            public Rib(Vector2 from, Vector2 to, float amplitude, float width)
            {
                From = from;
                To = to;
                Amplitude = amplitude;
                Width = width;
            }
        }
    }
}
