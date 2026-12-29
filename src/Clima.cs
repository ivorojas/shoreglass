using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Shoreglass
{
    public class HoraDeClima { public DateTime Cuando; public double Grados; public int Codigo, Lluvia; public bool Dia; }
    public class DiaDeClima { public DateTime Fecha; public int Codigo, Lluvia; public double Max, Min, Uv, Viento; public DateTime Sale, SePone; }
    public class Lugar_ { public string Nombre = "", Zona = ""; public double Lat, Lon; }

    // El clima, de Open-Meteo: gratis, sin cuenta y sin clave. Lo único que sale de esta PC es la ciudad.
    // No usa la ubicación: arranca con la ciudad de la zona horaria de Windows y se cambia tocando el nombre.
    public static class Clima
    {
        public class Datos { public Lugar_ Donde; public DateTime Leido; public double Grados, Sensacion, Viento; public int Codigo, Humedad, Corrido; public bool Dia; public List<HoraDeClima> Horas = new List<HoraDeClima>(); public List<DiaDeClima> Dias = new List<DiaDeClima>(); }

        static readonly CultureInfo ci = CultureInfo.InvariantCulture;
        static readonly object llave = new object();
        static volatile Datos actual;
        static Lugar_ lugar;
        static int andando;
        static DateTime pedido = DateTime.MinValue;
        static string Archivo { get { return Path.Combine(Registro.Carpeta, "clima.txt"); } }

        public static Datos Actual { get { var a = actual; return a == null || (Ahora() - a.Leido).TotalHours > 6 ? null : a; } }       // más viejo que eso ya no es el clima de ahora
        public static event Action Cambio;                   // desde otro hilo
        internal static Func<DateTime> Ahora = delegate { return DateTime.Now; };

        internal static Func<string, string> Traer = delegate(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var p = (HttpWebRequest)WebRequest.Create(url);
            p.Timeout = p.ReadWriteTimeout = 10000; p.UserAgent = "Shoreglass"; p.AutomaticDecompression = DecompressionMethods.GZip;          // con Deflate, este servicio manda algo que .NET no abre
            using (var r = p.GetResponse()) using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) return s.ReadToEnd();
        };

        // Se puede llamar todas las veces que haga falta: solo pide si lo que hay ya tiene un rato.
        public static void Pedir(bool ya = false)
        {
            var a = actual;
            if (!ya && (a != null && (Ahora() - a.Leido).TotalMinutes < 20 || (Ahora() - pedido).TotalSeconds < 45)) return;
            if (Interlocked.Exchange(ref andando, 1) == 1) return;
            pedido = Ahora();
            Task.Run(delegate
            {
                try
                {
                    if (actual == null && lugar == null) Leer();
                    var l = lugar ?? (lugar = DeLaZona());
                    if (l == null) return;
                    var d = Interpretar(Traer(Url(l)), l);
                    actual = d;
                    Guardar(l);
                    Avisar();
                }
                catch (WebException) { }                      // sin internet: queda lo último que se supo
                catch (Exception e) { Registro.Error(e); }
                finally { Volatile.Write(ref andando, 0); }
            });
        }

        static void Avisar() { var c = Cambio; if (c != null) Ui.Probar(c); }

        static string Url(Lugar_ l)
        {
            return "https://api.open-meteo.com/v1/forecast?latitude=" + l.Lat.ToString("0.00", ci) + "&longitude=" + l.Lon.ToString("0.00", ci) + "&current=temperature_2m,apparent_temperature,relative_humidity_2m,is_day,weather_code,wind_speed_10m"
                + "&hourly=temperature_2m,weather_code,precipitation_probability,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min,sunrise,sunset,uv_index_max,precipitation_probability_max,wind_speed_10m_max&timezone=auto&forecast_days=6" + (Tr.Metrico ? "" : "&temperature_unit=fahrenheit&wind_speed_unit=mph");
        }

        // ---------- la ciudad ----------

        public static void Elegir(Lugar_ l) { lugar = l; Guardar(l); Pedir(true); }

        // Desde otro hilo.
        public static List<Lugar_> Buscar(string que)
        {
            var o = Json.Leer(Traer("https://geocoding-api.open-meteo.com/v1/search?count=6&language=" + Tr.E("es", "en") + "&format=json&name=" + Uri.EscapeDataString(que)));
            return Json.Lista(o, "results").Select(z => new Lugar_ { Nombre = Json.Texto(z, "name"), Zona = string.Join(", ", new[] { Json.Texto(z, "admin1"), Json.Texto(z, "country") }.Where(q => q != "" && q != Json.Texto(z, "name")).Distinct()), Lat = Json.Numero(z, "latitude"), Lon = Json.Numero(z, "longitude") }).ToList();
        }

        [DllImport("icu.dll", CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)] static extern int ucal_getTimeZoneIDForWindowsID(string w, int n, [MarshalAs(UnmanagedType.LPStr)] string region, StringBuilder id, int tope, out int estado);

        internal static Func<string> ZonaDeWindows = delegate
        {
            int e;
            var s = new StringBuilder(128);
            string w = TimeZoneInfo.Local.Id;
            int n = ucal_getTimeZoneIDForWindowsID(w, w.Length, RegionInfo.CurrentRegion.TwoLetterISORegionName, s, 128, out e);
            return e > 0 || n <= 0 ? "" : s.ToString();
        };

        // "America/Buenos_Aires" es Buenos Aires. De las que se llaman igual, la más grande de esa zona horaria.
        static Lugar_ DeLaZona()
        {
            string z = "";
            try { z = ZonaDeWindows(); } catch (Exception e) { Registro.Error(e); }
            string ciudad = z.Substring(z.LastIndexOf('/') + 1).Replace('_', ' ');
            if (ciudad == "") return null;
            return Buscar(ciudad).FirstOrDefault();
        }

        // ---------- guardar y leer ----------

        static void Guardar(Lugar_ l) { Ui.Probar(delegate { lock (llave) File.WriteAllText(Archivo, string.Join("\t", l.Nombre, l.Zona, l.Lat.ToString(ci), l.Lon.ToString(ci))); }); }

        static void Leer()
        {
            try
            {
                if (!File.Exists(Archivo)) return;
                var p = File.ReadAllText(Archivo).Split('\t');
                if (p.Length >= 4) lugar = new Lugar_ { Nombre = p[0], Zona = p[1], Lat = double.Parse(p[2], ci), Lon = double.Parse(p[3], ci) };
            }
            catch (Exception e) { Registro.Error(e); }
        }

        // ---------- lo que contesta el servicio ----------

        static DateTime Fecha(string s) { return DateTime.Parse(s, ci); }

        internal static Datos Interpretar(string texto, Lugar_ l)
        {
            var o = Json.Leer(texto);
            var c = Json.Hijo(o, "current"); var h = Json.Hijo(o, "hourly"); var d = Json.Hijo(o, "daily");
            var r = new Datos { Donde = l, Leido = Ahora(), Grados = Json.Numero(c, "temperature_2m"), Sensacion = Json.Numero(c, "apparent_temperature"), Viento = Json.Numero(c, "wind_speed_10m"), Codigo = (int)Json.Numero(c, "weather_code"), Humedad = (int)Json.Numero(c, "relative_humidity_2m"), Dia = Json.Numero(c, "is_day") != 0, Corrido = (int)Json.Numero(o, "utc_offset_seconds") };
            var t = Json.Lista(h, "time");
            for (int i = 0; i < t.Count; i++) r.Horas.Add(new HoraDeClima { Cuando = Fecha((string)t[i]), Grados = Json.En(h, "temperature_2m", i), Codigo = (int)Json.En(h, "weather_code", i), Lluvia = (int)Json.En(h, "precipitation_probability", i), Dia = Json.En(h, "is_day", i) != 0 });
            t = Json.Lista(d, "time");
            for (int i = 0; i < t.Count; i++) r.Dias.Add(new DiaDeClima { Fecha = Fecha((string)t[i]), Codigo = (int)Json.En(d, "weather_code", i), Max = Json.En(d, "temperature_2m_max", i), Min = Json.En(d, "temperature_2m_min", i), Uv = Json.En(d, "uv_index_max", i), Lluvia = (int)Json.En(d, "precipitation_probability_max", i), Viento = Json.En(d, "wind_speed_10m_max", i), Sale = Fecha((string)Json.Lista(d, "sunrise")[i]), SePone = Fecha((string)Json.Lista(d, "sunset")[i]) });
            if (r.Dias.Count == 0 || r.Horas.Count == 0) throw new InvalidDataException("clima sin días");
            return r;
        }

        // ---------- en palabras y en dibujos ----------

        public static string Nombre(int c)
        {
            return c == 0 ? Tr.E("Despejado", "Clear") : c == 1 ? Tr.E("Casi despejado", "Mostly clear") : c == 2 ? Tr.E("Algo nublado", "Partly cloudy") : c == 3 ? Tr.E("Nublado", "Cloudy") : c <= 48 ? Tr.E("Niebla", "Fog") : c <= 57 ? Tr.E("Llovizna", "Drizzle") : c <= 63 ? Tr.E("Lluvia", "Rain") : c <= 65 ? Tr.E("Lluvia fuerte", "Heavy rain") : c <= 67 ? Tr.E("Lluvia helada", "Freezing rain") : c <= 77 ? Tr.E("Nieve", "Snow") : c <= 81 ? Tr.E("Chaparrones", "Showers") : c == 82 ? Tr.E("Chaparrón fuerte", "Heavy showers") : c <= 86 ? Tr.E("Nieve", "Snow") : c <= 95 ? Tr.E("Tormenta", "Thunderstorm") : Tr.E("Tormenta fuerte", "Severe storm");
        }

        public static string Dibujo(int c, bool dia)
        {
            return c <= 1 ? dia ? "sol" : "luna" : c == 2 ? dia ? "parcial" : "nochenube" : c == 3 ? "nube" : c <= 48 ? "niebla" : c <= 67 || c >= 80 && c <= 82 ? "lluvia" : c <= 77 || c <= 86 ? "nieve" : "tormenta";
        }

        public static string Grados(double g) { return Math.Round(g, MidpointRounding.AwayFromZero).ToString("0", ci).Replace("-0", "0") + "°"; }
        public static string Uv(double u) { u = Math.Round(u); return u < 3 ? Tr.E("bajo", "low") : u < 6 ? Tr.E("moderado", "moderate") : u < 8 ? Tr.E("alto", "high") : u < 11 ? Tr.E("muy alto", "very high") : Tr.E("extremo", "extreme"); }

        internal static void Fijar(Datos d) { actual = d; lugar = d == null ? null : d.Donde; Avisar(); }
    }

    // Lo justo para leer una respuesta: objetos como diccionarios, listas, textos y números.
    static class Json
    {
        public static object Leer(string s) { int i = 0; return Valor(s, ref i, 0); }

        static void Blancos(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static object Valor(string s, ref int i, int hondo)
        {
            Blancos(s, ref i);
            if (i >= s.Length || hondo > 40) throw new InvalidDataException("json cortado");
            char c = s[i];
            if (c == '{')
            {
                var o = new Dictionary<string, object>();
                for (i++; ; i++)
                {
                    Blancos(s, ref i);
                    if (s[i] == '}') { i++; return o; }
                    string k = Texto(s, ref i);
                    Blancos(s, ref i);
                    if (s[i++] != ':') throw new InvalidDataException("json raro");
                    o[k] = Valor(s, ref i, hondo + 1);
                    Blancos(s, ref i);
                    if (s[i] == '}') { i++; return o; }
                    if (s[i] != ',') throw new InvalidDataException("json raro");
                }
            }
            if (c == '[')
            {
                var l = new List<object>();
                for (i++; ; i++)
                {
                    Blancos(s, ref i);
                    if (s[i] == ']') { i++; return l; }
                    l.Add(Valor(s, ref i, hondo + 1));
                    Blancos(s, ref i);
                    if (s[i] == ']') { i++; return l; }
                    if (s[i] != ',') throw new InvalidDataException("json raro");
                }
            }
            if (c == '"') return Texto(s, ref i);
            int a = i;
            while (i < s.Length && ",]}".IndexOf(s[i]) < 0 && !char.IsWhiteSpace(s[i])) i++;
            string t = s.Substring(a, i - a);
            return t == "null" ? null : t == "true" ? (object)true : t == "false" ? (object)false : double.Parse(t, CultureInfo.InvariantCulture);
        }

        static string Texto(string s, ref int i)
        {
            if (s[i] != '"') throw new InvalidDataException("json raro");
            var b = new StringBuilder();
            for (i++; s[i] != '"'; i++)
            {
                if (s[i] != '\\') { b.Append(s[i]); continue; }
                char c = s[++i];
                if (c == 'u') { b.Append((char)int.Parse(s.Substring(i + 1, 4), NumberStyles.HexNumber)); i += 4; }
                else b.Append(c == 'n' ? '\n' : c == 't' ? '\t' : c == 'r' ? '\r' : c == 'b' || c == 'f' ? ' ' : c);
            }
            i++;
            return b.ToString();
        }

        public static object Hijo(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
        public static List<object> Lista(object o, string k) { return Hijo(o, k) as List<object> ?? new List<object>(); }
        public static string Texto(object o, string k) { return Hijo(o, k) as string ?? ""; }
        public static double Numero(object o, string k) { var v = Hijo(o, k); return v is double ? (double)v : 0; }
        public static double En(object o, string k, int i) { var l = Lista(o, k); return i < l.Count && l[i] is double ? (double)l[i] : 0; }
    }
}
