using System.Collections.Generic;
using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The resort's land. Generates the ground, its trees and rocks, and the lake from a seed,
    /// in the Editor as well as in play, so the hill is visible without pressing Play. The
    /// meshes are rebuilt on load and never saved with the scene.
    /// It also answers where the ground is, under the pointer or under a point, and fells the
    /// trees where the resort builds.
    /// </summary>
    [ExecuteAlways]
    public sealed class Hill : MonoBehaviour
    {
        [SerializeField] MeshFilter ground;
        [SerializeField] MeshFilter scenery;
        [SerializeField] MeshFilter water;

        [Header("Shape")]
        [Tooltip("Side of the square of land, in metres.")]
        [SerializeField, Min(40f)] float size = 300f;
        [Tooltip("How far the summit rises above the flat land, in metres.")]
        [SerializeField, Min(0f)] float peakHeight = 56f;
        [SerializeField] float waterLevel = 0.8f;
        [Tooltip("The same seed always gives the same hill.")]
        [SerializeField] int seed = 7;

        [Header("Low-poly look")]
        [Tooltip("Size of a facet of ground, in metres. Bigger is chunkier.")]
        [SerializeField, Min(1f)] float cellSize = 5f;
        [Tooltip("How far the block of earth reaches below the land, in metres.")]
        [SerializeField, Min(0f)] float skirtDepth = 14f;

        // Cleared ground is remembered as squares this wide, in metres.
        const float ClearingCell = 2f;

        readonly List<Mesh> meshes = new();
        readonly HashSet<Vector2Int> cleared = new();
        MeshCollider groundCollider;
        Mesh sceneryMesh;

        // Room for the trees that stand on the summit.
        const float TallestTree = 16f;

        public HillShape Shape { get; private set; }

        /// <summary>
        /// The points a view has to hold to show the whole block of land: the foot and the
        /// treetops of its four corners, and the treetops of the summit.
        /// </summary>
        public Vector3[] Outline()
        {
            float half = Shape.HalfSize;
            var points = new Vector3[9];
            for (int corner = 0; corner < 4; corner++)
            {
                float x = (corner & 1) == 0 ? -half : half;
                float z = (corner & 2) == 0 ? -half : half;
                points[corner * 2] = new Vector3(x, -skirtDepth, z);
                points[corner * 2 + 1] = new Vector3(x, Shape.Height(x, z) + TallestTree, z);
            }

            points[8] = Shape.Summit + Vector3.up * TallestTree;
            return points;
        }

        void OnEnable() => Rebuild();

        void OnDisable() => Clear();

#if UNITY_EDITOR
        void OnValidate()
        {
            // Meshes cannot be swapped during validation: wait for the Editor's next tick.
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && isActiveAndEnabled) Rebuild();
            };
        }
#endif

        /// <summary>Height of the land at a point, in metres. Outside the land, the height at its nearest edge.</summary>
        public float HeightAt(float x, float z)
        {
            float half = Shape.HalfSize;
            return Shape.Height(Mathf.Clamp(x, -half, half), Mathf.Clamp(z, -half, half));
        }

        /// <summary>
        /// Where a ray meets the land, the way a click picks a place on it. The lake and the
        /// earth walls around the block are not places to build: they give no answer.
        /// </summary>
        public bool TryPick(Ray ray, out Vector3 point)
        {
            return TryHit(ray, out point) && point.y >= Shape.WaterLevel;
        }

        /// <summary>
        /// The point of the land's surface straight above or below a position, facets and all.
        /// Under the lake, that is the lake's bed.
        /// </summary>
        public bool TryGetGround(float x, float z, out Vector3 point)
        {
            return TryHit(new Ray(new Vector3(x, 1000f, z), Vector3.down), out point);
        }

        bool TryHit(Ray ray, out Vector3 point)
        {
            point = default;
            if (groundCollider == null || !groundCollider.Raycast(ray, out RaycastHit hit, 5000f)) return false;
            // The earth walls around the block are not ground.
            if (hit.normal.y < 0.2f) return false;

            point = hit.point;
            return true;
        }

        /// <summary>Fells the trees and removes the rocks within a distance of a path, in metres.</summary>
        public void ClearScenery(IEnumerable<Vector3> path, float radius)
        {
            int reach = Mathf.CeilToInt(radius / ClearingCell);
            foreach (Vector3 point in path)
            {
                Vector2Int centre = ClearingCellAt(point.x, point.z);
                for (int dz = -reach; dz <= reach; dz++)
                {
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        if (new Vector2(dx, dz).magnitude * ClearingCell <= radius) cleared.Add(centre + new Vector2Int(dx, dz));
                    }
                }
            }

            RebuildScenery();
        }

        public bool IsCleared(float x, float z) => cleared.Contains(ClearingCellAt(x, z));

        static Vector2Int ClearingCellAt(float x, float z) => new(Mathf.FloorToInt(x / ClearingCell), Mathf.FloorToInt(z / ClearingCell));

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            Clear();
            Shape = new HillShape(size, peakHeight, waterLevel, seed);
            if (ground == null || scenery == null || water == null) return;

            Mesh groundMesh = GroundMesh.Build(Shape, cellSize, skirtDepth, seed);
            Show(ground, groundMesh);
            if (ground.TryGetComponent(out groundCollider)) groundCollider.sharedMesh = groundMesh;
            RebuildScenery();
            Show(water, BuildWater());
        }

        void RebuildScenery()
        {
            if (scenery == null) return;
            if (sceneryMesh != null)
            {
                meshes.Remove(sceneryMesh);
                Discard(sceneryMesh);
            }

            sceneryMesh = SceneryMesh.Build(Shape, seed, IsCleared);
            Show(scenery, sceneryMesh);
        }

        /// <summary>A flat sheet over the lake's hollow. The land around the hollow rises through it and hides the rest.</summary>
        Mesh BuildWater()
        {
            Vector3 centre = Shape.Lake;
            float reach = Shape.LakeReach;
            var mesh = new LowPolyMeshBuilder();
            mesh.Quad(
                centre + new Vector3(-reach, 0f, -reach),
                centre + new Vector3(-reach, 0f, reach),
                centre + new Vector3(reach, 0f, reach),
                centre + new Vector3(reach, 0f, -reach),
                Vector2.zero);
            return mesh.ToMesh("Water");
        }

        void Show(MeshFilter filter, Mesh mesh)
        {
            mesh.hideFlags = HideFlags.DontSave;
            meshes.Add(mesh);
            filter.sharedMesh = mesh;
        }

        void Clear()
        {
            foreach (Mesh mesh in meshes) Discard(mesh);
            meshes.Clear();
            sceneryMesh = null;
        }

        static void Discard(Mesh mesh)
        {
            if (mesh == null) return;
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }
    }
}
