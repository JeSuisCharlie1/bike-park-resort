using System;
using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// A mountain biker riding a trail from its higher end to its lower one. The slope speeds
    /// the rider up, and the rider brakes in time for what is ahead: a turn too tight for the
    /// speed, and the end of the trail. On flat or rising ground the rider pedals.
    /// There is no physics body: the rider follows the trail's line, and only the speed is worked out.
    /// </summary>
    public sealed class Rider : MonoBehaviour
    {
        const float Gravity = 9.81f;
        // The longest stretch of time worked out in one go, in seconds: a slow frame must not skip a turn.
        const float LongestStep = 0.05f;
        const float LookAheadStep = 1.5f;

        [Header("Speed")]
        [Tooltip("The fastest this rider is happy to go, in m/s. 10 is 36 km/h.")]
        [SerializeField] float comfortSpeed = 10f;
        [Tooltip("The speed the rider pedals up to when the slope does not give it, in m/s.")]
        [SerializeField] float cruiseSpeed = 3.5f;
        [Tooltip("How hard the rider pedals, in m/s².")]
        [SerializeField] float pedalling = 1.5f;
        [Tooltip("How fast the rider sheds speed on the brakes, whatever the slope, in m/s².")]
        [SerializeField] float braking = 4.5f;
        [Tooltip("The sideways pull the rider accepts in a turn, in m/s². It sets the speed a turn is taken at.")]
        [SerializeField] float grip = 6f;
        [Tooltip("The speed the rider rolls to at the end of the trail, in m/s.")]
        [SerializeField] float arrivalSpeed = 1.5f;
        [Tooltip("The slowest the rider ever goes on the trail, pushing the bike up if need be, in m/s.")]
        [SerializeField] float pushingSpeed = 1f;

        [Header("What slows the bike")]
        [Tooltip("Drag of the tyres on the dirt, in m/s².")]
        [SerializeField] float rollingDrag = 0.35f;
        [Tooltip("Drag of the air, in m/s² per (m/s)². With the rolling drag it sets the top speed on a given slope.")]
        [SerializeField] float airDrag = 0.012f;

        [Header("Look")]
        [Tooltip("The furthest the bike leans into a turn, in degrees.")]
        [SerializeField] float maxLean = 35f;
        [SerializeField] float leanSharpness = 6f;

        // Whether the ride goes the way the trail was drawn, or back up its line.
        bool alongTheLine;
        float lean;
        // The bike's wheels, how far their rim is from their axle, in the model's metres, and how far they have turned, in degrees.
        Transform[] wheels = Array.Empty<Transform>();
        float wheelRadius;
        float spin;

        public Trail Trail { get; private set; }
        /// <summary>Distance ridden since the top of the trail, in metres.</summary>
        public float Progress { get; private set; }
        /// <summary>In m/s.</summary>
        public float Speed { get; private set; }
        public bool IsRiding { get; private set; }
        public bool IsBraking { get; private set; }
        /// <summary>The fastest this rider is happy to go, in m/s.</summary>
        public float ComfortSpeed => comfortSpeed;
        /// <summary>The speed the rider pedals up to on the flat, in m/s.</summary>
        public float CruiseSpeed => cruiseSpeed;
        /// <summary>The sideways pull the rider accepts in a turn, in m/s².</summary>
        public float Grip => grip;
        /// <summary>How tightly the trail turns under the rider: one over the turn's radius, in metres. Positive turns right.</summary>
        public float Curvature => Trail == null ? 0f : (alongTheLine ? 1f : -1f) * Trail.CurvatureAt(TrailDistance(Progress));

        /// <summary>The rider reached the bottom of the trail.</summary>
        public event Action<Rider> Arrived;

        /// <summary>Gives the rider the wheels of their bike, to turn as the bike rolls.</summary>
        public void Fit(float radius, params Transform[] fitted)
        {
            wheelRadius = radius;
            wheels = fitted;
        }

        /// <summary>Starts a run from the higher end of a trail, from a standstill.</summary>
        public void Ride(Trail trail)
        {
            Trail = trail;
            alongTheLine = RunsAlongTheLine(trail);
            Progress = 0f;
            Speed = 0f;
            lean = 0f;
            IsBraking = false;
            IsRiding = true;
            Place(0f);
        }

        /// <summary>
        /// The trail under the rider was laid again, longer or shorter. The rider carries on
        /// from the same place when the new trail still goes down the same way, and starts
        /// again from its top when it does not.
        /// </summary>
        public void MoveTo(Trail relaid)
        {
            bool along = RunsAlongTheLine(relaid);
            if (!IsRiding)
            {
                // Catching their breath at the bottom: they stay where they stopped, and their next run takes the new trail.
                Trail = relaid;
                alongTheLine = along;
                Progress = relaid.Length;
                return;
            }

            if (along != alongTheLine)
            {
                Ride(relaid);
                return;
            }

            float place = TrailDistance(Progress);
            Trail = relaid;
            Progress = Mathf.Clamp(along ? place : relaid.Length - place, 0f, relaid.Length);
        }

        /// <summary>Whether a ride down a trail goes the way it was drawn: its start is its higher end.</summary>
        static bool RunsAlongTheLine(Trail trail) => trail.PointAt(0f).y >= trail.PointAt(trail.Length).y;

        void Update()
        {
            if (!IsRiding) return;

            float remaining = Time.deltaTime;
            while (remaining > 0f && IsRiding)
            {
                float step = Mathf.Min(remaining, LongestStep);
                Advance(step);
                remaining -= step;
            }

            Place(Time.deltaTime);
        }

        void Advance(float dt)
        {
            float descent = -Heading(Progress).y;
            float pull = Gravity * descent - rollingDrag - airDrag * Speed * Speed;
            float allowed = AllowedSpeed();

            // What the slope alone would give, with a push on the pedals when that is too little.
            float rolling = Speed + pull * dt;
            if (rolling < cruiseSpeed) rolling = Mathf.Min(cruiseSpeed, rolling + pedalling * dt);

            IsBraking = rolling > allowed;
            Speed = IsBraking ? Mathf.Max(allowed, Speed - braking * dt) : rolling;
            Speed = Mathf.Max(Speed, pushingSpeed);
            Progress += Speed * dt;
            if (Progress < Trail.Length) return;

            Progress = Trail.Length;
            Speed = 0f;
            IsBraking = false;
            IsRiding = false;
            Arrived?.Invoke(this);
        }

        /// <summary>
        /// The fastest the rider can go right now and still be slow enough, braking all the
        /// way, for every turn ahead and for the end of the trail.
        /// </summary>
        float AllowedSpeed()
        {
            float allowed = comfortSpeed;
            float reach = Speed * Speed / (2f * braking) + 2f * LookAheadStep;
            for (float ahead = 0f; ahead <= reach; ahead += LookAheadStep)
            {
                float there = Progress + ahead;
                if (there >= Trail.Length)
                {
                    allowed = Mathf.Min(allowed, SpeedToBeAt(arrivalSpeed, Trail.Length - Progress));
                    break;
                }

                float tightness = Mathf.Abs(Trail.CurvatureAt(TrailDistance(there)));
                if (tightness > 0.0001f) allowed = Mathf.Min(allowed, SpeedToBeAt(Mathf.Sqrt(grip / tightness), ahead));
            }

            return allowed;
        }

        /// <summary>The speed to be at now, to be down to a speed after braking over a distance.</summary>
        float SpeedToBeAt(float speed, float distance) => Mathf.Sqrt(speed * speed + 2f * braking * Mathf.Max(distance, 0f));

        void Place(float dt)
        {
            Vector3 heading = Heading(Progress);
            // Lean into the turn as a real bike does: by the sideways pull against the weight.
            float wanted = Mathf.Clamp(Mathf.Atan(Speed * Speed * Curvature / Gravity) * Mathf.Rad2Deg, -maxLean, maxLean);
            lean = Mathf.Lerp(lean, wanted, 1f - Mathf.Exp(-leanSharpness * dt));

            // A positive roll tips the bike to its left, so a right turn rolls it the other way.
            Quaternion rotation = Quaternion.LookRotation(heading, Vector3.up) * Quaternion.Euler(0f, 0f, -lean);
            transform.SetPositionAndRotation(Trail.PointAt(TrailDistance(Progress)), rotation);

            if (wheels.Length == 0) return;

            // The wheels roll the ground they cover: the rider is drawn bigger than life, and so are they.
            spin = Mathf.Repeat(spin + Speed * dt / (wheelRadius * transform.lossyScale.y) * Mathf.Rad2Deg, 360f);
            Quaternion turned = Quaternion.Euler(spin, 0f, 0f);
            foreach (Transform wheel in wheels) wheel.localRotation = turned;
        }

        Vector3 Heading(float progress)
        {
            Vector3 direction = Trail.DirectionAt(TrailDistance(progress));
            return alongTheLine ? direction : -direction;
        }

        /// <summary>A distance ridden from the top, as a distance from the start of the trail's line.</summary>
        float TrailDistance(float progress) => alongTheLine ? progress : Trail.Length - progress;
    }
}
