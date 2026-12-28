using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Where the stream's water lies: its course as the water's mesh drew it, station by
    /// station, with how far it spreads to either bank. Tells what is over the stream, and
    /// how high the water is there.
    /// </summary>
    sealed class StreamBand
    {
        // The middle of the stream at each station, at the height of its surface.
        readonly Vector3[] centres;
        // Across the stream at each station, level, from the middle towards its left reach.
        readonly Vector3[] sides;
        readonly float[] lefts;
        readonly float[] rights;
        // The square of land the whole stream fits in.
        readonly Rect extent;

        public StreamBand(Vector3[] centres, Vector3[] sides, float[] lefts, float[] rights)
        {
            this.centres = centres;
            this.sides = sides;
            this.lefts = lefts;
            this.rights = rights;

            float widest = 0f;
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            for (int station = 0; station < centres.Length; station++)
            {
                widest = Mathf.Max(widest, lefts[station], rights[station]);
                min = Vector2.Min(min, new Vector2(centres[station].x, centres[station].z));
                max = Vector2.Max(max, new Vector2(centres[station].x, centres[station].z));
            }

            extent = Rect.MinMaxRect(min.x - widest, min.y - widest, max.x + widest, max.y + widest);
        }

        /// <summary>
        /// Whether a place is over the stream, or within a margin of its banks, in metres,
        /// and the height of the water there.
        /// </summary>
        public bool TryGetSurface(float x, float z, float margin, out float surface)
        {
            surface = 0f;
            if (x < extent.xMin - margin || x > extent.xMax + margin || z < extent.yMin - margin || z > extent.yMax + margin) return false;

            for (int station = 0; station < centres.Length - 1; station++)
            {
                Vector3 from = centres[station];
                Vector3 to = centres[station + 1];
                float alongX = to.x - from.x;
                float alongZ = to.z - from.z;
                float length = alongX * alongX + alongZ * alongZ;
                if (length < 0.0001f) continue;

                // A little past either end, so no gap opens on the outside of a bend.
                float along = ((x - from.x) * alongX + (z - from.z) * alongZ) / length;
                if (along < -0.2f || along > 1.2f) continue;

                along = Mathf.Clamp01(along);
                Vector3 side = Vector3.Lerp(sides[station], sides[station + 1], along);
                float across = (x - Mathf.Lerp(from.x, to.x, along)) * side.x + (z - Mathf.Lerp(from.z, to.z, along)) * side.z;
                if (across > Mathf.Lerp(lefts[station], lefts[station + 1], along) + margin) continue;
                if (across < -Mathf.Lerp(rights[station], rights[station + 1], along) - margin) continue;

                surface = Mathf.Lerp(from.y, to.y, along);
                return true;
            }

            return false;
        }
    }
}
