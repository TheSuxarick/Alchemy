using System;
using System.Collections.Generic;
using UnityEngine;

namespace Alchemy.Core
{
    /// <summary>
    /// Implemented by components that need lifecycle reset hooks when acquired from or returned to <see cref="PoolService"/>.
    /// </summary>
    public interface IPoolable
    {
        void OnSpawnedFromPool();
        void OnReturnedToPool();
    }

    /// <summary>
    /// Scene-scoped zero-GC object pool service for prefabs and procedural runtime templates
    /// (projectiles, VFX, shatter shards, dash ghosts, floating UI popups, and enemies).
    /// Automatically tears down cleanly with the active scene.
    /// </summary>
    public sealed class PoolService : MonoBehaviour
    {
        private sealed class PooledRecord
        {
            public GameObject GameObject;
            public Transform Transform;
            public Component PrimaryComponent;
            public IPoolable[] Poolables;
            public PoolBucket Bucket;
            public bool InPool;
        }

        private sealed class PoolBucket
        {
            public readonly Transform InactiveContainer;
            public readonly Stack<PooledRecord> Inactive = new Stack<PooledRecord>(32);

            public PoolBucket(Transform root, string label)
            {
                var containerGo = new GameObject($"Pool_{label}");
                containerGo.transform.SetParent(root, false);
                InactiveContainer = containerGo.transform;
            }
        }

        private static PoolService _instance;
        private static bool _isQuitting;

        private readonly Dictionary<EntityId, PoolBucket> _prefabBuckets = new Dictionary<EntityId, PoolBucket>(32);
        private readonly Dictionary<string, PoolBucket> _keyBuckets = new Dictionary<string, PoolBucket>(16, StringComparer.Ordinal);
        private readonly Dictionary<EntityId, PooledRecord> _instanceRecords = new Dictionary<EntityId, PooledRecord>(256);

        public static bool HasInstance => _instance != null;

        public static PoolService Instance
        {
            get
            {
                if (_isQuitting) return null;
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<PoolService>();
                    if (_instance == null)
                    {
                        var go = new GameObject("[PoolService]");
                        _instance = go.AddComponent<PoolService>();
                    }
                }
                return _instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
            _isQuitting = false;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
        }

        private void OnApplicationQuit()
        {
            _isQuitting = true;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
            _prefabBuckets.Clear();
            _keyBuckets.Clear();
            _instanceRecords.Clear();
        }

        public T SpawnPrefab<T>(T prefab, Vector3 position, Quaternion rotation, Transform activeParent = null)
            where T : Component
        {
            if (prefab == null) return null;

            EntityId prefabId = prefab.gameObject.GetEntityId();
            if (!_prefabBuckets.TryGetValue(prefabId, out PoolBucket bucket))
            {
                bucket = new PoolBucket(transform, prefab.gameObject.name);
                _prefabBuckets[prefabId] = bucket;
            }

            PooledRecord record = PopValidRecord(bucket);
            if (record == null)
            {
                T created = Instantiate(prefab, position, rotation, activeParent);
                record = RegisterNewInstance(created.gameObject, created, bucket);
            }
            else
            {
                ActivateRecord(record, position, rotation, activeParent);
            }

            NotifySpawned(record);
            return (T)record.PrimaryComponent;
        }

        public T SpawnFactory<T>(
            string poolKey,
            Func<T> factory,
            Vector3 position,
            Quaternion rotation,
            Transform activeParent = null)
            where T : Component
        {
            if (string.IsNullOrEmpty(poolKey) || factory == null) return null;

            if (!_keyBuckets.TryGetValue(poolKey, out PoolBucket bucket))
            {
                bucket = new PoolBucket(transform, poolKey);
                _keyBuckets[poolKey] = bucket;
            }

            PooledRecord record = PopValidRecord(bucket);
            if (record == null)
            {
                T created = factory();
                if (created == null) return null;

                Transform tr = created.transform;
                if (activeParent != null)
                {
                    tr.SetParent(activeParent, false);
                }
                tr.SetPositionAndRotation(position, rotation);
                record = RegisterNewInstance(created.gameObject, created, bucket);
            }
            else
            {
                ActivateRecord(record, position, rotation, activeParent);
            }

            NotifySpawned(record);
            return (T)record.PrimaryComponent;
        }

        public void Despawn(GameObject instance)
        {
            if (instance == null) return;

            EntityId id = instance.GetEntityId();
            if (!_instanceRecords.TryGetValue(id, out PooledRecord record) || record.Bucket == null)
            {
                Destroy(instance);
                return;
            }

            if (record.InPool) return;
            record.InPool = true;

            for (int i = 0; i < record.Poolables.Length; i++)
            {
                record.Poolables[i]?.OnReturnedToPool();
            }

            instance.SetActive(false);
            if (record.Bucket.InactiveContainer != null && record.Transform.parent != record.Bucket.InactiveContainer)
            {
                record.Transform.SetParent(record.Bucket.InactiveContainer, false);
            }

            record.Bucket.Inactive.Push(record);
        }

        public static void ReturnOrDestroy(GameObject instance)
        {
            if (instance == null) return;
            if (_instance != null && !_isQuitting)
            {
                _instance.Despawn(instance);
            }
            else
            {
                Destroy(instance);
            }
        }

        private PooledRecord RegisterNewInstance(GameObject go, Component primary, PoolBucket bucket)
        {
            IPoolable[] poolables = go.GetComponents<IPoolable>() ?? Array.Empty<IPoolable>();
            var record = new PooledRecord
            {
                GameObject = go,
                Transform = go.transform,
                PrimaryComponent = primary,
                Poolables = poolables,
                Bucket = bucket,
                InPool = false
            };

            _instanceRecords[go.GetEntityId()] = record;
            if (!go.activeSelf) go.SetActive(true);
            return record;
        }

        private static PooledRecord PopValidRecord(PoolBucket bucket)
        {
            while (bucket.Inactive.Count > 0)
            {
                PooledRecord candidate = bucket.Inactive.Pop();
                if (candidate != null && candidate.GameObject != null)
                {
                    candidate.InPool = false;
                    return candidate;
                }
            }
            return null;
        }

        private static void ActivateRecord(PooledRecord record, Vector3 position, Quaternion rotation, Transform activeParent)
        {
            Transform tr = record.Transform;
            if (tr.parent != activeParent)
            {
                tr.SetParent(activeParent, false);
            }
            tr.SetPositionAndRotation(position, rotation);
            record.GameObject.SetActive(true);
        }

        private static void NotifySpawned(PooledRecord record)
        {
            for (int i = 0; i < record.Poolables.Length; i++)
            {
                record.Poolables[i]?.OnSpawnedFromPool();
            }
        }
    }
}
