using System;
using System.Collections.Generic;
using Game.Prefabs;
using Game.Zones;
using Game.Tools;
using Game.Simulation;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace CS2MCP
{
    /// <summary>
    /// Zoning endpoints. Zone cells live in a Cell buffer on Block entities
    /// (blocks are auto-created along roads). Painting uses the game's zone tool
    /// pipeline so vacant lots are rebuilt and zoned buildings can grow.
    /// </summary>
    public sealed partial class RequestHandlers
    {
        private const float kCellSize = 8f;

        private EntityQuery m_ZonePrefabQuery;
        private bool m_ZonePrefabQueryCreated;
        private EntityQuery m_ZoneBlockQuery;
        private bool m_ZoneBlockQueryCreated;

        private EntityQuery ZonePrefabQuery
        {
            get
            {
                if (!m_ZonePrefabQueryCreated)
                {
                    m_ZonePrefabQuery = EntityManager.CreateEntityQuery(
                        ComponentType.ReadOnly<PrefabData>(),
                        ComponentType.ReadOnly<ZoneData>());
                    m_ZonePrefabQueryCreated = true;
                }
                return m_ZonePrefabQuery;
            }
        }

        private EntityQuery ZoneBlockQuery
        {
            get
            {
                if (!m_ZoneBlockQueryCreated)
                {
                    m_ZoneBlockQuery = EntityManager.CreateEntityQuery(new EntityQueryDesc
                    {
                        All = new[]
                        {
                            ComponentType.ReadOnly<Block>(),
                            ComponentType.ReadOnly<Cell>(),
                        },
                        None = new[]
                        {
                            ComponentType.ReadOnly<Game.Tools.Temp>(),
                            ComponentType.ReadOnly<Game.Common.Deleted>(),
                        },
                    });
                    m_ZoneBlockQueryCreated = true;
                }
                return m_ZoneBlockQuery;
            }
        }

        private BridgeResponse GetZoneTypes()
        {
            if (!TryGetCity(out _, out BridgeResponse error))
            {
                return error;
            }

            PrefabSystem prefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            var zones = new List<object>();
            // A zone that no building belongs to can be painted, but stays empty.
            var buildings = new Dictionary<Entity, int>();
            using (EntityQuery query = EntityManager.CreateEntityQuery(
                ComponentType.ReadOnly<PrefabData>(),
                ComponentType.ReadOnly<SpawnableBuildingData>()))
            using (NativeArray<SpawnableBuildingData> spawnables = query.ToComponentDataArray<SpawnableBuildingData>(Allocator.Temp))
            {
                foreach (SpawnableBuildingData spawnable in spawnables)
                {
                    buildings.TryGetValue(spawnable.m_ZonePrefab, out int count);
                    buildings[spawnable.m_ZonePrefab] = count + 1;
                }
            }
            using (NativeArray<Entity> entities = ZonePrefabQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity entity in entities)
                {
                    PrefabBase prefab = prefabSystem.GetPrefab<PrefabBase>(entity);
                    if (prefab == null)
                    {
                        continue;
                    }
                    ZoneData zoneData = EntityManager.GetComponentData<ZoneData>(entity);
                    zones.Add(new
                    {
                        name = prefab.name,
                        areaType = zoneData.m_AreaType.ToString(),
                        office = zoneData.IsOffice(),
                        locked = IsLocked(entity),
                        buildings = buildings.TryGetValue(entity, out int count) ? count : 0,
                    });
                }
            }

            return BridgeResponse.Json(new
            {
                note = "use 'name' with /build/zone; zone 'None' clears zoning (dezone)",
                stalenessWarning = LockStalenessWarning,
                zones,
            });
        }

        private bool TryFindAnyZonePrefab(out Entity entity, out PrefabBase prefab)
        {
            entity = Entity.Null;
            prefab = null;
            PrefabSystem prefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            using (NativeArray<Entity> zones = ZonePrefabQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in zones)
                {
                    PrefabBase p = prefabSystem.GetPrefab<PrefabBase>(e);
                    if (p != null)
                    {
                        entity = e;
                        prefab = p;
                        return true;
                    }
                }
            }
            return false;
        }

        private BridgeResponse ZoneArea(BridgeRequest request)
        {
            if (!TryGetCity(out _, out BridgeResponse error))
            {
                return error;
            }

            if (!request.Query.TryGetValue("zone", out string zoneName) || string.IsNullOrEmpty(zoneName))
            {
                return BridgeResponse.Error(400, "provide ?zone=<name from /zones, or 'None' to dezone>");
            }
            bool dezone = string.Equals(zoneName, "None", StringComparison.OrdinalIgnoreCase);
            Entity prefabEntity;
            PrefabBase prefab;
            if (dezone)
            {
                if (!TryFindAnyZonePrefab(out prefabEntity, out prefab))
                {
                    return BridgeResponse.Error(500, "no zone prefab found");
                }
            }
            else
            {
                if (!TryFindPrefabByName(ZonePrefabQuery, zoneName, out prefabEntity, out prefab))
                {
                    return BridgeResponse.Error(404, $"unknown zone '{zoneName}'; list via /zones");
                }
                if (IsLocked(prefabEntity) && !IsForced(request))
                {
                    return BridgeResponse.Error(409, $"zone '{prefab.name}' is locked (milestone not reached); pass force=true to zone anyway");
                }
            }

            float x1, z1, x2, z2;
            bool rectangle = request.Query.ContainsKey("x1") || request.Query.ContainsKey("z1")
                || request.Query.ContainsKey("x2") || request.Query.ContainsKey("z2");
            if (rectangle)
            {
                if (!request.TryGetFloat("x1", out float rx1) || !request.TryGetFloat("z1", out float rz1)
                    || !request.TryGetFloat("x2", out float rx2) || !request.TryGetFloat("z2", out float rz2)
                    || !math.isfinite(rx1) || !math.isfinite(rz1) || !math.isfinite(rx2) || !math.isfinite(rz2))
                {
                    return BridgeResponse.Error(400, "provide all four finite rectangle coordinates: x1, z1, x2, z2");
                }
                x1 = math.min(rx1, rx2); x2 = math.max(rx1, rx2);
                z1 = math.min(rz1, rz2); z2 = math.max(rz1, rz2);
            }
            else
            {
                if (!request.TryGetFloat("x", out float x) || !request.TryGetFloat("z", out float z)
                    || !math.isfinite(x) || !math.isfinite(z))
                {
                    return BridgeResponse.Error(400, "provide x/z center coordinates or x1/z1/x2/z2 rectangle corners");
                }
                float radius = 32f;
                if (request.Query.ContainsKey("radius"))
                {
                    if (!request.TryGetFloat("radius", out radius) || !math.isfinite(radius))
                    {
                        return BridgeResponse.Error(400, "radius must be a finite square half-size in meters");
                    }
                    radius = math.clamp(radius, kCellSize, 200f);
                }
                x1 = x - radius; x2 = x + radius; z1 = z - radius; z2 = z + radius;
            }
            if (x2 - x1 < kCellSize || z2 - z1 < kCellSize)
            {
                return BridgeResponse.Error(400, "rectangle too small (at least one 8m cell each way)");
            }

            ZoningFlags flags = ZoningFlags.Marquee;
            flags |= dezone ? ZoningFlags.Dezone : ZoningFlags.Zone;
            bool overwrite = true;
            if (request.Query.ContainsKey("overwrite") && !request.TryGetBool("overwrite", out overwrite))
            {
                return BridgeResponse.Error(400, "overwrite must be true or false");
            }
            // Dezoning must overwrite existing cells, just like the game's erase tool.
            // Painting preserves the bridge's original repaint behavior by default.
            if (dezone || overwrite)
            {
                flags |= ZoningFlags.Overwrite;
            }

            TerrainHeightData heights = World.GetOrCreateSystemManaged<Game.Simulation.TerrainSystem>().GetHeightData();
            float3 P(float px, float pz) => new float3(px, TerrainUtils.SampleHeight(ref heights, new float3(px, 0f, pz)), pz);
            var quad = new Colossal.Mathematics.Quad3(P(x1, z1), P(x2, z1), P(x2, z2), P(x1, z2));

            var tool = World.GetOrCreateSystemManaged<BridgeToolSystem>();
            if (!tool.TryQueueZone(prefabEntity, prefab, quad, flags, request))
            {
                return BridgeResponse.Error(409, "another build operation is in progress, retry shortly");
            }
            return null;
        }
    }
}
