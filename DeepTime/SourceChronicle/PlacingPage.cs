using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using WorldChronicle;

namespace DeepTime
{
    // An empty world and a tray of peoples. Each is dragged from the tray to where its first town will stand,
    // and can be picked up again. World Chronicle founds the other towns around it.
    public class PlacingPage : PlanetPage
    {
        private class Start
        {
            public Faction faction;
            public Settlement town;
            public string key;
            public bool placed;
        }

        private const float Row = 44f, Marker = 34f, Apart = 6f;

        private readonly List<Start> starts = new List<Start>();

        // Kept until the world changes, so stepping back from the history does not lose the choices.
        private static readonly Dictionary<string, int> chosen = new Dictionary<string, int>();
        private static string chosenFor;

        public static string WriteChosen() => chosenFor == null || chosen.Count == 0 ? null
            : chosenFor + "|" + string.Join(",", chosen.Select(c => c.Key + ":" + c.Value));

        public static void ClearChosen()
        {
            chosen.Clear();
            chosenFor = null;
        }

        public static void ReadChosen(string text)
        {
            int cut = text.LastIndexOf('|');
            chosen.Clear();
            chosenFor = text.Substring(0, cut);
            foreach (var part in text.Substring(cut + 1).Split(','))
            {
                int colon = part.LastIndexOf(':');
                chosen[part.Substring(0, colon)] = int.Parse(part.Substring(colon + 1));
            }
        }

        private Start held;
        private PlanetTile heldFrom = PlanetTile.Invalid;
        private Vector2 pressedAt, scroll;
        private bool open, redraw;
        private float redrawAt;

        private PlanetTile over = PlanetTile.Invalid, judged = PlanetTile.Invalid;
        private Start judgedFor;
        private bool fits;
        private string verdict = "";

        public override Vector2 InitialSize => new Vector2(330f, Mathf.Clamp(starts.Count * Row + 276f, 360f, UI.screenHeight - 190f));

        protected override void SetInitialSizeAndPosition() =>
            windowRect = new Rect(UI.screenWidth - InitialSize.x - 10f, 10f, InitialSize.x, InitialSize.y);

        public override void PostOpen()
        {
            base.PostOpen();
            if (!DeepTimeMod.Settings.place || !Aside.Allowed)
            {
                Aside.GiveBack();
                Skip();
                return;
            }
            Aside.Take();
            starts.Clear();
            var counts = new Dictionary<string, int>();
            foreach (var faction in HistoryComponent.Factions())
            {
                var town = Aside.Towns.FirstOrDefault(s => s.Faction == faction);
                if (town == null) continue;
                counts.TryGetValue(faction.def.defName, out int number);
                counts[faction.def.defName] = number + 1;
                starts.Add(new Start { faction = faction, town = town, key = faction.def.defName + "#" + number });
            }
            if (starts.Count == 0)
            {
                Aside.GiveBack();
                Skip();
                return;
            }
            open = true;
            Pages.HideIcons = true;
            SetInitialSizeAndPosition();
            ShowPlanet();

            string key = Find.World.info.seedString + "|" + Find.World.info.planetCoverage;
            if (chosenFor != key)
            {
                chosen.Clear();
                chosenFor = key;
            }
            foreach (var start in starts)
            {
                if (!chosen.TryGetValue(start.key, out int id)) continue;
                var tile = new PlanetTile(id, Find.WorldGrid.Surface);
                if (Judge(start, tile, out _)) Put(start, tile);
            }
        }

        public override void PostClose()
        {
            base.PostClose();
            if (open) Leave();
        }

        private void Leave()
        {
            if (!open) return;
            if (held != null) Return();
            open = false;
            Pages.HideIcons = false;
            Find.WorldInterface.SelectedTile = PlanetTile.Invalid;
        }

        protected override void DoNext()
        {
            Scatter();
            Leave();
            // The history reads the towns to know what to found, so they have to be back before it opens.
            Aside.GiveBack();
            base.DoNext();
        }

        protected override void DoBack()
        {
            Leave();
            foreach (var start in starts) Lift(start);
            Find.World.renderer.wantedMode = WorldRenderMode.None;
            base.DoBack();
        }

