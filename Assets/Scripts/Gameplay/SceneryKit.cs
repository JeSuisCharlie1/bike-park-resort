using System;
using System.Collections.Generic;
using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// One model of the scenery kit, as bare faces: three corners each, in metres from the
    /// model's foot, and the swatch of the palette each face is painted from.
    /// </summary>
    [Serializable]
    public sealed class SceneryModel
    {
        [SerializeField] string name;
        [SerializeField] string family;
        [SerializeField] Vector3[] corners;
        [SerializeField] Swatch[] faces;
        [SerializeField] float[] ups;
        [SerializeField] float[] rises;
        [SerializeField] float height;
        [SerializeField] float radius;

        public SceneryModel(string name, string family, Vector3[] corners, Swatch[] faces)
        {
            this.name = name;
            this.family = family;
            this.corners = corners;
            this.faces = faces;
            foreach (Vector3 corner in corners)
            {
                height = Mathf.Max(height, corner.y);
                radius = Mathf.Max(radius, new Vector2(corner.x, corner.z).magnitude);
            }

            // Worked out once here rather than for every tree of every forest.
            ups = new float[faces.Length];
            rises = new float[faces.Length];
            for (int face = 0; face < faces.Length; face++)
            {
                Vector3 a = corners[face * 3];
                Vector3 b = corners[face * 3 + 1];
                Vector3 c = corners[face * 3 + 2];
                ups[face] = Vector3.Cross(b - a, c - a).normalized.y;
                rises[face] = Mathf.Clamp01((a.y + b.y + c.y) / (3f * Mathf.Max(height, 0.01f)));
            }
        }

        public string Name => name;
        /// <summary>The models that can stand in for each other: "Pine" for Pine_A, Pine_B...</summary>
        public string Family => family;
        /// <summary>Three corners per face, wound clockwise seen from the face's front.</summary>
        public Vector3[] Corners => corners;
        public Swatch[] Faces => faces;
        /// <summary>How much each face looks up: 1 for a face lying flat, 0 for an upright one, -1 for one looking down.</summary>
        public float[] Ups => ups;
        /// <summary>How far up the model each face is, from 0 at its foot to 1 at its top.</summary>
        public float[] Rises => rises;
        /// <summary>How far the model stands above its foot.</summary>
        public float Height => height;
        /// <summary>How far the model reaches from its foot across the ground.</summary>
        public float Radius => radius;
    }

    /// <summary>
    /// The trees, bushes and rocks the mountain is dressed with. They are modelled in Blender
    /// (see Tools/Blender) and baked into this asset by the scene builder, so the mountain
    /// can stamp thousands of them into its scenery without touching the model files.
    /// </summary>
    public sealed class SceneryKit : ScriptableObject
    {
        public const string Pine = "Pine";
        public const string SnowyPine = "Pine_Snowy";
        public const string Broadleaf = "Broadleaf";
        public const string Bush = "Bush";
        public const string Deadwood = "Deadwood";
        public const string Boulder = "Rock_Boulder";
        public const string Block = "Rock_Block";
        public const string Spire = "Rock_Spire";
        public const string Slab = "Rock_Slab";
        public const string Grass = "Grass";
        public const string Reed = "Reed";
        public const string Stump = "Stump";
        public const string Log = "Log";

        [SerializeField] List<SceneryModel> models = new();

        Dictionary<string, List<SceneryModel>> families;

        public IReadOnlyList<SceneryModel> Models => models;

        /// <summary>Replaces the kit's models with freshly baked ones.</summary>
        public void Fill(IEnumerable<SceneryModel> baked)
        {
            models = new List<SceneryModel>(baked);
            families = null;
        }

        /// <summary>The models of a family. Empty when the kit has none.</summary>
        public IReadOnlyList<SceneryModel> Family(string family)
        {
            if (families == null)
            {
                families = new Dictionary<string, List<SceneryModel>>();
                foreach (SceneryModel model in models)
                {
                    if (!families.TryGetValue(model.Family, out List<SceneryModel> members)) families.Add(model.Family, members = new List<SceneryModel>());
                    members.Add(model);
                }
            }

            return families.TryGetValue(family, out List<SceneryModel> found) ? found : Array.Empty<SceneryModel>();
        }

        void OnEnable() => families = null;
    }
}
