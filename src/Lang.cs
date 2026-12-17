using System.Globalization;

namespace Ignite
{
    /// <summary>
    /// English / German. "auto" follows the Windows display language. Texts sit next to where they are used:
    /// L.T("English", "Deutsch").
    /// </summary>
    static class L
    {
        static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
        static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

        public static bool De { get; private set; }

        /// <summary>Number format: decimal comma in German, decimal point in English.</summary>
        public static CultureInfo Num => De ? German : CultureInfo.InvariantCulture;

        /// <summary>Day and month names.</summary>
        public static CultureInfo Dates => De ? German : English;

        public static void Use(string language)
        {
            switch ((language ?? "auto").ToLowerInvariant())
            {
                case "de": De = true; break;
                case "en": De = false; break;
                default: De = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de"; break;
            }
        }

        public static string T(string en, string de) => De ? de : en;
    }
}
