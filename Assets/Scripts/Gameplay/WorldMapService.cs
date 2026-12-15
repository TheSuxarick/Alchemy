using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Alchemy.Gameplay
{
    /// <summary>
    /// Centralized WorldGrid Tilemap query service shared by <see cref="PlayerController2D"/>,
    /// <see cref="WaveManager2D"/>, and <see cref="MinotaurBossEnemy2D"/>.
    /// Eliminates per-frame TileBase.name string marshaling and ensures enemies only spawn on real walkable land.
    /// </summary>
    public sealed class WorldMapService : MonoBehaviour
    {
        private static readonly Collider2D[] ObstacleBuffer = new Collider2D[8];
        private static readonly ContactFilter2D SolidObstacleFilter = new ContactFilter2D
        {
            useTriggers = false,
            useLayerMask = false,
            useDepth = false
        };

        private readonly Dictionary<EntityId, bool> _isIceTileCache = new Dictionary<EntityId, bool>(32);

        private Tilemap _waterTilemap;
        private Tilemap _groundTilemap;
        private Tilemap _bridgeTilemap;
        private bool _hasTilemaps;

        public bool HasTilemaps => _hasTilemaps;

        // Finds the tilemaps on start.
        private void Awake()
        {
            RefreshTilemaps();
        }

        // Finds the water, ground and bridge tilemaps under "WorldGrid".
        public void RefreshTilemaps()
        {
            _waterTilemap = null;
            _groundTilemap = null;
            _bridgeTilemap = null;
            _isIceTileCache.Clear();

            GameObject worldGrid = GameObject.Find("WorldGrid");
            if (worldGrid != null)
            {
                Transform root = worldGrid.transform;
                Transform w = root.Find("1_Water") ?? root.Find("Water");
                Transform g = root.Find("2_Ground") ?? root.Find("Ground");
                Transform b = root.Find("5_Bridges") ?? root.Find("Bridges");

                if (w != null) _waterTilemap = w.GetComponent<Tilemap>();
                if (g != null) _groundTilemap = g.GetComponent<Tilemap>();
                if (b != null) _bridgeTilemap = b.GetComponent<Tilemap>();
            }

            _hasTilemaps = _waterTilemap != null && _groundTilemap != null;
        }

        // True if this spot is water (not ground, bridge or ice).
        public bool IsPositionInWater(Vector2 worldPos)
        {
            if (!_hasTilemaps) return false;

            Vector3Int cell = _groundTilemap.WorldToCell(new Vector3(worldPos.x, worldPos.y - 0.15f, 0f));

            if (_groundTilemap.HasTile(cell)) return false;
            if (_bridgeTilemap != null && _bridgeTilemap.HasTile(cell)) return false;

            TileBase waterTile = _waterTilemap.GetTile(cell);
            if (waterTile == null) return false;

            return !IsIceTile(waterTile);
        }

        // True if this spot is land (or ice) and has no obstacle nearby.
        public bool IsWalkableLand(Vector2 worldPos, float clearanceRadius = 0.42f)
        {
            if (_hasTilemaps)
            {
                Vector3Int cell = _groundTilemap.WorldToCell(new Vector3(worldPos.x, worldPos.y - 0.15f, 0f));
                bool onGround = _groundTilemap.HasTile(cell) ||
                                (_bridgeTilemap != null && _bridgeTilemap.HasTile(cell));

                if (!onGround)
                {
                    TileBase waterTile = _waterTilemap.GetTile(cell);
                    if (waterTile == null || !IsIceTile(waterTile))
                    {
                        return false;
                    }
                }
            }

            if (clearanceRadius > 0.01f)
            {
                int hitCount = Physics2D.OverlapCircle(worldPos, clearanceRadius, SolidObstacleFilter, ObstacleBuffer);
                if (hitCount > 0) return false;
            }

            return true;
        }

        // Finds a random walkable spot far enough from the player (or near a given point).
        public Vector2 FindValidSpawnPoint(
            Vector2 playerPos,
            float minPlayerDist,
            Vector2? nearPoint,
            int mapWidthTiles,
            int mapHeightTiles,
            float clearanceRadius = 0.42f)
        {
            float halfW = Mathf.Max(6f, mapWidthTiles * 0.5f - 4f);
            float halfH = Mathf.Max(6f, mapHeightTiles * 0.5f - 4f);
            float minDistSqr = minPlayerDist * minPlayerDist;

            for (int attempt = 0; attempt < 40; attempt++)
            {
                Vector2 candidate;
                if (nearPoint.HasValue)
                {
                    float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                    float rad = UnityEngine.Random.Range(2.2f, 5.2f);
                    candidate = nearPoint.Value + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rad;
                    candidate.x = Mathf.Clamp(candidate.x, -halfW, halfW);
                    candidate.y = Mathf.Clamp(candidate.y, -halfH, halfH);
                }
                else
                {
                    candidate = new Vector2(
                        UnityEngine.Random.Range(-halfW, halfW),
                        UnityEngine.Random.Range(-halfH, halfH));
                }

                if ((candidate - playerPos).sqrMagnitude < minDistSqr) continue;
                if (IsWalkableLand(candidate, clearanceRadius))
                {
                    return candidate;
                }
            }

            // Second-pass radial search around map center / target point ignoring strict min distance if map is dense
            Vector2 anchor = nearPoint ?? Vector2.zero;
            for (int ring = 1; ring <= 6; ring++)
            {
                float radius = ring * 2.2f;
                for (int step = 0; step < 12; step++)
                {
                    float ang = step * (Mathf.PI * 2f / 12f);
                    Vector2 candidate = anchor + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius;
                    candidate.x = Mathf.Clamp(candidate.x, -halfW, halfW);
                    candidate.y = Mathf.Clamp(candidate.y, -halfH, halfH);
                    if (IsWalkableLand(candidate, clearanceRadius * 0.75f))
                    {
                        return candidate;
                    }
                }
            }

            return anchor;
        }

        // Moves a position to the closest walkable spot if it is not walkable.
        public Vector3 ClampToWalkableNear(Vector3 desiredPos, float maxSearchRadius = 3.5f)
        {
            Vector2 pos2D = desiredPos;
            if (IsWalkableLand(pos2D, 0.4f)) return desiredPos;

            for (int r = 1; r <= 4; r++)
            {
                float rad = (r / 4f) * maxSearchRadius;
                for (int i = 0; i < 10; i++)
                {
                    float ang = i * (Mathf.PI * 2f / 10f);
                    Vector2 candidate = pos2D + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rad;
                    if (IsWalkableLand(candidate, 0.35f))
                    {
                        return new Vector3(candidate.x, candidate.y, desiredPos.z);
                    }
                }
            }

            return desiredPos;
        }

        // True if the tile is ice (checks its name once, then caches it).
        private bool IsIceTile(TileBase tile)
        {
            EntityId id = tile.GetEntityId();
            if (_isIceTileCache.TryGetValue(id, out bool cached))
            {
                return cached;
            }

            // TileBase.name marshals a managed string from native C++; cache once per unique TileBase asset!
            string tileName = tile.name;
            bool isIce = !string.IsNullOrEmpty(tileName) &&
                         tileName.IndexOf("ice", StringComparison.OrdinalIgnoreCase) >= 0;
            _isIceTileCache[id] = isIce;
            return isIce;
        }
    }
}
