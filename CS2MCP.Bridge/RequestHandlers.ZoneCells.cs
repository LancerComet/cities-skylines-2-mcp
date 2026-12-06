using System.Collections.Generic;
using Game.Prefabs;
using Game.Zones;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace CS2MCP
{
    /// <summary>
    /// Every zonable cell with its world position, so a
    /// client can draw a zoning map. cells = [x, z, zone, occupied] where zone indexes
    /// `zones` (-1 = zonable but not zoned) and occupied is 1 when a building stands on it.
    /// </summary>
    public sealed partial class RequestHandlers
    {
        private BridgeResponse GetZoneCells(BridgeRequest request)
        {
            if (!TryGetCity(out _, out BridgeResponse error))
            {
                return error;
            }
            request.TryGetBool("zonedOnly", out bool zonedOnly);

            var zoneNames = new Dictionary<ushort, string>();
            PrefabSystem prefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            using (NativeArray<Entity> zonePrefabs = ZonePrefabQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity entity in zonePrefabs)
                {
                    PrefabBase prefab = prefabSystem.GetPrefab<PrefabBase>(entity);
                    if (prefab != null)
                    {
                        zoneNames[EntityManager.GetComponentData<ZoneData>(entity).m_ZoneType.m_Index] = prefab.name;
                    }
                }
            }

            var names = new List<string>();
            var nameIndex = new Dictionary<ushort, int>();
            var cellsOut = new List<int[]>();
            using (NativeArray<Entity> blocks = ZoneBlockQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity blockEntity in blocks)
                {
                    Block block = EntityManager.GetComponentData<Block>(blockEntity);
                    DynamicBuffer<Cell> cells = EntityManager.GetBuffer<Cell>(blockEntity, isReadOnly: true);
                    for (int i = 0; i < cells.Length; i++)
                    {
                        Cell cell = cells[i];
                        if ((cell.m_State & CellFlags.Visible) == 0)
                        {
                            continue;
                        }
                        int zone = -1;
                        if (!cell.m_Zone.Equals(ZoneType.None))
                        {
                            ushort idx = cell.m_Zone.m_Index;
                            if (!nameIndex.TryGetValue(idx, out zone))
                            {
                                zone = names.Count;
                                nameIndex[idx] = zone;
                                names.Add(zoneNames.TryGetValue(idx, out string n) ? n : "<index " + idx + ">");
                            }
                        }
                        else if (zonedOnly)
                        {
                            continue;
                        }
                        float3 p = ZoneUtils.GetCellPosition(block, new int2(i % block.m_Size.x, i / block.m_Size.x));
                        cellsOut.Add(new[]
                        {
                            (int)math.round(p.x),
                            (int)math.round(p.z),
                            zone,
                            (cell.m_State & CellFlags.Occupied) != 0 ? 1 : 0,
                        });
                    }
                }
            }

            return BridgeResponse.Json(new
            {
                cellSize = kCellSize,
                zones = names,
                count = cellsOut.Count,
                cells = cellsOut,
                note = "cells = [x, z, zone, occupied]; zone indexes 'zones', -1 = zonable but unzoned",
            });
        }
    }
}
