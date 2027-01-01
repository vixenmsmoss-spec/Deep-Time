using System.Collections.Generic;
using System.Linq;
using RimWorld.Planet;
using Verse;
using WorldChronicle;

namespace DeepTime
{
    // The towns the game has already put on the map. They are kept off it until the history starts, so the
    // film and the placing of peoples show a world nobody lives on yet.
    public static class Aside
    {
        private static World from;
        private static List<Settlement> towns = new List<Settlement>();

        public static bool Holding => from != null && from == Find.World;
        public static IEnumerable<Settlement> Towns => Holding ? towns : Enumerable.Empty<Settlement>();

        // A world made in the Worldbuilder keeps the towns its maker gave it.
        public static bool Allowed => Find.World != null && !Worldbuilding.KeepsTowns;

        public static bool OnGround(Settlement s) => s.Tile.Valid && s.Tile.Layer == Find.WorldGrid.Surface;

        public static void Take()
        {
            if (Holding || !Allowed) return;
            TownShares.Homeless();
            towns = Find.WorldObjects.Settlements.Where(s => s.Faction != null && !s.Faction.IsPlayer && !s.HasMap && OnGround(s)).ToList();
            from = Find.World;
            foreach (var town in towns) Find.WorldObjects.Remove(town);
            Borders.Refresh();
        }

        // First towns that were placed are on the map already, and have to come before the others of their people.
        public static void GiveBack()
        {
            if (!Holding) return;
            var onMap = new HashSet<Settlement>(Find.WorldObjects.Settlements);
            var taken = new HashSet<PlanetTile>(onMap.Select(s => s.Tile));
            foreach (var town in towns)
            {
                if (onMap.Contains(town)) continue;
                if (!taken.Add(town.Tile))
                {
                    town.Tile = TileFinder.RandomSettlementTileFor(Find.WorldGrid.Surface, town.Faction);
                    taken.Add(town.Tile);
                }
                Find.WorldObjects.Add(town);
            }
            towns = new List<Settlement>();
            from = null;
        }
    }
}
