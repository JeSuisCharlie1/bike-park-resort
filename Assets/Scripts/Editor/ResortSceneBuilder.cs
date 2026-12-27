using System.IO;
using BikeParkResort.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace BikeParkResort.Editor
{
    /// <summary>
    /// Builds the resort scene from code: the mountain, its light and mood, the isometric camera
    /// and the trail tool. Rerun it to reset the scene, or after changing the palette.
    /// </summary>
    public static class ResortSceneBuilder
    {
        internal const string ScenePath = "Assets/Scenes/Resort.unity";

        const string ArtRoot = "Assets/Art/Terrain";
        const string AtlasPath = ArtRoot + "/PaletteAtlas.asset";
        const string LandMaterialPath = ArtRoot + "/Land.mat";
        const string WaterMaterialPath = ArtRoot + "/Water.mat";
        const string LookPath = "Assets/Settings/ResortLook.asset";


        [MenuItem("Bike Park Resort/Build Resort Scene")]
        public static void Build()
        {
            Directory.CreateDirectory(ArtRoot);
            Material land = CreateLandMaterial();
            Material water = CreateWaterMaterial();
            VolumeProfile look = CreateLook();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildLight();
            Mountain mountain = BuildMountain(land, water);
            Camera camera = BuildCamera(mountain, out IsoCameraRig rig);
            ConfigurePipeline(rig.LongestSight);
            TrailNetwork trails = BuildTrails(mountain, camera, land);
            BuildRiders(trails, land);
            BuildLook(look);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log($"Resort scene built at {ScenePath}");
        }

        // ---------- Assets ----------

        static Material CreateLandMaterial()
        {
            Texture2D atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
            if (atlas == null)
            {
                atlas = PaletteAtlas.CreateTexture();
                AssetDatabase.CreateAsset(atlas, AtlasPath);
            }
            else
            {
                PaletteAtlas.Paint(atlas);
                EditorUtility.SetDirty(atlas);
            }

            Material material = LoadOrCreateMaterial(LandMaterialPath);
            material.SetTexture("_BaseMap", atlas);
            material.SetColor("_BaseColor", Color.white);
            MakeMatte(material);
            return material;
        }

        static Material CreateWaterMaterial()
        {
            Material material = LoadOrCreateMaterial(WaterMaterialPath);
            material.SetColor("_BaseColor", Palette.Water);
            material.SetFloat("_Smoothness", 0.85f);
            material.SetFloat("_EnvironmentReflections", 0f);
            material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material LoadOrCreateMaterial(string path)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;

            // The pipeline's own lit shader, whichever pipeline asset the quality level uses.
            material = new Material(GraphicsSettings.currentRenderPipeline.defaultMaterial.shader);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>No shine and no reflections: low-poly facets read by their flat colour alone.</summary>
        static void MakeMatte(Material material)
        {
            material.SetFloat("_Smoothness", 0f);
            material.SetFloat("_SpecularHighlights", 0f);
            material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            material.SetFloat("_EnvironmentReflections", 0f);
            material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            EditorUtility.SetDirty(material);
        }

        static VolumeProfile CreateLook()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(LookPath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, LookPath);
            }

            // Neutral keeps the palette's pastels; a filmic curve would crush them.
            Override<Tonemapping>(profile).mode.Override(TonemappingMode.Neutral);

            Bloom bloom = Override<Bloom>(profile);
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.25f);

            Override<Vignette>(profile).intensity.Override(0.15f);

            ColorAdjustments colours = Override<ColorAdjustments>(profile);
            // A third of a stop brighter: a summer morning, and the sky back to its palette tone.
            colours.postExposure.Override(0.35f);
            colours.saturation.Override(8f);
            colours.contrast.Override(5f);

            EditorUtility.SetDirty(profile);
            return profile;
        }

        static T Override<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T component)) return component;

            component = profile.Add<T>();
            component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }

        /// <summary>
        /// The template's pipeline is set up for a camera close to its subject. This one looks
        /// at the whole mountain from far away, so shadows have to reach much further, and the
        /// hard edges of low-poly shapes need anti-aliasing.
        /// </summary>
        static void ConfigurePipeline(float shadowDistance)
        {
            var pipeline = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            pipeline.shadowDistance = shadowDistance;
            pipeline.shadowCascadeCount = 1;
            pipeline.mainLightShadowmapResolution = 4096;
            pipeline.msaaSampleCount = 4;
            EditorUtility.SetDirty(pipeline);
        }

        // ---------- Scene ----------

        static void BuildLight()
        {
            var sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = Palette.Sun;
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            // From the camera's left and a little behind it: the slope facing the player is lit, and shadows fall across it.
            sun.transform.rotation = Quaternion.Euler(40f, 110f, 0f);

            // No skybox: the land floats on a flat sky, and its shadow sides take their tint from these three colours.
            RenderSettings.skybox = null;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.AmbientSky;
            RenderSettings.ambientEquatorColor = Palette.AmbientEquator;
            RenderSettings.ambientGroundColor = Palette.AmbientGround;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.fog = false;
        }

        static Mountain BuildMountain(Material land, Material water)
        {
            var mountain = new GameObject("Mountain").AddComponent<Mountain>();
            MeshFilter ground = Part(mountain.transform, "Ground", land, castShadows: true);
            // The ground is what the pointer picks, and what trails are laid on.
            ground.gameObject.AddComponent<MeshCollider>();
            SetReference(mountain, "ground", ground);
            // The mountain fills this with its trees and rocks, piece by piece.
            var scenery = new GameObject("Scenery");
            scenery.transform.SetParent(mountain.transform, false);
            SetReference(mountain, "scenery", scenery.transform);
            SetReference(mountain, "water", Part(mountain.transform, "Water", water, castShadows: false));
            SetReference(mountain.gameObject.AddComponent<MountainRoller>(), "mountain", mountain);
            mountain.Rebuild();
            return mountain;
        }

        static MeshFilter Part(Transform parent, string name, Material material, bool castShadows)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(parent, false);
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return part.GetComponent<MeshFilter>();
        }

        static Camera BuildCamera(Mountain mountain, out IsoCameraRig rig)
        {
            rig = new GameObject("Camera Rig").AddComponent<IsoCameraRig>();

            var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" };
            cameraObject.transform.SetParent(rig.transform, false);
            var camera = cameraObject.GetComponent<Camera>();
            camera.orthographic = true;
            camera.nearClipPlane = 1f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Palette.Sky;
            // A camera made from code has post-processing off: without this the look profile does nothing.
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            SetReference(rig, "cam", camera);
            SetReference(rig, "mountain", mountain);
            // Frame the resort now, so the Game view shows it without pressing Play.
            rig.SnapToStart();
            return camera;
        }

        static TrailNetwork BuildTrails(Mountain mountain, Camera camera, Material land)
        {
            var network = new GameObject("Trails").AddComponent<TrailNetwork>();
            SetReference(network, "mountain", mountain);
            SetReference(network, "material", land);

            var tool = network.gameObject.AddComponent<TrailTool>();
            SetReference(tool, "cam", camera);
            SetReference(tool, "mountain", mountain);
            SetReference(tool, "network", network);
            SetReference(tool, "preview", Part(network.transform, "Preview", land, castShadows: false));
            return network;
        }

        static void BuildRiders(TrailNetwork trails, Material land)
        {
            var riders = new GameObject("Riders").AddComponent<Riders>();
            SetReference(riders, "network", trails);
            SetReference(riders, "material", land);
        }

        static void BuildLook(VolumeProfile look)
        {
            var volume = new GameObject("Look").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = look;
        }

        static void SetReference(Object target, string property, Object value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(property).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
