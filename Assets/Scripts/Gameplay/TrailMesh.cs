using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Builds a trail's look: a band of packed earth following the ground, raised a little
    /// above it with low banks on its sides, so the land's facets never poke through.
    /// </summary>
    static class TrailMesh
    {
        // How far the surface sits above the ground, and how far its banks reach down into it.
        const float Lift = 0.2f;
        const float BankDepth = 0.7f;
        const float PostWidth = 0.7f;
        const float PostHeight = 3.2f;

        public static void AddTrail(LowPolyMeshBuilder mesh, Trail trail, Swatch swatch)
        {
            Vector3 lift = Vector3.up * Lift;
            Vector3 down = Vector3.down * (Lift + BankDepth);
            int last = trail.StationCount - 1;
            for (int station = 0; station < last; station++)
            {
                Vector3 left = trail.Left(station) + lift;
                Vector3 right = trail.Right(station) + lift;
                Vector3 nextLeft = trail.Left(station + 1) + lift;
                Vector3 nextRight = trail.Right(station + 1) + lift;

                // Each stretch gets its own tone: the band reads as slabs of earth, not as a ribbon.
                float shade = 0.25f + 0.5f * Mathf.Repeat(station * 0.618034f, 1f);
                mesh.Quad(left, nextLeft, nextRight, right, PaletteAtlas.Uv(swatch, shade));
                Vector2 bank = PaletteAtlas.Uv(swatch, shade * 0.4f);
                mesh.Quad(nextLeft, left, left + down, nextLeft + down, bank);
                mesh.Quad(right, nextRight, nextRight + down, right + down, bank);
            }

            // Close both ends.
            Vector2 end = PaletteAtlas.Uv(swatch, 0.1f);
            Vector3 startLeft = trail.Left(0) + lift;
            Vector3 startRight = trail.Right(0) + lift;
            Vector3 endLeft = trail.Left(last) + lift;
            Vector3 endRight = trail.Right(last) + lift;
            mesh.Quad(startLeft, startRight, startRight + down, startLeft + down, end);
            mesh.Quad(endRight, endLeft, endLeft + down, endRight + down, end);
        }

        /// <summary>A marker post standing on a point of the ground.</summary>
        public static void AddPost(LowPolyMeshBuilder mesh, Vector3 foot)
        {
            float half = PostWidth * 0.5f;
            Vector3 bottom = foot + Vector3.down * BankDepth;
            Vector3 top = foot + Vector3.up * PostHeight;
            // Corners in order around the post, turning left seen from above, so each side faces outwards.
            var corners = new[] { new Vector3(-half, 0f, -half), new Vector3(half, 0f, -half), new Vector3(half, 0f, half), new Vector3(-half, 0f, half) };
            for (int side = 0; side < corners.Length; side++)
            {
                Vector3 from = corners[side];
                Vector3 to = corners[(side + 1) % corners.Length];
                mesh.Quad(top + from, top + to, bottom + to, bottom + from, PaletteAtlas.Uv(Swatch.Marker, side % 2 == 0 ? 0.2f : 0.7f));
            }

            mesh.Quad(top + corners[0], top + corners[3], top + corners[2], top + corners[1], PaletteAtlas.Uv(Swatch.Marker, 1f));
        }
    }
}
