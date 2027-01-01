using System;
using System.Collections.Generic;

namespace DeepTime
{
    // Sees to it that no valley is walled in: wherever impassable peaks cut off a piece of land, the shortest way
    // through them is opened as a mountain pass.
    public static class Passes
    {
        // The land from 0 for water to 5 for impassable. Gives the number of tiles that were opened.
        public static int Open(byte[] hill, Func<int, int, int> next)
        {
            int n = hill.Length, opened = 0;
            var part = new int[n];
            var size = new List<int> { 0 };
            var queue = new Queue<int>();
            for (int i = 0; i < n; i++)
            {
                if (hill[i] == 0 || hill[i] == 5 || part[i] != 0) continue;
                int id = size.Count, count = 0;
                part[i] = id;
                queue.Enqueue(i);
                while (queue.Count > 0)
                {
                    int at = queue.Dequeue();
                    count++;
                    for (int k = 0; k < 6; k++)
                    {
                        int to = next(at, k);
                        if (to < 0 || hill[to] == 0 || hill[to] == 5 || part[to] != 0) continue;
                        part[to] = id;
                        queue.Enqueue(to);
                    }
                }
                size.Add(count);
            }
            // Every part grows into the peaks around it at the same pace. Where two meet they are joined, the shortest way first.
            var from = new int[n];
            var far = new int[n];
            for (int i = 0; i < n; i++)
            {
                from[i] = -1;
                if (part[i] == 0) continue;
                for (int k = 0; k < 6; k++)
                {
                    int to = next(i, k);
                    if (to < 0 || hill[to] != 5) continue;
                    queue.Enqueue(i);
                    break;
                }
            }
            var meets = new List<(int length, int a, int b)>();
            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                for (int k = 0; k < 6; k++)
                {
                    int to = next(at, k);
                    if (to < 0 || hill[to] == 0) continue;
                    if (part[to] == 0)
                    {
                        part[to] = part[at];
                        from[to] = at;
                        far[to] = far[at] + 1;
                        queue.Enqueue(to);
                    }
                    else if (part[to] != part[at] && at < to) meets.Add((far[at] + far[to], at, to));
                }
            }
            meets.Sort();
            var root = new int[size.Count];
            for (int i = 0; i < root.Length; i++) root[i] = i;
            int Root(int i)
            {
                while (root[i] != i) i = root[i] = root[root[i]];
                return i;
            }
            foreach (var (_, a, b) in meets)
            {
                int one = Root(part[a]), other = Root(part[b]);
                if (one == other) continue;
                root[one] = other;
                foreach (int end in new[] { a, b })
                    for (int t = end; t >= 0; t = from[t])
                        if (hill[t] == 5)
                        {
                            hill[t] = 4;
                            opened++;
                        }
            }
            return opened;
        }
    }
}
