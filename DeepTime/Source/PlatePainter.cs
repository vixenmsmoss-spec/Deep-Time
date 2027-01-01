using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using Verse;

namespace DeepTime
{
    // The painting half of the preview: the world as it was at the very start, to be changed by hand.
    public partial class PlatePreview
    {
        private enum Tool { Plate, Land, Sea, Way, Spot }

        private static readonly string[] ToolNames = { "Plate", "Land", "Sea", "Direction", "Hot spot" };

        private static readonly string[] Hints =
        {
            "Paint with the chosen plate. Right-click the map to pick up the plate under the mouse.",
            "Paint continents. Land is light and never sinks under sea floor.",
            "Paint sea floor. It is heavy, and sinks where it meets land.",
            "Drag on a plate to send it that way. A longer arrow is faster. Right-click lets it drift by itself again.",
            "Click to put a hot spot that builds islands, or click one to take it away."
        };

        private const int Undos = 20;

        // Goes up with every change that needs the plates worked out again.
        private int changes;

        private bool painting, touched, repaint;
        private Drawing draft;
        private readonly List<Drawing> earlier = new List<Drawing>();
        private Tool tool;
        private int chosen;
        private float size = 12f, repaintAt, countedAt = -1f;
        private string counts = "";
        private Vector3? last, arrow;
        private int arrowOf;
        private Noise ragged;

        private void StartPainting()
        {
            draft = Drawing.From(plates);
            earlier.Clear();
            chosen = 0;
            touched = false;
            painting = true;
            repaint = true;
            last = arrow = null;
            ragged = new Noise(GenText.StableStringHash(Seed) + 97);
        }

        private void StopPainting()
        {
            painting = false;
            draft = null;
            drawn = -1f;
        }

        private void Remember()
        {
            earlier.Add(draft.Copy());
            if (earlier.Count > Undos) earlier.RemoveAt(0);
            touched = true;
        }

        private void PaintUpdate()
        {
            if (!repaint || Time.realtimeSinceStartup < repaintAt) return;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            repaint = false;
            PaintDraft();
            // Leaves the game as much time as the painting took.
            repaintAt = Time.realtimeSinceStartup + watch.ElapsedMilliseconds / 1000f;
        }

        private void PaintDraft()
        {
            FindCells();
            var globe = Globe.Get;
            var plate = draft.plate;
            var dry = draft.land;
            Color ground = new Color(0.86f, 0.84f, 0.7f), sea = new Color(0.04f, 0.08f, 0.17f);
            Parallel.For(0, High, y =>
            {
                for (int x = 0; x < Wide; x++)
                {
                    int i = y * Wide + x, c = cells[i];
                    var color = Color.Lerp(dry[c] ? ground : sea, Hue(plate[c]), dry[c] ? 0.5f : 0.34f);
                    if (x > 0 && plate[cells[i - 1]] != plate[c] || y > 0 && plate[cells[i - Wide]] != plate[c]) color = Color.white;
                    color.a = 1f;
                    pixels[i] = color;
                }
            });
            ShowPixels();
        }

        private static Vector3 Under(Rect frame)
        {
            var mouse = Event.current.mousePosition;
            float x = (mouse.x - frame.x) / frame.width * Wide, y = (1f - (mouse.y - frame.y) / frame.height) * High;
            return Place(Mathf.Clamp(x, 0f, Wide - 1f), Mathf.Clamp(y, 0f, High - 1f));
        }

