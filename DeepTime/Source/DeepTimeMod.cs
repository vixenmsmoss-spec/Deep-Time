using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace DeepTime
{
    public class DeepTimeSettings : ModSettings
    {
        public bool shape = true, simulator = true, film, place = true, story = true;
        public Rules rules = new Rules();
        public Vector2 window;        // how large the simulator was left

        public override void ExposeData()
        {
            Scribe_Values.Look(ref shape, "shape", true);
            Scribe_Values.Look(ref simulator, "simulator", true);
            Scribe_Values.Look(ref film, "film");
            Scribe_Values.Look(ref place, "place", true);
            Scribe_Values.Look(ref story, "story", true);
            Scribe_Values.Look(ref window, "window");
            string all = rules.Write();
            Scribe_Values.Look(ref all, "rules");
            if (Scribe.mode != LoadSaveMode.LoadingVars || all.NullOrEmpty()) return;
            try { rules = Rules.Read(all); }
            catch (Exception e) { Log.Warning("[Deep Time] The plate settings could not be read, so they are as at first: " + e.Message); }
        }
    }

    public class DeepTimeMod : Mod
    {
        public static DeepTimeSettings Settings;
        public static bool Chronicled;      // World Chronicle is there as well

        public DeepTimeMod(ModContentPack content) : base(content) => Settings = GetSettings<DeepTimeSettings>();

        private Vector2 scroll;

        public override string SettingsCategory() => "Deep Time";

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var list = new Listing_Standard();
            list.Begin(inRect);
            list.CheckboxLabeled("Moving plates shape the land of new worlds", ref Settings.shape,
                "Off: the game makes the land as it always did.");
            list.CheckboxLabeled("Start every new world in the planet simulator", ref Settings.simulator,
                "Nothing is generated until you commit to a planet. Off: the simulator only opens from its button.");
            list.CheckboxLabeled("Play the plates again on the finished planet", ref Settings.film,
                "Off: the plates only move in the planet simulator, and the finished world comes straight after it.");
            if (Chronicled)
            {
                list.CheckboxLabeled("Choose where each people begins", ref Settings.place);
                list.CheckboxLabeled("The chronicle opens with the ages before people", ref Settings.story);
            }
            list.Gap();
            list.Label("How the plates behave. The preview on the world creation page has the same sliders and shows what they do.");
            float top = list.CurHeight + 6f;
            list.End();
            Sliders.Scrolled(new Rect(inRect.x, inRect.y + top, Mathf.Min(460f, inRect.width), inRect.height - top), Settings.rules, false, ref scroll);
        }
    }

    [StaticConstructorOnStartup]
    public static class Startup
    {
        static Startup()
        {
            var harmony = new Harmony("moss.deeptime");
            Try("land", () => Shaping.Patch(harmony));
            Try("rivers", () => Rivers.Patch(harmony));
            Try("new pages", () => Pages.Patch(harmony));
            // A new world starts without the plates painted for the last one.
            Try("painted plates", () => harmony.Patch(AccessTools.Method(typeof(Page_CreateWorldParams), "Reset"),
                postfix: new HarmonyMethod(typeof(Startup), nameof(Forget))));
        }

        private static void Forget()
        {
            Drawing.Current = null;
            Shaping.Side = null;
            PlatePreview.Committed = null;
        }

        private static void Try(string what, Action action)
        {
            try { action(); }
            catch (Exception e) { Log.Error($"[Deep Time] The {what} could not be set up and will be missing.\n{e}"); }
        }
    }
}
