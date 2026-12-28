using System.Collections.Generic;
using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// A bike trail: a smooth line through the points the player clicked, laid on the ground.
    /// It is cut into stations a step apart, each with a centre and two edges resting on the
    /// land, which is what the trail's mesh and its riders follow. Where the line passes over
    /// water the trail leaves the ground: its stations there are the level deck of a bridge,
    /// from one bank to the other. Riders ask it where they are after a distance, which way
    /// the trail heads there, and how tightly it turns.
    /// </summary>
    public sealed class Trail
    {
        /// <summary>Width of the riding surface, in metres.</summary>
        public const float Width = 2.4f;

        /// <summary>How far the riding surface sits above the ground, in metres, so the land's facets never poke through it.</summary>
        public const float SurfaceHeight = 0.2f;

        const float StationSpacing = 1.5f;
        // Headings and turns are read over this distance either side of a point, in metres:
        // the ground's facets make the line twitch from one station to the next.
        const float HeadingSpan = 2f;
        const float TurnSpan = 3f;

        /// <summary>How many points of the ground the trail's earth is laid through, across each station.</summary>
        public const int ProfilePoints = 7;
        // Where those points lie, from the left of the trail to its right, in half widths from
        // its middle: a shoulder, an edge and the side of the worn lane, then the middle, then the same again.
        static readonly float[] ProfileReach = { -1.5f, -1f, -0.42f, 0f, 0.42f, 1f, 1.5f };
        // How much an edge wanders in and out along the trail, as a share of its reach: no trail is cut with a ruler.
        const float EdgeWander = 0.2f;
        // How far apart the wanderings are, in metres.
        const float WanderSpan = 7f;

        // How far a bridge's deck clears the water under it, in metres.
        const float DeckClearance = 0.9f;
        // How many stations of dry land a bridge reaches onto at each end, rising to its height.
        const int Approach = 3;
        // Water this many stations or fewer after other water is crossed by the same bridge.
        const int SameBridge = 6;

        readonly Vector3[] controlPoints;
        readonly Vector3[] centres;
        readonly Vector3[] lefts;
        readonly Vector3[] rights;
        // The ground across each station, ProfilePoints of them, from left to right.
        readonly Vector3[] profile;
        // The station each of the player's points stands at.
        readonly int[] milestones;
        // The stations a bridge carries, and the ground or the bed under each edge of every station.
        readonly bool[] bridged;
        readonly float[] leftBeds;
        readonly float[] rightBeds;
        // Distance from the start of the trail to each station, along the ground.
        readonly float[] distances;

        Trail(Vector3[] controlPoints, int[] milestones, Vector3[] centres, Vector3[] lefts, Vector3[] rights, Vector3[] profile, bool[] bridged, float[] leftBeds, float[] rightBeds)
        {
            this.profile = profile;
            this.controlPoints = controlPoints;
            this.milestones = milestones;
            this.centres = centres;
            this.lefts = lefts;
            this.rights = rights;
            this.bridged = bridged;
            this.leftBeds = leftBeds;
            this.rightBeds = rightBeds;
            HasBridge = System.Array.IndexOf(bridged, true) >= 0;
            distances = new float[centres.Length];
            for (int station = 1; station < centres.Length; station++)
            {
                distances[station] = distances[station - 1] + Vector3.Distance(centres[station - 1], centres[station]);
            }

            Length = distances[^1];
        }

        /// <summary>The points the player clicked, in order, from the start of the trail.</summary>
        public IReadOnlyList<Vector3> ControlPoints => controlPoints;
        /// <summary>The middle of the trail at each station: on the ground, or on a bridge's deck.</summary>
        public IReadOnlyList<Vector3> Centres => centres;
        public int StationCount => centres.Length;
        /// <summary>Length along the ground, in metres.</summary>
        public float Length { get; }
        /// <summary>Part of the trail passes over water, on a bridge.</summary>
        public bool HasBridge { get; }

        public Vector3 Left(int station) => lefts[station];
        public Vector3 Right(int station) => rights[station];

        /// <summary>
        /// A point of the ground across a station, from 0 on the trail's left shoulder to
        /// ProfilePoints - 1 on its right one: the earth of the trail is laid through them.
        /// </summary>
        public Vector3 Profile(int station, int point) => profile[station * ProfilePoints + point];

        /// <summary>How far along the trail a station is from its start, in metres.</summary>
        public float DistanceTo(int station) => distances[station];

        /// <summary>The station one of the player's points stands at.</summary>
        public int StationOf(int controlPoint) => milestones[controlPoint];

        /// <summary>Whether a bridge carries the trail at a station, rather than the ground.</summary>
        public bool IsBridged(int station) => bridged[station];

        /// <summary>The height of the ground, or of the water's bed, under the left edge of a station.</summary>
        public float LeftBed(int station) => leftBeds[station];
        public float RightBed(int station) => rightBeds[station];

        /// <summary>The point of the riding surface a distance from the start of the trail, in metres.</summary>
        public Vector3 PointAt(float distance)
        {
            distance = Mathf.Clamp(distance, 0f, Length);
            // The last station at or before that distance.
            int station = System.Array.BinarySearch(distances, distance);
            if (station < 0) station = ~station - 1;
            station = Mathf.Clamp(station, 0, centres.Length - 2);

            float span = distances[station + 1] - distances[station];
            float progress = span > 0f ? (distance - distances[station]) / span : 0f;
            return Vector3.Lerp(centres[station], centres[station + 1], progress) + Vector3.up * SurfaceHeight;
        }

        /// <summary>Which way the trail heads at a distance from its start, slope included. Its y is negative going downhill.</summary>
        public Vector3 DirectionAt(float distance)
        {
            Vector3 direction = PointAt(distance + HeadingSpan) - PointAt(distance - HeadingSpan);
            return direction.sqrMagnitude > 0f ? direction.normalized : Vector3.forward;
        }

        /// <summary>
        /// How tightly the trail turns at a distance from its start, seen from above: one over
        /// the radius of the turn, in metres. Positive turns right, negative left, zero is straight.
        /// </summary>
        public float CurvatureAt(float distance)
        {
            Vector2 before = Flat(PointAt(distance - TurnSpan));
            Vector2 here = Flat(PointAt(distance));
            Vector2 after = Flat(PointAt(distance + TurnSpan));
            Vector2 into = here - before;
            Vector2 away = after - here;
            float product = into.magnitude * away.magnitude * (after - before).magnitude;
            if (product < 0.0001f) return 0f;

            // Twice the area of the triangle over the product of its sides is one over the radius of the circle through its corners.
            return 2f * (into.y * away.x - into.x * away.y) / product;
        }

        /// <summary>Lays a trail through points on the land. It takes two points to make one: with fewer there is none.</summary>
        public static Trail Through(IReadOnlyList<Vector3> points, Mountain mountain)
        {
            if (points.Count < 2) return null;

            // The line is drawn flat, seen from above, then dropped onto the ground.
            var line = new List<Vector2>();
            var milestones = new int[points.Count];
            for (int i = 0; i < points.Count - 1; i++)
            {
                milestones[i] = line.Count;
                Vector2 from = Flat(points[i]);
                Vector2 to = Flat(points[i + 1]);
                // Past either end, carry straight on.
                Vector2 before = i > 0 ? Flat(points[i - 1]) : 2f * from - to;
                Vector2 after = i + 2 < points.Count ? Flat(points[i + 2]) : 2f * to - from;

                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / StationSpacing));
                for (int step = 0; step < steps; step++) line.Add(Curve(before, from, to, after, (float)step / steps));
            }

            milestones[^1] = line.Count;
            line.Add(Flat(points[^1]));

            // A curve can swing wider than its points: keep it on the land.
            float limit = mountain.Shape.HalfSize - Width;
            for (int i = 0; i < line.Count; i++)
            {
                line[i] = new Vector2(Mathf.Clamp(line[i].x, -limit, limit), Mathf.Clamp(line[i].y, -limit, limit));
            }

            var centres = new Vector3[line.Count];
            var lefts = new Vector3[line.Count];
            var rights = new Vector3[line.Count];
            var profile = new Vector3[line.Count * ProfilePoints];
            var leftBeds = new float[line.Count];
            var rightBeds = new float[line.Count];
            // The height of the water under each station. No number where the station is dry.
            var water = new float[line.Count];
            for (int i = 0; i < line.Count; i++)
            {
                Vector2 heading = (line[Mathf.Min(i + 1, line.Count - 1)] - line[Mathf.Max(i - 1, 0)]).normalized;
                Vector2 toRight = new Vector2(heading.y, -heading.x) * (Width * 0.5f);
                centres[i] = OnGround(mountain, line[i]);
                lefts[i] = OnGround(mountain, line[i] - toRight);
                rights[i] = OnGround(mountain, line[i] + toRight);
                leftBeds[i] = lefts[i].y;
                rightBeds[i] = rights[i].y;

                for (int point = 0; point < ProfilePoints; point++)
                {
                    float reach = ProfileReach[point];
                    // Each side wanders on its own, the same way every time the trail is laid through here.
                    float wander = Mathf.PerlinNoise(line[i].x / WanderSpan + point * 17.3f, line[i].y / WanderSpan + 40f) * 2f - 1f;
                    profile[i * ProfilePoints + point] = reach == 0f ? centres[i] : OnGround(mountain, line[i] + toRight * (reach * (1f + EdgeWander * wander)));
                }

                water[i] = float.NaN;
                Wet(mountain, centres[i], ref water[i]);
                Wet(mountain, lefts[i], ref water[i]);
                Wet(mountain, rights[i], ref water[i]);
            }

            var bridged = new bool[line.Count];
            LayBridges(centres, lefts, rights, water, bridged);

            var controlPoints = new Vector3[points.Count];
            for (int i = 0; i < controlPoints.Length; i++) controlPoints[i] = points[i];
            return new Trail(controlPoints, milestones, centres, lefts, rights, profile, bridged, leftBeds, rightBeds);
        }

        /// <summary>Notes the water over a point of the ground, keeping the highest found so far.</summary>
        static void Wet(Mountain mountain, Vector3 ground, ref float water)
        {
            if (!mountain.IsUnderWater(ground, out float surface)) return;
            water = float.IsNaN(water) ? surface : Mathf.Max(water, surface);
        }

        /// <summary>
        /// Lifts the trail off the ground wherever it passes over water: each stretch of wet
        /// stations, with a few dry ones at either end, becomes the deck of a bridge.
        /// </summary>
        static void LayBridges(Vector3[] centres, Vector3[] lefts, Vector3[] rights, float[] water, bool[] bridged)
        {
            int count = centres.Length;
            int station = 0;
            while (station < count)
            {
                if (float.IsNaN(water[station]))
                {
                    station++;
                    continue;
                }

                int lastWet = station;
                for (int next = station + 1; next < count && next - lastWet <= SameBridge; next++)
                {
                    if (!float.IsNaN(water[next])) lastWet = next;
                }

                int from = Mathf.Max(station - Approach, 0);
                int to = Mathf.Min(lastWet + Approach, count - 1);
                LayDeck(centres, lefts, rights, water, bridged, from, to);
                station = to + 1;
            }
        }

        /// <summary>
        /// One bridge, from a station on one bank to a station on the other. Its deck runs
        /// straight between the two, level from edge to edge, and rises over its first and
        /// last stations by as much as it takes to clear the water all the way.
        /// </summary>
        static void LayDeck(Vector3[] centres, Vector3[] lefts, Vector3[] rights, float[] water, bool[] bridged, int from, int to)
        {
            int span = to - from;
            if (span < 1) return;

            float start = centres[from].y;
            float end = centres[to].y;
            float rise = 0f;
            for (int station = from; station <= to; station++)
            {
                if (!float.IsNaN(water[station])) rise = Mathf.Max(rise, water[station] + DeckClearance - Mathf.Lerp(start, end, (station - from) / (float)span));
            }

            // Both ends stay on the ground: that is where the bridge meets the trail.
            bridged[from] = true;
            bridged[to] = true;
            for (int station = from + 1; station < to; station++)
            {
                float ramp = Mathf.Clamp01(Mathf.Min(station - from, to - station) / (float)Approach);
                float deck = Mathf.Lerp(start, end, (station - from) / (float)span) + rise * Mathf.SmoothStep(0f, 1f, ramp);
                // On dry land the deck lies on the ground at the lowest.
                if (float.IsNaN(water[station])) deck = Mathf.Max(deck, centres[station].y, lefts[station].y, rights[station].y);

                centres[station].y = deck;
                lefts[station].y = deck;
                rights[station].y = deck;
                bridged[station] = true;
            }
        }

        static Vector2 Flat(Vector3 point) => new(point.x, point.z);

        static Vector3 OnGround(Mountain mountain, Vector2 spot)
        {
            return mountain.TryGetGround(spot.x, spot.y, out Vector3 ground) ? ground : new Vector3(spot.x, mountain.HeightAt(spot.x, spot.y), spot.y);
        }

        /// <summary>
        /// A centripetal Catmull-Rom curve from one point to the next. Unlike the plain kind,
        /// it does not loop or overshoot when the points are unevenly spaced.
        /// </summary>
        static Vector2 Curve(Vector2 before, Vector2 from, Vector2 to, Vector2 after, float progress)
        {
            float t0 = 0f;
            float t1 = t0 + Knot(before, from);
            float t2 = t1 + Knot(from, to);
            float t3 = t2 + Knot(to, after);
            float t = Mathf.Lerp(t1, t2, progress);

            Vector2 a1 = Blend(before, from, t0, t1, t);
            Vector2 a2 = Blend(from, to, t1, t2, t);
            Vector2 a3 = Blend(to, after, t2, t3, t);
            Vector2 b1 = Blend(a1, a2, t0, t2, t);
            Vector2 b2 = Blend(a2, a3, t1, t3, t);
            return Blend(b1, b2, t1, t2, t);
        }

        static float Knot(Vector2 a, Vector2 b) => Mathf.Max(Mathf.Sqrt(Vector2.Distance(a, b)), 0.001f);

        static Vector2 Blend(Vector2 a, Vector2 b, float ta, float tb, float t) => ((tb - t) * a + (t - ta) * b) / (tb - ta);
    }
}
