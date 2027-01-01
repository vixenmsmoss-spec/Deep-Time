using System;
using UnityEngine;

namespace DeepTime
{
    // Small and self-contained, so the same seed gives the same planet on any thread and any machine.
    public struct Dice
    {
        private uint state;

        public Dice(int seed)
        {
            state = (uint)seed * 2654435769u + 1u;
            if (state == 0) state = 1;
            for (int i = 0; i < 4; i++) Next();
        }

        private uint Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }

        public float Value => (Next() & 0xFFFFFF) / 16777216f;

        public float Range(float from, float to) => from + (to - from) * Value;

        public int Below(int n) => (int)(Value * n);

        public Vector3 Direction()
        {
            float y = Range(-1f, 1f), turn = Range(0f, Mathf.PI * 2f), r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
            return new Vector3(r * Mathf.Cos(turn), y, r * Mathf.Sin(turn));
        }
    }

    public class Noise
    {
        private readonly int seed;

        public Noise(int seed) => this.seed = seed;

        private float Corner(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)(seed + x * 374761393 + y * 668265263 + z * 1440662683);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFF) / 32767.5f - 1f;
            }
        }

        private static float Ease(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        private float One(float x, float y, float z)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y), zi = (int)Math.Floor(z);
            float u = Ease(x - xi), v = Ease(y - yi), w = Ease(z - zi);
            float a = Mathf.Lerp(Mathf.Lerp(Corner(xi, yi, zi), Corner(xi + 1, yi, zi), u),
                Mathf.Lerp(Corner(xi, yi + 1, zi), Corner(xi + 1, yi + 1, zi), u), v);
            float b = Mathf.Lerp(Mathf.Lerp(Corner(xi, yi, zi + 1), Corner(xi + 1, yi, zi + 1), u),
                Mathf.Lerp(Corner(xi, yi + 1, zi + 1), Corner(xi + 1, yi + 1, zi + 1), u), v);
            return Mathf.Lerp(a, b, w);
        }

        // Roughly -1 to 1. The point is on a sphere of radius one.
        public float At(Vector3 p, float frequency, int octaves)
        {
            float sum = 0f, strength = 1f, total = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += One(p.x * frequency + i * 17.3f, p.y * frequency - i * 9.1f, p.z * frequency + i * 5.7f) * strength;
                total += strength;
                strength *= 0.5f;
                frequency *= 2f;
            }
            return Mathf.Clamp(sum / total * 1.6f, -1f, 1f);
        }

        // 0 to 1, highest along thin winding lines.
        public float Ridge(Vector3 p, float frequency, int octaves) => 1f - Mathf.Abs(At(p, frequency, octaves));
    }
}
