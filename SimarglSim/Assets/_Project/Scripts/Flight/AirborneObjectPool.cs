using System;
using System.Collections.Generic;
using UnityEngine;

namespace Simargl.Flight
{
    [DisallowMultipleComponent]
    public sealed class AirborneObjectPool : MonoBehaviour
    {
        [Serializable]
        public sealed class Entry
        {
            [Min(0)] public int classId;
            public string className;
            public GameObject prefab;
            [Min(1)] public int capacity = 2;
            public FlightArchetype defaultArchetype = FlightArchetype.ReconUav;
            public FlightProfile flightProfile;
        }

        public List<Entry> entries = new List<Entry>();
        private readonly Dictionary<int, Queue<GameObject>> available = new Dictionary<int, Queue<GameObject>>();
        private readonly Dictionary<GameObject, int> leased = new Dictionary<GameObject, int>();
        private readonly Dictionary<GameObject, Vector3> scales = new Dictionary<GameObject, Vector3>();
        private sealed class Pose
        {
            public Transform Transform;
            public Vector3 Position, Scale;
            public Quaternion Rotation;
        }
        private readonly Dictionary<GameObject, List<Pose>> poses = new Dictionary<GameObject, List<Pose>>();
        private Transform container;
        public bool Initialized { get; private set; }

        public int[] ClassIds()
        {
            var ids = new List<int>();
            foreach (var entry in entries)
                if (entry != null && entry.prefab && !ids.Contains(entry.classId)) ids.Add(entry.classId);
            ids.Sort();
            return ids.ToArray();
        }

        public FlightProfile GetProfile(int classId, out FlightArchetype fallback)
        {
            foreach (var entry in entries)
            {
                if (entry != null && entry.classId == classId)
                {
                    fallback = entry.defaultArchetype;
                    return entry.flightProfile;
                }
            }
            fallback = classId == 1 ? FlightArchetype.CruiseMissile : FlightArchetype.LoiteringMunition;
            return null;
        }

        private void Start()
        {
            if (ClassIds().Length > 0) Initialize();
        }

        public void Initialize()
        {
            if (Initialized) return;
            var ids = ClassIds();
            if (ids.Length == 0) throw new InvalidOperationException("AirborneObjectPool: no prefabs configured.");
            for (int i = 0; i < ids.Length; i++)
                if (ids[i] != i) throw new InvalidOperationException("Class IDs must be contiguous and start at zero.");
            var root = new GameObject("Airborne Pool");
            root.hideFlags = HideFlags.HideInHierarchy;
            root.SetActive(false);
            container = root.transform;
            container.SetParent(transform, false);
            foreach (var entry in entries)
            {
                if (entry == null || !entry.prefab) continue;
                if (!available.TryGetValue(entry.classId, out var queue))
                    available.Add(entry.classId, queue = new Queue<GameObject>());
                for (int i = 0; i < Mathf.Max(1, entry.capacity); i++)
                {
                    var instance = Instantiate(entry.prefab, container);
                    instance.SetActive(false);
                    scales.Add(instance, entry.prefab.transform.localScale);
                    var children = new List<Pose>();
                    foreach (var child in instance.GetComponentsInChildren<Transform>(true))
                        if (child != instance.transform) children.Add(new Pose { Transform = child, Position = child.localPosition, Rotation = child.localRotation, Scale = child.localScale });
                    poses.Add(instance, children);
                    ResetInstance(instance);
                    queue.Enqueue(instance);
                }
            }
            Initialized = true;
        }

        public GameObject Get(int classId)
        {
            Initialize();
            if (!available.TryGetValue(classId, out var queue) || queue.Count == 0)
                throw new InvalidOperationException("Pool exhausted for class " + classId);
            var instance = queue.Dequeue();
            instance.transform.SetParent(null, false);
            ResetInstance(instance);
            leased.Add(instance, classId);
            instance.SetActive(true);
            return instance;
        }

        public void Return(GameObject instance)
        {
            if (!instance || !leased.TryGetValue(instance, out int id)) return;
            instance.SetActive(false);
            instance.transform.SetParent(container, false);
            ResetInstance(instance);
            leased.Remove(instance);
            available[id].Enqueue(instance);
        }

        private void ResetInstance(GameObject instance)
        {
            instance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            instance.transform.localScale = scales[instance];
            foreach (var pose in poses[instance])
                if (pose.Transform)
                {
                    pose.Transform.SetLocalPositionAndRotation(pose.Position, pose.Rotation);
                    pose.Transform.localScale = pose.Scale;
                }
            foreach (var body in instance.GetComponentsInChildren<Rigidbody>(true))
            {
                if (!body.isKinematic)
                {
                    body.velocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                body.isKinematic = true;
                body.useGravity = false;
            }
            foreach (var controller in instance.GetComponentsInChildren<DroneFlightController>(true)) controller.enabled = false;
            foreach (var metadata in instance.GetComponentsInChildren<DroneMotionMetadata>(true)) metadata.Close();
        }

        private void OnDestroy()
        {
            foreach (var instance in leased.Keys) if (instance) Destroy(instance);
            if (container) Destroy(container.gameObject);
        }
    }
}
