using UnityEngine;
using Verse;

namespace DeepTime
{
    // How the borders between plates are drawn, and the key to it.
    public static class Edges
    {
        private static readonly Color[] Colors =
        {
            Color.clear, new Color(1f, 0.36f, 0.24f), new Color(0.3f, 0.76f, 1f), new Color(1f, 0.8f, 0.25f), new Color(0.75f, 0.75f, 0.75f),
            new Color(0.5f, 1f, 0.5f)
        };

        private static readonly string[] Names = { "", "Spreading", "Subduction", "Collision", "Sliding past", "Obduction" };

        private static readonly string[] Tips =
        {
            "", "The plates move apart and new sea floor wells up between them.",
            "Sea floor sinks under the other plate. A deep trench forms, with volcanoes behind it.",
            "Two continents meet. Neither can sink, so the ground folds up into mountains.",
            "The plates slide past each other. Nothing is made or lost.",
            "A slice of sea floor is pushed up onto the edge of a continent instead of sinking."
        };

        public static Color Of(byte edge) => Colors[edge];

        public static void Key(Rect row)
        {
            float x = row.x;
            for (int i = 1; i < Colors.Length; i++)
            {
                float width = Text.CalcSize(Names[i]).x + 34f;
                var part = new Rect(x, row.y, width, row.height);
                Widgets.DrawBoxSolid(new Rect(x, row.y + row.height / 2f - 5f, 14f, 10f), Colors[i]);
                GUI.color = Look.Text;
                Widgets.Label(new Rect(x + 19f, row.y, width - 19f, row.height), Names[i]);
                GUI.color = Color.white;
                TooltipHandler.TipRegion(part, Tips[i]);
                x += width;
            }
        }
    }
}
