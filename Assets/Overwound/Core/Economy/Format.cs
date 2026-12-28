using System;
using System.Globalization;

namespace Overwound.Core
{
    /// <summary>Numbers as the player reads them. The letters match the ones on the counter's last wheel.</summary>
    public static class Format
    {
        static readonly string[] Suffix = { "", "K", "M", "B", "T", "a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k" };

        public static string Number(double v)
        {
            if (double.IsNaN(v)) return "0";
            if (v < 0) return "-" + Number(-v);
            if (v < 10 && v != Math.Floor(v)) return (Math.Floor(v * 10) / 10).ToString("0.#", CultureInfo.InvariantCulture);
            if (v < 1000) return Math.Floor(v).ToString("0", CultureInfo.InvariantCulture);
            int g = 0;
            while (v >= 1000 && g < Suffix.Length - 1) { v /= 1000; g++; }
            // Truncate, so a price never looks affordable a moment too early.
            string f = v < 10 ? "0.00" : v < 100 ? "0.0" : "0"; double k = v < 10 ? 100 : v < 100 ? 10 : 1;
            return (Math.Floor(v * k + 1e-9) / k).ToString(f, CultureInfo.InvariantCulture) + Suffix[g];
        }

        /// <summary>A price: rounded up, for the same reason.</summary>
        public static string Price(double v)
        {
            v = Math.Ceiling(v - 1e-9);
            if (v < 1000) return Number(v);
            double g = Math.Pow(1000, Math.Floor(Math.Log10(v) / 3 + 1e-12)), m = v / g, k = m < 10 ? 100 : m < 100 ? 10 : 1;
            return Number(Math.Ceiling(m * k - 1e-9) / k * g * (1 + 1e-12));
        }

        public static string Duration(double seconds)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, Math.Min(seconds, 1e8)));
            if (t.TotalHours >= 1) return t.Minutes == 0 ? $"{(int)t.TotalHours} h" : $"{(int)t.TotalHours} h {t.Minutes} min";
            return t.TotalMinutes >= 1 ? $"{t.Minutes} min" : $"{t.Seconds} s";
        }
    }

    public sealed class CatalogItem
    {
        public string Id, Name; public int Tier; public double Needs;
        public string Requirement(Balance b) => Needs <= 0 ? "" : $"{Format.Number(Needs)} {b.tiers[Tier].currency}";
    }

    /// <summary>Looks and sounds earned by playing. Reaching the amount unlocks an item for good and spends nothing, so a look never costs power.</summary>
    public static class Catalog
    {
        public static readonly CatalogItem[] Faceplates = { I("walnut", "Walnut", 0, 0), I("aluminium", "Brushed Aluminium", 0, 12), I("ivory", "Ivory", 0, 25), I("midnight", "Midnight Matte", 1, 8) };
        public static readonly CatalogItem[] Kits = { I("studio", "Woodblock & Sub-Kick", 0, 0), I("modular", "Modular Synth", 0, 15), I("glass", "Glass & Ceramic", 0, 20), I("mellotron", "Tape Mellotron", 1, 4) };
        public static readonly CatalogItem[] Themes = { I("ribbon", "Amber Ribbon", 0, 0), I("cyan", "Cyan Waterfall", 0, 5), I("contour", "Contour Wireframe", 1, 2) };
        static CatalogItem I(string id, string n, int tier, double needs) => new CatalogItem { Id = id, Name = n, Tier = tier, Needs = needs };

        public static bool Owned(GameState s, CatalogItem i) => i.Needs <= 0 || s.Owned.Contains(i.Id);

        static readonly CatalogItem[][] Groups = { Faceplates, Kits, Themes };

        public static CatalogItem Next(GameState s, int tier)
        {
            CatalogItem next = null;
            foreach (var group in Groups)
                foreach (var item in group)
                    if (item.Tier == tier && !Owned(s, item) && (next == null || item.Needs < next.Needs))
                        next = item;
            return next;
        }

        /// <summary>Adds everything the current holdings have earned. Returns the last new one, if any.</summary>
        public static CatalogItem Grant(GameState s)
        {
            CatalogItem fresh = null;
            foreach (var group in Groups)
                foreach (CatalogItem i in group)
                    if (i.Needs > 0 && s.Currency[i.Tier] >= i.Needs && s.Owned.Add(i.Id)) fresh = i;
            return fresh;
        }
    }
}
