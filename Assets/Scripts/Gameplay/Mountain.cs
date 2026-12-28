using System;
using System.Collections.Generic;
using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The resort's land. Generates the ground, its trees and rocks, the lake and the stream
    /// from a seed and the player's settings, in the Editor as well as in play, so the
    /// mountain is visible without pressing Play. The meshes are rebuilt on load and never
    /// saved with the scene.
    /// It also answers where the ground is, under the pointer or under a point, and fells the
    /// trees where the resort builds.
    /// </summary>
    [ExecuteAlways]
    // The land comes first: what is loaded with it finds its shape already made.
    [DefaultExecutionOrder(-100)]
    public sealed class Mountain : MonoBehaviour
    {
        [SerializeField] MeshFilter ground;
        [Tooltip("Parent of the pieces of scenery, which are made anew with every mountain.")]
        [SerializeField] Transform scenery;
        [SerializeField] MeshFilter water;
        [Tooltip("The trees and rocks the land is dressed with. Without it, the mountain makes do with plain shapes.")]
        [SerializeField] SceneryKit kit;

        [Header("Mountain")]
        [Tooltip("Side of the square of land, in metres.")]
        [SerializeField, Min(200f)] float size = 1000f;
        [Tooltip("The same seed and settings always give the same mountain.")]
        [SerializeField] int seed = 7;
        [SerializeField] MountainSettings settings = MountainSettings.Default;
        [Tooltip("Draws a new seed every time the game starts. Off, the game plays on the mountain shown in the Editor.")]
        [SerializeField] bool newMountainEachGame = true;

        [Header("Low-poly look")]
        [Tooltip("Size of a facet of ground, in metres. Bigger is chunkier.")]
        [SerializeField, Min(1f)] float cellSize = 6.25f;
        [Tooltip("How far the block of earth reaches below the land, in metres.")]
        [SerializeField, Min(0f)] float skirtDepth = 70f;

        // Cleared ground is remembered as squares this wide, in metres.
        const float ClearingCell = 2f;
        // How far past the stream's banks the ground still counts as the stream's, in metres.
        const float StreamEdge = 0.4f;
        // Trees and rocks are built in square pieces this wide, in metres: felling trees
        // rebuilds the pieces it touches, not the whole mountain's woods.
        const float SceneryPiece = 125f;
        // Room for the trees that stand on the heights.
        const float TallestTree = 19f;

        /// <summary>The seeds a game draws from, and the ones a player can type.</summary>
        public const int LowestSeed = 1;
        public const int HighestSeed = 999_999;

        readonly List<Mesh> meshes = new();
        readonly Dictionary<Vector2Int, MeshFilter> sceneryPieces = new();
        readonly HashSet<Vector2Int> cleared = new();
        MeshCollider groundCollider;
        // Where the stream's water lies. None on a mountain without a stream.
        StreamBand stream;

        public MountainShape Shape { get; private set; }
        public int Seed => seed;
        public MountainSettings Settings => settings;
        /// <summary>The trees and rocks the land is dressed with. Null when the mountain makes do with plain shapes.</summary>
        public SceneryKit Kit => kit;

        /// <summary>A mountain has just been made: whatever stood on the previous one is gone.</summary>
        public event Action Rebuilt;

        /// <summary>
        /// The points a view has to hold to show the whole block of land: the foot of its
        /// four corners, and its treetops all over.
        /// </summary>
        public Vector3[] Outline()
        {
            const int Steps = 16;
            float half = Shape.HalfSize;
            var points = new List<Vector3>();
            for (int j = 0; j <= Steps; j++)
            {
                for (int i = 0; i <= Steps; i++)
                {
                    float x = Mathf.Lerp(-half, half, i / (float)Steps);
                    float z = Mathf.Lerp(-half, half, j / (float)Steps);
                    points.Add(new Vector3(x, Shape.Height(x, z) + TallestTree, z));
                    bool corner = (i == 0 || i == Steps) && (j == 0 || j == Steps);
                    if (corner) points.Add(new Vector3(x, -skirtDepth, z));
                }
            }

            foreach (Vector3 summit in Shape.Summits) points.Add(summit + Vector3.up * TallestTree);
            points.Add(Shape.Crown + Vector3.up * TallestTree);
            return points.ToArray();
        }

        /// <summary>How far the block of earth reaches below the land, in metres.</summary>
        public float Depth => skirtDepth;

        /// <summary>From the lowest point of the block of earth to the highest treetop, in metres.</summary>
        public float Relief => Shape.PeakHeight + TallestTree + skirtDepth;

        void OnEnable()
        {
            if (Application.isPlaying && newMountainEachGame) seed = NewSeed();
            Rebuild();
        }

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

        /// <summary>Makes the mountain a seed and settings give. The same pair always gives the same one.</summary>
        public void Generate(int newSeed, MountainSettings newSettings)
        {
            seed = newSeed;
            settings = newSettings;
            Rebuild();
        }

        /// <summary>A seed drawn at random, for a mountain nobody has seen.</summary>
        public static int NewSeed() => new System.Random().Next(LowestSeed, HighestSeed + 1);

        /// <summary>Height of the land at a point, in metres. Outside the land, the height at its nearest edge.</summary>
        public float HeightAt(float x, float z)
        {
            float half = Shape.HalfSize;
            return Shape.Height(Mathf.Clamp(x, -half, half), Mathf.Clamp(z, -half, half));
        }

        /// <summary>
        /// Where a ray meets the land, the way a click picks a place on it. The lake, the
        /// stream and the earth walls around the block are not places to build: they give no answer.
        /// </summary>
        public bool TryPick(Ray ray, out Vector3 point)
        {
            return TryHit(ray, out point) && !IsUnderWater(point, out _);
        }

        /// <summary>
        /// Whether a point of the ground lies under the lake or the stream, or on the very
        /// edge of the stream, and how high the water's surface is there.
        /// </summary>
        public bool IsUnderWater(Vector3 ground, out float surface)
        {
            surface = MountainShape.WaterLevel;
            if (ground.y < MountainShape.WaterLevel) return true;
            return stream != null && stream.TryGetSurface(ground.x, ground.z, StreamEdge, out surface);
        }

        /// <summary>
        /// The point of the land's surface straight above or below a position, facets and all.
        /// Under the lake, that is the lake's bed.
        /// </summary>
        public bool TryGetGround(float x, float z, out Vector3 point)
        {
            return TryHit(new Ray(new Vector3(x, 2000f, z), Vector3.down), out point);
        }

        bool TryHit(Ray ray, out Vector3 point)
        {
            point = default;
            if (groundCollider == null || !groundCollider.Raycast(ray, out RaycastHit hit, 10000f)) return false;
            // The earth walls around the block are not ground.
            if (hit.normal.y < 0.2f) return false;

            point = hit.point;
            return true;
        }

        /// <summary>Fells the trees and removes the rocks within a distance of a path, in metres.</summary>
        public void ClearScenery(IEnumerable<Vector3> path, float radius)
        {
            var touched = new HashSet<Vector2Int>();
            int reach = Mathf.CeilToInt(radius / ClearingCell);
            // A tree's crown is wider than the square its foot stands in.
            float spread = radius + ClearingCell + 8f;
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

                for (int corner = 0; corner < 4; corner++)
                {
                    touched.Add(SceneryPieceAt(point.x + ((corner & 1) == 0 ? -spread : spread), point.z + ((corner & 2) == 0 ? -spread : spread)));
                }
            }

            foreach (Vector2Int piece in touched)
            {
                if (sceneryPieces.ContainsKey(piece)) BuildSceneryPiece(piece);
            }
        }

        public bool IsCleared(float x, float z) => cleared.Contains(ClearingCellAt(x, z));

        static Vector2Int ClearingCellAt(float x, float z) => new(Mathf.FloorToInt(x / ClearingCell), Mathf.FloorToInt(z / ClearingCell));

        static Vector2Int SceneryPieceAt(float x, float z) => new(Mathf.FloorToInt(x / SceneryPiece), Mathf.FloorToInt(z / SceneryPiece));

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            Clear();
            Shape = MountainShape.Generate(size, seed, settings);
            if (!Shape.IsPlayable) Debug.LogWarning($"Seed {seed} found no layout that keeps every promise of its settings: {Shape.Shortcoming}.", this);
            if (ground == null || scenery == null || water == null) return;

            Mesh groundMesh = Keep(GroundMesh.Build(Shape, cellSize, skirtDepth, seed));
            ground.sharedMesh = groundMesh;
            if (ground.TryGetComponent(out groundCollider)) groundCollider.sharedMesh = groundMesh;

            Vector2Int first = SceneryPieceAt(-Shape.HalfSize, -Shape.HalfSize);
            Vector2Int last = SceneryPieceAt(Shape.HalfSize - 0.01f, Shape.HalfSize - 0.01f);
            for (int z = first.y; z <= last.y; z++)
            {
                for (int x = first.x; x <= last.x; x++) BuildSceneryPiece(new Vector2Int(x, z));
            }

            // The stream is laid on the ground itself, facets and all: it comes after the ground.
            water.sharedMesh = Keep(WaterMesh.Build(Shape, TryGetGround, seed, out stream));
            Rebuilt?.Invoke();
        }

        void BuildSceneryPiece(Vector2Int piece)
        {
            if (!sceneryPieces.TryGetValue(piece, out MeshFilter filter))
            {
                // Never saved with the scene: the pieces are made anew with every mountain.
                var holder = new GameObject($"Scenery {piece.x} {piece.y}", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
                holder.transform.SetParent(scenery, false);
                holder.GetComponent<MeshRenderer>().sharedMaterial = ground.GetComponent<MeshRenderer>().sharedMaterial;
                filter = holder.GetComponent<MeshFilter>();
                sceneryPieces.Add(piece, filter);
            }

            Mesh old = filter.sharedMesh;
            var area = new Rect(piece.x * SceneryPiece, piece.y * SceneryPiece, SceneryPiece, SceneryPiece);
            filter.sharedMesh = Keep(SceneryMesh.Build(Shape, kit, seed, area, IsCleared));
            if (old != null)
            {
                meshes.Remove(old);
                Discard(old);
            }
        }

        Mesh Keep(Mesh mesh)
        {
            mesh.hideFlags = HideFlags.DontSave;
            meshes.Add(mesh);
            return mesh;
        }

        void Clear()
        {
            foreach (Mesh mesh in meshes) Discard(mesh);
            meshes.Clear();
            cleared.Clear();
            stream = null;
            sceneryPieces.Clear();
            if (scenery == null) return;

            // Every child, not only the pieces known here: none may outlive its mountain.
            for (int child = scenery.childCount - 1; child >= 0; child--)
            {
                GameObject piece = scenery.GetChild(child).gameObject;
                piece.SetActive(false);
                Discard(piece);
            }
        }

        static void Discard(UnityEngine.Object thing)
        {
            if (thing == null) return;
            if (Application.isPlaying) Destroy(thing);
            else DestroyImmediate(thing);
        }
    }
}
