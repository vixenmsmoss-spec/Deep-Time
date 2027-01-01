using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace DeepTime
{
    // Plays the recorded ages on a shell just above the planet, and takes it away to show the finished world.
    public class FilmPage : PlanetPage
    {
        public static string Watched;
        public static Action BeforeFilm;

        private static readonly float[] Speeds = { 1f, 2.5f, 5f, 10f, 25f };
        private static readonly string[] SpeedNames = { "1 million/sec", "2.5 million/sec", "5 million/sec", "10 million/sec", "25 million/sec" };

        private Mesh shell;
        private Material paint;
        private Color32[] colors;
        private float at;
        private int pace = 1;
        private bool paused, showPlates = true, showDrift = true;
        private bool labels;
        private long last;
        private float shownAt = -1f;
        private bool shownPlates;
        private List<KeyValuePair<int, string>> story;

        public override Vector2 InitialSize => new Vector2(Mathf.Min(760f, UI.screenWidth - 20f), 202f);

        protected override void SetInitialSizeAndPosition() =>
            windowRect = new Rect((UI.screenWidth - InitialSize.x) / 2f, UI.screenHeight - InitialSize.y - 12f, InitialSize.x, InitialSize.y);

        private static bool Wanted => DeepTimeMod.Settings.film && Shaping.IsOf(Find.World) && Watched != Shaping.KeyOf(Find.World);

        public override void PostOpen()
        {
            base.PostOpen();
            if (!Wanted)
            {
                Skip();
                return;
            }
            BeforeFilm?.Invoke();
            ShowPlanet();
            labels = Find.PlaySettings.showWorldFeatures;
            Find.PlaySettings.showWorldFeatures = false;
            Pages.HideIcons = true;
            at = 0f;
            shownAt = -1f;
            paused = false;
            last = Environment.TickCount64;
            story = Story.Lines(Find.World);
            Build();
        }

        public override void PostClose()
        {
            base.PostClose();
            if (shell == null) return;
            UnityEngine.Object.Destroy(shell);
            shell = null;
            Pages.HideIcons = false;
            Find.PlaySettings.showWorldFeatures = labels;
            Pages.PutPlanetAway();
        }

        private void Build()
        {
            var globe = Globe.Get;
            float radius = Find.WorldGrid.Surface.Radius * 1.012f;
            colors = new Color32[globe.Count];
            shell = new Mesh { name = "Deep Time" };
            shell.vertices = globe.points.Select(p => Shaping.FromPlates(p) * radius).ToArray();
            shell.triangles = globe.triangles;
            shell.normals = globe.points.Select(Shaping.FromPlates).ToArray();
            shell.RecalculateBounds();
            // Above the land, hills, rivers and roads, below the clouds.
            paint = new Material(WorldMaterials.VertexColor) { renderQueue = 3600 };
            Paint();
        }

        private static readonly (float at, Color color)[] Ramp =
        {
            (-6500f, new Color(0.05f, 0.09f, 0.22f)), (-3200f, new Color(0.08f, 0.18f, 0.38f)), (-400f, new Color(0.22f, 0.45f, 0.62f)),
            (-1f, new Color(0.36f, 0.6f, 0.7f)), (0f, new Color(0.42f, 0.48f, 0.3f)), (450f, new Color(0.5f, 0.5f, 0.32f)),
            (1300f, new Color(0.5f, 0.42f, 0.31f)), (2600f, new Color(0.46f, 0.4f, 0.37f)), (4800f, new Color(0.93f, 0.94f, 0.96f))
        };

        public static Color Tint(float height)
        {
            for (int i = 1; i < Ramp.Length; i++)
                if (height <= Ramp[i].at)
                    return Color.Lerp(Ramp[i - 1].color, Ramp[i].color, Mathf.InverseLerp(Ramp[i - 1].at, Ramp[i].at, height));
            return Ramp[Ramp.Length - 1].color;
        }

        // The marks in the crust, and the colour of the plate it belongs to. They are what shows that the sea floor moves too.
        public static Color Marked(Color tint, float mark, float height, int plate)
        {
            float off = (mark - 128f) / 128f;
            if (plate >= 0) tint = Color.Lerp(tint, Hue(plate), height > 0f ? 0.24f : 0.3f);
            tint *= 1f + off * (height > 0f ? 0.16f : 0.62f);
            return tint;
        }

        public static readonly Color Water = new Color(0.25f, 0.5f, 0.85f);

        public static Color Hue(int plate) => Color.HSVToRGB(plate * 0.381966f % 1f, 0.6f, 0.9f);

        private void Paint()
        {
            var globe = Globe.Get;
            var plates = Shaping.Now;
            int from = Mathf.Clamp((int)at, 0, Shaping.Now.End), to = Mathf.Min(Shaping.Now.End, from + 1);
            float part = at - from;
            short[] a = plates.heights[from], b = plates.heights[to];
            var edges = plates.edges[part < 0.5f ? from : to];
            var owners = plates.owners[part < 0.5f ? from : to];
            var run = plates.streams[to];
            byte[] markA = plates.marks[from], markB = plates.marks[to];
            System.Threading.Tasks.Parallel.For(0, globe.Count, c =>
            {
                float h = Mathf.Lerp(a[c], b[c], part);
                var tint = Tint(h);
                var p = globe.points[c];
                // Ice on land near the poles.
                if (h > 0f) tint = Color.Lerp(tint, new Color(0.9f, 0.93f, 0.96f), Mathf.InverseLerp(0.86f, 0.95f, Mathf.Abs(p.y)));
                float slope = 0f;
                foreach (int n in globe.near[c])
                    slope += (Mathf.Max(h, -300f) - Mathf.Max(Mathf.Lerp(a[n], b[n], part), -300f)) * Vector3.Dot(globe.points[n] - p, new Vector3(0.6f, 0.6f, 0.5f));
                tint *= Mathf.Clamp(1f + slope / 55f, 0.62f, 1.35f);
                tint = Marked(tint, Mathf.Lerp(markA[c], markB[c], part), h, showPlates && at <= plates.Span ? owners[c] : -1);
                if (showPlates && edges[c] != 0 && at <= plates.Span) tint = Color.Lerp(tint, Edges.Of(edges[c]), 0.62f);
                if (run != null && run[c] > 0) tint = Color.Lerp(tint, Water, run[c] / 255f * 0.5f + 0.4f);
                tint.a = 1f;
                colors[c] = tint;
            });
            shell.colors32 = colors;
            shownAt = at;
            shownPlates = showPlates;
        }

        private bool Over => at >= Shaping.Now.End;

        public override void WindowUpdate()
        {
            base.WindowUpdate();
            if (shell == null) return;
            long now = Environment.TickCount64;
            float passed = Mathf.Min(0.1f, (now - last) / 1000f);
            last = now;
            if (!paused && !Over)
            {
                at = Mathf.Min(Shaping.Now.End, at + passed * Speeds[pace]);
                var camera = Find.WorldCameraDriver;
                if (camera != null) camera.sphereRotation *= Quaternion.AngleAxis(-5f * passed, Vector3.up);
                if (Over)
                {
                    Watched = Shaping.KeyOf(Find.World);
                    Find.PlaySettings.showWorldFeatures = labels;
                }
            }
            if (Over) return;
            if (Mathf.Abs(at - shownAt) > 0.02f || shownPlates != showPlates) Paint();
            Graphics.DrawMesh(shell, Vector3.zero, Quaternion.identity, paint, WorldCameraManager.WorldLayer);
        }

        // Arrows on the planet itself, for the way the ground is going.
        public override void ExtraOnGUI()
        {
            base.ExtraOnGUI();
            if (shell == null || at > Shaping.Now.Span || !showDrift || Event.current.type != EventType.Repaint) return;
            float radius = Find.WorldGrid.Surface.Radius * 1.012f;
            foreach (var arrow in Shaping.Now.Flow(Mathf.Clamp((int)at, 0, Shaping.Now.End), 260))
            {
                Vector3 from = Shaping.FromPlates(arrow.from) * radius, to = Shaping.FromPlates(arrow.to) * radius;
                if (WorldRendererUtility.HiddenBehindTerrainNow(from) || WorldRendererUtility.HiddenBehindTerrainNow(to)) continue;
                Vector2 a = GenWorldUI.WorldToUIPosition(from), b = GenWorldUI.WorldToUIPosition(to);
                if ((b - a).magnitude > 4f && !windowRect.Contains(a)) PlatePreview.Arrow(a, b, 6f);
            }
        }

        public override void DoWindowContents(Rect rect)
        {
            if (shell == null) return;
            Widgets.DrawBoxSolid(rect, Look.Window);
            var inner = rect.ContractedBy(8f);
            int age = Shaping.Now.Span - (int)at;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inner.x, inner.y, inner.width - 380f, 32f), Over ? "The world as people will find it"
                : age < 0 ? "The rivers cut their valleys" : age <= 1 ? "The last million years" : age + " million years ago");
            Text.Font = GameFont.Small;

            float x = inner.xMax - 366f;
            if (Over)
            {
                if (Look.Button(new Rect(inner.xMax - 130f, inner.y, 130f, 30f), "Watch again"))
                {
                    at = 0f;
                    paused = false;
                    Find.PlaySettings.showWorldFeatures = false;
                }
            }
            else
            {
                if (Look.Button(new Rect(x, inner.y, 70f, 30f), paused ? "Play" : "Pause")) paused = !paused;
                if (Look.Button(new Rect(x + 76f, inner.y, 120f, 30f), SpeedNames[pace])) pace = (pace + 1) % Speeds.Length;
                if (Look.Button(new Rect(x + 202f, inner.y, 79f, 30f), "Plates", showPlates)) showPlates = !showPlates;
                if (Look.Button(new Rect(x + 287f, inner.y, 79f, 30f), "Drift", showDrift)) showDrift = !showDrift;
            }

            var bar = new Rect(inner.x, inner.y + 40f, inner.width, 8f);
            Widgets.DrawBoxSolid(bar, Look.Well);
            Widgets.DrawBoxSolid(new Rect(bar.x, bar.y, bar.width * at / Shaping.Now.End, bar.height), Look.Heading);
            if (!Over && Mouse.IsOver(bar.ExpandedBy(4f)) && Event.current.type == EventType.MouseDown)
            {
                at = Mathf.Clamp01((Event.current.mousePosition.x - bar.x) / bar.width) * (Shaping.Now.End - 0.01f);
                Event.current.Use();
            }

            var told = story.LastOrDefault(s => s.Key >= Mathf.Max(0, age) && s.Key < Mathf.Max(0, age) + (age < 0 ? 1 : 14));
            if (told.Value != null && !Over)
            {
                GUI.color = Look.Text;
                Widgets.Label(new Rect(inner.x, inner.y + 56f, inner.width, 48f), told.Value);
                GUI.color = Color.white;
            }

            if (showPlates && age >= 0) Edges.Key(new Rect(inner.x, inner.yMax - 64f, inner.width, 24f));
            float y = inner.yMax - 34f;
            if (Look.Button(new Rect(inner.x, y, 140f, 34f), "Back".Translate()) && CanDoBack()) DoBack();
            else if (Look.Button(new Rect(inner.xMax - 160f, y, 160f, 34f), Over ? (string)"Next".Translate() : "Skip"))
            {
                if (Over) DoNext();
                else
                {
                    at = Shaping.Now.End;
                    Watched = Shaping.KeyOf(Find.World);
                    Find.PlaySettings.showWorldFeatures = labels;
                }
            }
        }
    }
}
