using System;
using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>What water a mountain has.</summary>
    public enum WaterFeatures
    {
        None,
        Lake,
        /// <summary>A lake at the foot of the mountain and the stream that runs down a gully into it.</summary>
        LakeAndStream,
    }

    /// <summary>
    /// What the player asks of a new mountain. The seed then decides everything else: where
    /// the summits stand, how the ridges run, where the woods grow.
    /// </summary>
    [Serializable]
    public struct MountainSettings
    {
        [Tooltip("How many summits the mountain has. The highest one always looks down on the base station.")]
        [Range(1, 3)] public int Summits;
        [Tooltip("From rounded hills at 0 to a high, craggy mountain with cliffs at 1.")]
        [Range(0f, 1f)] public float Relief;
        [Tooltip("From open meadows at 0 to wooded slopes at 1.")]
        [Range(0f, 1f)] public float Forest;
        public WaterFeatures Water;

        public static MountainSettings Default => new()
        {
            Summits = 2,
            Relief = 0.5f,
            Forest = 0.5f,
            Water = WaterFeatures.LakeAndStream,
        };
    }
}
