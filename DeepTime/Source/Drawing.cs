using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace DeepTime
{
    // Plates laid out by hand: which plate and which kind of crust is at every cell, and where each plate is headed.
    public class Drawing
    {
        public const int Most = 24;

        // What the next world is made from, or null to let the seed decide.
        public static Drawing Current;

        public byte[] plate;
        public bool[] land;
        public List<Vector3> spins = new List<Vector3>();      // axis times degrees per million years
        public List<bool> held = new List<bool>();             // told where to go, and not left to the forces
        public List<Vector3> hotspots = new List<Vector3>();

        public static Drawing From(Plates plates) => plates.drawing?.Copy() ?? new Drawing
        {
            plate = (byte[])plates.owners[0].Clone(), land = (bool[])plates.landAtStart.Clone(), spins = plates.spinsAtStart.ToList(),
            held = plates.spinsAtStart.Select(_ => false).ToList(), hotspots = plates.hotspotsAtStart.ToList()
        };

        public Drawing Copy() => new Drawing
        {
            plate = (byte[])plate.Clone(), land = (bool[])land.Clone(), spins = spins.ToList(), held = held.ToList(), hotspots = hotspots.ToList()
        };

        public float LandShare => land.Count(l => l) / (float)land.Length;

        public bool Used(int p) => Array.IndexOf(plate, (byte)p) >= 0;

        public int Add()
        {
            for (int i = 0; i < spins.Count; i++)
                if (!Used(i))
                {
                    spins[i] = Vector3.zero;
                    held[i] = false;
                    return i;
                }
            if (spins.Count >= Most) return -1;
            spins.Add(Vector3.zero);
            held.Add(false);
            return spins.Count - 1;
        }

        public Vector3 Middle(int p)
        {
            var points = Globe.Get.points;
            var sum = Vector3.zero;
            for (int c = 0; c < plate.Length; c++) if (plate[c] == p) sum += points[c];
            return sum.magnitude < 0.01f ? Vector3.zero : sum.normalized;
        }

        // An arrow is as long as the way a plate goes in twenty million years, the same as the ones the preview shows.
        public void Push(int p, Vector3 from, Vector3 to)
        {
            float angle = Vector3.Angle(from, to);
            held[p] = angle >= 1.5f;
            spins[p] = held[p] ? Vector3.Cross(from, to).normalized * Mathf.Min(1f, angle / 20f) : Vector3.zero;
        }

        // The edge of a stroke is a little ragged, so what is painted has coasts and not circles.
        public void Brush(Vector3 at, float size, Noise ragged, Action<int> change)
        {
            var points = Globe.Get.points;
            float widest = Mathf.Cos(Mathf.Min(170f, size * 1.4f) * Mathf.Deg2Rad);
            int nearest = Globe.Get.Nearest(at);
            for (int c = 0; c < points.Length; c++)
            {
                if (Vector3.Dot(points[c], at) < widest) continue;
                if (c == nearest || Vector3.Angle(points[c], at) < size * (1f + 0.3f * ragged.At(points[c], 6f, 4))) change(c);
            }
        }

        // Crumbs of a plate left behind by the brush go to whatever lies around them.
        public void Tidy()
        {
            var near = Globe.Get.near;
            var piece = new int[plate.Length];
            var pieces = new List<List<int>> { null };
            for (int c = 0; c < plate.Length; c++)
            {
                if (piece[c] != 0) continue;
                var all = new List<int> { c };
                piece[c] = pieces.Count;
                for (int i = 0; i < all.Count; i++)
                    foreach (int m in near[all[i]])
                        if (piece[m] == 0 && plate[m] == plate[c])
                        {
                            piece[m] = pieces.Count;
                            all.Add(m);
                        }
                pieces.Add(all);
            }
            foreach (var all in pieces.Skip(1).Where(p => p.Count < 60).OrderBy(p => p.Count))
            {
                byte mine = plate[all[0]];
                var around = all.SelectMany(c => near[c]).Select(m => plate[m]).Where(p => p != mine).GroupBy(p => p)
                    .OrderByDescending(g => g.Count()).FirstOrDefault();
                if (around == null) continue;
                foreach (int c in all) plate[c] = around.Key;
            }
        }

        public bool Ocean(int p)
        {
            int all = 0, dry = 0;
            for (int c = 0; c < plate.Length; c++)
                if (plate[c] == p)
                {
                    all++;
                    if (land[c]) dry++;
                }
            return all > 0 && dry < all * 0.06f;
        }

        // Cuts plates of their own out of the open sea, keeping away from the coasts.
        public int SplitSea(int wanted)
        {
            var globe = Globe.Get;
            var far = new int[plate.Length];
            var line = new Queue<int>();
            for (int c = 0; c < far.Length; c++)
                if (land[c])
                {
                    far[c] = 1;
                    line.Enqueue(c);
                }
            while (line.Count > 0)
            {
                int c = line.Dequeue();
                foreach (int m in globe.near[c])
                    if (far[m] == 0)
                    {
                        far[m] = far[c] + 1;
                        line.Enqueue(m);
                    }
            }
            var middles = new List<int>();
            for (int i = 0; i < wanted; i++)
            {
                int best = -1;
                float room = 14f;
                for (int c = 0; c < far.Length; c += 7)
                {
                    float free = far[c] == 0 ? 180f : far[c];
                    foreach (int m in middles) free = Mathf.Min(free, Vector3.Angle(globe.points[m], globe.points[c]) * 0.6f);
                    if (free > room) { room = free; best = c; }
                }
                if (best < 0) break;
                middles.Add(best);
            }
            var bend = new Noise(plate.Length + middles.Sum());
            var made = new List<int>();
            foreach (int m in middles)
            {
                int p = Add();
                if (p < 0) break;
                made.Add(p);
                plate[m] = (byte)p;
            }
            for (int c = 0; c < plate.Length; c++)
            {
                if (land[c]) continue;
                int nearest = -1;
                float least = far[c] == 0 ? 180f : far[c] * 2.2f;
                for (int i = 0; i < made.Count; i++)
                {
                    float d = Vector3.Angle(globe.points[middles[i]], globe.points[c]) * (1f + 0.25f * bend.At(globe.points[c], 3f, 3));
                    if (d < least) { least = d; nearest = made[i]; }
                }
                if (nearest >= 0) plate[c] = (byte)nearest;
            }
            Tidy();
            return made.Count;
        }

        public string Write()
        {
            var bytes = new List<byte>();
            for (int c = 0; c < plate.Length;)
            {
                int same = 1;
                while (c + same < plate.Length && same < 255 && plate[c + same] == plate[c] && land[c + same] == land[c]) same++;
                bytes.Add((byte)same);
                bytes.Add((byte)(plate[c] * 2 + (land[c] ? 1 : 0)));
                c += same;
            }
            string One(Vector3 v) => string.Join(",", new[] { v.x, v.y, v.z }.Select(f => f.ToString("0.#####", CultureInfo.InvariantCulture)));
            return Convert.ToBase64String(bytes.ToArray()) + "|" + string.Join(";", spins.Select((s, i) => One(s) + (held[i] ? ",1" : ",0")))
                + "|" + string.Join(";", hotspots.Select(One));
        }

        public static Drawing Read(string text)
        {
            var parts = text.Split('|');
            var bytes = Convert.FromBase64String(parts[0]);
            int n = Globe.Get.Count, c = 0;
            var made = new Drawing { plate = new byte[n], land = new bool[n] };
            for (int i = 0; i + 1 < bytes.Length; i += 2)
                for (int k = 0; k < bytes[i] && c < n; k++, c++)
                {
                    made.plate[c] = (byte)(bytes[i + 1] / 2);
                    made.land[c] = bytes[i + 1] % 2 == 1;
                }
            if (c != n) throw new FormatException("The saved plates do not cover the globe.");
            Vector3 One(string[] f) => new Vector3(Number(f[0]), Number(f[1]), Number(f[2]));
            foreach (var spin in parts[1].Split(';'))
            {
                var f = spin.Split(',');
                made.spins.Add(One(f));
                made.held.Add(f[3] == "1");
            }
            if (made.plate.Any(p => p >= made.spins.Count)) throw new FormatException("The saved plates name one that is not there.");
            foreach (var spot in parts[2].Split(';').Where(s => s.Length > 0)) made.hotspots.Add(One(spot.Split(',')));
            return made;
        }

        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
    }
}
