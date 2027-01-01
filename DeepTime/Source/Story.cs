using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace DeepTime
{
    // Turns the largest upheavals into lines for the chronicle, named after what stands there today.
    public static class Story
    {
        private static List<KeyValuePair<int, string>> lines;
        private static string linesFor;

        public static IEnumerable<KeyValuePair<int, string>> Prologue() =>
            DeepTimeMod.Settings.story ? Lines(Find.World) : new List<KeyValuePair<int, string>>();

        public static List<KeyValuePair<int, string>> Lines(World world)
        {
            if (!Shaping.IsOf(world)) return new List<KeyValuePair<int, string>>();
            string key = Shaping.KeyOf(world) + "|" + Shaping.Now.landShare;
            if (linesFor == key && lines != null) return lines;
            linesFor = key;
            return lines = Write(Shaping.Now, (place, kinds, reach) => Named(world, place, kinds, reach));
        }

        private static string Named(World world, Vector3 place, string[] kinds, float reach)
        {
            var p = Shaping.FromPlates(place);
            return world.features?.features.Where(f => f.def != null && !f.name.NullOrEmpty() && kinds.Any(k => f.def.defName.Contains(k)))
                .Select(f => new { f.name, off = Vector3.Angle(f.drawCenter, p) }).Where(f => f.off < reach)
                .OrderBy(f => f.off).FirstOrDefault()?.name;
        }

        public static List<KeyValuePair<int, string>> Write(Plates plates, Func<Vector3, string[], float, string> named)
        {
            var told = new List<KeyValuePair<int, string>>();
            var used = new HashSet<string>();
            void Tell(int age, string text) => told.Add(new KeyValuePair<int, string>(age, text));
            string Fresh(Vector3 at, float reach, params string[] kinds)
            {
                string name = named(at, kinds, reach);
                return name != null && used.Add(name) ? name : null;
            }

            int span = plates.Span;
            Tell(span, "Nearly all the land lay together in one great continent, with the sea on every side.");
            var first = plates.upheavals.Where(u => u.deed == Deed.Rift && u.age >= span - 10).ToList();
            if (first.Count > 0)
                Tell(first.Max(u => u.age), first.Count > 3 ? "The great continent cracked from end to end, and its pieces began to drift apart."
                    : "The great continent split, and its pieces began to drift apart.");

            foreach (var u in Largest(plates, Deed.Rift, 3, span - 11))
            {
                string sea = Fresh(u.place, 25f, "Ocean", "Bay", "Sea");
                Tell(u.age, sea == null ? Plain(told, "The land tore open once more, and the sea came in between.",
                        "A long valley sank between two lands until the sea found it.", "One land became two, with a widening sea between them.")
                    : "The land tore open, and the waters of " + sea + " came in between.");
            }
            foreach (var u in Largest(plates, Deed.Collision, 4, span - 5))
            {
                string range = Fresh(u.place, 14f, "Mountain");
                Tell(u.age, range == null ? Plain(told, "Two lands ran into each other, and the ground folded up between them.",
                        "Another land drove in against the coast, and new mountains rose where they met.", "Two shores met, and the sea between them was gone.",
                        "The edge of one land was pushed up over another.")
                    : "Two lands ran into each other, and the ground folded up into " + range + ".");
            }
            foreach (var u in Largest(plates, Deed.Trench, 2, span - 8))
            {
                string sea = Fresh(u.place, 25f, "Ocean", "Bay", "Sea");
                Tell(u.age, sea == null ? Plain(told, "The floor of the sea grew old and heavy and began to sink, and a row of fire mountains woke behind it.",
                        "A deep trench opened along the sea floor, and one plate slid down beneath the other.")
                    : "The floor of " + sea + " grew old and heavy and began to sink, and fire mountains woke behind the trench.");
            }
            foreach (var u in Largest(plates, Deed.Obduction, 2, span - 8))
                Tell(u.age, Plain(told, "A slice of the sea floor was shoved up onto the land, and shells came to lie on the hills.",
                    "Where the sea floor could not sink, it was pushed up over the edge of the coast."));
            foreach (var u in Largest(plates, Deed.Volcano, 3, span - 10))
            {
                string island = Fresh(u.place, 10f, "Island", "Archipelago");
                Tell(u.age, island == null ? Plain(told, "Fire broke through the floor of the sea and built an island.",
                        "Far from any coast, a mountain of ash and lava rose out of the water.", "The sea boiled, and when the steam cleared there was new land.")
                    : "Fire broke through the floor of the sea. What it built is called " + island + " today.");
            }
            Tell(0, "The plates slowed, and rain ran down the young mountains. The rivers cut their valleys and found the sea.");
            return told.OrderByDescending(t => t.Key).ToList();
        }

        // The first wording not used yet.
        private static string Plain(List<KeyValuePair<int, string>> told, params string[] ways) =>
            ways.FirstOrDefault(w => told.All(t => t.Value != w)) ?? ways[0];

        private static IEnumerable<Upheaval> Largest(Plates plates, Deed deed, int most, int oldest)
        {
            var kept = new List<Upheaval>();
            foreach (var u in plates.upheavals.Where(u => u.deed == deed && u.age <= oldest && u.age > 0)
                         .OrderByDescending(u => u.size).ThenBy(u => u.age))
            {
                if (kept.Count == most) break;
                if (kept.All(k => Mathf.Abs(k.age - u.age) > 4 && Vector3.Angle(k.place, u.place) > 15f)) kept.Add(u);
            }
            return kept;
        }
    }
}
