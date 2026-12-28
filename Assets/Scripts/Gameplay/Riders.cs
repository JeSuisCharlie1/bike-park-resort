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
        [Tooltip("The rider and their bike, baked from the Blender model.")]
        [SerializeField] RiderKit kit;
        [Tooltip("The palette atlas material shared by every low-poly mesh.")]
        [SerializeField] Material material;
        [Tooltip("Riders are drawn bigger than life, to be seen from far above.")]
        [SerializeField] float riderScale = 2.2f;
        [Tooltip("Pause at the bottom of a trail before the next run, in seconds.")]
        [SerializeField] float restAtTheBottom = 1.5f;

        readonly List<Rider> riders = new();
        // One rider and one wheel per look, shared by every rider dressed that way.
        Mesh[] riderMeshes;
        Mesh[] wheelMeshes;
        // Riders sent since the mountain was made: names them and picks their look.
        int sent;

        public IReadOnlyList<Rider> All => riders;

        void Awake()
        {
            riderMeshes = new Mesh[RiderMesh.LookCount];
            wheelMeshes = new Mesh[RiderMesh.LookCount];
            for (int look = 0; look < riderMeshes.Length; look++)
            {
                riderMeshes[look] = RiderMesh.Build(kit, look);
                wheelMeshes[look] = RiderMesh.BuildWheel(kit, look);
            }
        }

        void OnEnable()
        {
            network.TrailBuilt += SendRider;
            network.TrailLaidAgain += MoveRiders;
            network.TrailRemoved += SendHome;
            network.Cleared += SendEveryoneHome;
        }

        void OnDisable()
        {
            network.TrailBuilt -= SendRider;
            network.TrailLaidAgain -= MoveRiders;
            network.TrailRemoved -= SendHome;
            network.Cleared -= SendEveryoneHome;
        }

        /// <summary>The trails are gone, and their riders with them.</summary>
        void SendEveryoneHome()
        {
            // Nobody is waiting to ride again either.
            StopAllCoroutines();
            foreach (Rider rider in riders) Destroy(rider.gameObject);
            riders.Clear();
            sent = 0;
        }

        /// <summary>A trail was laid again through other points: its riders ride what stands in its place.</summary>
        void MoveRiders(Trail old, Trail relaid)
        {
            foreach (Rider rider in riders)
            {
                if (rider.Trail == old) rider.MoveTo(relaid);
            }
        }

        /// <summary>A trail is gone, and its riders with it.</summary>
        void SendHome(Trail trail)
        {
            for (int index = riders.Count - 1; index >= 0; index--)
            {
                if (riders[index].Trail != trail) continue;

                Destroy(riders[index].gameObject);
                riders.RemoveAt(index);
            }
        }

        void OnDestroy()
        {
            foreach (Mesh mesh in riderMeshes) Destroy(mesh);
            foreach (Mesh mesh in wheelMeshes) Destroy(mesh);
        }

        void SendRider(Trail trail)
        {
            // Each rider in turn takes the next look: no two in a row are dressed alike.
            int look = sent % riderMeshes.Length;
            sent++;
            GameObject body = Part($"Rider {sent}", transform, riderMeshes[look]);
            body.transform.localScale = Vector3.one * riderScale;
            Transform front = Part("Front Wheel", body.transform, wheelMeshes[look]).transform;
            Transform rear = Part("Rear Wheel", body.transform, wheelMeshes[look]).transform;
            front.localPosition = kit.FrontAxle;
            rear.localPosition = kit.RearAxle;

            var rider = body.AddComponent<Rider>();
            rider.Fit(kit.WheelRadius, front, rear);
            riders.Add(rider);
            rider.Arrived += arrived => StartCoroutine(RideAgain(arrived));
            rider.Ride(trail);
        }

        GameObject Part(string name, Transform parent, Mesh mesh)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            return part;
        }

        IEnumerator RideAgain(Rider rider)
        {
            yield return new WaitForSeconds(restAtTheBottom);
            // Their trail may have been taken away while they rested.
            if (rider != null) rider.Ride(rider.Trail);
        }
    }
}
