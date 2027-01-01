using System.Collections.Generic;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace DeepTime
{
    // A flat map of the plates and where they will go, before any world is made. The plates it works out are
    // the ones the world then uses, so what is shown here is what will be there. PlatePainter holds the painting.
    public partial class PlatePreview : Window
    {
        private const float Side = 290f, Least = 720f, Below = 280f;
        private const int Sharpest = 1280;

        // The size the map is painted at. It follows the window, up to where a larger one would be too slow to turn.
        private static int Wide = 720, High = 360;

        // How wide the map is on the screen. It is always half as high.
        private float wide = Least;
        private Rect before;
        private bool full, fillAsked, turning;

        private static readonly float[] Paces = { 5f, 10f, 20f };
        private readonly Traverse page;
        private Plates plates;
        private Task<Plates> work;
        private string workFor, shownFor;
        private Texture2D map;
        private Color32[] pixels = new Color32[Wide * High];
        private static int[] cells;
        private float at, drawn = -1f;
        private readonly Rules sliders = DeepTimeMod.Settings.rules.Copy();
        private bool playing = true, showPlates = true, showDrift = true, failed;
        private Quaternion turn = Quaternion.identity;
        private Vector3 middle;
        private float edge;
        private int pace;

        // The planet that was agreed to. Another seed, slider or painting makes another planet, which has to be agreed to again.
        public static string Committed;
        private readonly Page_CreateWorldParams window;
        private readonly bool goOn;
        private Color32[] ball = new Color32[Wide * High];
        private bool round = true;
        private float east, north = 12f;
        private Vector2 scroll;
        private string facts;

        // The world is only made once there is a planet to make it from.
        public static bool Before(Page_CreateWorldParams __instance, ref bool __result)
        {
            if (!DeepTimeMod.Settings.shape || !DeepTimeMod.Settings.simulator || Committed == PlanetOf(Traverse.Create(__instance))) return true;
            __result = false;
            if (!Find.WindowStack.IsOpen<PlatePreview>()) Find.WindowStack.Add(new PlatePreview(__instance, true));
            return false;
        }

        private static string PlanetOf(Traverse page) => page.Field("seedString").GetValue<string>() + "|" + page.Field("planetCoverage").GetValue<float>() + "|"
            + DeepTimeMod.Settings.rules.Write() + "|" + Drawing.Current?.Write() + "|" + Shaping.Side;

        private void Commit()
        {
            DeepTimeMod.Settings.rules = sliders.Copy();
            Committed = PlanetOf(page);
            Close();
            if (goOn) AccessTools.Method(typeof(Page_CreateWorldParams), "CanDoNext").Invoke(window, null);
        }

        public PlatePreview(Page_CreateWorldParams page, bool goOn = false)
        {
            this.page = Traverse.Create(page);
            window = page;
            this.goOn = goOn;
            doCloseX = true;
            forcePause = true;
            absorbInputAroundWindow = true;
            draggable = true;
            resizeable = true;
            AccessTools.Field(typeof(Window), "resizer")?.SetValue(this, new WindowResizer { minWindowSize = Smallest });
        }

        private static Vector2 Smallest => new Vector2(Least + Side + 36f, Least / 2f + Below + 36f);

        // As large as it was left last time, if that still fits on the screen.
        public override Vector2 InitialSize
        {
            get
            {
                Vector2 least = Smallest, kept = DeepTimeMod.Settings.window;
                return new Vector2(Mathf.Max(least.x, Mathf.Min(kept.x, UI.screenWidth)), Mathf.Max(least.y, Mathf.Min(kept.y, UI.screenHeight)));
            }
        }

        // Between two pictures, as the game puts back the old size of a window that is being drawn.
        private void Fill()
        {
            fillAsked = false;
            full = !full;
            if (full)
            {
                before = windowRect;
                windowRect = new Rect(0f, 0f, Mathf.Max(Smallest.x, UI.screenWidth), Mathf.Max(Smallest.y, UI.screenHeight));
            }
            else windowRect = before;
        }

        // Once the corner is let go, the map is painted anew in the size it is shown at.
        private void Sharpen()
        {
            int fit = Mathf.Clamp(Mathf.RoundToInt(wide * Prefs.UIScale / 2f) * 2, (int)Least, Sharpest);
            if (fit == Wide && pixels.Length == Wide * High || Input.GetMouseButton(0)) return;
            Wide = fit;
            High = fit / 2;
            cells = null;
            pixels = new Color32[Wide * High];
            ball = new Color32[Wide * High];
            drawn = -1f;
            repaint = true;
        }

        private string Seed => page.Field("seedString").GetValue<string>() ?? "";
        private float Coverage => page.Field("planetCoverage").GetValue<float>();
        private string Key => Seed + "|" + DeepTimeMod.Settings.rules.Write() + "|" + Coverage + "|" + changes;

        public override void PostClose()
        {
            base.PostClose();
            if (map != null) Object.Destroy(map);
            DeepTimeMod.Settings.window = full ? before.size : windowRect.size;
            LoadedModManager.GetMod<DeepTimeMod>()?.WriteSettings();
        }

        public override void WindowUpdate()
        {
            base.WindowUpdate();
            if (fillAsked) Fill();
            Sharpen();
            if (painting)
            {
                PaintUpdate();
                return;
            }
            if (work != null && work.IsCompleted)
            {
                failed = work.IsFaulted;
                if (failed) Log.Error("[Deep Time] The plates could not be worked out: " + work.Exception);
                else if (workFor == Key) Use(work.Result);
                if (failed) shownFor = workFor;
                work = null;
            }
            if (work == null && shownFor != Key)
            {
                workFor = Key;
                int seed = GenText.StableStringHash(Seed);
                var rules = DeepTimeMod.Settings.rules.Copy();
                var drawing = Drawing.Current;
                var ready = Shaping.Fits(seed) ? Shaping.Now : null;
                // The globe is made here once, because two threads must not both make it.
                var globe = Globe.Get;
                work = ready != null ? Task.FromResult(ready) : Task.Run(() => new Plates(seed, rules, drawing));
            }
            if (plates == null) return;
            if (playing) at = Mathf.Min(plates.End, at + Mathf.Min(0.1f, Time.unscaledDeltaTime) * Paces[pace]);
            if (at >= plates.End) playing = false;
            if (Mathf.Abs(at - drawn) > 0.05f || drawn < 0f) Paint();
            else if (round && playing) ShowBall();
        }

        private void Use(Plates made)
        {
            plates = made;
            facts = made.Facts();
            Shaping.Keep(made);
            shownFor = workFor;
            FaceSide();
            at = 0f;
            drawn = -1f;
            playing = true;
        }

        private void FaceSide()
        {
            Shaping.View(Coverage, out middle, out edge);
            turn = Coverage < 0.9999f ? Shaping.BestSide(plates, middle, edge) : Quaternion.identity;
        }

        private static Vector3 Place(float x, float y)
        {
            float lon = (x / Wide * 2f - 1f) * Mathf.PI, lat = (y / High - 0.5f) * Mathf.PI;
            return new Vector3(Mathf.Cos(lat) * Mathf.Sin(lon), Mathf.Sin(lat), -Mathf.Cos(lat) * Mathf.Cos(lon));
        }

        private static void FindCells()
        {
            if (cells != null && cells.Length == Wide * High) return;
            var globe = Globe.Get;
            var found = new int[Wide * High];
            Parallel.For(0, High, y =>
            {
                for (int x = 0; x < Wide; x++) found[y * Wide + x] = globe.Nearest(Place(x + 0.5f, y + 0.5f));
            });
            cells = found;
        }

        private void Paint()
        {
            var globe = Globe.Get;
            FindCells();
            int step = Mathf.Clamp(Mathf.RoundToInt(at), 0, plates.End);
            var heights = plates.heights[step];
            var owners = plates.owners[step];
            var edges = plates.edges[step];
            var marks = plates.marks[step];
            var run = plates.streams[step];
            // A white line goes around the part that a smaller world is made from.
            float inner = Mathf.Cos(Mathf.Min(180f, edge + 0.7f) * Mathf.Deg2Rad), outer = Mathf.Cos(Mathf.Max(0f, edge - 0.7f) * Mathf.Deg2Rad);
            bool partial = Coverage < 0.9999f;
            var back = Quaternion.Inverse(turn);
            Parallel.For(0, High, y =>
            {
                for (int x = 0; x < Wide; x++)
                {
                    int i = y * Wide + x, c = cells[i];
                    float h = heights[c];
                    var color = FilmPage.Marked(FilmPage.Tint(h), marks[c], h, showPlates && step <= plates.Span ? owners[c] : -1);
                    if (run != null && run[c] > 0) color = Color.Lerp(color, FilmPage.Water, run[c] / 255f * 0.5f + 0.4f);
                    if (showPlates && edges[c] != 0 && step <= plates.Span) color = Color.Lerp(color, Edges.Of(edges[c]), 0.72f);
                    if (partial && Vector3.Dot(back * Place(x + 0.5f, y + 0.5f), middle) is var near && near > inner && near < outer) color = Color.white;
                    color.a = 1f;
                    pixels[i] = color;
                }
            });
            if (round) ShowBall();
            else ShowPixels();
            drawn = at;
        }

        private Quaternion Seen => Quaternion.AngleAxis(east, Vector3.up) * Quaternion.AngleAxis(north, Vector3.right);

        private static float Radius => High / 2f - 6f;

        // The flat map wrapped round a globe that can be turned.
        private void ShowBall()
        {
            if (playing && !turning) east -= Time.unscaledDeltaTime * 6f;
            var seen = Seen;
            float radius = Radius;
            Parallel.For(0, High, y =>
            {
                for (int x = 0; x < Wide; x++)
                {
                    float a = (x + 0.5f - Wide / 2f) / radius, b = (y + 0.5f - High / 2f) / radius, off = a * a + b * b;
                    int i = y * Wide + x;
                    if (off >= 1f)
                    {
                        // A thin glow of air, then stars.
                        float air = Mathf.Clamp01(1f - (Mathf.Sqrt(off) - 1f) * 22f) * 0.7f;
                        uint star = (uint)i * 2654435761u;
                        byte s = star % 997u < 2u ? (byte)(90u + (star >> 24) / 2u) : (byte)10;
                        ball[i] = Color32.Lerp(new Color32(s, s, (byte)Mathf.Min(255, s + 8), 255), new Color32(120, 175, 225, 255), air);
                        continue;
                    }
                    var p = seen * new Vector3(a, b, -Mathf.Sqrt(1f - off));
                    int px = Mathf.Clamp((int)((Mathf.Atan2(p.x, -p.z) / Mathf.PI + 1f) / 2f * Wide), 0, Wide - 1);
                    int py = Mathf.Clamp((int)((Mathf.Asin(Mathf.Clamp(p.y, -1f, 1f)) / Mathf.PI + 0.5f) * High), 0, High - 1);
                    ball[i] = Color32.Lerp(new Color32(8, 10, 22, 255), pixels[py * Wide + px], 0.35f + 0.65f * Mathf.Sqrt(1f - off));
                }
            });
            ShowPixels(ball);
        }

        private void ShowPixels(Color32[] from = null)
        {
            if (map != null && map.width != Wide)
            {
                Object.Destroy(map);
                map = null;
            }
            if (map == null) map = new Texture2D(Wide, High, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            map.SetPixels32(from ?? pixels);
            map.Apply();
        }

        private static Color Hue(int plate) => FilmPage.Hue(plate);

        public override void DoWindowContents(Rect rect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, 420f, 32f), painting ? "Paint the plates" : "Planet simulator");
            Text.Font = GameFont.Small;
            wide = Mathf.Max(Least, Mathf.Min(rect.width - Side, (rect.height - Below) * 2f));
            var frame = new Rect(0f, 38f, wide, wide / 2f);
            if (Look.Button(new Rect(rect.width - 150f, 0f, 116f, 28f), full ? "Smaller" : "Fill the screen")) fillAsked = true;
            Widgets.DrawBoxSolid(frame, Look.Well);
            if (painting)
            {
                PaintWindow(rect, frame);
                return;
            }
            bool busy = work != null || plates == null;
            // What is pressed on the map belongs to the map, so the window stays where it is. Moving the window does not turn the globe either.
            bool pressed = Event.current.type == EventType.MouseDown && Mouse.IsOver(frame);
            if (Event.current.rawType == EventType.MouseUp || !Input.GetMouseButton(0) && !pressed) turning = false;
            if (turning && Event.current.type == EventType.MouseDrag)
            {
                east += Event.current.delta.x * 0.35f;
                north = Mathf.Clamp(north + Event.current.delta.y * 0.35f, -85f, 85f);
                if (plates != null) ShowBall();
                Event.current.Use();
            }
            if (!busy && !round && Coverage < 0.9999f && Event.current.type == EventType.MouseDown && Event.current.button == 0 && Mouse.IsOver(frame))
            {
                Shaping.Side = Under(frame);
                FaceSide();
                drawn = -1f;
                Event.current.Use();
            }
            if (pressed && Event.current.type == EventType.MouseDown)
            {
                turning = round && Event.current.button == 0;
                Event.current.Use();
            }
            if (map != null && plates != null)
            {
                GUI.color = busy ? new Color(1f, 1f, 1f, 0.4f) : Color.white;
                GUI.DrawTexture(frame, map);
                GUI.color = Color.white;
                if (showDrift && !busy) DrawDrift(frame);
                if (!busy && Coverage < 0.9999f) NameSide(frame);
            }
            if (busy || failed)
            {
                var anchor = Text.Anchor;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(frame, failed ? "The plates could not be worked out. The log says why." : "Working out the plates...");
                Text.Anchor = anchor;
            }

            Edges.Key(new Rect(0f, frame.yMax + 6f, wide, 24f));
            float y = frame.yMax + 38f;
            var bar = new Rect(0f, y, wide - 150f, 14f);
            Widgets.DrawBoxSolid(bar, Look.Well);
            Widgets.DrawBoxSolid(new Rect(bar.x, bar.y, bar.width * at / (plates?.End ?? 1), bar.height), Look.Heading);
            if (plates != null && Event.current.button == 0 && Mouse.IsOver(bar.ExpandedBy(4f))
                && (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseDrag))
            {
                at = Mathf.Clamp01((Event.current.mousePosition.x - bar.x) / bar.width) * plates.End;
                playing = false;
                Event.current.Use();
            }
            int age = (plates?.Span ?? 0) - Mathf.RoundToInt(at);
            Widgets.Label(new Rect(bar.xMax + 10f, y - 5f, 140f, 24f), age > 0 ? age + " million years ago" : plates != null && at >= plates.End ? "When people come"
                : "Rivers carve the land");

            y += 26f;
            if (Look.Button(new Rect(0f, y, 90f, 30f), playing ? "Pause" : "Play"))
            {
                playing = !playing;
                if (playing && plates != null && at >= plates.End) at = 0f;
            }
            if (Look.Button(new Rect(96f, y, 90f, 30f), pace == 0 ? "Slow" : pace == 1 ? "Normal" : "Fast")) pace = (pace + 1) % Paces.Length;
            if (Look.Button(new Rect(192f, y, 90f, 30f), "Plates", showPlates)) { showPlates = !showPlates; drawn = -1f; }
            if (Look.Button(new Rect(288f, y, 90f, 30f), "Drift", showDrift)) showDrift = !showDrift;
            if (Look.Button(new Rect(384f, y, 90f, 30f), round ? "Flat map" : "Globe")) { round = !round; drawn = -1f; }
            if (Drawing.Current != null) Widgets.Label(new Rect(486f, y + 4f, wide - 486f, 24f), "Painted by hand: " + Drawing.Current.LandShare.ToStringPercent() + " land");
            else if (!busy) Widgets.Label(new Rect(486f, y + 4f, wide - 486f, 24f), plates.PlateCount + " plates, " + plates.OceanPlates(0) + " of them only sea");
            Sliders.Scrolled(new Rect(wide + 20f, 38f, rect.width - wide - 20f, rect.height - 38f), sliders, Drawing.Current != null, ref scroll);
            // Working it out takes a moment, so it waits until the slider is let go.
            if (!Input.GetMouseButton(0) && sliders.Write() != DeepTimeMod.Settings.rules.Write()) DeepTimeMod.Settings.rules = sliders.Copy();

            y += 40f;
            GUI.color = Look.Faint;
            Widgets.Label(new Rect(0f, y, wide, 24f), facts ?? "");
            Widgets.Label(new Rect(0f, y + 22f, wide, 24f), Coverage < 0.9999f
                ? "The part inside the white line becomes your world. Click the flat map to pick another. Seed: " + Seed : "Seed: " + Seed);
            GUI.color = Color.white;
            y = rect.height - 38f;
            float third = (wide - 20f) / 3f;
            if (Look.Button(new Rect(0f, y, third, 38f), Drawing.Current == null ? "Another planet" : "Drop the painting") && !busy)
            {
                if (Drawing.Current == null) page.Field("seedString").SetValue(GenText.RandomSeedString());
                Drawing.Current = null;
                Shaping.Side = null;
                changes++;
            }
            if (Look.Button(new Rect(third + 10f, y, third, 38f), "Paint the plates") && !busy) StartPainting();
            if (Look.Button(new Rect(wide - third, y, third, 38f), "Commit to this planet") && !busy && !failed) Commit();
        }

        private void NameSide(Rect frame)
        {
            var center = turn * middle;
            if (round && !Shown(center)) return;
            var at = round ? OnBall(center, frame) : Flat(center, frame);
            const string label = "Your world";
            var size = Text.CalcSize(label) + new Vector2(14f, 6f);
            var box = new Rect(Mathf.Clamp(at.x - size.x / 2f, frame.x, frame.xMax - size.x), Mathf.Clamp(at.y - size.y / 2f, frame.y, frame.yMax - size.y), size.x, size.y);
            Widgets.DrawBoxSolid(box, new Color(0f, 0f, 0f, 0.65f));
            var anchor = Text.Anchor;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(box, label);
            Text.Anchor = anchor;
        }

        // Arrows for the way the ground goes, on the sea floor as much as on land.
        private void DrawDrift(Rect frame)
        {
            if (Event.current.type != EventType.Repaint || at > plates.Span) return;
            int step = Mathf.Clamp(Mathf.RoundToInt(at), 0, plates.End);
            foreach (var arrow in plates.Flow(step, 190))
            {
                if (round && (!Shown(arrow.from) || !Shown(arrow.to))) continue;
                Vector2 a = round ? OnBall(arrow.from, frame) : Flat(arrow.from, frame), b = round ? OnBall(arrow.to, frame) : Flat(arrow.to, frame);
                if (Mathf.Abs(a.x - b.x) > frame.width / 2f) continue;
                var way = b - a;
                if (way.magnitude >= 4f && Mathf.Abs(arrow.from.y) < 0.97f) Arrow(a, b, 5f);
            }
        }

        public static void Arrow(Vector2 a, Vector2 b, float head = 8f)
        {
            Line(a, b);
            var side = (b - a).normalized * head;
            Line(b, b - side + new Vector2(-side.y, side.x) * 0.6f);
            Line(b, b - side - new Vector2(-side.y, side.x) * 0.6f);
        }

        private static void Line(Vector2 a, Vector2 b)
        {
            Widgets.DrawLine(a, b, new Color(0f, 0f, 0f, 0.6f), 4f);
            Widgets.DrawLine(a, b, Color.white, 2f);
        }

        private bool Shown(Vector3 p) => (Quaternion.Inverse(Seen) * p).z < -0.2f;

        private Vector2 OnBall(Vector3 p, Rect frame)
        {
            var q = Quaternion.Inverse(Seen) * p;
            float radius = Radius * frame.height / High;
            return new Vector2(frame.center.x + q.x * radius, frame.center.y - q.y * radius);
        }

        private static Vector2 Flat(Vector3 p, Rect frame) => new Vector2(
            frame.x + (Mathf.Atan2(p.x, -p.z) / Mathf.PI + 1f) / 2f * frame.width,
            frame.y + (0.5f - Mathf.Asin(Mathf.Clamp(p.y, -1f, 1f)) / Mathf.PI) * frame.height);
    }
}
