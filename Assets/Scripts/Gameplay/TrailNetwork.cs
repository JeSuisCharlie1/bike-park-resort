using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The resort's trails. Building one lays its band of earth on the mountain, throws a
    /// wooden bridge over the water in its way and fells the trees. A built trail can be
    /// laid again through other points: that is how it grows, one point at a time, while the
    /// player draws it.
    /// </summary>
    public sealed class TrailNetwork : MonoBehaviour
    {
        // How far from a trail's edge the trees are felled, in metres: no crown hangs over the riders.
        const float Clearance = 3.5f;

        [SerializeField] Mountain mountain;
        [Tooltip("The palette atlas material shared by every low-poly mesh.")]
        [SerializeField] Material material;

        readonly List<Trail> trails = new();
        // What draws each trail, in the order of the trails.
        readonly List<View> views = new();
        // Trails built since the mountain was made: names them.
        int built;

        public IReadOnlyList<Trail> Trails => trails;

        public event Action<Trail> TrailBuilt;
        /// <summary>A built trail was laid again through other points: the first is gone, the second stands in its place.</summary>
        public event Action<Trail, Trail> TrailLaidAgain;
        public event Action<Trail> TrailRemoved;
        /// <summary>Every trail is gone: the mountain they were built on has been replaced.</summary>
        public event Action Cleared;

        void OnEnable() => mountain.Rebuilt += Clear;

        void OnDisable() => mountain.Rebuilt -= Clear;

        /// <summary>Whether a trail through these points could be built: it takes two points.</summary>
        public bool CanBuild(Trail trail) => trail != null;

        /// <summary>Builds a trail through points on the land. Returns null when it cannot be built.</summary>
        public Trail Build(IReadOnlyList<Vector3> points)
        {
            Trail trail = Trail.Through(points, mountain);
            if (!CanBuild(trail)) return null;

            built++;
            var view = new View($"Trail {built}", transform, material);
            trails.Add(trail);
            views.Add(view);
            view.Show(trail);

            mountain.ClearScenery(trail.Centres, Trail.Width * 0.5f + Clearance);
            TrailBuilt?.Invoke(trail);
            return trail;
        }

        /// <summary>
        /// Lays a built trail again through other points: one more, to carry it on, or one
        /// fewer, to take its last stretch back. The trail it returns stands in place of the
        /// old one. Returns null, and leaves the old one be, when it cannot be built.
        /// Trees felled for a stretch that is taken back do not grow again.
        /// </summary>
        public Trail LayAgain(Trail old, IReadOnlyList<Vector3> points)
        {
            int index = trails.IndexOf(old);
            if (index < 0) return null;

            Trail trail = Trail.Through(points, mountain);
            if (!CanBuild(trail)) return null;

            trails[index] = trail;
            views[index].Show(trail);

            // Only what changed needs clearing: a new point bends the stretch before it, and no more.
            int same = 0;
            while (same < points.Count && same < old.ControlPoints.Count && points[same] == old.ControlPoints[same]) same++;
            var changed = new List<Vector3>();
            for (int station = trail.StationOf(Mathf.Clamp(same - 2, 0, points.Count - 1)); station < trail.StationCount; station++) changed.Add(trail.Centres[station]);
            mountain.ClearScenery(changed, Trail.Width * 0.5f + Clearance);

            TrailLaidAgain?.Invoke(old, trail);
            return trail;
        }

        /// <summary>Takes a built trail away. Trees felled for it do not grow again.</summary>
        public void Remove(Trail trail)
        {
            int index = trails.IndexOf(trail);
            if (index < 0) return;

            views[index].Discard();
            views.RemoveAt(index);
            trails.RemoveAt(index);
            TrailRemoved?.Invoke(trail);
        }

        void Clear()
        {
            foreach (View view in views) view.Discard();
            views.Clear();
            trails.Clear();
            built = 0;
            Cleared?.Invoke();
        }

        void OnDestroy()
        {
            foreach (View view in views) view.DiscardMeshes();
        }

        /// <summary>
        /// What draws one trail: its earth, lying on the ground, and under it its bridges,
        /// which stand above the water and cast their shadow on it.
        /// </summary>
        sealed class View
        {
            readonly GameObject earth;
            readonly GameObject bridges;

            public View(string name, Transform parent, Material material)
            {
                // A band lying on the ground: its shadow would only darken its own banks.
                earth = Part(name, parent, material, ShadowCastingMode.Off);
                bridges = Part("Bridges", earth.transform, material, ShadowCastingMode.On);
            }

            public void Show(Trail trail)
            {
                DiscardMeshes();

                var builder = new LowPolyMeshBuilder();
                TrailMesh.AddEarth(builder, trail, Swatch.Dirt);
                earth.GetComponent<MeshFilter>().sharedMesh = builder.ToMesh(earth.name);

                builder = new LowPolyMeshBuilder();
                TrailMesh.AddBridges(builder, trail);
                bridges.SetActive(!builder.IsEmpty);
                if (!builder.IsEmpty) bridges.GetComponent<MeshFilter>().sharedMesh = builder.ToMesh($"{earth.name} Bridges");
            }

            public void Discard()
            {
                DiscardMeshes();
                Destroy(earth);
            }

            public void DiscardMeshes()
            {
                foreach (GameObject part in new[] { earth, bridges })
                {
                    if (part == null) continue;

                    var filter = part.GetComponent<MeshFilter>();
                    if (filter.sharedMesh != null) Destroy(filter.sharedMesh);
                    filter.sharedMesh = null;
                }
            }

            static GameObject Part(string name, Transform parent, Material material, ShadowCastingMode shadows)
            {
                var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                part.transform.SetParent(parent, false);
                var meshRenderer = part.GetComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = material;
                meshRenderer.shadowCastingMode = shadows;
                return part;
            }
        }
    }
}
