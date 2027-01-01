using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace DeepTime
{
    // Rivers for the game's own tiles. Rain runs downhill over the land the plates and valleys made, fills
    // the basins until they spill, and always ends in the sea, instead of starting from a random coast.
    public static class Rivers
    {
        public static void Patch(Harmony harmony) => harmony.Patch(AccessTools.Method(typeof(WorldGenStep_Rivers), "GenerateFresh"),
            prefix: new HarmonyMethod(typeof(Rivers), nameof(Run)));

        public static bool Run(PlanetLayer layer)
        {
            if (!layer.IsRootSurface || !Shaping.IsOf(Find.World)) return true;
            try
            {
                float many = Shaping.Now.rules.rivers;
                if (many <= 0.01f) return false;
                var links = Flow(layer.TilesCount, i => (SurfaceTile)layer[i], Neighbors(layer), many);
                var kinds = DefDatabase<RiverDef>.AllDefsListForReading.Where(d => d.degradeThreshold > 0).OrderBy(d => d.degradeThreshold).ToList();
                if (kinds.Count == 0) return true;
                foreach (var link in links)
                {
                    // Never smaller further down, as the water does not leave a river again.
                    var kind = kinds.LastOrDefault(d => d.degradeThreshold <= link.flow) ?? kinds[0];
                    Find.WorldGrid.OverlayRiver(new PlanetTile(link.to, layer), new PlanetTile(link.from, layer), kind);
                }
                return false;
            }
            catch (Exception e)
            {
                Log.Error("[Deep Time] The rivers could not be worked out, so the game makes its own: " + e);
                return true;
            }
        }

        private static Func<int, List<int>> Neighbors(PlanetLayer layer)
        {
            var near = new List<PlanetTile>();
            var ids = new List<int>();
            return i =>
            {
                near.Clear();
                ids.Clear();
                layer.GetTileNeighbors(new PlanetTile(i, layer), near);
                foreach (var t in near) ids.Add(t.tileId);
                return ids;
            };
        }

        public struct Link
        {
            public int from, to;
            public float flow;
        }

        // From the mouths up, so each stretch knows how far it is from the sea.
        public static List<Link> Flow(int count, Func<int, SurfaceTile> tiles, Func<int, List<int>> neighbors, float many)
        {
            var level = new float[count];
            var down = new int[count];
            var seen = new bool[count];
            var order = new List<int>();
            var queue = new PriorityQueue<int, float>();
            float Ground(SurfaceTile t) => t.elevation + (t.hilliness == Hilliness.Impassable ? 900f : t.hilliness == Hilliness.Mountainous ? 350f
                : t.hilliness == Hilliness.LargeHills ? 120f : 0f);
            for (int i = 0; i < count; i++)
            {
                down[i] = -1;
                if (!tiles(i).WaterCovered) continue;
                seen[i] = true;
                queue.Enqueue(i, 0f);
            }
            while (queue.TryDequeue(out int i, out _))
            {
                bool dry = !tiles(i).WaterCovered;
                if (dry) order.Add(i);
                foreach (int m in neighbors(i))
                {
                    if (seen[m]) continue;
                    seen[m] = true;
                    down[m] = i;
                    level[m] = Mathf.Max(Ground(tiles(m)), (dry ? level[i] : 0f) + 0.1f);
                    queue.Enqueue(m, level[m]);
                }
            }

            var flow = new float[count];
            for (int k = order.Count - 1; k >= 0; k--)
            {
                int i = order[k];
                var tile = tiles(i);
                // What falls as snow on frozen ground stays there. In the heat most of it dries up again.
                float runs = tile.temperature < -15f ? 0.1f : Mathf.Lerp(0.75f, 0.3f, Mathf.InverseLerp(5f, 35f, tile.temperature));
                flow[i] += tile.rainfall * runs;
                if (flow[i] > 0f) flow[i] = Mathf.Max(0f, flow[i] - WorldGenStep_Rivers.CalculateTotalEvaporation(flow[i], tile.temperature) * 0.35f);
                if (!tiles(down[i]).WaterCovered) flow[down[i]] += flow[i];
            }
            var links = new List<Link>();
            foreach (int i in order)
                if (flow[i] * many >= 20000f) links.Add(new Link { from = i, to = down[i], flow = flow[i] * many });
            return links;
        }
    }
}
