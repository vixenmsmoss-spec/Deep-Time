using System;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace DeepTime
{
    // Everything about the plates that can be set with a slider.
    public class Rules
    {
        public float land = 0.4f, speed = 1f, mountains = 1f, volcanoes = 1.2f, ride = 1f;
        public int continents = 6, oceans = 7, hotspots = 10;
        public int years = 100, small = 4;                                // millions of years, and the lands beside the great one
        public float lasting = 1f, wear = 1f, rivers = 1f, carving = 1f, coasts = 1f, rain = 1f, inland = 1f;

        public Rules Copy() => (Rules)MemberwiseClone();

        public void Take(Rules other)
        {
            var from = Read(other.Write());
            foreach (var field in typeof(Rules).GetFields()) field.SetValue(this, field.GetValue(from));
        }

        private float[] All => new[] { land, speed, mountains, volcanoes, ride, continents, oceans, hotspots, years, small, lasting, wear, rivers,
            carving, coasts, rain, inland };

        public string Write() => string.Join(",", All.Select(f => f.ToString("0.###", CultureInfo.InvariantCulture)));

        // Setups saved before there were as many sliders keep the usual setting for the rest.
        public static Rules Read(string text)
        {
            var f = new Rules().All;
            var given = text.Split(',').Select(p => float.Parse(p, CultureInfo.InvariantCulture)).ToArray();
            Array.Copy(given, f, Math.Min(given.Length, f.Length));
            int Whole(int i, int least, int most) => Mathf.Clamp(Mathf.RoundToInt(f[i]), least, most);
            return new Rules
            {
                land = Mathf.Clamp(f[0], 0.2f, 0.7f), speed = Mathf.Clamp(f[1], 0.4f, 1.6f), mountains = Mathf.Clamp(f[2], 0.4f, 1.6f),
                volcanoes = Mathf.Clamp(f[3], 0f, 2f), ride = Mathf.Clamp01(f[4]), continents = Whole(5, 2, 10), oceans = Whole(6, 0, 12),
                hotspots = Whole(7, 0, 25), years = Whole(8, 40, 400), small = Whole(9, 0, 8), lasting = Mathf.Clamp(f[10], 0.4f, 2f),
                wear = Mathf.Clamp(f[11], 0.2f, 2f), rivers = Mathf.Clamp(f[12], 0f, 2.5f), carving = Mathf.Clamp(f[13], 0f, 2f),
                coasts = Mathf.Clamp(f[14], 0f, 2f), rain = Mathf.Clamp(f[15], 0.4f, 1.8f), inland = Mathf.Clamp(f[16], 0f, 2f)
            };
        }
    }
}
