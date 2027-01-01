using System;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace DeepTime
{
    // The simulator opens from the world settings, and the film can follow them.
    public static class Pages
    {
        public static bool HideIcons;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(Page_CreateWorldParams), "PreOpen"),
                postfix: new HarmonyMethod(typeof(Pages), nameof(AddPages)));
            harmony.Patch(AccessTools.Method(typeof(Page_CreateWorldParams), "DoWindowContents"),
                postfix: new HarmonyMethod(typeof(Pages), nameof(AddButton)));
            harmony.Patch(AccessTools.Method(typeof(Page_CreateWorldParams), "CanDoNext"),
                prefix: new HarmonyMethod(typeof(PlatePreview), nameof(PlatePreview.Before)));
            var hide = new HarmonyMethod(typeof(Pages), nameof(ShowIcons));
            harmony.Patch(AccessTools.Method(typeof(ExpandableWorldObjectsUtility), "ExpandableWorldObjectsOnGUI"), prefix: hide);
            harmony.Patch(AccessTools.Method(typeof(ExpandableLandmarksUtility), "ExpandableLandmarksOnGUI"), prefix: hide);
        }

        public static bool ShowIcons() => !HideIcons;

        public static void AddPages(Page_CreateWorldParams __instance)
        {
            FilmPage.Watched = null;
            if (__instance.next == null || __instance.next is FilmPage) return;
            // Back from the page after it goes to the settings, not through the film again.
            __instance.next = new FilmPage { prev = __instance, next = __instance.next };
        }

        // Turned off by an add-on that puts the button in a row of its own.
        public static bool OwnButton = true;

        public static void AddButton(Page_CreateWorldParams __instance, Rect __0)
        {
            if (OwnButton && Look.Button(new Rect(__0.xMax - 150f, __0.y + 4f, 150f, 30f), "Planet simulator")) OpenSimulator(__instance);
        }

        public static void OpenSimulator(Page_CreateWorldParams page)
        {
            if (DeepTimeMod.Settings.shape) Find.WindowStack.Add(new PlatePreview(page));
            else Messages.Message("Moving plates are turned off in Deep Time's settings.", MessageTypeDefOf.RejectInput, false);
        }

        // Windows of add-ons that show the planet.
        public static Func<Window, bool> OnPlanet = w => false;

        // The next page may want the planet too, so it is only put away when nothing uses it.
        public static void PutPlanetAway()
        {
            foreach (var window in Find.WindowStack.Windows)
                if (window is Page_SelectStartingSite || OnPlanet(window)) return;
            if (Find.World != null) Find.World.renderer.wantedMode = WorldRenderMode.None;
        }
    }

    public abstract class PlanetPage : Page
    {
        protected PlanetPage()
        {
            absorbInputAroundWindow = false;
            preventCameraMotion = false;
            forcePause = true;
        }

        protected void Skip()
        {
            Close(false);
            if (next != null) Find.WindowStack.Add(next);
        }

        protected static void ShowPlanet()
        {
            Find.World.renderer.wantedMode = WorldRenderMode.Planet;
            Find.WorldInterface.Reset();
            Find.WorldInterface.SelectedTile = PlanetTile.Invalid;
            Find.WorldSelector.ClearSelection();
            // Layered Atmosphere and Orbit hides every planet until one of its layers is chosen.
            Find.WorldSelector.SelectedLayer = Find.WorldGrid.Surface;
        }
    }
}
