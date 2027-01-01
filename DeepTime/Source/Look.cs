using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Verse;

namespace DeepTime
{
    // Borrows the player's UI Rethemed palette when that mod is active.
    // Colors are read each time so a palette change shows at once.
    internal static class Look
    {
        private static bool searched;
        private static Type theme;

        private static Type Theme
        {
            get
            {
                if (!searched)
                {
                    searched = true;
                    theme = GenTypes.GetTypeInAnyAssembly("UIRethemed.Core.Theme");
                }
                return theme;
            }
        }

        public static bool Themed => Theme != null;

        private static Type widgets;
        private static MethodInfo button;

        // UI Rethemed's own widgets, so these screens are drawn the way the rest of the game is.
        private static MethodInfo Widget(ref MethodInfo cache, string name, int parameters)
        {
            if (!Themed) return null;
            if (cache != null) return cache;
            widgets = widgets ?? GenTypes.GetTypeInAnyAssembly("UIRethemed.Core.CoreWidgets");
            if (widgets == null) return null;
            foreach (var method in widgets.GetMethods(BindingFlags.Public | BindingFlags.Static))
                if (method.Name == name && method.GetParameters().Length == parameters) return cache = method;
            return null;
        }

        public static bool Button(Rect rect, string label, bool on = false, Color? color = null)
        {
            var themed = Widget(ref button, "Button", 10);
            if (themed != null)
                return (bool)themed.Invoke(null, new object[]
                    { rect, label, null, null, true, null, GameFont.Small, null, on, false });

            Widgets.DrawBoxSolid(rect, on ? Selected : Well);
            Widgets.DrawHighlightIfMouseover(rect);
            var anchor = Verse.Text.Anchor;
            var wrap = Verse.Text.WordWrap;
            Verse.Text.Anchor = TextAnchor.MiddleCenter;
            Verse.Text.WordWrap = false;
            GUI.color = color ?? Text;
            Widgets.Label(rect, label);
            GUI.color = Color.white;
            Verse.Text.Anchor = anchor;
            Verse.Text.WordWrap = wrap;
            return Widgets.ButtonInvisible(rect, true);
        }

        private static readonly Dictionary<string, PropertyInfo> colors = new Dictionary<string, PropertyInfo>();

        private static Color Read(string name, Color fallback)
        {
            var current = Theme;
            if (current == null) return fallback;
            if (!colors.TryGetValue(name, out var property))
                colors[name] = property = current.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
            var value = property?.GetValue(null);
            return value is Color color ? color : fallback;
        }

        public static Color Window => Read("WindowFill", new Color(0.08f, 0.09f, 0.10f));
        public static Color Panel => Read("BG", new Color(0.13f, 0.14f, 0.15f));
        public static Color Well => Read("BGDark", new Color(0.10f, 0.11f, 0.12f));
        public static Color Selected => Read("BGGreen", new Color(0.20f, 0.30f, 0.20f));
        public static Color Heading => Read("TextYellow", new Color(0.95f, 0.82f, 0.45f));
        public static Color Text => Read("TextBright", Color.white);
        public static Color Faint => Read("TextDim", new Color(0.7f, 0.7f, 0.7f));
        public static Color Link => Read("TextBlue", new Color(0.55f, 0.75f, 1f));
    }
}
