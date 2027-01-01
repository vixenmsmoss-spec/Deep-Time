using System.Linq;
using UnityEngine;

namespace DeepTime
{
    // Reads the finished globe at any point and adds the detail the coarse cells cannot hold.
    public class Land
    {
        private readonly Globe globe = Globe.Get;
        private readonly Plates plates;
        private readonly Noise coast, detail, hills, damp, gaps;

        // Water gathers on the lowest ground: all of it below the first height, none above the second.
        public readonly float wettest, driest;

        public Land(Plates plates)
        {
            this.plates = plates;
            coast = new Noise(plates.seed + 11);
            detail = new Noise(plates.seed + 23);
            hills = new Noise(plates.seed + 37);
            damp = new Noise(plates.seed + 53);
            gaps = new Noise(plates.seed + 71);
            var dry = plates.height.Where(h => h > 0f).OrderBy(h => h).ToArray();
            wettest = dry.Length == 0 ? 0f : dry[dry.Length / 10];
            driest = dry.Length == 0 ? 1f : Mathf.Max(wettest + 1f, dry[dry.Length * 3 / 10]);
        }

        public struct Spot
        {
            public float height, ruggedness, rain, damp, drift;
        }

        // The point is on a sphere of radius one.
        public Spot At(Vector3 p)
        {
            var bent = (p + new Vector3(coast.At(p, 9f, 6), coast.At(p + Vector3.one * 2f, 9f, 6), coast.At(p - Vector3.one * 2f, 9f, 6)) * 0.03f * plates.rules.coasts).normalized;
            float height = globe.Blend(plates.height, bent), peaks = globe.Blend(plates.mountains, bent);
            float isle = Isle(bent);
            if (isle > height)
            {
                height = isle;
                peaks = Mathf.Max(peaks, isle * 1.6f);
            }
            float grain = detail.At(p, 26f, 4);
            height += grain * (height > -400f ? 90f : 30f);
            float rugged = 0f;
            if (height > 0f)
            {
                float high = Mathf.InverseLerp(150f, 3000f, peaks);
                float line = hills.Ridge(p, 24f, 4);
                // The setting says how much of the land is mountain, however long the plates have been pushing it up.
                float steep = high * (0.3f + 0.8f * line) * Mathf.LerpUnclamped(0.62f, 0.84f, (plates.rules.mountains - 0.4f) / 0.6f);
                // Passes lead through the ranges every so often, or they would be walls.
                steep *= 1f - 0.62f * Mathf.InverseLerp(0.84f, 0.95f, gaps.Ridge(p, 13f, 2));
                rugged = steep + Mathf.Max(0f, hills.At(p + Vector3.one * 4f, 34f, 3) - 0.35f) * 0.45f;
                height += peaks * 0.18f * (line - 0.6f);
                height = Mathf.Clamp(height, 1f, 5000f);
            }
            return new Spot { height = height, ruggedness = rugged, rain = globe.Blend(plates.rain, bent), damp = damp.At(p, 38f, 4),
                drift = damp.At(p + Vector3.up * 5f, 3.5f, 4) };
        }

        // Volcanoes in the sea as cones, wider the higher they stand.
        private float Isle(Vector3 p)
        {
            int c = globe.Nearest(p);
            float top = Cone(c, p);
            foreach (int m in globe.near[c]) top = Mathf.Max(top, Cone(m, p));
            return top;
        }

        private float Cone(int c, Vector3 p)
        {
            float high = plates.isles[c];
            if (high <= 0f) return float.MinValue;
            float reach = Mathf.Lerp(0.5f, 1.35f, high / 1800f);
            return Mathf.Max(250f, high) * (1f - Vector3.Angle(globe.points[c], p) / reach);
        }

        private static readonly float[] Lats = { 0f, 8f, 18f, 27f, 36f, 48f, 60f, 75f, 90f };
        private static readonly float[] Rains = { 1.15f, 1.05f, 0.66f, 0.42f, 0.62f, 0.86f, 0.66f, 0.3f, 0.12f };

        public static float RainAt(float latitude, Spot spot)
        {
            float lat = Mathf.Min(90f, Mathf.Abs(latitude + spot.drift * 9f)), belt = Rains[Rains.Length - 1];
            for (int i = 1; i < Lats.Length; i++)
                if (lat <= Lats[i])
                {
                    belt = Mathf.Lerp(Rains[i - 1], Rains[i], (lat - Lats[i - 1]) / (Lats[i] - Lats[i - 1]));
                    break;
                }
            return Mathf.Max(0f, belt * spot.rain * 4200f * (1f + spot.damp * 0.25f + spot.drift * 0.15f));
        }
    }
}
