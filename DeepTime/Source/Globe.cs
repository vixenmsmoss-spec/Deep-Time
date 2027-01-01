using System.Collections.Generic;
using UnityEngine;

namespace DeepTime
{
    // The coarse planet the plates move on. Cells are about 110 km apart on a world the size of Earth.
    public class Globe
    {
        private const int Splits = 6, Side = 400;

        private static Globe made;
        public static Globe Get => made ?? (made = new Globe());

        public readonly Vector3[] points;
        public readonly int[] triangles;
        public readonly int[][] near;
        private readonly int[] closest = new int[6 * Side * Side];

        public int Count => points.Length;

        private Globe()
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var verts = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
            };
            for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
            var tris = new List<int>
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
            };
            for (int split = 0; split < Splits; split++)
            {
                var halves = new Dictionary<long, int>();
                int Half(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (halves.TryGetValue(key, out int at)) return at;
                    verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
                    return halves[key] = verts.Count - 1;
                }
                var finer = new List<int>(tris.Count * 4);
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Half(a, b), bc = Half(b, c), ca = Half(c, a);
                    finer.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = finer;
            }
            points = verts.ToArray();
            triangles = tris.ToArray();
            // The game draws the side a triangle winds clockwise on, so check one and turn them all if needed.
            Vector3 p0 = points[triangles[0]], p1 = points[triangles[1]], p2 = points[triangles[2]];
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), p0) < 0f)
                for (int i = 0; i < triangles.Length; i += 3) (triangles[i + 1], triangles[i + 2]) = (triangles[i + 2], triangles[i + 1]);

            var sets = new List<int>[points.Length];
            for (int i = 0; i < sets.Length; i++) sets[i] = new List<int>(6);
            for (int i = 0; i < triangles.Length; i += 3)
                for (int j = 0; j < 3; j++)
                    sets[triangles[i + j]].Add(triangles[i + (j + 1) % 3]);
            near = new int[points.Length][];
            for (int i = 0; i < near.Length; i++) near[i] = sets[i].ToArray();

            int last = 0;
            for (int face = 0; face < 6; face++)
                for (int y = 0; y < Side; y++)
                    for (int k = 0; k < Side; k++)
                    {
                        int x = y % 2 == 0 ? k : Side - 1 - k;
                        last = Walk(FacePoint(face, (x + 0.5f) * 2f / Side - 1f, (y + 0.5f) * 2f / Side - 1f), last);
                        closest[(face * Side + y) * Side + x] = last;
                    }
        }

        private static Vector3 FacePoint(int face, float a, float b)
        {
            switch (face)
            {
                case 0: return new Vector3(1f, a, b).normalized;
                case 1: return new Vector3(-1f, a, b).normalized;
                case 2: return new Vector3(a, 1f, b).normalized;
                case 3: return new Vector3(a, -1f, b).normalized;
                case 4: return new Vector3(a, b, 1f).normalized;
                default: return new Vector3(a, b, -1f).normalized;
            }
        }

        private int Walk(Vector3 p, int from)
        {
            float best = Vector3.Dot(points[from], p);
            while (true)
            {
                int next = from;
                foreach (int n in near[from])
                {
                    float d = Vector3.Dot(points[n], p);
                    if (d > best) { best = d; next = n; }
                }
                if (next == from) return from;
                from = next;
            }
        }

        public int Nearest(Vector3 p)
        {
            float x = Mathf.Abs(p.x), y = Mathf.Abs(p.y), z = Mathf.Abs(p.z);
            int face;
            float a, b;
            if (x >= y && x >= z) { face = p.x > 0f ? 0 : 1; a = p.y / x; b = p.z / x; }
            else if (y >= z) { face = p.y > 0f ? 2 : 3; a = p.x / y; b = p.z / y; }
            else { face = p.z > 0f ? 4 : 5; a = p.x / z; b = p.y / z; }
            int i = Mathf.Clamp((int)((a + 1f) * 0.5f * Side), 0, Side - 1), j = Mathf.Clamp((int)((b + 1f) * 0.5f * Side), 0, Side - 1);
            return closest[(face * Side + j) * Side + i];
        }

        // Blends the cells around a point, so the finer game tiles do not show the coarse ones.
        public float Blend(float[] field, Vector3 p)
        {
            int c = Nearest(p);
            const float reach = 0.0009f;       // a little over one cell, as one minus the cosine
            float w = Mathf.Max(0.0001f, reach - (1f - Vector3.Dot(points[c], p)));
            w *= w;
            float sum = field[c] * w, total = w;
            foreach (int n in near[c])
            {
                w = reach - (1f - Vector3.Dot(points[n], p));
                if (w <= 0f) continue;
                w *= w;
                sum += field[n] * w;
                total += w;
            }
            return sum / total;
        }
    }
}
