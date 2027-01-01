using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace DeepTime
{
    public enum Deed { Rift, Collision, Trench, Volcano, Obduction }

    // What goes on where two plates touch.
    public enum Edge : byte { None, Ridge, Trench, Collision, Slide, Obduction }

    // Something large that happened to the land, for the chronicle to tell.
    public class Upheaval
    {
        public Deed deed;
        public int age;            // millions of years before people came
        public Vector3 place;
        public float size;
    }

    // Millions of years in steps of one, a hundred unless the rules say otherwise. Each plate is a rigid shell that carries its own crust, so land
    // is moved whole and keeps its shape. Where two shells overlap one of them goes under, and where none
    // covers the globe new sea floor is made. What moves them is mostly their own sinking edge: old sea floor is
    // heavy and drags the rest of the plate down after it, while continents have deep roots and hold it back.
    // Volcanic islands ride along as far as the rules say, from all the way to not at all.
    public class Plates
    {
        // The last of the steps in which plates move, and the last one of all, when the rivers have had their time.
        public readonly int Span, End;
        private const int RiverSteps = 24;

        private class Plate
        {
            public byte[] kind;            // 0 nothing, 1 sea floor, 2 continent
            public float[] floor, peaks;
            public short[] born;
            public Quaternion turned = Quaternion.identity;
            public Vector3 spin;           // axis times degrees per million years
            public int land, area;
            public bool held;
            public Vector3 under;
            public float jam;              // how firmly it has run into other land, from 0 to 1
            public Vector3 wanted;
        }

        private readonly Globe globe = Globe.Get;
        private readonly int n;
        private readonly Noise noise;
        private Dice dice;
        private readonly List<Plate> plates = new List<Plate>();
        private readonly byte[] owner, before;
        private readonly int[] local;
        private readonly float[] push;
        private Vector3[] hotspots;
        // A volcano standing in the sea.
        private class Isle
        {
            public Vector3 at;
            public float height;
            public int plate;
        }

        private readonly List<Isle> isleList = new List<Isle>();
        private readonly Isle[] standing;   // the highest one at each cell
        private readonly float[] cones;     // and how high it is
        private readonly byte[] edge;
        private readonly float[] closing;   // how fast the two sides come together, in degrees per million years
        private readonly int[] facing;      // the plate on the other side
        // For two plates whose sea floor meets, the one that sinks. It stays that way until a continent jams the trench.
        private readonly Dictionary<(int, int), int> sinks = new Dictionary<(int, int), int>();
        private readonly Dictionary<(int, int), int> jammed = new Dictionary<(int, int), int>();
        private readonly HashSet<(int, int)> trenchesTold = new HashSet<(int, int)>(), obductionsTold = new HashSet<(int, int)>();
        private readonly Dictionary<(int, int), (int since, int count, int cell)> meetings = new Dictionary<(int, int), (int, int, int)>();
        private readonly Dictionary<int, int> spotTold = new Dictionary<int, int>();

        public readonly short[][] heights;
        public readonly byte[][] owners;
        public readonly byte[][] edges;

        // Marks in the crust that travel with it: bands of sea floor of the same age, and a grain on everything.
        public readonly byte[][] marks;
        private readonly float[] grain;
        public readonly Rules rules;
        public readonly List<Upheaval> upheavals = new List<Upheaval>();
        public readonly float[] height, mountains, rain;
        public readonly float[] isles;      // how high a volcano stands out of the sea, for single cells that blending would drown
        public readonly int seed;
        public readonly float landShare;

        // How it all lay at the beginning, for painting over it.
        public readonly Drawing drawing;
        public bool[] landAtStart;
        public Vector3[] spinsAtStart, hotspotsAtStart;

        public int PlateCount => plates.Count;
        public readonly byte[][] streams;        // how much water runs through each cell, once there are rivers
        private readonly Quaternion[][] turns;
        private Quaternion tilt = Quaternion.identity;

        // Which way the ground goes at places spread over the globe, and how far in twelve million years.
        public List<(Vector3 from, Vector3 to, int plate)> Flow(int step, int places)
        {
            int start = Mathf.Min(step, Span - 4);
            step = Mathf.Min(step, Span);
            var list = new List<(Vector3, Vector3, int)>();
            for (int i = 0; i < places; i++)
            {
                float y = 1f - 2f * (i + 0.5f) / places, round = Mathf.Sqrt(1f - y * y), way = i * 2.3999632f;
                var p = new Vector3(round * Mathf.Sin(way), y, round * Mathf.Cos(way));
                int plate = owners[step][globe.Nearest(p)];
                var turned = turns[start + 4][plate] * Quaternion.Inverse(turns[start][plate]);
                var to = p;
                for (int k = 0; k < 3; k++) to = tilt * (turned * (Quaternion.Inverse(tilt) * to));
                list.Add((p, to, plate));
            }
            return list;
        }

        // Plates with next to no land on them.
        public int OceanPlates(int step)
        {
            var all = new int[plates.Count];
            var dry = new int[plates.Count];
            for (int c = 0; c < n; c++)
            {
                all[owners[step][c]]++;
                if (heights[step][c] > 0) dry[owners[step][c]]++;
            }
            return Enumerable.Range(0, plates.Count).Count(p => all[p] > n / 200 && dry[p] < all[p] * 0.06f);
        }

        public Plates(int seed, Rules rules, Drawing drawing = null)
        {
            this.rules = rules = rules.Copy();
            Span = rules.years;
            End = Span + RiverSteps;
            heights = new short[End + 1][];
            owners = new byte[End + 1][];
            edges = new byte[End + 1][];
            marks = new byte[End + 1][];
            streams = new byte[End + 1][];
            turns = new Quaternion[Span + 1][];
            this.seed = seed;
            this.drawing = drawing;
            this.landShare = drawing == null ? rules.land : Mathf.Clamp(drawing.LandShare, 0.03f, 0.95f);
            n = globe.Count;
            noise = new Noise(seed);
            grain = new float[n];
            var fine = new Noise(seed + 131);
            Parallel.For(0, n, c => grain[c] = fine.At(globe.points[c], 7f, 4));
            dice = new Dice(seed);
            owner = new byte[n];
            before = new byte[n];
            local = new int[n];
            cones = new float[n];
            standing = new Isle[n];
            edge = new byte[n];
            closing = new float[n];
            facing = new int[n];
            push = new float[n];
            height = new float[n];
            mountains = new float[n];
            isles = new float[n];
            down = new int[n];
            water = new float[n];
            rain = new float[n];
            hotspots = Enumerable.Range(0, rules.hotspots).Select(_ => dice.Direction()).ToArray();
            if (drawing == null) Begin();
            else Lay(drawing);
            foreach (var plate in plates)
                plate.under = plate.spin.magnitude > 0.05f ? plate.spin.normalized * 0.16f * rules.speed : dice.Direction() * 0.16f * rules.speed;
            landAtStart = new bool[n];
            for (int c = 0; c < n; c++) landAtStart[c] = plates[owner[c]].kind[c] == 2;
            spinsAtStart = plates.Select(p => p.spin).ToArray();
            hotspotsAtStart = (Vector3[])hotspots.Clone();
            for (int step = 0; step <= Span; step++)
            {
                Settle(step);
                Record(step);
                turns[step] = plates.Select(p => p.turned).ToArray();
                Pull(step);
                if (step < Span) Move(step);
            }
            Finish();
        }

        private void Begin()
        {
            // One great continent with a few small ones out at sea, already cut by the plates that will split it.
            var heart = dice.Direction();
            heart.y *= 0.5f;
            heart = heart.normalized;
            float reach = Mathf.Lerp(38f, 75f, Mathf.InverseLerp(0.2f, 0.7f, landShare));
            var blobs = new List<(Vector3 at, float size)> { (heart, reach) };
            for (int i = 0; i < rules.small; i++)
            {
                var at = dice.Direction();
                for (int tries = 0; tries < 30 && blobs.Any(b => Vector3.Angle(b.at, at) < b.size + 22f); tries++) at = dice.Direction();
                blobs.Add((at, dice.Range(12f, 24f)));
            }

            var shape = new float[n];
            Parallel.For(0, n, c =>
            {
                var p = globe.points[c];
                float best = blobs.Max(b => 1f - Vector3.Angle(b.at, p) / b.size);
                shape[c] = Mathf.Max(best, -1f) + noise.At(p, 1.9f, 6) * 0.85f * rules.coasts;
            });
            var sorted = (float[])shape.Clone();
            Array.Sort(sorted);
            float shore = sorted[Mathf.Clamp((int)(n * (1f - landShare - 0.05f)), 0, n - 1)];

            var seeds = new List<Vector3>();
            for (int i = 0; i < rules.continents; i++)
            {
                var at = heart;
                for (int tries = 0; tries < 40; tries++)
                {
                    at = dice.Direction();
                    if (Vector3.Angle(at, heart) < reach * 0.9f && seeds.All(s => Vector3.Angle(s, at) > reach * 1.1f / Mathf.Sqrt(rules.continents))) break;
                }
                seeds.Add(at);
            }
            foreach (var blob in blobs.Skip(1)) seeds.Add(blob.at);
            int rooted = seeds.Count;
            // Plates of nothing but sea floor, as the Pacific one is. They have no roots to hold them and move the fastest.
            for (int i = 0; i < rules.oceans; i++)
            {
                var at = dice.Direction();
                for (int tries = 0; tries < 60 && (Vector3.Angle(at, heart) < reach + 8f || seeds.Any(s => Vector3.Angle(s, at) < 72f / Mathf.Sqrt(Mathf.Max(1, rules.oceans)))); tries++)
                    at = dice.Direction();
                seeds.Add(at);
            }

            for (int i = 0; i < seeds.Count; i++)
            {
                var plate = new Plate { kind = new byte[n], floor = new float[n], peaks = new float[n], born = new short[n] };
                bool ofHeart = i < rules.continents;
                // Fragments of the great continent leave its middle, the small ones wander towards it or past it.
                var outward = Vector3.Cross(heart, seeds[i]);
                outward = outward.magnitude < 0.05f ? dice.Direction() : outward.normalized;
                var way = ofHeart ? outward + dice.Direction() * 0.55f : dice.Direction() - outward * (i < rooted ? 0.5f : 0f);
                plate.spin = way.normalized * dice.Range(0.18f, ofHeart ? 0.55f : 0.65f) * rules.speed;
                plates.Add(plate);
            }

            var wobble = new Noise(seed + 71);
            for (int c = 0; c < n; c++)
            {
                var p = globe.points[c];
                var bent = (p + new Vector3(wobble.At(p, 2.5f, 4), wobble.At(p + Vector3.one, 2.5f, 4), wobble.At(p - Vector3.one, 2.5f, 4)) * 0.22f).normalized;
                int mine = 0;
                float best = -2f;
                for (int i = 0; i < seeds.Count; i++)
                {
                    float d = Vector3.Dot(seeds[i], bent);
                    if (d > best) { best = d; mine = i; }
                }
                bool land = shape[c] > shore;
                if (land && mine >= rooted)
                {
                    // Sea plates carry no land. A coast that reaches into one belongs to the continent beside it, and the rest is drowned.
                    int beside = 0;
                    float close = -2f;
                    for (int i = 0; i < rooted; i++)
                    {
                        float d = Vector3.Dot(seeds[i], bent);
                        if (d > close) { close = d; beside = i; }
                    }
                    if (Mathf.Acos(Mathf.Clamp(close, -1f, 1f)) - Mathf.Acos(Mathf.Clamp(best, -1f, 1f)) < 0.3f) mine = beside;
                    else land = false;
                }
                var plate = plates[mine];
                owner[c] = (byte)mine;
                plate.kind[c] = (byte)(land ? 2 : 1);
                if (land)
                {
                    plate.floor[c] = Mathf.Lerp(-120f, 330f, Mathf.InverseLerp(shore, shore + 0.25f, shape[c])) + noise.At(p + Vector3.up * 3f, 5f, 4) * 260f;
                    float old = noise.Ridge(p + Vector3.right * 5f, 1.8f, 4);
                    plate.peaks[c] = Mathf.Max(0f, old - 0.8f) * 8500f;
                }
                else plate.born[c] = (short)-Mathf.RoundToInt(20f + 130f * Mathf.Abs(noise.At(p - Vector3.up * 3f, 1.5f, 3)));
            }
            Array.Copy(owner, before, n);
            Count();
        }

        // The same beginning, from plates that were painted.
        private void Lay(Drawing drawn)
        {
            hotspots = drawn.hotspots.ToArray();
            for (int i = 0; i < drawn.spins.Count; i++)
                plates.Add(new Plate { kind = new byte[n], floor = new float[n], peaks = new float[n], born = new short[n],
                    spin = drawn.spins[i], wanted = drawn.spins[i], held = drawn.held[i] });
            var inland = new int[n];
            var line = new Queue<int>();
            for (int c = 0; c < n; c++)
                if (drawn.land[c] && globe.near[c].Any(m => !drawn.land[m]))
                {
                    inland[c] = 1;
                    line.Enqueue(c);
                }
            while (line.Count > 0)
            {
                int c = line.Dequeue();
                if (inland[c] >= 8) continue;
                foreach (int m in globe.near[c])
                    if (drawn.land[m] && inland[m] == 0)
                    {
                        inland[m] = inland[c] + 1;
                        line.Enqueue(m);
                    }
            }
            for (int c = 0; c < n; c++)
            {
                var p = globe.points[c];
                owner[c] = drawn.plate[c];
                var plate = plates[owner[c]];
                plate.kind[c] = (byte)(drawn.land[c] ? 2 : 1);
                if (drawn.land[c])
                {
                    float deep = (inland[c] == 0 ? 8 : inland[c]) / 8f;
                    plate.floor[c] = Mathf.Max(30f, Mathf.Lerp(40f, 330f, deep) + noise.At(p + Vector3.up * 3f, 5f, 4) * 220f);
                    plate.peaks[c] = Mathf.Max(0f, noise.Ridge(p + Vector3.right * 5f, 1.8f, 4) - 0.8f) * 8500f * deep;
                }
                else plate.born[c] = (short)-Mathf.RoundToInt(20f + 130f * Mathf.Abs(noise.At(p - Vector3.up * 3f, 1.5f, 3)));
            }
            Array.Copy(owner, before, n);
            Count();
        }

        private void Count()
        {
            foreach (var plate in plates)
            {
                plate.land = plate.kind.Count(k => k == 2);
                plate.area = plate.kind.Count(k => k != 0);
            }
        }

        private static float Depth(int age) => -2500f - 330f * Mathf.Sqrt(Mathf.Clamp(age, 0, 90));

        private float HeightOf(Plate plate, int l, int step) =>
            (plate.kind[l] == 2 ? plate.floor[l] : Depth(step - plate.born[l])) + plate.peaks[l];

        // With what is fixed to the globe: volcanoes standing in the sea, and the deep trench where a plate bends down.
        private float HeightAt(int c, int step)
        {
            var plate = plates[owner[c]];
            float h = HeightOf(plate, local[c], step);
            if (plate.kind[local[c]] == 2) return h;
            h += cones[c];
            bool bends = edge[c] == (byte)Edge.Trench && sinks.TryGetValue(Pair(owner[c], facing[c]), out int down) && down == owner[c];
            return bends && h < -1500f ? h - 2600f : h;
        }

        private static (int, int) Pair(int a, int b) => a < b ? (a, b) : (b, a);

        // Decides which plate lies on top at every point, and what that does to it.
        private void Settle(int step)
        {
            int count = plates.Count;
            var back = plates.Select(p => Quaternion.Inverse(p.turned)).ToArray();
            var found = new int[n * count];
            Parallel.For(0, n, c =>
            {
                var at = globe.points[c];
                for (int i = 0; i < count; i++)
                {
                    int l = globe.Nearest(back[i] * at);
                    found[c * count + i] = plates[i].kind[l] == 0 ? -1 : l;
                }
            });

            Array.Copy(owner, before, n);
            Array.Clear(push, 0, n);
            var clash = new Dictionary<(int, int), (int count, int cell)>();
            var opened = new Dictionary<(int, int), int>();
            for (int c = 0; c < n; c++)
            {
                int top = -1;
                for (int i = 0; i < count; i++)
                {
                    int l = found[c * count + i];
                    if (l < 0) continue;
                    if (top < 0) { top = i; continue; }
                    int over = Over(top, found[c * count + top], i, l), under = over == top ? i : top;
                    int lo = found[c * count + over], lu = found[c * count + under];
                    Meet(plates[over], lo, plates[under], lu, c, step, over, under, clash);
                    top = over;
                }
                if (top < 0)
                {
                    top = Claim(c);
                    int l = globe.Nearest(back[top] * globe.points[c]);
                    var plate = plates[top];
                    plate.kind[l] = 1;
                    plate.born[l] = (short)step;
                    plate.peaks[l] = 0f;
                    found[c * count + top] = l;
                    foreach (int m in globe.near[c])
                    {
                        int other = before[m];
                        int lm = found[m * count + other];
                        if (lm < 0 || plates[other].kind[lm] != 2) continue;
                        // The torn edge of a continent sags and becomes a shallow shelf.
                        plates[other].floor[lm] = Mathf.Max(-160f, plates[other].floor[lm] - 70f);
                        plates[other].peaks[lm] *= 0.9f;
                        if (other == top) continue;
                        var pair = other < top ? (other, top) : (top, other);
                        opened[pair] = c;
                    }
                }
                owner[c] = (byte)top;
                local[c] = found[c * count + top];
            }
            Tell(step, clash, opened);
            Classify(step);
            Raise(step);
            Slow(clash);
        }

        // New sea floor goes to the plate that most of its neighbours belong to, so ridges stay in one piece.
        private int Claim(int c)
        {
            int best = before[c], most = 0;
            foreach (int m in globe.near[c])
            {
                int votes = before[m] == before[c] ? 1 : 0;
                foreach (int k in globe.near[c])
                    if (before[k] == before[m]) votes++;
                if (votes > most) { most = votes; best = before[m]; }
            }
            return best;
        }

        private int Over(int a, int la, int b, int lb)
        {
            Plate pa = plates[a], pb = plates[b];
            if (pa.kind[la] != pb.kind[lb]) return pa.kind[la] == 2 ? a : b;
            if (pa.kind[la] == 2) return pa.land >= pb.land ? a : b;
            // Old sea floor is heavy and sinks. Once it does, the whole of that boundary goes on the same way.
            var pair = Pair(a, b);
            if (!sinks.TryGetValue(pair, out int down))
            {
                down = pa.born[la] >= pb.born[lb] ? b : a;
                sinks[pair] = down;
            }
            return down == a ? b : a;
        }

        private void Meet(Plate over, int lo, Plate under, int lu, int c, int step, int o, int u, Dictionary<(int, int), (int, int)> clash)
        {
            bool landOver = over.kind[lo] == 2, landUnder = under.kind[lu] == 2;
            if (landOver && landUnder)
            {
                push[c] += 3600f + under.peaks[lu] * 0.5f;
                var pair = o < u ? (o, u) : (u, o);
                clash.TryGetValue(pair, out var was);
                clash[pair] = (was.Item1 + 1, c);
            }
            else if (landOver)
            {
                var pair = Pair(o, u);
                bool facedDown = sinks.TryGetValue(pair, out int down) && down == o;
                if (facedDown || step - under.born[lu] < 9)
                {
                    // Obduction. The continent was being drawn under, or the sea floor is too young and warm to sink,
                    // so a slice of it is shoved up onto the edge of the land instead.
                    push[c] += 2100f;
                    over.floor[lo] = Mathf.Max(over.floor[lo], 260f);
                    over.peaks[lo] = Mathf.Max(over.peaks[lo], 900f);
                    scraped.Add(c);
                    jammed.TryGetValue(pair, out int so);
                    jammed[pair] = so + 1;
                    if (facedDown && so > 25) sinks[pair] = u;      // land does not sink, so the trench turns round
                }
                else
                {
                    sinks[pair] = u;
                    push[c] += 1300f;
                }
                // Whatever stood on the sea floor is scraped off and stays on the coast.
                over.floor[lo] = Mathf.Min(420f, over.floor[lo] + 14f);
            }
            else push[c] += 350f;
            under.kind[lu] = 0;
        }

        private readonly HashSet<int> scraped = new HashSet<int>();

        private Vector3 Speed(int plate, Vector3 at) => Vector3.Cross(plates[plate].spin, at);

        // Looks at how the two sides of every boundary move against each other.
        private void Classify(int step)
        {
            Parallel.For(0, n, c =>
            {
                edge[c] = 0;
                closing[c] = 0f;
                facing[c] = owner[c];
                var way = Vector3.zero;
                int other = -1;
                foreach (int m in globe.near[c])
                {
                    if (owner[m] == owner[c]) continue;
                    if (other < 0) other = owner[m];
                    if (owner[m] == other) way += globe.points[m] - globe.points[c];
                }
                if (other < 0 || way.sqrMagnitude < 1e-10f) return;
                facing[c] = other;
                var slip = Speed(owner[c], globe.points[c]) - Speed(other, globe.points[c]);
                float close = Vector3.Dot(slip, way.normalized), all = slip.magnitude;
                closing[c] = close;
                bool land = plates[owner[c]].kind[local[c]] == 2, across = false;
                foreach (int m in globe.near[c]) across |= owner[m] == other && plates[other].kind[local[m]] == 2;
                if (all < 0.02f || Mathf.Abs(close) < all * 0.38f) edge[c] = (byte)Edge.Slide;
                else if (close < 0f) edge[c] = (byte)Edge.Ridge;
                else edge[c] = (byte)(land && across ? Edge.Collision : Edge.Trench);
            });
            foreach (int c in scraped) if (facing[c] != owner[c]) edge[c] = (byte)Edge.Obduction;
            for (int c = 0; c < n; c++)
            {
                if (edge[c] != (byte)Edge.Trench) continue;
                var pair = Pair(owner[c], facing[c]);
                if (sinks.ContainsKey(pair)) continue;
                // A boundary that has only begun to close has not swallowed anything yet, so it is decided here.
                bool land = plates[owner[c]].kind[local[c]] == 2;
                int beyond = globe.near[c].First(m => owner[m] == facing[c]);
                bool across = plates[facing[c]].kind[local[beyond]] == 2;
                sinks[pair] = land != across ? land ? facing[c] : owner[c]
                    : plates[owner[c]].born[local[c]] <= plates[facing[c]].born[local[beyond]] ? owner[c] : facing[c];
            }
            if (step < 3) { scraped.Clear(); return; }
            foreach (var group in Enumerable.Range(0, n).Where(c => edge[c] == (byte)Edge.Trench).GroupBy(c => Pair(owner[c], facing[c])))
            {
                int cells = group.Count();
                if (cells < 24 || !trenchesTold.Add(group.Key)) continue;
                upheavals.Add(new Upheaval { deed = Deed.Trench, age = Span - step, place = globe.points[group.ElementAt(cells / 2)], size = cells / (float)n });
            }
            foreach (var pair in jammed.Where(p => p.Value > 18 && obductionsTold.Add(p.Key)).ToList())
            {
                int at = scraped.Where(c => Pair(owner[c], facing[c]) == pair.Key).DefaultIfEmpty(-1).First();
                if (at < 0) obductionsTold.Remove(pair.Key);
                else upheavals.Add(new Upheaval { deed = Deed.Obduction, age = Span - step, place = globe.points[at], size = pair.Value / (float)n });
            }
            scraped.Clear();
        }

        // Every plate leans towards the speed at which what drags it is held up by what it rests on.
        private void Pull(int step)
        {
            var torque = new Vector3[plates.Count];
            for (int c = 0; c < n; c++)
            {
                if (edge[c] == (byte)Edge.None || edge[c] == (byte)Edge.Slide) continue;
                int mine = owner[c], other = facing[c];
                if (other == mine) continue;
                var p = globe.points[c];
                var way = Vector3.zero;
                foreach (int m in globe.near[c]) if (owner[m] == other) way += globe.points[m] - p;
                if (way.sqrMagnitude < 1e-10f) continue;
                way = way.normalized;
                float force;
                if (edge[c] == (byte)Edge.Ridge) force = -0.12f;                      // the ridge stands high and pushes both sides off
                else if (edge[c] == (byte)Edge.Trench)
                {
                    bool down = sinks.TryGetValue(Pair(mine, other), out int s) && s == mine && plates[mine].kind[local[c]] == 1;
                    // The older the sinking floor, the harder it pulls. The upper plate is drawn after the trench a little.
                    force = down ? Mathf.Sqrt(Mathf.Clamp(step - plates[mine].born[local[c]], 0, 120) / 80f) : 0.22f;
                }
                else force = -0.55f;                                                    // thick crust against thick crust
                torque[mine] += Vector3.Cross(p, way) * force;
            }
            for (int i = 0; i < plates.Count; i++)
            {
                var plate = plates[i];
                float drag = plate.area + plate.land * 1.2f;
                if (plate.area < 20) continue;
                if (plate.held)
                {
                    // Told where to go. Running into other land stops it all the same, though it goes on leaning on it.
                    plate.spin = Vector3.Lerp(plate.spin, plate.wanted, 0.15f * (1f - 0.93f * plate.jam));
                    continue;
                }
                // What flows underneath carries every plate along a little, whether anything pulls at it or not.
                var wanted = torque[i] / drag * 42f * rules.speed + plate.under;
                if (wanted.magnitude > 0.95f * rules.speed) wanted = wanted.normalized * 0.95f * rules.speed;
                plate.spin = Vector3.Lerp(plate.spin, wanted, 0.05f);
            }
        }

        private readonly HashSet<(int, int)> riftsTold = new HashSet<(int, int)>();

        private void Tell(int step, Dictionary<(int, int), (int count, int cell)> clash, Dictionary<(int, int), int> opened)
        {
            if (step < 2) return;
            foreach (var o in opened)
                if (plates[o.Key.Item1].land > n / 90 && plates[o.Key.Item2].land > n / 90 && riftsTold.Add(o.Key))
                    upheavals.Add(new Upheaval { deed = Deed.Rift, age = Span - step, place = globe.points[o.Value],
                        size = Mathf.Min(plates[o.Key.Item1].land, plates[o.Key.Item2].land) / (float)n });
            foreach (var pair in clash)
            {
                meetings.TryGetValue(pair.Key, out var met);
                bool first = met.count < 40 && met.count + pair.Value.count >= 40;
                meetings[pair.Key] = (met.count == 0 ? step : met.since, met.count + pair.Value.count, pair.Value.cell);
                if (first)
                    upheavals.Add(new Upheaval { deed = Deed.Collision, age = Span - step, place = globe.points[pair.Value.cell],
                        size = Mathf.Min(plates[pair.Key.Item1].land, plates[pair.Key.Item2].land) / (float)n });
            }
        }

        private float[] seams;

        // How many cells each piece of land lies from the sea.
        private int[] FromSea()
        {
            var far = new int[n];
            var line = new Queue<int>();
            bool Land(int c) => plates[owner[c]].kind[local[c]] == 2;
            for (int c = 0; c < n; c++)
            {
                if (!Land(c)) continue;
                foreach (int m in globe.near[c])
                {
                    if (Land(m)) continue;
                    far[c] = 1;
                    line.Enqueue(c);
                    break;
                }
            }
            while (line.Count > 0)
            {
                int c = line.Dequeue();
                foreach (int m in globe.near[c])
                {
                    if (far[m] != 0 || !Land(m)) continue;
                    far[m] = far[c] + 1;
                    line.Enqueue(m);
                }
            }
            return far;
        }

        // Every continent is welded together from older ones. When its plate is pushed the old seams fold up again, far from any edge.
        private void Seams()
        {
            if (rules.inland <= 0f) return;
            if (seams == null)
            {
                seams = new float[n];
                var old = new Noise(seed + 91);
                Parallel.For(0, n, l =>
                {
                    var p = globe.points[l];
                    float seam = Mathf.InverseLerp(0.76f, 0.9f, old.Ridge(p + Vector3.one * (old.At(p, 7f, 2) * 0.035f), 2.9f, 2));
                    // Some parts were welded long ago and hardly stir.
                    seams[l] = seam * Mathf.Lerp(0.5f, 1.12f, Mathf.InverseLerp(-0.35f, 0.1f, old.At(p + Vector3.one * 7f, 3.2f, 2)));
                });
            }
            var far = FromSea();
            float most = Mathf.Lerp(3700f, 4700f, (rules.mountains - 0.4f) / 1.2f) * Mathf.Min(1.25f, 0.4f + 0.6f * rules.inland);
            for (int c = 0; c < n; c++)
            {
                if (far[c] < 4) continue;
                var plate = plates[owner[c]];
                int l = local[c];
                float high = most * seams[l] * Mathf.InverseLerp(3f, 7f, far[c]);
                if (plate.peaks[l] < high) plate.peaks[l] += (high - plate.peaks[l]) * 0.09f;
            }
        }

        // What is left for the coasts.
        private float Coastal => Mathf.Clamp(1.2f - 0.35f * rules.inland, 0.5f, 1f);

        private void Raise(int step)
        {
            // Folding reaches inland from the edge, so mountains come out as ranges and not as a single line.
            var next = new float[n];
            for (int pass = 0; pass < 9; pass++)
            {
                Parallel.For(0, n, c =>
                {
                    float sum = push[c] * 1.5f, total = 1.5f;
                    foreach (int m in globe.near[c])
                    {
                        if (owner[m] != owner[c]) { total += 0.12f; continue; }
                        sum += push[m];
                        total++;
                    }
                    next[c] = sum / total;
                });
                Array.Copy(next, push, n);
            }
            for (int c = 0; c < n; c++)
            {
                var plate = plates[owner[c]];
                int l = local[c];
                bool land = plate.kind[l] == 2;
                float most = (land ? 5200f : 4600f) * rules.mountains, peak = plate.peaks[l];
                float rough = 0.55f + 0.9f * noise.Ridge(globe.points[l], 9f, 3);
                peak += push[c] * rules.mountains * (land ? Coastal : 1f) * rough * Mathf.Max(0f, 1f - peak / most);
                bool dry = HeightOf(plate, l, step) > 0f;
                peak *= land ? 1f - (dry ? 0.016f : 0.01f) * rules.wear : 0.985f;
                plate.peaks[l] = peak;
            }
            Seams();
            Islands();
            Volcanoes(step);
            HotSpots(step);
        }

        private void Erupt(int c, float more, float most)
        {
            more *= rules.volcanoes;
            if (more <= 0f) return;
            var isle = standing[c];
            if (isle == null)
            {
                isle = standing[c] = new Isle { at = globe.points[c], plate = owner[c] };
                isleList.Add(isle);
            }
            isle.height = Mathf.Max(isle.height, Mathf.Min(most, isle.height + more));
            cones[c] = isle.height;
        }

        // Islands wear away and sink, go some of the way with the plate they stand on, and end on a coast or in a trench.
        private void Islands()
        {
            Array.Clear(cones, 0, n);
            Array.Clear(standing, 0, n);
            foreach (var isle in isleList)
            {
                isle.height *= 1f - 0.009f / rules.lasting;
                int c = globe.Nearest(isle.at), now = owner[c];
                var plate = plates[now];
                if (plate.kind[local[c]] == 2)
                {
                    // Land has met it: the island is welded to its edge.
                    plate.peaks[local[c]] = Mathf.Max(plate.peaks[local[c]], isle.height * 0.3f);
                    plate.floor[local[c]] = Mathf.Max(plate.floor[local[c]], 120f);
                    isle.height = 0f;
                    continue;
                }
                if (now != isle.plate)
                {
                    // Its plate went under here, and it goes down too unless it was standing still.
                    isle.height *= Mathf.Lerp(1f, 0.3f, rules.ride);
                    isle.plate = now;
                }
                if (isle.height <= cones[c]) continue;
                cones[c] = isle.height;
                standing[c] = isle;
            }
            isleList.RemoveAll(i => i.height < 900f);
        }

        // The sinking plate melts once it is deep enough, a few hundred kilometres behind the trench.
        private void Volcanoes(int step)
        {
            var behind = new int[n];
            var from = new int[n];
            var line = new Queue<int>();
            for (int c = 0; c < n; c++)
            {
                if (edge[c] != (byte)Edge.Trench || closing[c] < 0.08f) continue;
                if (!sinks.TryGetValue(Pair(owner[c], facing[c]), out int down) || down == owner[c]) continue;
                behind[c] = 1;
                from[c] = c;
                line.Enqueue(c);
            }
            while (line.Count > 0)
            {
                int c = line.Dequeue();
                var plate = plates[owner[c]];
                int l = local[c];
                float force = Mathf.Clamp01(closing[from[c]] / 0.5f);
                if (plate.kind[l] == 2)
                {
                    if (behind[c] >= 2 && behind[c] <= 4)
                    {
                        float rough = 0.4f + 1.1f * noise.Ridge(globe.points[l], 11f, 3);
                        plate.peaks[l] += 300f * rules.volcanoes * Coastal * Mathf.Min(1f, 0.3f + 0.7f * rules.mountains) * force * rough * Mathf.Max(0f, 1f - plate.peaks[l] / 4800f);
                    }
                }
                // Out at sea they stand in a row, a little apart from one another.
                else if (behind[c] == 2 && noise.At(globe.points[c], 13f, 1) > 0.12f)
                    Erupt(c, 900f * (0.4f + force), 5900f);
                if (behind[c] >= 4) continue;
                foreach (int m in globe.near[c])
                {
                    if (behind[m] != 0 || owner[m] != owner[c]) continue;
                    behind[m] = behind[c] + 1;
                    from[m] = from[c];
                    line.Enqueue(m);
                }
            }
        }

        // Fire from deep below, which stays where it is while the plate carries its islands off in a row. As far as the
        // islands do not go along, the fire wanders the other way instead, and leaves the same row.
        private void HotSpots(int step)
        {
            for (int h = 0; h < hotspots.Length; h++)
            {
                int c = globe.Nearest(hotspots[h]);
                var plate = plates[owner[c]];
                int l = local[c];
                float pace = plate.spin.magnitude;
                if (rules.ride < 1f && plate.kind[l] == 1 && pace > 0.0001f)
                    hotspots[h] = (Quaternion.AngleAxis(-Mathf.Clamp(pace, 0.3f, 0.8f) * (1f - rules.ride), plate.spin / pace) * hotspots[h]).normalized;
                if ((step + h * 3) % 8 > 2) continue;
                if (plate.kind[l] == 2)
                {
                    plate.peaks[l] = Mathf.Min(5000f, plate.peaks[l] + 260f);
                    continue;
                }
                bool sunk = HeightAt(c, step) < 0f;
                Erupt(c, 2400f, 6900f);
                if (sunk && HeightAt(c, step) > 250f && (!spotTold.TryGetValue(h, out int last) || step - last > 25))
                {
                    spotTold[h] = step;
                    upheavals.Add(new Upheaval { deed = Deed.Volcano, age = Span - step, place = globe.points[c], size = 0.001f });
                }
            }
        }

        // Continents that run into each other lose their speed and end up moving as one.
        private void Slow(Dictionary<(int, int), (int count, int cell)> clash)
        {
            foreach (var plate in plates) plate.jam *= 0.97f;
            foreach (var pair in clash)
            {
                Plate a = plates[pair.Key.Item1], b = plates[pair.Key.Item2];
                // The longer the front they meet along, the sooner they stop. Continents do not sink, they jam.
                float share = Mathf.Min(0.3f, pair.Value.count / 120f), all = a.land + b.land + 1f;
                a.jam = Mathf.Max(a.jam, Mathf.Min(1f, pair.Value.count / 25f));
                b.jam = Mathf.Max(b.jam, Mathf.Min(1f, pair.Value.count / 25f));
                var common = (a.spin * a.land + b.spin * b.land) / all;
                a.spin = Vector3.Lerp(a.spin, common, share);
                b.spin = Vector3.Lerp(b.spin, common, share);
            }
        }

        private void Move(int step)
        {
            if (step % 10 == 9) Count();
            foreach (var plate in plates)
            {
                if (step % 25 == 24 && !plate.held) plate.spin = (plate.spin + dice.Direction() * plate.spin.magnitude * 0.35f).normalized * plate.spin.magnitude;
                float pace = plate.spin.magnitude;
                if (pace > 0.0001f) plate.turned = Quaternion.AngleAxis(pace, plate.spin / pace) * plate.turned;
            }
            if (rules.ride <= 0f) return;
            foreach (var isle in isleList)
            {
                var spin = plates[isle.plate].spin;
                float pace = spin.magnitude;
                if (pace > 0.0001f) isle.at = (Quaternion.AngleAxis(pace * rules.ride, spin / pace) * isle.at).normalized;
            }
        }

        private void Record(int step)
        {
            var now = new short[n];
            for (int c = 0; c < n; c++)
                now[c] = (short)Mathf.Clamp(HeightAt(c, step), -11000f, 9000f);
            var marked = new byte[n];
            for (int c = 0; c < n; c++)
            {
                var plate = plates[owner[c]];
                int l = local[c];
                float mark = grain[l] * 80f;
                // Floor made since the beginning comes out of the ridges in stripes, as the magnetic ones of the real sea floor do.
                if (plate.kind[l] == 1 && plate.born[l] >= 0) mark = mark * 0.4f + (plate.born[l] % 10 < 5 ? 42f : -42f);
                marked[c] = (byte)Mathf.Clamp(128f + mark, 0f, 255f);
            }
            marks[step] = marked;
            heights[step] = now;
            owners[step] = (byte[])owner.Clone();
            edges[step] = (byte[])edge.Clone();
        }

        private void Finish()
        {
            for (int c = 0; c < n; c++)
            {
                height[c] = heights[Span][c];
                mountains[c] = plates[owner[c]].kind[local[c]] == 2 ? plates[owner[c]].peaks[local[c]] : cones[c] * 0.3f;
            }
            // The sea is let in until the wanted share of the globe is land.
            var sorted = (float[])height.Clone();
            Array.Sort(sorted);
            float sea = Mathf.Clamp(sorted[Mathf.Clamp((int)(n * (1f - landShare)), 0, n - 1)], -900f, 700f);
            for (int c = 0; c < n; c++)
            {
                height[c] -= sea;
                if (height[c] > 0f && plates[owner[c]].kind[local[c]] == 1) isles[c] = height[c];
            }
            foreach (var frame in heights.Take(Span + 1))
                for (int c = 0; c < n; c++) frame[c] = (short)Mathf.Clamp(frame[c] - sea, -12000f, 9500f);
            // Painted plates keep the poles where they were painted.
            if (drawing == null) Tilt();
            Weather();
            RunRivers();
        }

        // Nothing above depends on where the poles are, so they are put where they freeze the least land.
        private void Tilt()
        {
            var best = Quaternion.identity;
            float least = float.MaxValue;
            for (int i = 0; i < 80; i++)
            {
                var turn = i == 0 ? Quaternion.identity : Quaternion.FromToRotation(dice.Direction(), Vector3.up);
                float cold = 0f;
                for (int c = 0; c < n; c += 3)
                    if (height[c] > 0f)
                    {
                        float y = Mathf.Abs((turn * globe.points[c]).y);
                        if (y > 0.86f) cold += (y - 0.86f) * 7f;
                    }
                if (cold < least) { least = cold; best = turn; }
            }
            tilt = best;
            var back = Quaternion.Inverse(best);
            var source = globe.points.Select(p => globe.Nearest(back * p)).ToArray();
            void Turn(float[] field)
            {
                var old = (float[])field.Clone();
                for (int c = 0; c < n; c++) field[c] = old[source[c]];
            }
            Turn(height);
            Turn(mountains);
            Turn(isles);
            landAtStart = source.Select(c => landAtStart[c]).ToArray();
            for (int i = 0; i < spinsAtStart.Length; i++) spinsAtStart[i] = best * spinsAtStart[i];
            for (int i = 0; i < hotspotsAtStart.Length; i++) hotspotsAtStart[i] = best * hotspotsAtStart[i];
            Parallel.For(0, Span + 1, step =>
            {
                heights[step] = source.Select(c => heights[step][c]).ToArray();
                owners[step] = source.Select(c => owners[step][c]).ToArray();
                edges[step] = source.Select(c => edges[step][c]).ToArray();
                marks[step] = source.Select(c => marks[step][c]).ToArray();
            });
            foreach (var u in upheavals) u.place = best * u.place;
        }

        // Winds pick up water over the sea, drop it on rising ground and arrive dry on the other side.
        private void Weather()
        {
            var from = new int[n];
            Parallel.For(0, n, c =>
            {
                var p = globe.points[c];
                float lat = Mathf.Abs(Mathf.Asin(Mathf.Clamp(p.y, -1f, 1f)) * Mathf.Rad2Deg);
                var east = Vector3.Cross(Vector3.up, p);
                east = east.magnitude < 0.01f ? Vector3.right : east.normalized;
                var north = Vector3.Cross(p, east).normalized;
                var toEquator = p.y > 0f ? -north : north;
                var wind = lat < 28f ? -east + toEquator * 0.45f : lat < 60f ? east - toEquator * 0.3f : -east + toEquator * 0.3f;
                float best = -9f;
                foreach (int m in globe.near[c])
                {
                    float d = Vector3.Dot((p - globe.points[m]).normalized, wind);
                    if (d > best) { best = d; from[c] = m; }
                }
            });
            var wet = new float[n];
            var lift = new float[n];
            for (int c = 0; c < n; c++) wet[c] = height[c] <= 0f ? 1f : 0.4f;
            for (int pass = 0; pass < 60; pass++)
            {
                var next = new float[n];
                Parallel.For(0, n, c =>
                {
                    if (height[c] <= 0f) { next[c] = Mathf.Min(1f, wet[from[c]] + 0.22f); return; }
                    float rise = Mathf.Max(0f, height[c] - Mathf.Max(0f, height[from[c]]));
                    float drop = Mathf.Min(0.6f, rise / 3200f);
                    lift[c] = wet[from[c]] * drop;
                    next[c] = Mathf.Max(0.16f, wet[from[c]] * (1f - drop) * 0.976f);
                });
                wet = next;
            }
            for (int c = 0; c < n; c++) rain[c] = (wet[c] * 0.85f + lift[c] * 1.5f) * rules.rain;
            for (int pass = 0; pass < 3; pass++)
            {
                var next = new float[n];
                Parallel.For(0, n, c => next[c] = (rain[c] * 2f + globe.near[c].Sum(m => rain[m])) / (2f + globe.near[c].Length));
                Array.Copy(next, rain, n);
            }
        }

        private readonly int[] down;        // where the water of each cell goes, or -1 in the sea
        private readonly float[] water;

        // Rain runs off along the steepest way that ends in the sea. Basins fill until they spill over.
        private List<int> Drain()
        {
            var filled = new float[n];
            var seen = new bool[n];
            var order = new List<int>(n);
            var queue = new PriorityQueue<int, float>();
            for (int c = 0; c < n; c++)
            {
                down[c] = -1;
                water[c] = 0f;
                if (height[c] > 0f) continue;
                seen[c] = true;
                if (globe.near[c].Any(m => height[m] > 0f)) queue.Enqueue(c, 0f);
            }
            while (queue.TryDequeue(out int c, out float level))
            {
                if (height[c] > 0f)
                {
                    order.Add(c);
                    foreach (int m in globe.near[c])
                        if (seen[m] && (height[m] <= 0f || filled[m] < filled[down[c]]) && (height[m] <= 0f ? 0f : filled[m]) < filled[c]) down[c] = m;
                }
                foreach (int m in globe.near[c])
                {
                    if (seen[m]) continue;
                    seen[m] = true;
                    down[m] = c;
                    filled[m] = Mathf.Max(height[m], level + 0.5f);
                    queue.Enqueue(m, filled[m]);
                }
            }
            for (int i = order.Count - 1; i >= 0; i--)
            {
                int c = order[i];
                water[c] += rain[c];
                if (height[down[c]] > 0f) water[down[c]] += water[c] * 0.985f;
            }
            return order;
        }

        // The plates rest while the rivers cut their valleys and carry what they cut out to the coast.
        private void RunRivers()
        {
            for (int k = 1; k <= RiverSteps; k++)
            {
                var order = Drain();
                for (int i = 0; i < order.Count; i++)
                {
                    int c = order[i], to = down[c];
                    float drop = height[c] - Mathf.Max(0f, height[to]);
                    if (drop <= 0f) continue;
                    float strength = Mathf.Min(0.3f, 0.011f * rules.carving * Mathf.Sqrt(water[c]));
                    float cut = drop * strength;
                    height[c] = Mathf.Max(3f, height[c] - cut);
                    mountains[c] *= 1f - strength * 0.35f;
                    // A river's load builds a delta in the shallows before its mouth.
                    if (height[to] <= 0f && water[c] > 6f && height[to] > -900f && isles[to] <= 0f)
                        height[to] = Mathf.Min(12f, height[to] + Mathf.Min(90f, water[c] * 1.4f) * rules.carving);
                }
                int step = Span + k;
                var now = new short[n];
                var run = new byte[n];
                for (int c = 0; c < n; c++)
                {
                    now[c] = (short)Mathf.Clamp(height[c], -12000f, 9500f);
                    // The network shows from its mouths upward as it takes shape.
                    float least = Mathf.Lerp(60f, 5f, Mathf.Min(1f, k / 14f)) / Mathf.Max(0.0001f, rules.rivers);
                    if (height[c] > 0f && water[c] > least) run[c] = (byte)Mathf.Clamp(40f + Mathf.Sqrt(water[c]) * 18f, 40f, 255f);
                }
                heights[step] = now;
                streams[step] = run;
                owners[step] = owners[Span];
                edges[step] = edges[Span];
                marks[step] = marks[Span];
            }
        }

        // A few words on what came of it all, with distances as on a globe the size of the Earth.
        public string Facts()
        {
            var length = new int[n];
            int longest = 0, dry = 0;
            float highest = 0f;
            for (int c = 0; c < n; c++)
            {
                if (height[c] <= 0f) continue;
                dry++;
                highest = Mathf.Max(highest, height[c]);
                if (streams[End][c] == 0) continue;
                int steps = 0;
                for (int at = c; at >= 0 && height[at] > 0f && steps < 400; at = down[at])
                {
                    if (length[at] > 0) { steps += length[at]; break; }
                    steps++;
                }
                length[c] = steps;
                longest = Math.Max(longest, steps);
            }
            int lands = 0;
            var seen = new bool[n];
            var queue = new Queue<int>();
            for (int c = 0; c < n; c++)
            {
                if (seen[c] || height[c] <= 0f) continue;
                int size = 0;
                seen[c] = true;
                queue.Enqueue(c);
                while (queue.Count > 0)
                {
                    int at = queue.Dequeue();
                    size++;
                    foreach (int m in globe.near[at])
                        if (!seen[m] && height[m] > 0f) { seen[m] = true; queue.Enqueue(m); }
                }
                if (size > n / 100) lands++;
            }
            return $"Land {dry * 100 / n}%, {lands} large {(lands == 1 ? "landmass" : "landmasses")}, highest peaks {Mathf.RoundToInt(highest / 100f) * 100} m, "
                + (longest == 0 ? "no rivers" : $"longest river about {longest * 110} km");
        }
    }
}