        private void Put(Start start, PlanetTile tile)
        {
            start.town.Tile = tile;
            Find.WorldObjects.Add(start.town);
            start.placed = true;
            redraw = true;
        }

        private void Lift(Start start)
        {
            if (!start.placed) return;
            Find.WorldObjects.Remove(start.town);
            start.placed = false;
            redraw = true;
        }

        private bool Judge(Start start, PlanetTile tile, out string why)
        {
            why = "";
            if (!tile.Valid || tile.Layer != Find.WorldGrid.Surface) return false;
            var land = Find.WorldGrid[tile];
            var said = new StringBuilder();
            if (!TileFinder.IsValidTileForNewSettlement(tile, said))
            {
                why = said.Length > 0 ? said.ToString() : land.elevation <= 0f ? "Open sea" : "No town can stand here";
                return false;
            }
            foreach (var other in starts)
                if (other != start && other.placed && Find.WorldGrid.ApproxDistanceInTiles(other.town.Tile, tile) < Apart)
                {
                    why = "Too close to " + other.faction.Name;
                    return false;
                }
            why = land.PrimaryBiome.LabelCap + ", " + land.temperature.ToStringTemperature("F0");
            return true;
        }

        // Everyone still in the tray gets a place of their own, well away from the rest, in country they can live in.
        // Those hardest to please choose first, as Factions Redistributed does it.
        private void Scatter()
        {
            var waiting = starts.Where(s => !s.placed && s != held).Select(s => (start: s, likes: Likes.For(s.faction.def)))
                .OrderBy(s => s.likes.Known ? s.likes.Range : 2000f).ToList();
            if (waiting.Count == 0) return;
            var surface = Find.WorldGrid.Surface;
            var land = new List<PlanetTile>();
            for (int i = 0; i < surface.TilesCount; i++)
            {
                var tile = surface[i];
                if (!tile.WaterCovered && tile.PrimaryBiome != null && tile.PrimaryBiome.canBuildBase && tile.PrimaryBiome.implemented
                    && tile.hilliness != Hilliness.Impassable && tile.PrimaryBiome.settlementSelectionWeight > 0f) land.Add(new PlanetTile(i, surface));
            }
            if (land.Count == 0) return;
            foreach (var (start, likes) in waiting)
            {
                var best = PlanetTile.Invalid;
                // Country it loves, then country it can stand all year, then anywhere mild enough on average, then anywhere.
                for (int ease = likes.Known ? 0 : 3; ease < 4 && !best.Valid; ease++) best = Seek(start, likes, land, ease);
                if (!best.Valid) continue;
                Put(start, best);
                chosen[start.key] = best.tileId;
            }
        }

        private PlanetTile Seek(Start start, Likes likes, List<PlanetTile> land, int ease)
        {
            var best = PlanetTile.Invalid;
            float top = 0f;
            var winter = start.faction.def.minSettlementTemperatureChanceCurve;
            for (int tries = 0, found = 0; tries < 6000 && found < 14; tries++)
            {
                var tile = land.RandomElement();
                var there = Find.WorldGrid[tile];
                if (ease < 3 && !likes.Allows(there) || ease == 0 && !likes.Prefers(there.PrimaryBiome) || ease < 2 && !likes.Suits(tile)) continue;
                float wish = there.PrimaryBiome.settlementSelectionWeight;
                // The game's own idea of who can bear the cold counts where nothing better is known.
                if (!likes.Known && winter != null) wish *= winter.Evaluate(Climate.Of(tile).x);
                if (wish <= 0f || Rand.Value > wish || !Judge(start, tile, out _)) continue;
                found++;
                float near = starts.Where(s => s.placed).Select(s => Find.WorldGrid.ApproxDistanceInTiles(s.town.Tile, tile))
                    .DefaultIfEmpty(1000f).Min();
                float score = near * likes.Comfort(tile);
                if (score <= top) continue;
                top = score;
                best = tile;
            }
            return best;
        }

        private void Hold(Start start)
        {
            held = start;
            heldFrom = start.placed ? start.town.Tile : PlanetTile.Invalid;
            pressedAt = UI.MousePositionOnUIInverted;
            judged = PlanetTile.Invalid;
            Lift(start);
            Find.WorldSelector.ClearSelection();
            Find.WorldInterface.SelectedTile = PlanetTile.Invalid;
        }

