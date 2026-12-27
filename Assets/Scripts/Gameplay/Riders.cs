using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The resort's riders. For now each new trail gets one rider, who rides it down, catches
    /// their breath at the bottom and starts again from the top. The way back up will be a lift.
    /// </summary>
    public sealed class Riders : MonoBehaviour
    {
        [SerializeField] TrailNetwork network;
        [Tooltip("The palette atlas material shared by every low-poly mesh.")]
        [SerializeField] Material material;
        [Tooltip("Riders are drawn bigger than life, to be seen from far above.")]
        [SerializeField] float riderScale = 2.2f;
        [Tooltip("Pause at the bottom of a trail before the next run, in seconds.")]
        [SerializeField] float restAtTheBottom = 1.5f;

        readonly List<Rider> riders = new();
        Mesh riderMesh;

        public IReadOnlyList<Rider> All => riders;

        void Awake()
        {
            riderMesh = RiderMesh.Build();
        }

        void OnEnable()
        {
            network.TrailBuilt += SendRider;
            network.Cleared += SendEveryoneHome;
        }

        void OnDisable()
        {
            network.TrailBuilt -= SendRider;
            network.Cleared -= SendEveryoneHome;
        }

        /// <summary>The trails are gone, and their riders with them.</summary>
        void SendEveryoneHome()
        {
            // Nobody is waiting to ride again either.
            StopAllCoroutines();
            foreach (Rider rider in riders) Destroy(rider.gameObject);
            riders.Clear();
        }

        void OnDestroy()
        {
            Destroy(riderMesh);
        }

        void SendRider(Trail trail)
        {
            var body = new GameObject($"Rider {riders.Count + 1}", typeof(MeshFilter), typeof(MeshRenderer));
            body.transform.SetParent(transform, false);
            body.transform.localScale = Vector3.one * riderScale;
            body.GetComponent<MeshFilter>().sharedMesh = riderMesh;
            body.GetComponent<MeshRenderer>().sharedMaterial = material;

            var rider = body.AddComponent<Rider>();
            riders.Add(rider);
            rider.Arrived += arrived => StartCoroutine(RideAgain(arrived));
            rider.Ride(trail);
        }

        IEnumerator RideAgain(Rider rider)
        {
            yield return new WaitForSeconds(restAtTheBottom);
            rider.Ride(rider.Trail);
        }
    }
}