        private void PaintWindow(Rect rect, Rect frame)
        {
            if (map != null) GUI.DrawTexture(frame, map);
            Handle(frame);
            if (Event.current.type == EventType.Repaint) Marks(frame);

            Widgets.Label(new Rect(wide + 20f, 38f, rect.width - wide - 20f, 260f), "Lay out the world as it was at the very start.\n\n"
                + "Light is land and dark is sea. White lines are the edges of the plates.\n\nPlates without an arrow go where the forces take them.");
            float y = frame.yMax + 8f, each = (wide - 4f * 6f) / 5f;
            for (int i = 0; i < ToolNames.Length; i++)
                if (Look.Button(new Rect(i * (each + 6f), y, each, 30f), ToolNames[i], tool == (Tool)i)) tool = (Tool)i;
            y += 36f;
            GUI.color = Look.Faint;
            Widgets.Label(new Rect(0f, y, wide, 24f), Hints[(int)tool]);
            GUI.color = Color.white;
            y += 26f;
            Palette(new Rect(0f, y, wide, 30f));
            y += 36f;
            if (tool <= Tool.Sea)
                size = Widgets.HorizontalSlider(new Rect(0f, y, 300f, 34f), size, 2f, 40f, false, "Brush: " + (size * 111f).ToString("N0") + " km", null, null, 1f);
            if (countedAt != repaintAt)
            {
                countedAt = repaintAt;
                counts = Enumerable.Range(0, draft.spins.Count).Count(p => draft.Ocean(p)) + " ocean plates, " + draft.LandShare.ToStringPercent() + " land";
            }
            Widgets.Label(new Rect(320f, y + 6f, 240f, 24f), counts);
            var split = new Rect(wide - 150f, y, 150f, 30f);
            TooltipHandler.TipRegion(split, "Cuts new plates out of the open sea. They carry no land, so they are light on their feet and dive under the continents.");
            if (Look.Button(split, "Add ocean plates"))
            {
                Remember();
                if (draft.SplitSea(4) == 0)
                    Messages.Message("There is no open sea left that is wide enough.", RimWorld.MessageTypeDefOf.RejectInput, false);
                repaint = true;
            }

            y = rect.height - 38f;
            float part = (wide - 30f) / 4f;
            if (Look.Button(new Rect(0f, y, part, 38f), "Cancel"))
            {
                StopPainting();
                return;
            }
            if (Look.Button(new Rect(part + 10f, y, part, 38f), "Clear all"))
            {
                Remember();
                for (int c = 0; c < draft.plate.Length; c++)
                {
                    draft.plate[c] = 0;
                    draft.land[c] = false;
                }
                draft.spins = new List<Vector3> { Vector3.zero };
                draft.held = new List<bool> { false };
                draft.hotspots.Clear();
                chosen = 0;
                repaint = true;
            }
            if (Look.Button(new Rect(2f * (part + 10f), y, part, 38f), "Undo") && earlier.Count > 0)
            {
                draft = earlier[earlier.Count - 1];
                earlier.RemoveAt(earlier.Count - 1);
                chosen = Mathf.Min(chosen, draft.spins.Count - 1);
                repaint = true;
            }
            if (Look.Button(new Rect(3f * (part + 10f), y, part, 38f), "Set it moving")) Finish();
        }

