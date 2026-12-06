using System.Collections.Generic;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Transform = Game.Objects.Transform;

namespace CS2MCP
{
    /// <summary>
    /// Every road segment (bezier control points) and every
    /// top-level building, compact and without a limit, for drawing top-down maps.
    /// roads = [ax, az, bx, bz, cx, cz, dx, dz, prefab]; buildings = [x, z, prefab].
    /// </summary>
    public sealed partial class RequestHandlers
    {
        private BridgeResponse GetMapData()
        {
            if (!TryGetCity(out _, out BridgeResponse error))
            {
                return error;
            }
            PrefabSystem prefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            var names = new List<string>();
            var index = new Dictionary<Entity, int>();
            int PrefabIndex(Entity prefabEntity)
            {
                if (!index.TryGetValue(prefabEntity, out int i))
                {
                    PrefabBase prefab = prefabSystem.GetPrefab<PrefabBase>(prefabEntity);
                    i = names.Count;
                    index[prefabEntity] = i;
                    names.Add(prefab != null ? prefab.name : "<unknown>");
                }
                return i;
            }
            float R(float v) => math.round(v * 10f) / 10f;

            var roads = new List<float[]>();
            using (NativeArray<Entity> entities = PlacedRoadQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity entity in entities)
                {
                    var b = EntityManager.GetComponentData<Game.Net.Curve>(entity).m_Bezier;
                    int p = PrefabIndex(EntityManager.GetComponentData<PrefabRef>(entity).m_Prefab);
                    roads.Add(new[] { R(b.a.x), R(b.a.z), R(b.b.x), R(b.b.z), R(b.c.x), R(b.c.z), R(b.d.x), R(b.d.z), p });
                }
            }

            var buildings = new List<float[]>();
            using (NativeArray<Entity> entities = PlacedBuildingQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity entity in entities)
                {
                    if (EntityManager.HasComponent<Game.Common.Owner>(entity))
                    {
                        continue;
                    }
                    Transform t = EntityManager.GetComponentData<Transform>(entity);
                    int p = PrefabIndex(EntityManager.GetComponentData<PrefabRef>(entity).m_Prefab);
                    buildings.Add(new[] { R(t.m_Position.x), R(t.m_Position.z), p });
                }
            }

            return BridgeResponse.Json(new
            {
                prefabs = names,
                roadCount = roads.Count,
                buildingCount = buildings.Count,
                roads,
                buildings,
                note = "roads = [ax,az,bx,bz,cx,cz,dx,dz,prefab] cubic bezier; buildings = [x,z,prefab] top-level only",
            });
        }
    }
}
