using System;
using System.Collections.Generic;
using BikeParkResort.Gameplay;
using UnityEditor;
using UnityEngine;

namespace BikeParkResort.Editor
{
    /// <summary>
    /// Bakes the rider model exported from Blender into the rider kit: the bike, the rider
    /// and a wheel, as bare faces. A face takes the swatch its material is named after.
    /// Run again after exporting the model anew.
    /// </summary>
    public static class RiderKitBaker
    {
        const string ModelPath = "Assets/Art/Riders/Rider.fbx";
        const string KitPath = "Assets/Art/Riders/RiderKit.asset";

        [MenuItem("Bike Park Resort/Bake Rider Kit")]
        public static RiderKit Bake()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null) throw new InvalidOperationException($"No rider model at {ModelPath}. Export it with Tools/Blender/make_riders.py.");

            SceneryModel bike = Part(model, "Frame", aroundItsOrigin: false, out _);
            SceneryModel body = Part(model, "Body", aroundItsOrigin: false, out _);
            // Both wheels are the same: the front one is drawn at either axle.
            SceneryModel wheel = Part(model, "WheelFront", aroundItsOrigin: true, out Vector3 frontAxle);
            Part(model, "WheelRear", aroundItsOrigin: true, out Vector3 rearAxle);

            RiderKit kit = AssetDatabase.LoadAssetAtPath<RiderKit>(KitPath);
            if (kit == null)
            {
                kit = ScriptableObject.CreateInstance<RiderKit>();
                AssetDatabase.CreateAsset(kit, KitPath);
            }

            kit.Fill(bike, body, wheel, frontAxle, rearAxle);
            EditorUtility.SetDirty(kit);
            return kit;
        }

        /// <summary>
        /// One object of the model, as faces: where it stands in the model, or around its own
        /// origin for a part that turns on it.
        /// </summary>
        static SceneryModel Part(GameObject model, string name, bool aroundItsOrigin, out Vector3 origin)
        {
            Transform part = model.transform.Find(name);
            if (part == null || !part.TryGetComponent(out MeshFilter filter)) throw new InvalidOperationException($"{ModelPath} has no object called '{name}'.");

            origin = part.position;
            Matrix4x4 place = part.localToWorldMatrix;
            if (aroundItsOrigin) place = Matrix4x4.Translate(-origin) * place;

            var corners = new List<Vector3>();
            var faces = new List<Swatch>();
            SceneryKitBaker.ReadFaces(ModelPath, filter, place, corners, faces);
            return new SceneryModel(name, name, corners.ToArray(), faces.ToArray());
        }
    }
}
