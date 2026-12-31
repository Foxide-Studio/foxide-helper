using System;
using System.Collections.Generic;
using System.Text;

namespace FoxideDisk
{
    /// <summary>
    /// Interface language. The source text is Russian; translations are looked up by the Russian string
    /// in the tables of lang\En.*.cs and lang\Sr.*.cs (pairs "русский", "перевод"). A missing English pair falls
    /// back to Russian, a missing Serbian pair falls back to English.
    /// Serbian is shown in Latin script only ("sr-Latn"): the Sr tables are kept in Cyrillic and transliterated at lookup.
    /// Strings with values use L.F("Диск {0}", n) — the placeholders must be kept in every language.
    /// The language is applied at start; changing it in Settings restarts the program.
    /// </summary>
    public static partial class L
    {
        public static string Lang = "en";              // "en" | "ru" | "sr-Latn"
        public static bool Ru { get { return Lang == "ru"; } }
        public static bool Sr { get { return Lang == "sr-Latn"; } }
        public static readonly string[] Codes = { "en", "ru", "sr-Latn" };
        public static readonly string[] Names = { "English", "Русский", "Srpski" };

        public static System.Globalization.CultureInfo Culture { get { return System.Globalization.CultureInfo.GetCultureInfo(Ru ? "ru-RU" : Sr ? "sr-Latn-RS" : "en-US"); } }

        /// <summary>Known language code or "en".</summary>
        public static string Normalize(string code)
        {
            foreach (var c in Codes) if (string.Equals(c, code, StringComparison.OrdinalIgnoreCase)) return c;
            if (string.Equals(code, "sr", StringComparison.OrdinalIgnoreCase)) return "sr-Latn";   // Cyrillic option removed in 1.3
            return "en";
        }

        static Dictionary<string, string> en, sr;
        static readonly Dictionary<string, string> latn = new Dictionary<string, string>(StringComparer.Ordinal);

        public static string T(string ru)
        {
            if (ru == null || Ru) return ru;
            if (en == null) Build();
            string v;
            if (Sr && sr.TryGetValue(ru, out v))
            {
                string l;
                lock (latn) if (!latn.TryGetValue(v, out l)) latn[v] = l = ToLatin(v);
                return l;
            }
            return en.TryGetValue(ru, out v) ? v : ru;
        }

        public static string F(string ru, params object[] args)
        {
            try { return string.Format(T(ru), args); }
            catch (FormatException) { return string.Format(ru, args); }
        }

        static void Build()
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var t in new[] { EnCore, EnMainForm, EnViews, EnLights, EnServices, EnHardware, EnBattery, EnPawnCpu, EnPawnBoard, EnPawnMem, EnDisk, EnShell })
                for (int i = 0; i + 1 < t.Length; i += 2) d[t[i]] = t[i + 1];
            var s = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var t in new[] { SrCore, SrMainForm, SrViews, SrLights, SrServices, SrHardware, SrBattery, SrPawnCpu, SrPawnBoard, SrPawnMem, SrDisk, SrShell })
                for (int i = 0; i + 1 < t.Length; i += 2) s[t[i]] = t[i + 1];
            sr = s;
            en = d;
        }

        /// <summary>Serbian Cyrillic → Serbian Latin (Љ → Lj / LJ, Њ → Nj / NJ, Џ → Dž / DŽ).</summary>
        public static string ToLatin(string s)
        {
            const string cyr = "абвгдђежзијклмнопрстћуфхцчш";
            string[] lat = { "a", "b", "v", "g", "d", "đ", "e", "ž", "z", "i", "j", "k", "l", "m", "n", "o", "p", "r", "s", "t", "ć", "u", "f", "h", "c", "č", "š" };
            var sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i], lc = char.ToLowerInvariant(c);
                bool up = c != lc;
                string r = null;
                if (lc == 'љ') r = "lj"; else if (lc == 'њ') r = "nj"; else if (lc == 'џ') r = "dž";
                else { int k = cyr.IndexOf(lc); if (k >= 0) r = lat[k]; }
                if (r == null) { sb.Append(c); continue; }
                if (up)
                {
                    // a digraph is all-caps inside an all-caps word ("ЉУБАВ" → "LJUBAV"), else title-case ("Љубав" → "Ljubav")
                    bool nextUp = i + 1 < s.Length && char.IsLetter(s[i + 1]) && char.IsUpper(s[i + 1]);
                    bool prevUp = i > 0 && char.IsLetter(s[i - 1]) && char.IsUpper(s[i - 1]);
                    r = r.Length > 1 && !(nextUp || prevUp) ? char.ToUpperInvariant(r[0]) + r.Substring(1) : r.ToUpperInvariant();
                }
                sb.Append(r);
            }
            return sb.ToString();
        }
    }
}
