using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Paints the rider kit's model into meshes, in one of a few looks: the same rider and
    /// bike in other colours, so that no two riders in a row are dressed alike.
    /// </summary>
    static class RiderMesh
    {
        // Each look repaints the model by swapping swatches: a face painted from the first
        // takes the second instead. The swaps are not chained. The same table draws the
        // previews in Tools/Blender/make_riders.py.
        static readonly (Swatch from, Swatch to)[][] Looks =
        {
            // Classic: the model as it was painted.
            new (Swatch, Swatch)[0],
            // Teal
            new[] { (Swatch.Jersey, Swatch.Marker), (Swatch.Marker, Swatch.Water), (Swatch.Helmet, Swatch.Tyre), (Swatch.Pack, Swatch.Shorts), (Swatch.Shoe, Swatch.Tyre) },
            // Heather
            new[] { (Swatch.Jersey, Swatch.Heather), (Swatch.Marker, Swatch.Jersey), (Swatch.Skin, Swatch.SkinDeep), (Swatch.Pack, Swatch.Tyre) },
            // Sunny
            new[] { (Swatch.Jersey, Swatch.Blossom), (Swatch.Marker, Swatch.Tyre), (Swatch.Helmet, Swatch.Marker), (Swatch.Shorts, Swatch.Tyre), (Swatch.Pack, Swatch.Water) },
            // Racer
            new[] { (Swatch.Jersey, Swatch.JerseyRed), (Swatch.Marker, Swatch.Blossom), (Swatch.Helmet, Swatch.JerseyRed), (Swatch.Shorts, Swatch.Tyre), (Swatch.Pack, Swatch.Rock), (Swatch.Shoe, Swatch.Tyre) },
        };

        public static int LookCount => Looks.Length;

        /// <summary>The rider on the bike, without the wheels.</summary>
        public static Mesh Build(RiderKit kit, int look)
        {
            var mesh = new LowPolyMeshBuilder();
            Paint(mesh, kit.Bike, look);
            Paint(mesh, kit.Body, look);
            return mesh.ToMesh("Rider");
        }

        /// <summary>One wheel, around its axle.</summary>
        public static Mesh BuildWheel(RiderKit kit, int look)
        {
            var mesh = new LowPolyMeshBuilder();
            Paint(mesh, kit.Wheel, look);
            return mesh.ToMesh("Rider Wheel");
        }

        static void Paint(LowPolyMeshBuilder mesh, SceneryModel model, int look)
        {
            Vector3[] corners = model.Corners;
            Swatch[] faces = model.Faces;
            float[] ups = model.Ups;
            for (int face = 0; face < faces.Length; face++)
            {
                // Lighter where a face looks up, darker where it looks down: the shapes read from far above.
                Vector2 uv = PaletteAtlas.Uv(Worn(faces[face], look), 0.55f + 0.3f * ups[face]);
                mesh.Triangle(corners[face * 3], corners[face * 3 + 1], corners[face * 3 + 2], uv);
            }
        }

        /// <summary>The swatch a look wears where the model was painted from another.</summary>
        static Swatch Worn(Swatch painted, int look)
        {
            foreach ((Swatch from, Swatch to) in Looks[look])
            {
                if (from == painted) return to;
            }

            return painted;
        }
    }
}
