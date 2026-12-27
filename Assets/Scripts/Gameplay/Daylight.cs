using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The light of the resort at one hour of the day: where it comes from, how strong it
    /// is, and the colours of everything it tints.
    /// One light does for the sun and for the moon. The sun rises on the player's left,
    /// climbs and sets without ever crossing to the far side of the mountain, so the slope
    /// the player looks at is never left in the dark; the moon then travels the same arc the
    /// other way. The light is all but out when it reaches the horizon, so nobody sees the sun
    /// turn into the moon.
    /// </summary>
    public readonly struct Daylight
    {
        public const float HoursInADay = 24f;
        /// <summary>The hours of a day in high summer in the Alps.</summary>
        public const float Sunrise = 6f;
        public const float Sunset = 21f;
        /// <summary>The hour the game opens on: the mountain is chosen in the light of a late morning.</summary>
        public const float Opening = 10f;

        /// <summary>The headings the light travels along at sunrise and at sunset, in degrees. The game's view starts looking along 45.</summary>
        public const float RiseHeading = 75f;
        public const float SetHeading = 145f;
        /// <summary>How high the light stands above the horizon, in degrees: never lower, or shadows would run across the whole land.</summary>
        public const float LowestElevation = 14f;
        const float SunHighestElevation = 54f;
        const float MoonHighestElevation = 40f;
        /// <summary>
        /// The light at the horizon: too faint to see, but never quite out. A scene with no
        /// light at all is drawn another way, and the change would show as a jolt.
        /// </summary>
        public const float FaintestIntensity = 0.04f;
        /// <summary>The height of the sun the table shadow's reach was set for.</summary>
        const float ReferenceElevation = 40f;

        /// <summary>The way the light travels.</summary>
        public readonly Quaternion Rotation;
        public readonly float Intensity;
        public readonly Palette.Mood Mood;
        /// <summary>How far the block's shadow is pushed across the table, against its reach under a morning sun: further under a low light, and not at all when no light shines.</summary>
        public readonly float ShadowReach;

        Daylight(Quaternion rotation, float intensity, Palette.Mood mood, float shadowReach)
        {
            Rotation = rotation;
            Intensity = intensity;
            Mood = mood;
            ShadowReach = shadowReach;
        }

        public static bool IsDay(float hour)
        {
            hour = Mathf.Repeat(hour, HoursInADay);
            return hour >= Sunrise && hour < Sunset;
        }

        readonly struct Moment
        {
            public readonly float Hour;
            public readonly Palette.Mood Mood;
            public readonly float Intensity;

            public Moment(float hour, Palette.Mood mood, float intensity)
            {
                Hour = hour;
                Mood = mood;
                Intensity = intensity;
            }
        }

        // In the order of the day. The light is at its faintest at sunrise and at sunset.
        static readonly Moment[] Moments =
        {
            new(0f, Palette.Night, 0.5f),
            new(4.75f, Palette.Night, 0.4f),
            new(Sunrise, Palette.Dawn, FaintestIntensity),
            new(7.25f, Palette.Sunrise, 0.95f),
            new(Opening, Palette.Morning, 1.25f),
            new(13.5f, Palette.Noon, 1.35f),
            new(18.5f, Palette.Evening, 1.15f),
            new(20.25f, Palette.Sunset, 0.7f),
            new(Sunset, Palette.Dusk, FaintestIntensity),
            new(22.25f, Palette.Night, 0.4f),
        };

        public static Daylight At(float hour)
        {
            hour = Mathf.Repeat(hour, HoursInADay);

            int next = 0;
            while (next < Moments.Length && Moments[next].Hour <= hour) next++;
            Moment from = Moments[(next + Moments.Length - 1) % Moments.Length];
            Moment to = Moments[next % Moments.Length];
            // The last moment of the day runs on into the first of the next.
            float span = Mathf.Repeat(to.Hour - from.Hour, HoursInADay);
            float share = span > 0f ? Mathf.Repeat(hour - from.Hour, HoursInADay) / span : 0f;

            float intensity = Mathf.Lerp(from.Intensity, to.Intensity, share);
            float elevation = Elevation(hour);
            // A shadow is as long as the light is low; it gathers under the block as the light goes out.
            float stretch = Mathf.Tan(ReferenceElevation * Mathf.Deg2Rad) / Mathf.Tan(elevation * Mathf.Deg2Rad);
            float reach = Mathf.Min(stretch, 2.2f) * Mathf.Clamp01(intensity / 0.6f);

            return new Daylight(Quaternion.Euler(elevation, Heading(hour), 0f), intensity, Palette.Mood.Lerp(from.Mood, to.Mood, share), reach);
        }

        /// <summary>How far along its arc the light is, from 0 where it rises to 1 where it sets: the sun by day, the moon by night.</summary>
        static float Along(float hour) => IsDay(hour)
            ? Mathf.InverseLerp(Sunrise, Sunset, hour)
            : Mathf.Repeat(hour - Sunset, HoursInADay) / (HoursInADay - (Sunset - Sunrise));

        static float Elevation(float hour)
        {
            float highest = IsDay(hour) ? SunHighestElevation : MoonHighestElevation;
            return Mathf.Lerp(LowestElevation, highest, Mathf.Sin(Along(hour) * Mathf.PI));
        }

        // The moon comes back the way the sun went.
        static float Heading(float hour) => IsDay(hour)
            ? Mathf.Lerp(RiseHeading, SetHeading, Along(hour))
            : Mathf.Lerp(SetHeading, RiseHeading, Along(hour));
    }
}