        private void Finish()
        {
            draft.Tidy();
            string wrong = draft.LandShare < 0.05f ? "There is too little land. Paint at least a twentieth of the globe."
                : draft.LandShare > 0.85f ? "There is too little sea. Leave at least a seventh of the globe."
                : draft.plate.Distinct().Count() < 2 ? "There is only one plate. Nothing can move with fewer than two." : null;
            if (wrong != null)
            {
                Messages.Message(wrong, RimWorld.MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (touched)
            {
                Drawing.Current = draft;
                changes++;
            }
            StopPainting();
        }

        private void Palette(Rect row)
        {
            float x = row.x;
            for (int i = 0; i < draft.spins.Count; i++)
            {
                var box = new Rect(x, row.y, 26f, 26f);
                if (i == chosen) Widgets.DrawBoxSolid(box.ExpandedBy(2f), Color.white);
                Widgets.DrawBoxSolid(box, Hue(i));
                if (Widgets.ButtonInvisible(box))
                {
                    chosen = i;
                    tool = Tool.Plate;
                }
                x += 29f;
            }
            if (x + 26f > row.xMax || !Look.Button(new Rect(x, row.y, 26f, 26f), "+")) return;
            int made = draft.Add();
            if (made < 0) return;
            chosen = made;
            tool = Tool.Plate;
        }

        private void Handle(Rect frame)
        {
            var now = Event.current;
            if (now.rawType == EventType.MouseUp)
            {
                if (arrow is Vector3 from)
                {
                    Remember();
                    draft.Push(arrowOf, from, Under(frame));
                }
                last = arrow = null;
                return;
            }
            bool down = now.type == EventType.MouseDown && Mouse.IsOver(frame), drag = now.type == EventType.MouseDrag && last != null;
            if (!down && !drag) return;
            var at = Under(frame);
            int cell = Globe.Get.Nearest(at);
            if (down && now.button == 1)
            {
                if (tool == Tool.Way)
                {
                    Remember();
                    draft.Push(draft.plate[cell], at, at);
                }
                else chosen = draft.plate[cell];
            }
            else if (now.button == 0)
            {
                if (tool <= Tool.Sea)
                {
                    if (down) Remember();
                    Stroke(last ?? at, at);
                    last = at;
                }
                else if (down && tool == Tool.Way)
                {
                    arrow = at;
                    arrowOf = draft.plate[cell];
                }
                else if (down && tool == Tool.Spot)
                {
                    Remember();
                    if (draft.hotspots.RemoveAll(h => Vector3.Angle(h, at) < 4f) == 0) draft.hotspots.Add(at);
                }
            }
            now.Use();
        }

        private void Stroke(Vector3 from, Vector3 to)
        {
            int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Angle(from, to) / Mathf.Max(1f, size * 0.5f)), 1, 40);
            for (int i = 1; i <= steps; i++)
                draft.Brush(Vector3.Slerp(from, to, i / (float)steps), size, ragged, c =>
                {
                    if (tool == Tool.Plate) draft.plate[c] = (byte)chosen;
                    else draft.land[c] = tool == Tool.Land;
                });
            repaint = true;
        }

        private void Marks(Rect frame)
        {
            for (int i = 0; i < draft.spins.Count; i++)
            {
                if (!draft.held[i] || arrow != null && arrowOf == i) continue;
                var from = draft.Middle(i);
                float pace = draft.spins[i].magnitude;
                if (from == Vector3.zero || pace < 0.001f) continue;
                Between(from, Quaternion.AngleAxis(pace * 20f, draft.spins[i] / pace) * from, frame);
            }
            if (arrow is Vector3 start) Between(start, Under(frame), frame);
            foreach (var spot in draft.hotspots)
            {
                var at = Flat(spot, frame);
                Widgets.DrawBoxSolid(new Rect(at.x - 5f, at.y - 5f, 10f, 10f), Color.black);
                Widgets.DrawBoxSolid(new Rect(at.x - 3f, at.y - 3f, 6f, 6f), new Color(1f, 0.45f, 0.15f));
            }
            if (tool > Tool.Sea || !Mouse.IsOver(frame)) return;
            // How far the brush reaches, which on a flat map is wider near the poles.
            var middleOf = Under(frame);
            var side = Vector3.Cross(middleOf, Mathf.Abs(middleOf.y) > 0.99f ? Vector3.right : Vector3.up).normalized;
            var edgeOf = Quaternion.AngleAxis(size, side) * middleOf;
            var before = Flat(edgeOf, frame);
            for (int i = 1; i <= 32; i++)
            {
                var next = Flat(Quaternion.AngleAxis(i * 11.25f, middleOf) * edgeOf, frame);
                if (Mathf.Abs(next.x - before.x) < frame.width / 2f) Widgets.DrawLine(before, next, Color.white, 1.5f);
                before = next;
            }
        }

        private static void Between(Vector3 from, Vector3 to, Rect frame)
        {
            Vector2 a = Flat(from, frame), b = Flat(to, frame);
            if (Mathf.Abs(a.x - b.x) > frame.width / 2f) b.x += b.x < a.x ? frame.width : -frame.width;
            b.x = Mathf.Clamp(b.x, frame.x, frame.xMax);
            if ((b - a).magnitude > 3f) Arrow(a, b);
        }
    }
}
