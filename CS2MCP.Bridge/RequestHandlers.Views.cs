using System;
using System.Collections.Generic;
using Game.Prefabs;
using Game.Tools;

namespace CS2MCP
{
    /// <summary>
    /// List info views and resolve a view name
    /// for UI-less screenshots (/screenshot?clean=true&view=traffic).
    /// </summary>
    public sealed partial class RequestHandlers
    {
        // Friendly names -> candidate infoview prefab names (first match wins).
        private static readonly Dictionary<string, string[]> kViewAliases =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["traffic"] = new[] { "Traffic", "TrafficFlow", "Traffic Flow" },
                ["zoning"] = new[] { "Zoning", "Zones", "Zone" },
                ["terrain"] = new[] { "Terrain", "Topography", "Elevation", "NaturalResources", "Resources" },
            };

        private IEnumerable<InfoviewPrefab> AllInfoviews()
        {
            InfoviewInitializeSystem init = World.GetExistingSystemManaged<InfoviewInitializeSystem>();
            return init?.infoviews ?? new InfoviewPrefab[0];
        }

        private BridgeResponse ListInfoviews()
        {
            var names = new List<string>();
            foreach (InfoviewPrefab p in AllInfoviews())
            {
                names.Add(p.name);
            }
            ToolSystem tools = World.GetExistingSystemManaged<ToolSystem>();
            return BridgeResponse.Json(new
            {
                count = names.Count,
                active = tools?.infoview?.name,
                infoviews = names,
                aliases = kViewAliases,
                note = "use /screenshot?clean=true&view=<name or alias>; view=normal (or none) captures without an info view",
            });
        }

        /// <summary>Resolves a view name. Returns false with an error response when unknown.
        /// view "normal"/"none"/empty resolves to null (no info view).</summary>
        private bool TryResolveView(string view, out InfoviewPrefab prefab, out BridgeResponse error)
        {
            prefab = null;
            error = null;
            if (string.IsNullOrEmpty(view) || view.Equals("normal", StringComparison.OrdinalIgnoreCase)
                || view.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            var all = new List<InfoviewPrefab>(AllInfoviews());
            var candidates = new List<string> { view };
            if (kViewAliases.TryGetValue(view, out string[] aliasNames))
            {
                candidates.AddRange(aliasNames);
            }
            foreach (string c in candidates)
            {
                InfoviewPrefab hit = all.Find(p => p.name.Equals(c, StringComparison.OrdinalIgnoreCase));
                if (hit != null)
                {
                    prefab = hit;
                    return true;
                }
            }
            foreach (string c in candidates)
            {
                InfoviewPrefab hit = all.Find(p => p.name.IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0);
                if (hit != null)
                {
                    prefab = hit;
                    return true;
                }
            }
            error = BridgeResponse.Error(404, "unknown view '" + view + "'; see /infoviews");
            return false;
        }
    }
}
