using System.Collections.Generic;
using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// A bike trail: a smooth line through the points the player clicked, laid on the ground.
    /// It is cut into stations a step apart, each with a centre and two edges resting on the
    /// land, which is what the trail's mesh, and later its riders, follow.
    /// </summary>
    public sealed class Trail
    {
        /// <summary>Width of the riding surface, in metres.</summary>
        public const float Width = 2.4f;

        const float StationSpacing = 1.5f;

        readonly Vector3[] controlPoints;
        readonly Vector3[] centres;
        readonly Vector3[] lefts;
        readonly Vector3[] rights;

        Trail(Vector3[] controlPoints, Vector3[] centres, Vector3[] lefts, Vector3[] rights, bool crossesWater)
        {
            this.controlPoints = controlPoints;
            this.centres = centres;
            this.lefts = lefts;
            this.rights = rights;
            CrossesWater = crossesWater;
            for (int station = 1; station < centres.Length; station++) Length += Vector3.Distance(centres[station - 1], centres[station]);
        }

        /// <summary>The points the player clicked, in order, from the start of the trail.</summary>
        public IReadOnlyList<Vector3> ControlPoints => controlPoints;
        /// <summary>The middle of the trail at each station, on the ground.</summary>
        public IReadOnlyList<Vector3> Centres => centres;
        public int StationCount => centres.Length;
        /// <summary>Length along the ground, in metres.</summary>
        public float Length { get; }
        /// <summary>Part of the trail runs through the lake: it cannot be built.</summary>
        public bool CrossesWater { get; }

        public Vector3 Left(int station) => lefts[station];
        public Vector3 Right(int station) => rights[station];

        /// <summary>Lays a trail through points on the land. It takes two points to make one: with fewer there is none.</summary>
        public static Trail Through(IReadOnlyList<Vector3> points, Hill hill)
        {
            if (points.Count < 2) return null;

            // The line is drawn flat, seen from above, then dropped onto the ground.
            var line = new List<Vector2>();
            for (int i = 0; i < points.Count - 1; i++)
            {
                Vector2 from = Flat(points[i]);
                Vector2 to = Flat(points[i + 1]);
                // Past either end, carry straight on.
                Vector2 before = i > 0 ? Flat(points[i - 1]) : 2f * from - to;
                Vector2 after = i + 2 < points.Count ? Flat(points[i + 2]) : 2f * to - from;

                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / StationSpacing));
                for (int step = 0; step < steps; step++) line.Add(Curve(before, from, to, after, (float)step / steps));
            }

            line.Add(Flat(points[^1]));

            // A curve can swing wider than its points: keep it on the land.
            float limit = hill.Shape.HalfSize - Width;
            for (int i = 0; i < line.Count; i++)
            {
                line[i] = new Vector2(Mathf.Clamp(line[i].x, -limit, limit), Mathf.Clamp(line[i].y, -limit, limit));
            }

            var centres = new Vector3[line.Count];
            var lefts = new Vector3[line.Count];
            var rights = new Vector3[line.Count];
            bool crossesWater = false;
            for (int i = 0; i < line.Count; i++)
            {
                Vector2 heading = (line[Mathf.Min(i + 1, line.Count - 1)] - line[Mathf.Max(i - 1, 0)]).normalized;
                Vector2 toRight = new Vector2(heading.y, -heading.x) * (Width * 0.5f);
                centres[i] = OnGround(hill, line[i]);
                lefts[i] = OnGround(hill, line[i] - toRight);
                rights[i] = OnGround(hill, line[i] + toRight);
                crossesWater |= Mathf.Min(centres[i].y, lefts[i].y, rights[i].y) < hill.Shape.WaterLevel;
            }

            var controlPoints = new Vector3[points.Count];
            for (int i = 0; i < controlPoints.Length; i++) controlPoints[i] = points[i];
            return new Trail(controlPoints, centres, lefts, rights, crossesWater);
        }

        static Vector2 Flat(Vector3 point) => new(point.x, point.z);

        static Vector3 OnGround(Hill hill, Vector2 spot)
        {
            return hill.TryGetGround(spot.x, spot.y, out Vector3 ground) ? ground : new Vector3(spot.x, hill.HeightAt(spot.x, spot.y), spot.y);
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
