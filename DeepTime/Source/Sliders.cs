using UnityEngine;
using Verse;

namespace DeepTime
{
    public static class Sliders
    {
        private const float Row = 46f;
        private const float Title = 28f;
        public const float Height = Row * 17f + Title * 4f + 40f;

        public static void Scrolled(Rect rect, Rules rules, bool painted, ref Vector2 scroll)
        {
            var view = new Rect(0f, 0f, rect.width - 20f, Height);
            Widgets.BeginScrollView(rect, ref scroll, view);
            Draw(view, rules, painted);
            Widgets.EndScrollView();
        }

        // Painted plates bring their own land, plates and hot spots, so those are not asked for then.
        public static void Draw(Rect rect, Rules rules, bool painted)
        {
            float y = rect.y;
            float Slide(string label, float value, float least, float most, float step, string tip)
            {
                var row = new Rect(rect.x, y, rect.width, Row - 6f);
                y += Row;
                TooltipHandler.TipRegion(row, tip);
                Widgets.Label(new Rect(row.x, row.y, row.width, 22f), label);
                return Widgets.HorizontalSlider(new Rect(row.x, row.y + 22f, row.width, 16f), value, least, most, false, null, null, null, step);
            }

            float Share(string label, float value, float least, float most, string tip) => Slide(label + ": " + value.ToStringPercent(), value, least, most, 0.1f, tip);
            void Head(string label)
            {
                GUI.color = Look.Heading;
                Widgets.Label(new Rect(rect.x, y, rect.width, 24f), label);
                GUI.color = Color.white;
                y += Title;
            }

            Head("Time and plates");
            rules.years = (int)Slide("Simulated time: " + rules.years + " million years", rules.years, 40f, 400f, 20f,
                "How long the plates move before people come. Longer takes longer to work out, and gives the land time to break up and meet again.");
            rules.speed = Share("Plate speed", rules.speed, 0.4f, 1.6f,
                "How strongly the plates are driven. Plates that were given a direction by hand keep the speed of their arrow.");
            if (!painted)
            {
                rules.continents = (int)Slide("Pieces the great continent breaks into: " + rules.continents, rules.continents, 2f, 10f, 1f,
                    "Few make large continents, many make small ones.");
                rules.small = (int)Slide("Smaller lands out at sea: " + rules.small, rules.small, 0f, 8f, 1f, "Lands that start apart from the great continent, each on a plate of its own.");
                rules.oceans = (int)Slide("Ocean plates: " + rules.oceans, rules.oceans, 0f, 12f, 1f,
                    "Plates of nothing but sea floor. They move the fastest and sink under the continents, which builds coastal mountains and rows of islands.");
            }
            Head("Land and mountains");
            if (!painted) rules.land = Slide("Land: " + rules.land.ToStringPercent(), rules.land, 0.2f, 0.7f, 0.05f, "How much of the globe is land. The rest is sea.");
            rules.mountains = Share("Mountains", rules.mountains, 0.4f, 1.6f, "How much of the land is mountain, and how high it folds up where plates meet. Passes always lead through.");
            rules.inland = Share("Mountains inland", rules.inland, 0f, 2f,
                "Continents are welded together from older ones, and the seams fold up again when the plates push. High puts more of the ranges deep inland and fewer along the coasts.");
            rules.wear = Share("Erosion", rules.wear, 0.2f, 2f, "How fast wind, ice and rain wear old mountains down.");
            rules.coasts = Share("Ragged coasts", rules.coasts, 0f, 2f, "Low gives smooth coasts, high gives bays, capes and inlets.");
            Head("Volcanoes and islands");
            rules.volcanoes = Share("Volcanoes", rules.volcanoes, 0f, 2f, "How much the volcanoes build. More means more and larger islands.");
            if (!painted)
                rules.hotspots = (int)Slide("Hot spots: " + rules.hotspots, rules.hotspots, 0f, 25f, 1f,
                    "Places where fire breaks through from deep below and builds rows of islands far from any coast.");
            rules.ride = Slide("Islands move with their plate: " + (rules.ride <= 0f ? "not at all" : rules.ride >= 1f ? "all the way" : rules.ride.ToStringPercent()),
                rules.ride, 0f, 1f, 0.05f, "All the way is how it really is: islands are carried off, and the older ones sink. Not at all leaves them where they rose.");
            rules.lasting = Share("Islands last", rules.lasting, 0.4f, 2f, "How long an island stands before the sea takes it.");
            Head("Rain and rivers");
            rules.rain = Share("Rain", rules.rain, 0.4f, 1.8f, "How much rain falls. It changes the biomes as well as the rivers. The game's own rainfall setting comes on top of this.");
            rules.rivers = Share("Rivers", rules.rivers, 0f, 2.5f, "How many of the streams are large enough to be rivers. Nothing gives a world without any.");
            rules.carving = Share("River valleys", rules.carving, 0f, 2f, "How deep the rivers cut into the land, and how much of it they carry to their mouths.");
            y += 4f;
            if (!Look.Button(new Rect(rect.x, y, 130f, 28f), "Reset sliders")) return;
            var first = new Rules();
            if (painted)
            {
                // The painting decides these, so they stay for the next world.
                first.land = rules.land;
                first.continents = rules.continents;
                first.small = rules.small;
                first.oceans = rules.oceans;
                first.hotspots = rules.hotspots;
            }
            rules.Take(first);
        }
    }
}
