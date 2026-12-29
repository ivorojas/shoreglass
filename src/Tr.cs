using System;
using System.Globalization;

namespace Shoreglass
{
    // Los textos van en el idioma de Windows: castellano si está en castellano, inglés en cualquier otro. Cada uno está escrito en los dos, en el lugar donde se usa.
    static class Tr
    {
        // SHOREGLASS_LANG=es o en lo fuerza, para probar.
        public static readonly bool Es = Cual() == "es";

        static string Cual()
        {
            string f = Environment.GetEnvironmentVariable("SHOREGLASS_LANG");
            return string.IsNullOrEmpty(f) ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : f.ToLowerInvariant();
        }

        public static string E(string es, string en) { return Es ? es : en; }

        // Para los nombres de días y meses.
        public static readonly CultureInfo Fechas = CultureInfo.GetCultureInfo(Es ? "es-AR" : CultureInfo.CurrentCulture.TwoLetterISOLanguageName == "en" ? CultureInfo.CurrentCulture.Name : "en-US");

        // Grados Fahrenheit y millas donde se usan.
        public static readonly bool Metrico = RegionInfo.CurrentRegion.IsMetric;
    }
}
