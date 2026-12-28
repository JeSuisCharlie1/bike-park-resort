using System.IO;
using BikeParkResort.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace BikeParkResort.Editor
{
    /// <summary>
    /// Builds the resort scene from code: the mountain, its light and mood, the isometric camera,
    /// the trail tool and the new-game screen. Rerun it to reset the scene, or after changing
    /// the palette or the game's texts.
    /// </summary>
    public static class ResortSceneBuilder
    {
        internal const string ScenePath = "Assets/Scenes/Resort.unity";

        const string ArtRoot = "Assets/Art/Terrain";
        const string AtlasPath = ArtRoot + "/PaletteAtlas.asset";
        const string CloudShadowsPath = ArtRoot + "/CloudShadows.asset";
        const string LandMaterialPath = ArtRoot + "/Land.mat";
        const string WaterMaterialPath = ArtRoot + "/Water.mat";
        const string LandShader = "Bike Park Resort/Land";
        const string WaterShader = "Bike Park Resort/Water";
        const string TableShadowMaterialPath = ArtRoot + "/TableShadow.mat";
        const string TableShadowShader = "Bike Park Resort/Table Shadow";
        const string LookPath = "Assets/Settings/ResortLook.asset";
        const string UiRoot = "Assets/UI";
        const string ThemePath = UiRoot + "/Resort.tss";
        const string PanelSettingsPath = UiRoot + "/ResortPanel.asset";
        const string NewGameLayoutPath = UiRoot + "/NewGame/NewGameScreen.uxml";
        const string BuildBarLayoutPath = UiRoot + "/Build/BuildBar.uxml";


        [MenuItem("Bike Park Resort/Build Resort Scene")]
        public static void Build()
        {
            Directory.CreateDirectory(ArtRoot);
            Material land = CreateLandMaterial(out Texture2D atlas);
            Material water = CreateWaterMaterial(atlas);
            VolumeProfile look = CreateLook();
            GameTextsBaker.Bake();
            PanelSettings panel = CreatePanelSettings();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // The kits are baked once the scene is there: a freshly baked asset nothing refers to yet does not outlive the making of a new scene.
            SceneryKit kit = SceneryKitBaker.Bake();
            RiderKit riderKit = RiderKitBaker.Bake();
            Light sun = BuildLight();
            Mountain mountain = BuildMountain(land, water, kit);
            Renderer tableShadow = BuildTableShadow(mountain, out float tableShadowReach);
            Camera camera = BuildCamera(mountain, out IsoCameraRig rig);
            DayCycle day = BuildDayCycle(sun, camera, tableShadow, tableShadowReach);
            BuildWind(sun, CreateCloudShadows());
            ConfigurePipeline(rig.LongestSight);
            TrailNetwork trails = BuildTrails(mountain, camera, land);
            BuildRiders(trails, riderKit, land);
            // Nothing is built on a mountain the player may still change, and the day waits for the game to start.
            BuildBar bar = BuildBuildBar(panel, trails.GetComponent<TrailTool>());
            BuildNewGameScreen(panel, mountain, rig, bar, day);
            BuildLook(look);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log($"Resort scene built at {ScenePath}");
        }

        // ---------- Assets ----------

        static Texture2D CreateCloudShadows()
        {
            var clouds = AssetDatabase.LoadAssetAtPath<Texture2D>(CloudShadowsPath);
            if (clouds == null)
            {
                clouds = CloudShadows.CreateTexture();
                AssetDatabase.CreateAsset(clouds, CloudShadowsPath);
            }
            else
            {
                CloudShadows.Paint(clouds);
                EditorUtility.SetDirty(clouds);
            }

            return clouds;
        }

        static Material CreateLandMaterial(out Texture2D atlas)
        {
            atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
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
            Shader shader = Shader.Find(LandShader);
            if (shader == null) throw new System.InvalidOperationException($"The shader '{LandShader}' is missing from the project.");

            // Made anew each time: the shader's own settings are the ones in force, and nothing lingers from an older shader.
            var fresh = new Material(shader) { name = material.name };
            EditorUtility.CopySerialized(fresh, material);
            Object.DestroyImmediate(fresh);
            material.SetTexture("_BaseMap", atlas);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Water takes its colours from the atlas like the land, but its own shader makes it swell, glint and run.</summary>
        static Material CreateWaterMaterial(Texture2D atlas)
        {
            Material material = LoadOrCreateMaterial(WaterMaterialPath);
            Shader shader = Shader.Find(WaterShader);
            if (shader == null) throw new System.InvalidOperationException($"The shader '{WaterShader}' is missing from the project.");

            material.shader = shader;
            material.SetTexture("_BaseMap", atlas);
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
            colours.postExposure.Override(0.25f);
            colours.saturation.Override(4f);
            colours.contrast.Override(8f);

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

        /// <summary>
        /// The one light of the scene, the sun by day and the moon by night. The day cycle
        /// gives it its place, its colour and its strength, and tints the sky and the shadows.
        /// </summary>
        static Light BuildLight()
        {
            var sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;

            // No skybox: the land floats on a flat sky, and its shadow sides take their tint from three colours.
            RenderSettings.skybox = null;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.fog = false;
            return sun;
        }

        /// <summary>
        /// The day over the resort. The scene is saved in the light of the hour the game
        /// opens on, so the Game view shows it without pressing Play.
        /// </summary>
        static DayCycle BuildDayCycle(Light sun, Camera sky, Renderer tableShadow, float tableShadowReach)
        {
            var day = new GameObject("Day Cycle").AddComponent<DayCycle>();
            SetReference(day, "sun", sun);
            SetReference(day, "sky", sky);
            SetReference(day, "tableShadow", tableShadow);
            var serialized = new SerializedObject(day);
            serialized.FindProperty("tableShadowReach").floatValue = tableShadowReach;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            day.Apply();
            return day;
        }

        static Mountain BuildMountain(Material land, Material water, SceneryKit kit)
        {
            var mountain = new GameObject("Mountain").AddComponent<Mountain>();
            SetReference(mountain, "kit", kit);
            MeshFilter ground = Part(mountain.transform, "Ground", land, castShadows: true);
            // The ground is what the pointer picks, and what trails are laid on.
            ground.gameObject.AddComponent<MeshCollider>();
            SetReference(mountain, "ground", ground);
            // The mountain fills this with its trees and rocks, piece by piece.
            var scenery = new GameObject("Scenery");
            scenery.transform.SetParent(mountain.transform, false);
            SetReference(mountain, "scenery", scenery.transform);
            SetReference(mountain, "water", Part(mountain.transform, "Water", water, castShadows: false));
            mountain.Rebuild();
            return mountain;
        }

        /// <summary>The wind is in the scene from the start: clouds drift over the mountain while it is chosen.</summary>
        static void BuildWind(Light sun, Texture2D cloudShadows)
        {
            var wind = new GameObject("Wind").AddComponent<Wind>();
            SetReference(wind, "sun", sun);
            SetReference(wind, "cloudShadows", cloudShadows);
            wind.Apply();
        }

        /// <summary>
        /// A soft shadow under the block of land: the block stands on a table rather than
        /// hanging in the sky. The day cycle pushes it to the side the light does not reach,
        /// by <paramref name="reach"/> metres under a morning sun.
        /// </summary>
        static Renderer BuildTableShadow(Mountain mountain, out float reach)
        {
            // How far the shadow's sheet reaches, in sides of the land.
            const float Sheet = 1.9f;
            const float Offset = 0.07f;

            Material material = LoadOrCreateMaterial(TableShadowMaterialPath);
            Shader shader = Shader.Find(TableShadowShader);
            if (shader == null) throw new System.InvalidOperationException($"The shader '{TableShadowShader}' is missing from the project.");

            material.shader = shader;
            material.SetColor("_Color", Palette.TableShadow);
            material.SetFloat("_Block", 1f / Sheet);
            EditorUtility.SetDirty(material);

            GameObject shadow = GameObject.CreatePrimitive(PrimitiveType.Quad);
            shadow.name = "Table Shadow";
            Object.DestroyImmediate(shadow.GetComponent<Collider>());
            shadow.transform.SetParent(mountain.transform, false);
            var renderer = shadow.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            float side = mountain.Shape.Size;
            reach = side * Offset;
            shadow.transform.SetPositionAndRotation(Vector3.down * (mountain.Depth + 0.5f), Quaternion.Euler(90f, 0f, 0f));
            shadow.transform.localScale = new Vector3(side * Sheet, side * Sheet, 1f);
            return renderer;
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
            // Put away until the player picks it from the build bar.
            tool.enabled = false;
            return network;
        }

        static void BuildRiders(TrailNetwork trails, RiderKit kit, Material land)
        {
            var riders = new GameObject("Riders").AddComponent<Riders>();
            SetReference(riders, "network", trails);
            SetReference(riders, "kit", kit);
            SetReference(riders, "material", land);
        }

        /// <summary>
        /// The panel every screen of the game is drawn on. Its size follows the height of the
        /// screen, so a screen laid out for 1080 lines looks the same on any other.
        /// </summary>
        static PanelSettings CreatePanelSettings()
        {
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            if (theme == null) throw new System.InvalidOperationException($"The theme '{ThemePath}' is missing from the project.");

            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panel, PanelSettingsPath);
            }

            panel.themeStyleSheet = theme;
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1920, 1080);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 1f;
            EditorUtility.SetDirty(panel);
            return panel;
        }

        /// <summary>The bar the player picks what to build from. The only tool on it so far is the trails'.</summary>
        static BuildBar BuildBuildBar(PanelSettings panel, TrailTool trailTool)
        {
            var bar = BuildScreen("Build Bar", panel, BuildBarLayoutPath).gameObject.AddComponent<BuildBar>();
            SetReference(bar, "trailTool", trailTool);
            return bar;
        }

        /// <summary>One screen of the game: a layout drawn on the panel they all share.</summary>
        static UIDocument BuildScreen(string name, PanelSettings panel, string layoutPath)
        {
            var layout = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(layoutPath);
            if (layout == null) throw new System.InvalidOperationException($"The layout '{layoutPath}' is missing from the project.");

            var document = new GameObject(name).AddComponent<UIDocument>();
            document.panelSettings = panel;
            document.visualTreeAsset = layout;
            return document;
        }

        static void BuildNewGameScreen(PanelSettings panel, Mountain mountain, IsoCameraRig rig, params Behaviour[] heldUntilStart)
        {
            UIDocument document = BuildScreen("New Game Screen", panel, NewGameLayoutPath);
            var screen = document.gameObject.AddComponent<NewGameScreen>();
            SetReference(screen, "mountain", mountain);
            SetReference(screen, "rig", rig);
            var serialized = new SerializedObject(screen);
            SerializedProperty held = serialized.FindProperty("heldUntilStart");
            held.arraySize = heldUntilStart.Length;
            for (int i = 0; i < heldUntilStart.Length; i++) held.GetArrayElementAtIndex(i).objectReferenceValue = heldUntilStart[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static void BuildLook(VolumeProfile look)
        {
            var volume = new GameObject("Look").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = look;
        }

        static void SetReference(Object target, string property, Object value)
        {
            // An object unloaded since it was made would be saved as nothing at all, without a word.
            if (value == null && !ReferenceEquals(value, null)) throw new System.InvalidOperationException($"What was meant for '{property}' of {target.name} is gone: it was unloaded before the scene could refer to it.");

            var serialized = new SerializedObject(target);
            serialized.FindProperty(property).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