        private void Return()
        {
            if (heldFrom.Valid) Put(held, heldFrom);
            held = null;
        }

        private void Drop()
        {
            bool moved = (UI.MousePositionOnUIInverted - pressedAt).magnitude > 6f;
            if (!moved)
            {
                // A plain click shows where the people begins.
                if (heldFrom.Valid) Find.WorldCameraDriver.JumpTo(heldFrom);
                Return();
                return;
            }
            if (windowRect.Contains(UI.MousePositionOnUIInverted))
            {
                chosen.Remove(held.key);
                held = null;
                return;
            }
            if (Judge(held, over, out string why))
            {
                Put(held, over);
                chosen[held.key] = over.tileId;
                held = null;
                return;
            }
            if (why.Length > 0) Messages.Message(held.faction.Name + ": " + why + ".", MessageTypeDefOf.RejectInput, false);
            Return();
        }

        public override void WindowUpdate()
        {
            base.WindowUpdate();
            if (!open) return;
            // The land each people claims is redrawn after a change, but not more than once a second.
            if (redraw && Time.realtimeSinceStartup > redrawAt)
            {
                redraw = false;
                redrawAt = Time.realtimeSinceStartup + 1.1f;
                Borders.Refresh();
            }
            if (held == null) return;
            over = windowRect.Contains(UI.MousePositionOnUIInverted) ? PlanetTile.Invalid : GenWorld.MouseTile();
            if (over != judged || judgedFor != held)
            {
                judged = over;
                judgedFor = held;
                fits = Judge(held, over, out verdict);
            }
            if (over.Valid && over.Layer == Find.WorldGrid.Surface)
                WorldRendererUtility.DrawQuadTangentialToPlanet(Find.WorldGrid.GetTileCenter(over), 0.9f * Find.WorldGrid.AverageTileSize, 0.05f,
                    fits ? WorldMaterials.SelectedTile : WorldMaterials.MouseTile);
            if (!Input.GetMouseButton(0)) Drop();
        }

        private static bool OnScreen(Settlement town, out Vector2 at)
        {
            var place = Find.WorldGrid.GetTileCenter(town.Tile);
            at = GenWorldUI.WorldToUIPosition(place);
            return !WorldRendererUtility.HiddenBehindTerrainNow(place);
        }

        // The markers lie outside the window, on the planet itself.
        public override void ExtraOnGUI()
        {
            base.ExtraOnGUI();
            if (!open) return;
            var mouse = UI.MousePositionOnUIInverted;
            if (held == null && Event.current.type == EventType.MouseDown && Event.current.button == 0 && !windowRect.Contains(mouse))
            {
                var near = starts.Where(s => s.placed && OnScreen(s.town, out var at) && (at - mouse).magnitude < Marker * 0.6f)
                    .OrderBy(s => { OnScreen(s.town, out var at); return (at - mouse).magnitude; }).FirstOrDefault();
                if (near != null)
                {
                    Hold(near);
                    Event.current.Use();
                }
            }
            if (Event.current.type != EventType.Repaint) return;
            foreach (var start in starts)
                if (start.placed && OnScreen(start.town, out var at)) Mark(start, at, start.faction.Name, Color.white);
            if (held == null || (mouse - pressedAt).magnitude <= 6f) return;
            bool home = windowRect.Contains(mouse);
            Mark(held, mouse, home ? "Back to the list" : verdict.Length > 0 ? verdict : held.faction.Name,
                home || !over.Valid ? Color.white : fits ? new Color(0.6f, 0.95f, 0.6f) : new Color(1f, 0.55f, 0.45f));
        }

