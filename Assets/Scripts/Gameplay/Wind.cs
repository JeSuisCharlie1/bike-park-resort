using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The wind over the resort. It blows one way and at one pace, and everything that moves
    /// with the air takes them from here: the shadows of the clouds drift across the land,
    /// and the trees lean and sway. Like the day, it is only there to be looked at.
    /// </summary>
    public sealed class Wind : MonoBehaviour
    {
        /// <summary>For shaders: the way the wind blows across the ground in x and z, how hard things sway in w.</summary>
        static readonly int WindProperty = Shader.PropertyToID("_ResortWind");

        [Tooltip("The light that casts the clouds' shadows.")]
        [SerializeField] Light sun;
        [Tooltip("The shadows of the clouds, dark on white. It must repeat without a seam.")]
        [SerializeField] Texture cloudShadows;
        [Tooltip("The way the wind blows, in degrees: 0 towards +z, 90 towards +x.")]
        [SerializeField, Range(0f, 360f)] float heading = 250f;
        [Tooltip("How fast the clouds' shadows cross the land, in metres per second.")]
        [SerializeField, Min(0f)] float cloudSpeed = 9f;
        [Tooltip("How much ground the picture of the clouds covers before it repeats, in metres.")]
        [SerializeField, Min(1f)] float cloudSpan = 800f;
        [Tooltip("How hard the trees sway: 0 for still air.")]
        [SerializeField, Range(0f, 2f)] float sway = 1f;

        UniversalAdditionalLightData lightData;
        Vector3 drift;

        /// <summary>The way the wind blows across the ground, one metre long.</summary>
        public Vector3 Direction => Quaternion.Euler(0f, heading, 0f) * Vector3.forward;

        /// <summary>How far the clouds' shadows have travelled since the wind rose.</summary>
        public Vector3 Drift => drift;

        void OnEnable() => Apply();

        void Update()
        {
            drift += Direction * (cloudSpeed * Time.deltaTime);
            Apply();
        }

        /// <summary>Hangs the clouds in front of the sun and sets the air moving.</summary>
        public void Apply()
        {
            Vector3 direction = Direction;
            Shader.SetGlobalVector(WindProperty, new Vector4(direction.x, 0f, direction.z, sway));

            if (sun == null) return;

            sun.cookie = cloudShadows;
            if (lightData == null && !sun.TryGetComponent(out lightData)) lightData = sun.gameObject.AddComponent<UniversalAdditionalLightData>();
            lightData.lightCookieSize = new Vector2(cloudSpan, cloudSpan);
            // The picture hangs across the light's own axes: the shadows' way over the ground is read along them.
            Transform rays = sun.transform;
            lightData.lightCookieOffset = new Vector2(
                Mathf.Repeat(Vector3.Dot(drift, rays.right), cloudSpan),
                Mathf.Repeat(Vector3.Dot(drift, rays.up), cloudSpan));
        }
    }
}
