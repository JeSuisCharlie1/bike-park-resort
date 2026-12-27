using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The resort's trails. Building one lays its band of earth on the mountain and fells the
    /// trees in its way.
    /// </summary>
    public sealed class TrailNetwork : MonoBehaviour
    {
        // How far from a trail's edge the trees are felled, in metres: no crown hangs over the riders.
        const float Clearance = 3.5f;

        [SerializeField] Mountain mountain;
        [Tooltip("The palette atlas material shared by every low-poly mesh.")]
        [SerializeField] Material material;

        readonly List<Trail> trails = new();
        readonly List<Mesh> meshes = new();
        readonly List<GameObject> views = new();

        public IReadOnlyList<Trail> Trails => trails;

        public event Action<Trail> TrailBuilt;
        /// <summary>Every trail is gone: the mountain they were built on has been replaced.</summary>
        public event Action Cleared;

        void OnEnable() => mountain.Rebuilt += Clear;

        void OnDisable() => mountain.Rebuilt -= Clear;

        /// <summary>Whether a trail through these points could be built: it takes two points, and dry land all the way.</summary>
        public bool CanBuild(Trail trail) => trail != null && !trail.CrossesWater;

        /// <summary>Builds a trail through points on the land. Returns null when it cannot be built.</summary>
        public Trail Build(IReadOnlyList<Vector3> points)
        {
            Trail trail = Trail.Through(points, mountain);
            if (!CanBuild(trail)) return null;

            trails.Add(trail);

            var builder = new LowPolyMeshBuilder();
            TrailMesh.AddTrail(builder, trail, Swatch.Soil);
            Mesh mesh = builder.ToMesh($"Trail {trails.Count}");
            meshes.Add(mesh);

            var view = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            view.transform.SetParent(transform, false);
            views.Add(view);
            view.GetComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = view.GetComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            // A band lying on the ground: its shadow would only darken its own banks.
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;

            mountain.ClearScenery(trail.Centres, Trail.Width * 0.5f + Clearance);
            TrailBuilt?.Invoke(trail);
            return trail;
        }

        void Clear()
        {
            foreach (GameObject view in views) Destroy(view);
            foreach (Mesh mesh in meshes) Destroy(mesh);
            views.Clear();
            meshes.Clear();
            trails.Clear();
            Cleared?.Invoke();
        }

        void OnDestroy()
        {
            foreach (Mesh mesh in meshes) Destroy(mesh);
        }
    }
}
