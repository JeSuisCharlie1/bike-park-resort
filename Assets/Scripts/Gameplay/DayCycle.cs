using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Turns the day over the resort: the hours pass, and the sun, the sky and the shadows
    /// follow them. It is only there to be looked at: nothing in the game depends on the hour.
    /// A whole day takes a few minutes, and the night is the short part of it.
    /// </summary>
    public sealed class DayCycle : MonoBehaviour
    {
        static readonly int ShadowColour = Shader.PropertyToID("_Color");

        [Tooltip("The one light of the scene: the sun by day, the moon by night.")]
        [SerializeField] Light sun;
        [Tooltip("The camera whose background is the sky.")]
        [SerializeField] Camera sky;
        [Tooltip("The soft shadow the block of land casts on the table under it.")]
        [SerializeField] Renderer tableShadow;
        [Tooltip("How far the table shadow is pushed away from under the block by a morning sun, in metres.")]
        [SerializeField, Min(0f)] float tableShadowReach = 70f;
        [Tooltip("The hour it is, from 0 to 24. The game opens on a late morning.")]
        [SerializeField, Range(0f, Daylight.HoursInADay)] float hour = Daylight.Opening;
        [Tooltip("How long the sun is up, in minutes of play.")]
        [SerializeField, Min(0.1f)] float dayMinutes = 6f;
        [Tooltip("How long the night lasts, in minutes of play.")]
        [SerializeField, Min(0.1f)] float nightMinutes = 2f;

        MaterialPropertyBlock shadowTint;

        /// <summary>The hour it is, from 0 to 24. Setting it shows that hour at once.</summary>
        public float Hour
        {
            get => hour;
            set
            {
                hour = Mathf.Repeat(value, Daylight.HoursInADay);
                Apply();
            }
        }

        public bool IsDay => Daylight.IsDay(hour);

        /// <summary>How many hours of the day go by in a second of play, at this hour.</summary>
        public float HoursPerSecond
        {
            get
            {
                float daylightHours = Daylight.Sunset - Daylight.Sunrise;
                return IsDay ? daylightHours / (dayMinutes * 60f) : (Daylight.HoursInADay - daylightHours) / (nightMinutes * 60f);
            }
        }

        void OnEnable() => Apply();

        void Update()
        {
            hour = Mathf.Repeat(hour + HoursPerSecond * Time.deltaTime, Daylight.HoursInADay);
            Apply();
        }

        /// <summary>Lights the scene for the hour it is.</summary>
        public void Apply()
        {
            Daylight light = Daylight.At(hour);

            if (sun != null)
            {
                sun.transform.rotation = light.Rotation;
                sun.color = light.Mood.Light;
                sun.intensity = light.Intensity;
            }

            RenderSettings.ambientSkyColor = light.Mood.AmbientSky;
            RenderSettings.ambientEquatorColor = light.Mood.AmbientEquator;
            RenderSettings.ambientGroundColor = light.Mood.AmbientGround;
            if (sky != null) sky.backgroundColor = light.Mood.Sky;

            if (tableShadow != null)
            {
                // The shadow lies on the side the light does not reach, and keeps its depth under the block.
                Transform sheet = tableShadow.transform;
                Vector3 away = Vector3.ProjectOnPlane(light.Rotation * Vector3.forward, Vector3.up).normalized * (tableShadowReach * light.ShadowReach);
                Vector3 centre = sheet.parent != null ? sheet.parent.position : Vector3.zero;
                sheet.position = new Vector3(centre.x + away.x, sheet.position.y, centre.z + away.z);

                // Tinted on the renderer: the material on disk keeps the colour it was made with.
                shadowTint ??= new MaterialPropertyBlock();
                tableShadow.GetPropertyBlock(shadowTint);
                shadowTint.SetColor(ShadowColour, light.Mood.TableShadow);
                tableShadow.SetPropertyBlock(shadowTint);
            }
        }
    }
}