        private static void Mark(Start start, Vector2 at, string text, Color color)
        {
            var icon = new Rect(at.x - Marker / 2f, at.y - Marker / 2f, Marker, Marker);
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(icon.ExpandedBy(3f), BaseContent.WhiteTex);
            GUI.color = start.faction.Color;
            GUI.DrawTexture(icon, start.faction.def.FactionIcon);
            var font = Text.Font;
            var anchor = Text.Anchor;
            var wrap = Text.WordWrap;
            Text.Font = GameFont.Small;
            Text.WordWrap = false;
            Text.Anchor = TextAnchor.MiddleCenter;
            float width = Text.CalcSize(text).x + 12f;
            var label = new Rect(at.x - width / 2f, icon.yMax + 4f, width, 22f);
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(label, BaseContent.WhiteTex);
            GUI.color = color;
            Widgets.Label(label, text);
            GUI.color = Color.white;
            Text.Font = font;
            Text.Anchor = anchor;
            Text.WordWrap = wrap;
        }

        public override void DoWindowContents(Rect rect)
        {
            if (!open) return;
            Widgets.DrawBoxSolid(rect, Look.Window);
            var inner = rect.ContractedBy(4f);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inner.x, inner.y, inner.width, 32f), "Where the peoples begin");
            Text.Font = GameFont.Small;
            GUI.color = Look.Faint;
            int left = starts.Count(s => !s.placed);
            Widgets.Label(new Rect(inner.x, inner.y + 34f, inner.width, 46f), left == 0
                ? "Everyone has a place. Drag a people on the planet to move it."
                : "Drag each people onto the planet. " + left + " left. Drag one back here to take it off.");
            GUI.color = Color.white;

            var list = new Rect(inner.x, inner.y + 84f, inner.width, inner.height - 84f - 120f);
            Widgets.DrawBoxSolid(list, Look.Panel);
            var view = new Rect(0f, 0f, list.width - 18f, starts.Count * Row);
            Widgets.BeginScrollView(list, ref scroll, view);
            for (int i = 0; i < starts.Count; i++) DrawRow(starts[i], new Rect(2f, i * Row + 2f, view.width - 4f, Row - 4f));
            Widgets.EndScrollView();

            float y = inner.yMax - 114f, half = inner.width / 2f - 3f;
            if (Look.Button(new Rect(inner.x, y, half, 34f), "Place the rest")) Scatter();
            if (Look.Button(new Rect(inner.xMax - half, y, half, 34f), "Take all off"))
            {
                foreach (var start in starts) Lift(start);
                chosen.Clear();
            }
            y += 38f;
            if (Look.Button(new Rect(inner.x, y, inner.width, 34f), "Save this setup")) Find.WindowStack.Add(new SetupWindow(null));
            y = inner.yMax - 36f;
            if (Look.Button(new Rect(inner.x, y, half, 36f), "Back".Translate()) && CanDoBack()) DoBack();
            else if (Look.Button(new Rect(inner.xMax - half, y, half, 36f), "Watch the history") && CanDoNext()) DoNext();
        }

        private void DrawRow(Start start, Rect row)
        {
            Widgets.DrawBoxSolid(row, start == held ? Look.Selected : Look.Well);
            Widgets.DrawHighlightIfMouseover(row);
            var tint = start.faction.Color;
            tint.a = start.placed ? 0.45f : 1f;
            GUI.color = tint;
            GUI.DrawTexture(new Rect(row.x + 4f, row.y + 4f, 32f, 32f), start.faction.def.FactionIcon);
            var anchor = Text.Anchor;
            var wrap = Text.WordWrap;
            Text.Anchor = TextAnchor.MiddleLeft;
            Text.WordWrap = false;
            float width = row.width - 46f - (start.placed ? 58f : 0f);
            GUI.color = start.placed ? Look.Faint : Look.Text;
            Widgets.Label(new Rect(row.x + 44f, row.y, width, row.height), start.faction.Name.Truncate(width));
            if (start.placed)
            {
                GUI.color = Look.Heading;
                Widgets.Label(new Rect(row.xMax - 54f, row.y, 52f, row.height), "Placed");
            }
            GUI.color = Color.white;
            Text.Anchor = anchor;
            Text.WordWrap = wrap;
            TooltipHandler.TipRegion(row, start.faction.Name + "\n" + start.faction.def.LabelCap);
            if (held == null && Event.current.type == EventType.MouseDown && Event.current.button == 0 && Mouse.IsOver(row))
            {
                Hold(start);
                Event.current.Use();
            }
        }
    }
}
