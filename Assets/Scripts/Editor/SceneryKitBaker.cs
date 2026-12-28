using System;
using System.Collections.Generic;
using System.IO;
using BikeParkResort.Gameplay;
using UnityEditor;
using UnityEngine;

namespace BikeParkResort.Editor
{
    /// <summary>
    /// Bakes the scenery models exported from Blender into the scenery kit: each model file
    /// becomes bare faces the mountain can stamp. A face takes the swatch its material is
    /// named after. Run again after exporting the models anew.
    /// </summary>
    public static class SceneryKitBaker
    {
        const string ModelsRoot = "Assets/Art/Scenery";
        const string KitPath = ModelsRoot + "/SceneryKit.asset";

        [MenuItem("Bike Park Resort/Bake Scenery Kit")]
        public static SceneryKit Bake()
        {
            Directory.CreateDirectory(ModelsRoot);
            var baked = new List<SceneryModel>();
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ModelsRoot });
            var paths = new List<string>();
            foreach (string guid in guids) paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            // Always in the same order, whatever order the files were imported in: the mountain picks models by their place in the kit.
            paths.Sort(StringComparer.Ordinal);
            foreach (string path in paths) baked.Add(BakeModel(path));

            SceneryKit kit = AssetDatabase.LoadAssetAtPath<SceneryKit>(KitPath);
            if (kit == null)
            {
                kit = ScriptableObject.CreateInstance<SceneryKit>();
                AssetDatabase.CreateAsset(kit, KitPath);
            }

            kit.Fill(baked);
            EditorUtility.SetDirty(kit);
            return kit;
        }

        /// <summary>
        /// Adds the faces of one object of a model file, placed as asked: three corners each,
        /// and the swatch the face's material is named after.
        /// </summary>
        internal static void ReadFaces(string path, MeshFilter filter, Matrix4x4 place, List<Vector3> corners, List<Swatch> faces)
        {
            Mesh mesh = filter.sharedMesh;
            bool mirrored = place.determinant < 0f;
            Vector3[] vertices = mesh.vertices;
            Material[] materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
            for (int part = 0; part < mesh.subMeshCount; part++)
            {
                string material = materials[part].name;
                if (!Enum.TryParse(material, out Swatch swatch))
                {
                    throw new InvalidOperationException($"{path}: no swatch of the palette is called '{material}'. Name the model's materials after swatches.");
                }

                int[] triangles = mesh.GetTriangles(part);
                for (int corner = 0; corner < triangles.Length; corner += 3)
                {
                    Vector3 a = place.MultiplyPoint3x4(vertices[triangles[corner]]);
                    Vector3 b = place.MultiplyPoint3x4(vertices[triangles[corner + 1]]);
                    Vector3 c = place.MultiplyPoint3x4(vertices[triangles[corner + 2]]);
                    corners.Add(a);
                    corners.Add(mirrored ? c : b);
                    corners.Add(mirrored ? b : c);
                    faces.Add(swatch);
                }
            }
        }

        static SceneryModel BakeModel(string path)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            string name = Path.GetFileNameWithoutExtension(path);
            var corners = new List<Vector3>();
            var faces = new List<Swatch>();
            // The file's own units and axes are undone here, once and for all.
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>()) ReadFaces(path, filter, filter.transform.localToWorldMatrix, corners, faces);

            if (faces.Count == 0) throw new InvalidOperationException($"{path} holds no mesh.");

            // Pine_A and Pine_B are one family, Pine: either can stand where a pine is wanted.
            int letter = name.LastIndexOf('_');
            string family = letter > 0 ? name.Substring(0, letter) : name;
            return new SceneryModel(name, family, corners.ToArray(), faces.ToArray());
        }
    }
}
