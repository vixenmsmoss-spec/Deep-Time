using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using WorldChronicle;

namespace DeepTime
{
    // What Deep Time adds to World Chronicle. Only loaded when both are there.
    [StaticConstructorOnStartup]
    public static class ChronicleLink
    {
        static ChronicleLink()
        {
            DeepTimeMod.Chronicled = true;
            try
            {
                new Harmony("moss.deeptime.chronicle").Patch(AccessTools.Method(typeof(Page_CreateWorldParams), "PreOpen"),
                    postfix: new HarmonyMethod(typeof(ChronicleLink), nameof(AddPlacing)) { after = new[] { "moss.deeptime" } });
            }
            catch (Exception e) { Log.Error("[Deep Time] Peoples cannot be placed by hand: " + e); }
            FilmPage.BeforeFilm = Aside.Take;
            Pages.OnPlanet = window => window is PlacingPage || window is ChronicleWindow;
            Pages.OwnButton = false;
            HistoryComponent.Prologue = Story.Prologue;
            MenuPatches.WorldButtons.Add(new KeyValuePair<string, Action<Page_CreateWorldParams>>("Planet simulator", Pages.OpenSimulator));
            Setups.Extras.Add(new Setups.Extra
            {
                key = "rules", write = () => DeepTimeMod.Settings.rules.Write(), read = text => DeepTimeMod.Settings.rules = Rules.Read(text)
            });
            // From setups saved before there were more sliders than this one.
            Setups.Extras.Add(new Setups.Extra
            {
                key = "land", write = () => null, read = text => DeepTimeMod.Settings.rules.land = float.Parse(text, CultureInfo.InvariantCulture)
            });
            Setups.Extras.Add(new Setups.Extra { key = "placed", write = PlacingPage.WriteChosen, read = PlacingPage.ReadChosen, clear = PlacingPage.ClearChosen });
            Setups.Extras.Add(new Setups.Extra
            {
                key = "plates", write = () => Drawing.Current?.Write(), read = text => Drawing.Current = Drawing.Read(text),
                clear = () => Drawing.Current = null
            });
            Setups.Extras.Add(new Setups.Extra
            {
                key = "side", write = () => Shaping.Side is Vector3 s ? s.x.ToString(CultureInfo.InvariantCulture) + "," + s.z.ToString(CultureInfo.InvariantCulture) : null,
                read = text =>
                {
                    var f = text.Split(',');
                    Shaping.Side = new Vector3(float.Parse(f[0], CultureInfo.InvariantCulture), 0f, float.Parse(f[1], CultureInfo.InvariantCulture));
                },
                clear = () => Shaping.Side = null
            });
        }


        // Right before the history.
        public static void AddPlacing(Page_CreateWorldParams __instance)
        {
            Page before = __instance;
            while (before.next != null && !(before.next is HistoryPage))
            {
                if (before.next is PlacingPage) return;
                before = before.next;
            }
            if (before.next == null) return;
            var history = before.next;
            // Back from it skips the film.
            var placing = new PlacingPage { prev = before is FilmPage ? __instance : before, next = history };
            before.next = placing;
            history.prev = placing;
        }
    }
}
