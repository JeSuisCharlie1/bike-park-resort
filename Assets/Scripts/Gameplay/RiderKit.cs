using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The rider and their mountain bike, as bare faces. They are modelled in Blender (see
    /// Tools/Blender/make_riders.py) and baked into this asset by the scene builder, in
    /// parts: what turns is kept apart from what does not. Life-size, in metres: the tyres
    /// touch the ground at the origin and the bike points forward.
    /// </summary>
    public sealed class RiderKit : ScriptableObject
    {
        [SerializeField] SceneryModel bike;
        [SerializeField] SceneryModel body;
        [SerializeField] SceneryModel wheel;
        [SerializeField] Vector3 frontAxle;
        [SerializeField] Vector3 rearAxle;

        /// <summary>The bike without its wheels: frame, fork, handlebar, saddle and cranks.</summary>
        public SceneryModel Bike => bike;
        /// <summary>The rider, standing on the pedals.</summary>
        public SceneryModel Body => body;
        /// <summary>One wheel, around its axle. Both wheels of the bike are the same.</summary>
        public SceneryModel Wheel => wheel;
        public Vector3 FrontAxle => frontAxle;
        public Vector3 RearAxle => rearAxle;
        /// <summary>From the axle of a wheel to the ground under it.</summary>
        public float WheelRadius => frontAxle.y;

        /// <summary>Replaces the kit's parts with freshly baked ones.</summary>
        public void Fill(SceneryModel bike, SceneryModel body, SceneryModel wheel, Vector3 frontAxle, Vector3 rearAxle)
        {
            this.bike = bike;
            this.body = body;
            this.wheel = wheel;
            this.frontAxle = frontAxle;
            this.rearAxle = rearAxle;
        }
    }
}
