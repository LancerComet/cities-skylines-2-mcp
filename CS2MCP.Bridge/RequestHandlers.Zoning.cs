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
    /// (blocks are auto-created along roads). Painting = rewriting Cell.m_Zone
    /// for matching cells and marking the block Updated so the game's zone and
    /// spawning systems react - same net effect as the zone tool's apply job.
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
            if (!request.TryGetFloat("x", out float x) || !request.TryGetFloat("z", out float z))
            {
                return BridgeResponse.Error(400, "provide ?x=&z= center coordinates");
            }
            float radius = request.TryGetFloat("radius", out float rawRadius)
                ? math.clamp(rawRadius, kCellSize, 200f)
                : 32f;

            ZoneType targetZone;
            string resolvedName;
            if (string.Equals(zoneName, "None", StringComparison.OrdinalIgnoreCase))
            {
                targetZone = ZoneType.None;
                resolvedName = "None";
            }
            else
            {
                if (!TryFindPrefabByName(ZonePrefabQuery, zoneName, out Entity zonePrefabEntity, out PrefabBase zonePrefab))
                {
                    return BridgeResponse.Error(404, $"unknown zone '{zoneName}'; list via /zones");
                }
                if (IsLocked(zonePrefabEntity) && !IsForced(request))
                {
                    return BridgeResponse.Error(409, $"zone '{zonePrefab.name}' is locked (milestone not reached); pass force=true to zone anyway");
                }
                targetZone = EntityManager.GetComponentData<ZoneData>(zonePrefabEntity).m_ZoneType;
                resolvedName = zonePrefab.name;
            }

            // Rectangle: explicit x1,z1,x2,z2, else the square around (x,z) with half-size radius.
            float x1, z1, x2, z2;
            if (request.TryGetFloat("x1", out float rx1) && request.TryGetFloat("z1", out float rz1)
                && request.TryGetFloat("x2", out float rx2) && request.TryGetFloat("z2", out float rz2))
            {
                x1 = math.min(rx1, rx2); x2 = math.max(rx1, rx2);
                z1 = math.min(rz1, rz2); z2 = math.max(rz1, rz2);
            }
            else
            {
                x1 = x - radius; x2 = x + radius; z1 = z - radius; z2 = z + radius;
            }
            if (x2 - x1 < kCellSize || z2 - z1 < kCellSize)
            {
                return BridgeResponse.Error(400, "rectangle too small (at least one 8m cell each way)");
            }

            Entity prefabEntity;
            PrefabBase prefab;
            ZoningFlags flags = ZoningFlags.Marquee;
            if (targetZone.Equals(ZoneType.None))
            {
                // Dezone still needs some zone prefab on the definition, like the game tool.
                if (!TryFindAnyZonePrefab(out prefabEntity, out prefab))
                {
                    return BridgeResponse.Error(500, "no zone prefab found");
                }
                flags |= ZoningFlags.Dezone;
            }
            else
            {
                TryFindPrefabByName(ZonePrefabQuery, zoneName, out prefabEntity, out prefab);
                flags |= ZoningFlags.Zone;
            }
            if (request.TryGetBool("overwrite", out bool overwrite) && overwrite)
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
