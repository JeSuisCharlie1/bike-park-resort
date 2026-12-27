using System.Collections.Generic;
using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>Finds the land's surface straight above or below a place. False where there is no land.</summary>
    delegate bool GroundProbe(float x, float z, out Vector3 point);

    /// <summary>
    /// Builds the mountain's water: a flat sheet over the lake's hollow, which the land
    /// around it rises through, and the stream as a narrow band laid on the ground from its
    /// spring down into the lake.
    /// </summary>
    static class WaterMesh
    {
        // A point of the stream's band every so many metres: closer than the ground's facets, so none pokes through.
        const float StationSpacing = 1.5f;
        const float SpringWidth = 1.6f;
        const float MouthWidth = 5f;
        // How far the stream sits above the ground it runs on, and how far its sides reach down into it.
        const float Lift = 0.25f;
        const float BankDepth = 1.2f;

        public static Mesh Build(MountainShape shape, GroundProbe ground)
        {
            var mesh = new LowPolyMeshBuilder();
            if (shape.HasLake) AddLake(mesh, shape);
            if (shape.Stream.Count > 1) AddStream(mesh, shape.Stream, ground);
            return mesh.ToMesh("Water");
        }

        static void AddLake(LowPolyMeshBuilder mesh, MountainShape shape)
        {
            Vector3 centre = shape.Lake;
            float reach = shape.LakeReach;
            mesh.Quad(
                centre + new Vector3(-reach, 0f, -reach),
                centre + new Vector3(-reach, 0f, reach),
                centre + new Vector3(reach, 0f, reach),
                centre + new Vector3(reach, 0f, -reach),
                Vector2.zero);
        }

        static void AddStream(LowPolyMeshBuilder mesh, IReadOnlyList<Vector3> course, GroundProbe ground)
        {
            List<Vector3> centres = Resample(course);
            var lefts = new Vector3[centres.Count];
            var rights = new Vector3[centres.Count];
            for (int station = 0; station < centres.Count; station++)
            {
                Vector3 ahead = centres[Mathf.Min(station + 1, centres.Count - 1)] - centres[Mathf.Max(station - 1, 0)];
                Vector3 side = new Vector3(-ahead.z, 0f, ahead.x).normalized;
                // A trickle at the spring, a proper stream by the time it reaches the lake.
                float halfWidth = 0.5f * Mathf.Lerp(SpringWidth, MouthWidth, station / (float)(centres.Count - 1));

                Vector3 centre = OnGround(ground, centres[station]);
                Vector3 left = OnGround(ground, centres[station] + side * halfWidth);
                Vector3 right = OnGround(ground, centres[station] - side * halfWidth);
                // Water lies level from bank to bank, on the highest ground under it.
                float surface = Mathf.Max(centre.y, left.y, right.y) + Lift;
                lefts[station] = new Vector3(left.x, surface, left.z);
                rights[station] = new Vector3(right.x, surface, right.z);
            }

            Vector3 down = Vector3.down * BankDepth;
            for (int station = 0; station < centres.Count - 1; station++)
            {
                Vector3 left = lefts[station];
                Vector3 right = rights[station];
                Vector3 nextLeft = lefts[station + 1];
                Vector3 nextRight = rights[station + 1];
                mesh.Quad(left, nextLeft, nextRight, right, Vector2.zero);
                // Sides, so the band never shows a gap where the ground falls away under an edge.
                mesh.Quad(nextLeft, left, left + down, nextLeft + down, Vector2.zero);
                mesh.Quad(right, nextRight, nextRight + down, right + down, Vector2.zero);
            }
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
    }
}
