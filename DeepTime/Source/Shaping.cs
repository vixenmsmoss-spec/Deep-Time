using System;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace DeepTime
{
    // Puts the finished land into the game's own tiles just before it picks a biome for each of them, so
    // everything that follows, from biomes to rivers and towns, works from it.
    public static class Shaping
    {
        public static Plates Now { get; private set; }
        private static string madeFor;
        private static Land land;
        private static bool working, partial;
        private static int shaped;
        private static Quaternion turn;
        private static Vector3 middle;
        private static float edge;
        private static SimpleCurve warmth, wetness;
        private static Func<float, float> tilted;
        private static bool tiltSought;

        // Dynamic Planets leans the planet over, which moves the warm and cold belts. It works out the warmth at a latitude itself.
        private static Func<float, float> Tilted()
        {
            if (tiltSought) return tilted;
            tiltSought = true;
            var method = GenTypes.GetTypeInAnyAssembly("DynamicPlanets.Tilt.DP_TiltPatches+Patch_BaseTemperatureAtLatitude")?.GetMethod("Tilted");
            if (method != null) tilted = AccessTools.MethodDelegate<Func<float, float>>(method);
            return tilted;
        }

        private static readonly SimpleCurve ByLatitude = new SimpleCurve
        {
            new CurvePoint(0f, 30f), new CurvePoint(0.1f, 29f), new CurvePoint(0.5f, 7f), new CurvePoint(1f, -37f)
        };

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(WorldGenStep_Terrain), "GenerateFresh"),
                prefix: new HarmonyMethod(typeof(Shaping), nameof(Begin)), finalizer: new HarmonyMethod(typeof(Shaping), nameof(End)));
            harmony.Patch(AccessTools.Method(typeof(WorldGenStep_Terrain), "BiomeFrom"),
                prefix: new HarmonyMethod(typeof(Shaping), nameof(Shape)) { priority = Priority.First });
        }

        public static string KeyOf(World world) => world.info.seedString + "|" + world.info.planetCoverage + "|" + Now?.rules.Write() + "|"
            + (Now?.drawing == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Now.drawing)) + "|" + Side;

        // The side of the globe a smaller world is made from, if one was picked. Otherwise the best one is looked for.
        public static Vector3? Side;

        public static bool Fits(int seed) => Now != null && Now.seed == seed && Now.drawing == Drawing.Current
            && Now.rules.Write() == DeepTimeMod.Settings.rules.Write();

        // Plates that were worked out for the preview, so the world need not do it again.
        public static void Keep(Plates plates)
        {
            if (Now == plates) return;
            Now = plates;
            madeFor = null;
        }

        // The part of the globe the game makes for a world of this size, as WorldGrid works it out.
        public static void View(float coverage, out Vector3 middle, out float edge)
        {
            edge = coverage * 180f;
            middle = Quaternion.AngleAxis(edge > 45f ? Mathf.Max(90f - edge, 0f) : 45f, Vector3.right) * Vector3.back;
        }

        public static bool IsOf(World world) => world != null && Now != null && madeFor == KeyOf(world);

        public static void Begin(PlanetLayer layer)
        {
            working = false;
            if (!layer.IsRootSurface) return;
            madeFor = null;
            if (!DeepTimeMod.Settings.shape) return;
            var world = Find.World;
            int seed = GenText.StableStringHash(world.info.seedString);
            if (!Fits(seed))
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                Now = new Plates(seed, DeepTimeMod.Settings.rules, Drawing.Current);
                Log.Message($"[Deep Time] {DeepTimeMod.Settings.rules.years} million years passed in {watch.ElapsedMilliseconds} ms.");
            }
            land = new Land(Now);
            warmth = world.info.overallTemperature.GetTemperatureCurve();
            wetness = world.info.overallRainfall.GetRainfallCurve();
            partial = world.info.planetCoverage < 0.9999f;
            middle = layer.ViewCenter.normalized;
            edge = layer.ViewAngle;
            turn = partial ? BestSide(Now, middle, edge) : Quaternion.identity;
            shaped = 0;
            madeFor = KeyOf(world);
            working = true;
        }

        public static void End(PlanetLayer layer)
        {
            if (working && shaped > 0)
                try
                {
                    OpenPasses(layer);
                }
                catch (Exception e)
                {
                    Log.Warning("[Deep Time] The mountain passes could not be checked: " + e.Message);
                }
            if (working && shaped == 0)
            {
                madeFor = null;
                Log.Warning("[Deep Time] Another mod makes the land itself, so the plates did not shape this world.");
            }
            working = false;
        }

        private static void OpenPasses(PlanetLayer layer)
        {
            var hill = new byte[layer.TilesCount];
            if (layer.Tiles.Count < hill.Length) return;
            for (int i = 0; i < hill.Length; i++)
            {
                var tile = layer.Tiles[i];
                hill[i] = tile.WaterCovered ? (byte)0 : (byte)(int)tile.hilliness;
            }
            var first = layer.UnsafeTileIDToNeighbors_offsets;
            var near = layer.UnsafeTileIDToNeighbors_values;
            int opened = Passes.Open(hill, (t, k) => first[t] + k < (t + 1 < hill.Length ? first[t + 1] : near.Length) ? near[first[t] + k].tileId : -1);
            for (int i = 0; i < hill.Length && opened > 0; i++)
                if (hill[i] == (byte)(int)Hilliness.Mountainous) layer.Tiles[i].hilliness = Hilliness.Mountainous;
            int land = 0, high = 0, shut = 0;
            foreach (byte h in hill)
            {
                if (h > 0) land++;
                if (h == 4) high++;
                if (h == 5) shut++;
            }
            Log.Message($"[Deep Time] Mountains are {100f * high / Mathf.Max(1, land):0.0}% of the land and impassable peaks {100f * shut / Mathf.Max(1, land):0.0}%. {opened} tiles were opened so that no valley is cut off.");
        }

        // Only a part of the globe is made, so turn the side with the wanted share of land towards it.
        public static Quaternion BestSide(Plates of, Vector3 middle, float edge)
        {
            // Only turned about the poles, so the warm and the cold stay where they are.
            if (Side is Vector3 s)
                return Quaternion.AngleAxis((Mathf.Atan2(s.x, s.z) - Mathf.Atan2(middle.x, middle.z)) * Mathf.Rad2Deg, Vector3.up);
            var globe = Globe.Get;
            var best = Quaternion.identity;
            float closest = float.MaxValue, want = Mathf.Max(0.45f, of.landShare), wide = Mathf.Cos(edge * Mathf.Deg2Rad);
            for (int i = 0; i < 48; i++)
            {
                var spin = Quaternion.AngleAxis(i * 7.5f, Vector3.up);
                int all = 0, dry = 0;
                for (int c = 0; c < globe.Count; c += 5)
                {
                    if (Vector3.Dot(Quaternion.Inverse(spin) * globe.points[c], middle) < wide) continue;
                    all++;
                    if (of.height[c] > 0f) dry++;
                }
                float off = Mathf.Abs(dry / (float)Mathf.Max(1, all) - want);
                if (off < closest) { closest = off; best = spin; }
            }
            return best;
        }

        public static Hilliness Steepness(float rugged) => rugged < 0.12f ? Hilliness.Flat : rugged < 0.28f ? Hilliness.SmallHills
            : rugged < 0.5f ? Hilliness.LargeHills : rugged < 0.86f ? Hilliness.Mountainous : Hilliness.Impassable;

        // From a place on the game's globe to the same place on the plates', and back.
        public static Vector3 ToPlates(Vector3 p) => turn * p;
        public static Vector3 FromPlates(Vector3 p) => Quaternion.Inverse(turn) * p;

        public static void Shape(Tile ws, PlanetTile tile, PlanetLayer layer)
        {
            if (!working || !(ws is SurfaceTile)) return;
            shaped++;
            var p = layer.GetTileCenter(tile).normalized;
            var spot = land.At(ToPlates(p));
            if (partial)
            {
                // The game expects sea along the edge of a partial world.
                float rim = Mathf.InverseLerp(0.86f, 0.98f, Vector3.Angle(p, middle) / edge);
                spot.height = Mathf.Lerp(spot.height, -400f, rim);
            }
            ws.elevation = spot.height > 0f ? spot.height : Mathf.Max(-500f, spot.height * 0.1f - 5f);

            float rugged = spot.ruggedness;
            ws.hilliness = ws.elevation <= 0f ? Hilliness.Flat : Steepness(rugged);

            float latitude = layer.LongLatOf(tile).y;
            float warm = (Tilted()?.Invoke(latitude) ?? ByLatitude.Evaluate(Mathf.Abs(latitude) / 90f))
                - Mathf.Lerp(0f, 40f, (ws.elevation - 250f) / 4750f) + spot.drift * 5f + spot.damp * 1.5f;
            ws.temperature = warmth == null ? warm : warmth.Evaluate(warm);

            float rain = Land.RainAt(latitude, spot);
            ws.rainfall = wetness == null ? rain : Mathf.Max(0f, wetness.Evaluate(rain));

            ws.swampiness = 0f;
            if (ws.elevation > 0f && rugged < 0.28f)
                ws.swampiness = Mathf.Clamp01(0.6f + spot.damp * 0.95f) * Mathf.InverseLerp(land.driest, land.wettest, ws.elevation)
                    * Mathf.InverseLerp(725f, 1100f, ws.rainfall);
        }
    }
}
