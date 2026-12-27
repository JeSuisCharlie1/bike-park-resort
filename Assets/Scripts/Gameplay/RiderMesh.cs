using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Builds a rider on a mountain bike, standing on the pedals as riders do going downhill.
    /// Life-size, in metres: the tyres touch the ground at the origin and the bike points
    /// forward. Left is -x, right is +x.
    /// </summary>
    static class RiderMesh
    {
        const float WheelRadius = 0.36f;
        const float WheelWidth = 0.16f;
        const int WheelSides = 8;

        // The bike, from the side.
        static readonly Vector3 RearAxle = new(0f, WheelRadius, -0.56f);
        static readonly Vector3 FrontAxle = new(0f, WheelRadius, 0.6f);
        static readonly Vector3 Crank = new(0f, 0.34f, -0.05f);
        static readonly Vector3 Saddle = new(0f, 0.88f, -0.3f);
        static readonly Vector3 Stem = new(0f, 1f, 0.4f);
        const float HandlebarHalfWidth = 0.32f;

        // The rider, from the side.
        static readonly Vector3 Hips = new(0f, 1.02f, -0.24f);
        static readonly Vector3 Shoulders = new(0f, 1.38f, 0.12f);
        static readonly Vector3 Head = new(0f, 1.62f, 0.22f);

        public static Mesh Build()
        {
            var mesh = new LowPolyMeshBuilder();
            AddBike(mesh);
            AddRider(mesh);
            return mesh.ToMesh("Rider");
        }

        static void AddBike(LowPolyMeshBuilder mesh)
        {
            Wheel(mesh, RearAxle);
            Wheel(mesh, FrontAxle);

            // Thicker than a real frame: it has to read from far above.
            Beam(mesh, Crank, Saddle, 0.1f, 0.1f, Swatch.Marker, 0.4f);
            Beam(mesh, Crank, Stem, 0.11f, 0.13f, Swatch.Marker, 0.8f);
            Beam(mesh, Saddle, Stem, 0.1f, 0.1f, Swatch.Marker, 1f);
            Beam(mesh, Saddle, RearAxle, 0.1f, 0.08f, Swatch.Marker, 0.6f);
            Beam(mesh, Crank, RearAxle, 0.1f, 0.08f, Swatch.Marker, 0.2f);
            Beam(mesh, Stem, FrontAxle, 0.11f, 0.1f, Swatch.Tyre, 1f);
            Beam(mesh, Stem + Vector3.left * HandlebarHalfWidth, Stem + Vector3.right * HandlebarHalfWidth, 0.07f, 0.07f, Swatch.Tyre, 0.6f);
        }

        static void AddRider(LowPolyMeshBuilder mesh)
        {
            Beam(mesh, Hips, Shoulders, 0.36f, 0.2f, Swatch.Jersey, 0.8f);
            Beam(mesh, Head + Vector3.down * 0.13f, Head + Vector3.up * 0.13f, 0.25f, 0.3f, Swatch.Helmet, 0.9f);

            // Pedals level, one foot forward, knees bent: ready for what the trail throws.
            Limbs(mesh, side: -1f, footForward: 0.16f);
            Limbs(mesh, side: 1f, footForward: -0.16f);
        }

        static void Limbs(LowPolyMeshBuilder mesh, float side, float footForward)
        {
            Vector3 hip = Hips + Vector3.right * (side * 0.11f);
            Vector3 foot = Crank + new Vector3(side * 0.14f, 0f, footForward);
            Vector3 knee = Vector3.Lerp(hip, foot, 0.48f) + new Vector3(side * 0.03f, 0.04f, 0.22f);
            Beam(mesh, hip, knee, 0.14f, 0.15f, Swatch.Tyre, 0.9f);
            Beam(mesh, knee, foot, 0.11f, 0.12f, Swatch.Tyre, 0.5f);

            Vector3 shoulder = Shoulders + new Vector3(side * 0.2f, -0.04f, 0f);
            Vector3 hand = Stem + new Vector3(side * (HandlebarHalfWidth - 0.04f), 0.03f, 0f);
            Beam(mesh, shoulder, hand, 0.1f, 0.1f, Swatch.Jersey, 0.3f);
        }

        /// <summary>A thick disc standing upright, rolling forward.</summary>
        static void Wheel(LowPolyMeshBuilder mesh, Vector3 axle)
        {
            Vector3 half = Vector3.right * (WheelWidth * 0.5f);
            for (int side = 0; side < WheelSides; side++)
            {
                Vector3 from = axle + Rim(side);
                Vector3 to = axle + Rim(side + 1);
                // Two tones around the tyre, so the wheel reads as round.
                Vector2 tread = PaletteAtlas.Uv(Swatch.Tyre, side % 2 == 0 ? 0.1f : 0.45f);
                Vector2 flank = PaletteAtlas.Uv(Swatch.Tyre, 0.3f);
                Face(mesh, from - half, to - half, to + half, from + half, from + to - axle - axle, tread);
                Facing(mesh, axle - half, from - half, to - half, Vector3.left, flank);
                Facing(mesh, axle + half, from + half, to + half, Vector3.right, flank);
            }
        }

        static Vector3 Rim(int side)
        {
            float angle = side * Mathf.PI * 2f / WheelSides;
            return new Vector3(0f, Mathf.Cos(angle), Mathf.Sin(angle)) * WheelRadius;
        }

        /// <summary>A box stretched between two points, a width across and a depth the other way.</summary>
        static void Beam(LowPolyMeshBuilder mesh, Vector3 from, Vector3 to, float width, float depth, Swatch swatch, float shade)
        {
            Vector3 along = (to - from).normalized;
            Vector3 across = Vector3.Cross(Vector3.up, along);
            // A beam standing straight up has no level direction of its own.
            across = across.sqrMagnitude < 0.001f ? Vector3.right : across.normalized;
            Vector3 over = Vector3.Cross(along, across);
            Vector3 x = across * (width * 0.5f);
            Vector3 y = over * (depth * 0.5f);

            Vector3[] offsets = { -x - y, x - y, x + y, -x + y };
            Vector2 uv = PaletteAtlas.Uv(swatch, shade);
            for (int corner = 0; corner < offsets.Length; corner++)
            {
                Vector3 one = offsets[corner];
                Vector3 other = offsets[(corner + 1) % offsets.Length];
                Face(mesh, from + one, from + other, to + other, to + one, one + other, uv);
            }

            Face(mesh, from + offsets[0], from + offsets[1], from + offsets[2], from + offsets[3], -along, uv);
            Face(mesh, to + offsets[0], to + offsets[1], to + offsets[2], to + offsets[3], along, uv);
        }

        /// <summary>A four-cornered face, turned so its front looks the way given.</summary>
        static void Face(LowPolyMeshBuilder mesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Vector2 uv)
        {
            if (LooksAway(a, b, c, outward)) mesh.Quad(d, c, b, a, uv);
            else mesh.Quad(a, b, c, d, uv);
        }

        /// <summary>A triangle, turned so its front looks the way given.</summary>
        static void Facing(LowPolyMeshBuilder mesh, Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Vector2 uv)
        {
            if (LooksAway(a, b, c, outward)) mesh.Triangle(c, b, a, uv);
            else mesh.Triangle(a, b, c, uv);
        }

        // A face wound clockwise seen from its front has its front along this cross product.
        static bool LooksAway(Vector3 a, Vector3 b, Vector3 c, Vector3 outward) => Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f;
    }
}
