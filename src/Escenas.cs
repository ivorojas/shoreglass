using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Shoreglass
{
    // Un monitor con nombre propio: así se lo reconoce al volver a enchufarlo.
    public class Pantallita
    {
        public string Id = "";
        public Rectangulo Total, Util;      // Util: sin la franja de la barra
        public int Ppp = 96;
        public bool Mide(Pantallita o) { return Total.Ancho == o.Total.Ancho && Total.Alto == o.Total.Alto && Ppp == o.Ppp; }
    }

    public enum Modo { Comun, Maximizada, Minimizada, MinimizadaDeMaxima, Entera }       // Entera: pantalla completa, no se toca

    // Dónde está una ventana.
    public class Puesto
    {
        public Rectangulo R;                // sin maximizar, en píxeles de pantalla
        public Modo Como;
        public Pantallita Mon;
        public bool Fija;                   // no se le puede cambiar el tamaño
        public bool Abajo { get { return Como == Modo.Minimizada || Como == Modo.MinimizadaDeMaxima; } }
    }

    public class VentanaDeEscena
    {
        public Puesto P;
        public int Z;                       // 0 es la que estaba adelante de todas
        public long H; public uint Pid;     // para reconocer la misma ventana mientras no se cierre. No dice nada de lo que tiene adentro
    }

    public class AppDeEscena
    {
        public Programa A;
        public List<VentanaDeEscena> Ventanas = new List<VentanaDeEscena>();
    }

    // Cómo estaba la PC: programas, lugares, sonido y No molestar. Nunca títulos ni documentos.
    public class Escena
    {
        public string Nombre = "";
        public List<Pantallita> Mons = new List<Pantallita>();
        public List<AppDeEscena> Apps = new List<AppDeEscena>();
        public string Salida = "", SalidaNombre = "";
        public int Nivel = -1;              // -1: no se sabe
        public bool Mudo;
        public bool? Callado;

        public int Cuantas { get { return Apps.Sum(a => a.Ventanas.Count); } }
    }

    public static class Escenas
    {
        public const int Tecla1 = 0x74;     // Win+F5 a Win+F8. Win+F1 es la ayuda de Windows y Win+F11 también está tomada
        public const int ConTecla = 4;
        public static string Tecla(int i) { return i < ConTecla ? "Win+F" + (5 + i) : ""; }

        // ---------- Windows ----------

        [StructLayout(LayoutKind.Sequential)]
        struct Colocacion { public int cb, flags, como; public Punto min, max; public Rectangulo r; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct InfoMon { public int cb; public Rectangulo total, util; public uint f; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string nombre; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Aparato
        {
            public int cb; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string nombre; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string texto; public int f;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string clave;
        }
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref Colocacion c);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowPlacement(IntPtr h, ref Colocacion c);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowPos(IntPtr h, IntPtr tras, int x, int y, int w, int a, uint f);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr c, Nativo.ProcMonitor p, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr h, ref InfoMon i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string n, uint i, ref Aparato a, uint f);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr h, int que, out uint x, out uint y);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);

        // Se pueden reemplazar para probar sin tocar la PC.
        internal static Func<List<Pantallita>> LeerMonitores = Monitores;
        internal static Func<Programa, bool> Lanzar = LanzarYa;
        internal static Action<IntPtr> Enfocar = Shoreglass.Apps.Traer;
        internal static int Calma = 1500, TopeAbrir = 45000;

        static readonly Dictionary<string, string> nombres = new Dictionary<string, string>();       // preguntarlos cada vez es caro

        static List<Pantallita> Monitores()
        {
            var l = new List<Pantallita>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr h, IntPtr dc, ref Rectangulo r, IntPtr x)
            {
                var i = new InfoMon();
                i.cb = Marshal.SizeOf(i);
                if (!GetMonitorInfoW(h, ref i)) return true;
                uint px, py;
                var p = new Pantallita { Total = i.total, Util = i.util, Id = i.nombre };
                if (GetDpiForMonitor(h, 0, out px, out py) == 0) p.Ppp = (int)px;
                l.Add(p);
                return true;
            }, IntPtr.Zero);
            string todos = string.Join(";", l.Select(p => p.Id + Texto(p.Total)));
            lock (nombres)
            {
                if (l.Any(p => !nombres.ContainsKey(todos + p.Id)))
                {
                    nombres.Clear();          // cambiaron las pantallas: DISPLAY2 puede ser otro monitor
                    foreach (var p in l)
                    {
                        var a = new Aparato(); a.cb = Marshal.SizeOf(a);
                        nombres[todos + p.Id] = EnumDisplayDevicesW(p.Id, 0, ref a, 1) && !string.IsNullOrEmpty(a.id) ? a.id : p.Id;
                    }
                }
                foreach (var p in l) p.Id = nombres[todos + p.Id];
            }
            return l;
        }

        static string Texto(Rectangulo r) { return r.Izq + "," + r.Arr + "," + r.Der + "," + r.Aba; }

        internal static Pantallita MonDe(Rectangulo r, List<Pantallita> ms)
        {
            Pantallita mejor = null; double mas = double.NegativeInfinity;
            foreach (var m in ms)
            {
                double a = Math.Min(r.Der, m.Total.Der) - Math.Max(r.Izq, m.Total.Izq), b = Math.Min(r.Aba, m.Total.Aba) - Math.Max(r.Arr, m.Total.Arr);
                double v = a > 0 && b > 0 ? a * b : Math.Min(a, 0) + Math.Min(b, 0);          // afuera de todos: el más cercano
                if (v > mas) { mas = v; mejor = m; }
            }
            return mejor;
        }

        static Rectangulo Correr(Rectangulo r, int x, int y) { return new Rectangulo { Izq = r.Izq + x, Arr = r.Arr + y, Der = r.Der + x, Aba = r.Aba + y }; }

        // Windows cuenta el lugar "sin maximizar" desde donde empieza el área útil de ese monitor, no desde la punta de la pantalla.
        static Rectangulo Corregir(IntPtr h, Rectangulo r, List<Pantallita> ms, int signo)
        {
            var m = MonDe(r, ms);
            return m == null || (Nativo.GetWindowLong(h, -20) & 0x80) != 0 ? r : Correr(r, signo * (m.Util.Izq - m.Total.Izq), signo * (m.Util.Arr - m.Total.Arr));
        }

        // Null si la ventana ya no está.
        internal static Puesto Leer(IntPtr h, List<Pantallita> ms)
        {
            var c = new Colocacion(); c.cb = Marshal.SizeOf(c);
            Rectangulo r;
            if (ms.Count == 0 || !Nativo.GetWindowRect(h, out r) || !GetWindowPlacement(h, ref c)) return null;
            int estilo = Nativo.GetWindowLong(h, -16);
            var p = new Puesto { Fija = (estilo & 0x50000) == 0 };
            if (Nativo.IsIconic(h))
            {
                p.Como = (c.flags & 2) != 0 ? Modo.MinimizadaDeMaxima : Modo.Minimizada;
                p.R = Corregir(h, c.r, ms, 1); p.Mon = MonDe(p.R, ms);
            }
            else if (Nativo.IsZoomed(h))
            {
                p.Como = Modo.Maximizada;
                p.R = Corregir(h, c.r, ms, 1); p.Mon = MonDe(r, ms);
                var de = MonDe(p.R, ms);
                if (de != p.Mon) p.R = Pasar(p.R, de, p.Mon, p.Fija);
            }
            else
            {
                p.R = r; p.Mon = MonDe(r, ms);
                var t = p.Mon.Total;
                if ((estilo & 0xC00000) != 0xC00000 && r.Izq <= t.Izq && r.Arr <= t.Arr && r.Der >= t.Der && r.Aba >= t.Aba) p.Como = Modo.Entera;
            }
            return p;
        }

        // El mismo lugar en otro monitor: igual si mide lo mismo, en proporción si no, y siempre entero a la vista.
        internal static Rectangulo Pasar(Rectangulo r, Pantallita de, Pantallita a, bool fija)
        {
            if (de.Mide(a)) return Correr(r, a.Total.Izq - de.Total.Izq, a.Total.Arr - de.Total.Arr);
            double kx = (double)a.Util.Ancho / Math.Max(1, de.Util.Ancho), ky = (double)a.Util.Alto / Math.Max(1, de.Util.Alto);
            int w = Math.Min(a.Util.Ancho, fija ? r.Ancho : (int)Math.Round(r.Ancho * kx)), h = Math.Min(a.Util.Alto, fija ? r.Alto : (int)Math.Round(r.Alto * ky));
            int x = a.Util.Izq + (int)Math.Round((r.Izq - de.Util.Izq) * kx), y = a.Util.Arr + (int)Math.Round((r.Arr - de.Util.Arr) * ky);
            x = Math.Max(a.Util.Izq, Math.Min(a.Util.Der - w, x)); y = Math.Max(a.Util.Arr, Math.Min(a.Util.Aba - h, y));
            return new Rectangulo { Izq = x, Arr = y, Der = x + w, Aba = y + h };
        }

        // A qué monitor de los que hay ahora le toca. falta: el suyo no está.
        internal static Puesto Destino(Puesto p, List<Pantallita> ms, out bool falta)
        {
            var m = ms.FirstOrDefault(z => z.Id == p.Mon.Id);
            falta = m == null;
            if (m == null) m = ms.FirstOrDefault(z => z.Total.Equals(p.Mon.Total)) ?? ms.FirstOrDefault(z => z.Total.Izq == 0 && z.Total.Arr == 0) ?? ms[0];
            return new Puesto { Como = p.Como, Fija = p.Fija, Mon = m, R = Pasar(p.R, p.Mon, m, p.Fija) };
        }

        // ---------- mover ventanas ----------

        internal class Orden { public IntPtr H; public Puesto A; public int Z; public string Nombre = ""; public bool Listo, Admin, Movio; }

        static bool Cerca(Rectangulo a, Rectangulo b) { return Math.Abs(a.Izq - b.Izq) < 3 && Math.Abs(a.Arr - b.Arr) < 3 && Math.Abs(a.Der - b.Der) < 3 && Math.Abs(a.Aba - b.Aba) < 3; }

        // Un pasito hacia su lugar. Nunca le da el foco ni espera a la ventana: le deja el pedido y sigue.
        static void Paso(Orden o, List<Pantallita> ms)
        {
            if (!Nativo.IsWindow(o.H)) { o.Listo = true; return; }
            if (IsHungAppWindow(o.H)) return;
            var a = Leer(o.H, ms);
            if (a == null || a.Como == Modo.Entera || o.A.Como == Modo.Entera) { o.Listo = true; return; }
            var r = o.A.R;
            if (a.Fija) { r.Der = r.Izq + a.R.Ancho; r.Aba = r.Arr + a.R.Alto; }
            bool igual = Cerca(a.R, r);
            if (a.Como == o.A.Como && (igual || a.Como == Modo.Maximizada && a.Mon.Id == o.A.Mon.Id)) { o.Listo = true; return; }
            o.Movio = true;
            bool ok;
            if (a.Como == Modo.Comun && !igual && !o.A.Abajo)
                ok = SetWindowPos(o.H, IntPtr.Zero, r.Izq, r.Arr, r.Ancho, r.Alto, a.Fija ? 0x4015u : 0x4014u);
            else
            {
                var c = new Colocacion(); c.cb = Marshal.SizeOf(c);
                GetWindowPlacement(o.H, ref c);
                c.r = Corregir(o.H, r, ms, -1);
                // Para maximizarla en el monitor que va, primero tiene que estar en ese monitor.
                c.como = o.A.Abajo ? 7 : o.A.Como == Modo.Maximizada && a.Como == Modo.Comun ? 3 : 4;
                // Sin esperar, Windows además la activa al maximizarla. Por eso esa va esperando, y solo si la ventana contesta.
                if (c.como == 3 && !Contesta(o.H)) return;
                c.flags = (c.como == 3 ? 0 : 4) | (o.A.Como == Modo.MinimizadaDeMaxima ? 2 : 0);
                ok = SetWindowPlacement(o.H, ref c);
            }
            if (!ok && Marshal.GetLastWin32Error() == 5) { o.Admin = o.Listo = true; o.Movio = false; }
        }

        static int turno;       // cada escena nueva o Deshacer cancela lo que estaba en camino

        static bool Contesta(IntPtr h) { IntPtr r; return !IsHungAppWindow(h) && Nativo.SendMessageTimeout(h, 0, IntPtr.Zero, IntPtr.Zero, 2, 250, out r) != IntPtr.Zero; }

        internal static Action<IntPtr> PonerFrente = delegate(IntPtr h)
        {
            Nativo.SetForegroundWindow(h);
            if (Nativo.GetForegroundWindow() == h) return;
            TeclaWindows.Anular();                      // Windows solo deja cambiarlo al que recién usó el teclado
            Nativo.SetForegroundWindow(h);
        };

        // Si una de las que moví se quedó con el teclado, vuelve a la que estabas usando.
        static void Cuidar(List<Orden> l, IntPtr frente)
        {
            if (frente == IntPtr.Zero) return;
            IntPtr v = Nativo.LeerFrente();
            if (v != frente && l.Any(o => o.H == v) && Nativo.IsWindow(frente) && !Nativo.IsIconic(frente)) PonerFrente(frente);
        }

        // En otro hilo. Repite hasta que cada una llegó: al cambiar de monitor algunas se corrigen el tamaño solas.
        static void Acomodar(List<Orden> l, int este, IntPtr frente)
        {
            var ms = LeerMonitores();
            if (ms.Count == 0) return;
            for (int i = 0; i < 14 && este == turno; i++)
            {
                foreach (var o in l) if (!o.Listo) Ui.Probar(delegate { Paso(o, ms); });
                if (l.Any(o => o.Movio)) Cuidar(l, frente);
                if (l.All(o => o.Listo)) return;
                Thread.Sleep(i < 4 ? 40 : 90);
            }
        }

        // Una detrás de otra, como estaban. Las que van siempre arriba no entran en la fila.
        static void Encimar(IEnumerable<IntPtr> deAdelanteHaciaAtras)
        {
            IntPtr tras = IntPtr.Zero;
            foreach (IntPtr h in deAdelanteHaciaAtras)
            {
                if (!Nativo.IsWindow(h) || Nativo.IsIconic(h) || !Contesta(h) || (Nativo.GetWindowLong(h, -20) & 8) != 0) continue;
                if (SetWindowPos(h, tras, 0, 0, 0, 0, 0x213)) tras = h;
            }
        }

        // ---------- guardar ----------

        static bool Accesorio(IntPtr h) { return (Nativo.GetWindowLong(h, -20) & 8) != 0 && (Nativo.GetWindowLong(h, -16) & 0x30000) == 0; }

        static Dictionary<IntPtr, int> Alturas()
        {
            var d = new Dictionary<IntPtr, int>();
            Nativo.EnumWindows(delegate(IntPtr h, IntPtr x) { d[h] = d.Count; return true; }, IntPtr.Zero);
            return d;
        }

        static uint PidDe(IntPtr h) { uint p; Nativo.GetWindowThreadProcessId(h, out p); return p; }

        // El nombre del programa. Las apps de la Tienda a veces solo tienen el título de la ventana, y ese no se guarda.
        static string NombreDe(Programa a)
        {
            if (!a.Exe.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) return Ui.Corto(a.Nombre, 60);
            var c = Catalogo.Todas == null ? null : Catalogo.Todas.FirstOrDefault(z => z.Id.Equals(a.Id, StringComparison.OrdinalIgnoreCase));
            return c == null ? Tr.E("App de Windows", "Windows app") : c.Nombre;
        }

        // La orden para abrirlo no puede llevar un documento.
        static string SinDocumento(string comando)
        {
            if (comando == "") return "";
            string o = Shoreglass.Apps.Partir(comando)[1].Trim().Trim('"');
            try { return o != "" && File.Exists(o) ? "" : comando; } catch { return comando; }
        }

        public static Escena Capturar(Jefe j) { return Capturar(j.LeerAbiertas()); }

        internal static Escena Capturar(List<Programa> abiertas)
        {
            var e = new Escena { Mons = LeerMonitores() };
            var z = Alturas();
            foreach (var a in abiertas)
            {
                var g = new AppDeEscena { A = new Programa { Id = a.Id, Exe = a.Exe, Abrir = a.Id.Contains("!") ? "shell:AppsFolder\\" + a.Id : a.Abrir, Comando = SinDocumento(a.Comando), Nombre = NombreDe(a) } };
                foreach (IntPtr h in a.Ventanas.OrderBy(v => Shoreglass.Apps.Llegada(v)))
                {
                    var p = Accesorio(h) ? null : Leer(h, e.Mons);
                    if (p != null) g.Ventanas.Add(new VentanaDeEscena { P = p, H = h.ToInt64(), Pid = PidDe(h), Z = z.ContainsKey(h) ? z[h] : 9999 });
                }
                if (g.Ventanas.Count > 0) e.Apps.Add(g);
            }
            int n = 0;
            foreach (var v in e.Apps.SelectMany(a => a.Ventanas).OrderBy(v => v.Z).ToList()) v.Z = n++;
            var s = Sonido.Parlantes == null ? null : Sonido.Parlantes.FirstOrDefault(p => p.Elegida);
            if (s != null) { e.Salida = s.Id; e.SalidaNombre = s.Nombre; e.Mudo = Sonido.Volumen == 0; e.Nivel = Sonido.Volumen > 0 ? Sonido.Volumen : -1; }
            e.Callado = Callado();
            return e;
        }

        // Lo que pediste vos: el que Windows prende solo por algo en pantalla completa no cuenta.
        static bool? Callado()
        {
            bool? c = Silencio.Prendido;
            try { return c == true && Silencio.Solo() ? false : c; } catch { return c; }
        }

        // ---------- archivo ----------

        static string Archivo { get { return Path.Combine(Registro.Carpeta, "escenas.txt"); } }
        static List<Escena> lista;
        static bool ajeno;          // no se pudo leer: no se escribe nada encima

        public static List<Escena> Lista { get { return lista ?? (lista = Cargar()); } }
        internal static void Olvidar() { lista = null; }

        static string Limpio(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }

        internal static List<string> Escribir(List<Escena> l)
        {
            var r = new List<string> { "escenas\t1" };
            foreach (var e in l)
            {
                r.Add(string.Join("\t", "escena", Limpio(e.Nombre), Limpio(e.Salida), Limpio(e.SalidaNombre), e.Nivel, e.Mudo ? "si" : "no", e.Callado == null ? "" : e.Callado == true ? "si" : "no"));
                foreach (var m in e.Mons) r.Add(string.Join("\t", "pantalla", Limpio(m.Id), Texto(m.Total), Texto(m.Util), m.Ppp));
                foreach (var a in e.Apps)
                {
                    r.Add(string.Join("\t", "app", Limpio(a.A.Id), Limpio(a.A.Exe), Limpio(a.A.Abrir), Limpio(a.A.Comando), Limpio(a.A.Nombre)));
                    foreach (var v in a.Ventanas) r.Add(string.Join("\t", "ventana", Math.Max(0, e.Mons.FindIndex(m => m.Id == v.P.Mon.Id)), Texto(v.P.R), (int)v.P.Como, v.P.Fija ? "si" : "no", v.Z, v.H, v.Pid));
                }
            }
            r.Add("fin");
            return r;
        }

        static Rectangulo Rect(string s) { int[] n = s.Split(',').Select(z => int.Parse(z, CultureInfo.InvariantCulture)).ToArray(); return new Rectangulo { Izq = n[0], Arr = n[1], Der = n[2], Aba = n[3] }; }

        internal static List<Escena> Entender(string[] l)
        {
            var r = new List<Escena>();
            if (l.Length < 2 || l[l.Length - 1] != "fin") return null;          // un corte de luz lo dejó a medias
            foreach (string x in l)
            {
                string[] p = x.Split('\t');
                var e = r.LastOrDefault();
                try
                {
                    if (p[0] == "escena") r.Add(new Escena { Nombre = p[1], Salida = p[2], SalidaNombre = p[3], Nivel = int.Parse(p[4]), Mudo = p[5] == "si", Callado = p[6] == "" ? (bool?)null : p[6] == "si" });
                    else if (p[0] == "pantalla") e.Mons.Add(new Pantallita { Id = p[1], Total = Rect(p[2]), Util = Rect(p[3]), Ppp = int.Parse(p[4]) });
                    else if (p[0] == "app") e.Apps.Add(new AppDeEscena { A = new Programa { Id = p[1], Exe = p[2], Abrir = p[3], Comando = p[4], Nombre = p[5] } });
                    else if (p[0] == "ventana") e.Apps.Last().Ventanas.Add(new VentanaDeEscena { P = new Puesto { Mon = e.Mons[int.Parse(p[1])], R = Rect(p[2]), Como = (Modo)int.Parse(p[3]), Fija = p[4] == "si" }, Z = int.Parse(p[5]), H = long.Parse(p[6]), Pid = uint.Parse(p[7]) });
                }
                catch (Exception ex) { Registro.Error(ex); }
            }
            return r;
        }

        static List<Escena> Cargar()
        {
            foreach (string f in new[] { Archivo, Archivo + ".bak" })
            {
                if (!File.Exists(f)) continue;
                try { var l = Entender(File.ReadAllLines(f)); if (l != null) return l; }
                catch (Exception e) { Registro.Error(e); ajeno = true; }
            }
            return new List<Escena>();
        }

        public static void Guardar()
        {
            if (ajeno) return;
            try
            {
                string t = Archivo + ".tmp";
                File.WriteAllLines(t, Escribir(Lista));
                if (File.Exists(Archivo)) File.Replace(t, Archivo, Archivo + ".bak"); else File.Move(t, Archivo);
            }
            catch (Exception e) { Registro.Error(e); }
        }

        // "Trabajar", después "Jugar" y después numeradas.
        internal static string NombreNuevo()
        {
            foreach (string n in new[] { Tr.E("Trabajar", "Work"), Tr.E("Jugar", "Play") }) if (!Lista.Any(e => e.Nombre.Equals(n, StringComparison.OrdinalIgnoreCase))) return n;
            int i = Lista.Count + 1;
            while (Lista.Any(e => e.Nombre == Tr.E("Escena ", "Scene ") + i)) i++;
            return Tr.E("Escena ", "Scene ") + i;
        }

        // ---------- qué ventana es cuál ----------

        // Primero la mismísima ventana, después la que ya está en ese lugar y al final por orden de llegada.
        internal static List<Tuple<VentanaDeEscena, IntPtr>> Emparejar(AppDeEscena a, List<IntPtr> hay, Func<IntPtr, Puesto> donde, Func<IntPtr, uint> pid)
        {
            var r = new List<Tuple<VentanaDeEscena, IntPtr>>();
            var libres = hay.ToList(); var van = a.Ventanas.ToList();
            Action<VentanaDeEscena, IntPtr> junta = delegate(VentanaDeEscena v, IntPtr h) { r.Add(Tuple.Create(v, h)); van.Remove(v); libres.Remove(h); };
            foreach (var v in van.ToList()) { var h = libres.FirstOrDefault(z => z.ToInt64() == v.H && pid(z) == v.Pid); if (h != IntPtr.Zero) junta(v, h); }
            foreach (var v in van.ToList())
            {
                var h = libres.FirstOrDefault(z => { var p = donde(z); return p != null && p.Mon.Id == v.P.Mon.Id && Cerca(p.R, v.P.R); });
                if (h != IntPtr.Zero) junta(v, h);
            }
            while (van.Count > 0 && libres.Count > 0) junta(van[0], libres[0]);
            return r;
        }

        // ---------- aplicar ----------

        internal class Antes
        {
            public List<Orden> Ventanas = new List<Orden>();
            public List<IntPtr> Fila = new List<IntPtr>(), Nuevas = new List<IntPtr>();
            public IntPtr Frente;
            public string Salida = ""; public int Nivel = -1, NivelAlla = -1; public bool Mudo, MudoAlla, TocoSonido;
            public string SalidaAlla = "";
            public bool? Callado; public bool TocoCallado;
        }

        // Lo que se le va contando al cartel.
        internal class Marcha
        {
            public Escena E;
            public List<Tuple<VentanaDeEscena, IntPtr, Puesto, Puesto>> Pares = new List<Tuple<VentanaDeEscena, IntPtr, Puesto, Puesto>>();       // de dónde a dónde
            public int Movidas;
            public List<string> Abriendo = new List<string>(), NoAbrieron = new List<string>(), Admin = new List<string>(), Lejos = new List<string>();
            public bool SinSalida, SinMonitor, Acomodada, Terminada;
            public Action Cambio = delegate { };
            public Antes Antes = new Antes();
        }

        class Espera { public AppDeEscena A; public Dictionary<IntPtr, DateTime> Vistas = new Dictionary<IntPtr, DateTime>(); public List<IntPtr> Usadas = new List<IntPtr>(); public DateTime Primera = DateTime.MinValue; }

        static DispatcherTimer espera;
        internal static Marcha EnMarcha;
        public static bool Ocupada { get { return EnMarcha != null && !EnMarcha.Terminada || CartelDeEscena.Vivo != null; } }

        static string Clave(Programa a) { return a.Clave.ToLowerInvariant(); }

        // Desde el hilo de la interfaz. frente: la ventana que estabas usando.
        internal static Marcha Aplicar(Jefe j, Escena e, IntPtr frente)
        {
            Parar();
            int este = turno;
            var d = Dispatcher.CurrentDispatcher;
            var ms = LeerMonitores();
            var m = new Marcha { E = e };
            EnMarcha = m;
            if (ms.Count == 0) { m.Terminada = m.Acomodada = true; return m; }
            var abiertas = j.LeerAbiertas();
            var z = Alturas();
            foreach (IntPtr h in abiertas.SelectMany(a => a.Ventanas).OrderBy(h => z.ContainsKey(h) ? z[h] : 9999))
            {
                var p = Leer(h, ms);
                if (p == null) continue;
                m.Antes.Fila.Add(h);
                m.Antes.Ventanas.Add(new Orden { H = h, A = p });
            }
            m.Antes.Frente = frente;

            var ordenes = new List<Orden>();
            var faltan = new List<Espera>();
            foreach (var a in e.Apps)
            {
                var hay = abiertas.FirstOrDefault(x => x.EsEl(a.A));
                var vs = hay == null ? new List<IntPtr>() : hay.Ventanas.Where(h => !Accesorio(h)).OrderBy(h => Shoreglass.Apps.Llegada(h)).ToList();
                if (vs.Count == 0)
                {
                    if (EnOtroEscritorio(a.A)) m.Lejos.Add(a.A.Nombre);
                    else faltan.Add(new Espera { A = a });
                    continue;
                }
                foreach (var par in Emparejar(a, vs, h => Leer(h, ms), PidDe))
                {
                    bool falta;
                    var va = Destino(par.Item1.P, ms, out falta);
                    if (falta) m.SinMonitor = true;
                    m.Pares.Add(Tuple.Create(par.Item1, par.Item2, Leer(par.Item2, ms), va));
                    ordenes.Add(new Orden { H = par.Item2, A = va, Z = par.Item1.Z, Nombre = a.A.Nombre });
                }
            }
            m.Abriendo = faltan.Select(f => f.A.A.Nombre).Distinct().ToList();
            Registro.Uso("escena: " + ordenes.Count + " ventanas, " + faltan.Count + " por abrir");

            AplicarSonido(m, este, d);
            if (e.Callado != null)
            {
                bool? hoy = Callado();
                if (hoy != null && hoy != e.Callado) { m.Antes.Callado = hoy; m.Antes.TocoCallado = true; Silencio.Poner(e.Callado == true, delegate { }); }
            }
            if (faltan.Count > 0) { Abrir(j, faltan, m, este, d); Esperar(j, faltan, m, este, d); }

            Task.Run(delegate
            {
                Ui.Probar(delegate { Acomodar(ordenes, este, frente); if (este == turno) Encimar(ordenes.Where(o => !o.Admin).OrderBy(o => o.Z).Select(o => o.H)); });
                d.BeginInvoke((Action)delegate
                {
                    if (este != turno) return;
                    m.Movidas = ordenes.Count(o => o.Movio);
                    m.Admin = ordenes.Where(o => o.Admin).Select(o => o.Nombre).Distinct().ToList();
                    m.Acomodada = true;
                    var primera = ordenes.Where(o => !o.A.Abajo && !o.Admin).OrderBy(o => o.Z).Select(o => o.H).FirstOrDefault();
                    Ui.Probar(delegate { Foco(j, frente, primera); });
                    if (faltan.Count == 0) m.Terminada = true;
                    m.Cambio();
                });
            });
            return m;
        }

        // El teclado sigue en la ventana que estabas usando. Solo si quedó tapada o minimizada pasa a la de adelante.
        static void Foco(Jefe j, IntPtr frente, IntPtr primera)
        {
            j.LeerAbiertas();           // de paso ve cuáles quedaron a la vista
            IntPtr v = Nativo.IsWindow(frente) && !Nativo.IsIconic(frente) && Shoreglass.Apps.ALaVista.Contains(frente) ? frente : primera;
            if (v != IntPtr.Zero && v != Nativo.GetForegroundWindow()) Enfocar(v);
        }

        // Está abierto, pero en otro escritorio virtual de Windows: abrirlo de nuevo sería de más.
        static bool EnOtroEscritorio(Programa a)
        {
            bool si = false;
            if (a.Id.Contains("!")) return false;                // las de la Tienda quedan así aunque estén cerradas
            Nativo.EnumWindows(delegate(IntPtr h, IntPtr x)
            {
                int v;
                if (!Nativo.IsWindowVisible(h) || DwmGetWindowAttribute(h, 14, out v, 4) != 0 || v != 2 || (Nativo.GetWindowLong(h, -20) & 0x80) != 0 || Nativo.GetWindow(h, 4) != IntPtr.Zero || Nativo.Titulo(h) == "") return true;
                string exe, id;
                Nativo.Proceso(PidDe(h), out exe, out id);
                si = new Programa { Exe = exe, Id = Shoreglass.Apps.IdDe(h) }.EsEl(a);
                return !si;
            }, IntPtr.Zero);
            return si;
        }

        // ---------- abrir lo que falta ----------

        static void Abrir(Jefe j, List<Espera> l, Marcha m, int este, Dispatcher d)
        {
            var saben = j.Ajustes.Fijados.Concat(j.Ajustes.Anclados).Concat(Catalogo.Todas ?? new List<Programa>()).ToList();
            var que = l.Select(e => Tuple.Create(e, ParaAbrir(e.A.A, saben))).ToList();
            var t = new Thread(delegate()
            {
                foreach (var x in que)
                {
                    if (este != turno) return;
                    bool ok = false;
                    try { ok = x.Item2 != null && Lanzar(x.Item2); } catch (Exception e) { Registro.Error(e); }
                    var f = x.Item1;
                    if (!ok) d.BeginInvoke((Action)delegate { if (este == turno && l.Remove(f)) { m.NoAbrieron.Add(f.A.A.Nombre); Contar(l, m); } });
                    Thread.Sleep(120);
                }
            }) { IsBackground = true, Name = "Abrir escena" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        // Estos solos no abren nada útil: les falta saber qué programa correr.
        static readonly string[] huecos = { "python", "pythonw", "java", "javaw", "node", "rundll32", "dllhost", "mshta", "wscript", "msiexec", "conhost", "applicationframehost" };

        // De qué manera se abre. Null: no hay forma.
        internal static Programa ParaAbrir(Programa a, List<Programa> saben)
        {
            string[] c = Shoreglass.Apps.Partir(a.Comando);
            if (a.Comando != "" && File.Exists(c[0])) return a;
            if (a.Abrir.StartsWith("shell:")) return a;
            if (huecos.Contains(Path.GetFileNameWithoutExtension(a.Exe).ToLowerInvariant())) return null;
            if (a.Exe != "" && File.Exists(a.Exe)) return new Programa { Id = a.Id, Exe = a.Exe, Abrir = a.Exe, Nombre = a.Nombre };
            var s = saben.FirstOrDefault(z => z.Abrir != "" && z.EsEl(a) && (z.Abrir.StartsWith("shell:") || File.Exists(z.Abrir)));
            if (s != null) return s;
            // Se actualizó y cambió de carpeta: X\app-1.0.9\Discord.exe pasó a X\app-1.0.10.
            try
            {
                string dir = Path.GetDirectoryName(a.Exe), casa = Path.GetDirectoryName(dir);
                if (Path.GetFileName(dir).StartsWith("app-", StringComparison.OrdinalIgnoreCase) && Directory.Exists(casa))
                {
                    string n = Directory.GetDirectories(casa, "app-*").Select(z => Path.Combine(z, Path.GetFileName(a.Exe))).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                    if (n != null) return new Programa { Id = a.Id, Exe = n, Abrir = n, Nombre = a.Nombre };
                }
            }
            catch (ArgumentException) { }
            return null;
        }

        static bool LanzarYa(Programa a)
        {
            string[] c = Shoreglass.Apps.Partir(a.Comando);
            System.Diagnostics.ProcessStartInfo i;
            if (a.Comando != "" && File.Exists(c[0])) i = new System.Diagnostics.ProcessStartInfo(c[0], c[1]) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(c[0]) };
            else if (a.Abrir.StartsWith("shell:")) i = new System.Diagnostics.ProcessStartInfo("explorer.exe", a.Abrir) { UseShellExecute = false };
            else i = new System.Diagnostics.ProcessStartInfo(a.Abrir) { UseShellExecute = true, WorkingDirectory = a.Abrir.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(a.Abrir) : "" };
            using (System.Diagnostics.Process.Start(i)) return true;
        }

        static void Contar(List<Espera> l, Marcha m)
        {
            m.Abriendo = l.Select(f => f.A.A.Nombre).Distinct().ToList();
            if (l.Count == 0 && m.Acomodada) m.Terminada = true;
            m.Cambio();
        }

        // Mira cada tanto si ya aparecieron y las pone en su lugar. Termina solo.
        static void Esperar(Jefe j, List<Espera> l, Marcha m, int este, Dispatcher d)
        {
            DateTime tope = DateTime.Now.AddMilliseconds(TopeAbrir);
            var t = espera = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(350) };
            t.Tick += delegate { Ui.Probar(delegate
            {
                if (este != turno) { t.Stop(); return; }
                DateTime ya = DateTime.Now;
                var ms = LeerMonitores();
                var abiertas = ms.Count == 0 || l.Count == 0 ? new List<Programa>() : j.LeerAbiertas();
                foreach (var f in l.ToList())
                {
                    var hay = abiertas.FirstOrDefault(x => x.EsEl(f.A.A));
                    if (hay != null) foreach (IntPtr h in hay.Ventanas.OrderBy(v => Shoreglass.Apps.Llegada(v)))
                    {
                        if (f.Usadas.Count >= f.A.Ventanas.Count) break;
                        if (f.Usadas.Contains(h) || Accesorio(h)) continue;
                        var v = f.A.Ventanas[f.Usadas.Count];
                        var p = Leer(h, ms);
                        if (p == null || p.Fija && !v.P.Fija) continue;               // el cartelito de "cargando"
                        if (!f.Vistas.ContainsKey(h)) f.Vistas[h] = ya;
                        if ((ya - f.Vistas[h]).TotalMilliseconds < 450) continue;     // recién nacida, todavía se acomoda sola
                        bool falta;
                        var va = Destino(v.P, ms, out falta);
                        if (falta) m.SinMonitor = true;
                        f.Usadas.Add(h); m.Antes.Nuevas.Add(h);
                        if (f.Primera == DateTime.MinValue) f.Primera = ya;
                        string n = f.A.A.Nombre;
                        Task.Run(delegate
                        {
                            // Muchas se vuelven a poner en su último lugar apenas abren: una segunda mirada.
                            foreach (int ms2 in new[] { 0, 1300 })
                            {
                                Thread.Sleep(ms2);
                                if (este != turno) return;
                                var o = new Orden { H = h, A = va, Nombre = n };
                                Acomodar(new List<Orden> { o }, este, IntPtr.Zero);
                                if (o.Admin) { d.BeginInvoke((Action)delegate { if (este == turno && !m.Admin.Contains(n)) { m.Admin.Add(n); m.Cambio(); } }); return; }
                            }
                        });
                    }
                    // Con una ya alcanza para decir que abrió; las otras tienen unos segundos más.
                    if (f.Usadas.Count >= f.A.Ventanas.Count || f.Primera != DateTime.MinValue && (ya - f.Primera).TotalSeconds > 8) { l.Remove(f); Contar(l, m); }
                    else if (ya > tope) { l.Remove(f); if (f.Usadas.Count == 0) m.NoAbrieron.Add(f.A.A.Nombre); Contar(l, m); }
                }
                if (l.Count == 0) { t.Stop(); if (m.Acomodada && !m.Terminada) { m.Terminada = true; m.Cambio(); } }
            }); };
            t.Start();
        }

        static void Parar()
        {
            Interlocked.Increment(ref turno);
            if (espera != null) espera.Stop();
            espera = null;
            if (EnMarcha != null) EnMarcha.Terminada = true;
        }

        // ---------- sonido ----------

        // En la fila de Sonido, así va en orden con las teclas de volumen y no traba nada.
        static void AplicarSonido(Marcha m, int este, Dispatcher d)
        {
            var e = m.E; var a = m.Antes;
            if (e.Salida == "") return;
            Sonido.Despues(delegate
            {
                if (este != turno) return;
                var l = Sonido.LeerAparatos(0);
                var va = l.FirstOrDefault(s => s.Id == e.Salida); var hoy = l.FirstOrDefault(s => s.Elegida);
                // Sin esos parlantes tampoco se toca el volumen: el número era de ellos.
                if (va == null) { d.BeginInvoke((Action)delegate { m.SinSalida = true; m.Cambio(); }); return; }
                a.Salida = hoy == null ? "" : hoy.Id; a.Nivel = Sonido.LeerNivel(); a.Mudo = Sonido.LeerVolumen() == 0; a.TocoSonido = true;
                Elegir(e.Salida, hoy);
                a.SalidaAlla = e.Salida; a.NivelAlla = Sonido.LeerNivel(); a.MudoAlla = Sonido.LeerVolumen() == 0;
                Nivel(e.Nivel, e.Mudo);
                Sonido.Refrescar();
            });
        }

        static void Elegir(string id, Salida hoy)
        {
            if (hoy != null && hoy.Id == id) return;
            Sonido.ElegirAparato(id);
            for (int i = 0; i < 20 && !Sonido.LeerAparatos(0).Any(s => s.Elegida && s.Id == id); i++) Thread.Sleep(50);
        }

        static void Nivel(int n, bool mudo)
        {
            if (n > 0 && Sonido.LeerNivel() != n || !mudo && n > 0 && Sonido.LeerVolumen() == 0) Sonido.PonerVolumen(n);
            if (mudo && Sonido.LeerVolumen() > 0) Sonido.CambiarSilencio();
        }

        // ---------- deshacer ----------

        // Todo a donde estaba. Lo que abrió la escena no se cierra: queda minimizado.
        internal static void Deshacer(Jefe j, Marcha m)
        {
            Parar();
            int este = turno;
            var d = Dispatcher.CurrentDispatcher;
            var a = m.Antes;
            Registro.Uso("escena deshecha");
            if (a.TocoCallado) Silencio.Poner(a.Callado == true, delegate { });
            Sonido.Despues(delegate
            {
                if (!a.TocoSonido) return;
                if (a.SalidaAlla != a.Salida) Nivel(a.NivelAlla, a.MudoAlla);
                if (a.Salida != "") Elegir(a.Salida, Sonido.LeerAparatos(0).FirstOrDefault(s => s.Elegida));
                Nivel(a.Nivel, a.Mudo);
                Sonido.Refrescar();
            });
            Task.Run(delegate
            {
                Ui.Probar(delegate
                {
                    foreach (var o in a.Ventanas) o.Listo = o.Movio = o.Admin = false;
                    foreach (IntPtr h in a.Nuevas) if (Nativo.IsWindow(h)) Nativo.ShowWindowAsync(h, 7);
                    Acomodar(a.Ventanas, este, a.Frente);
                    if (este == turno) Encimar(a.Fila);
                });
                d.BeginInvoke((Action)delegate { if (este == turno) Ui.Probar(delegate { Foco(j, a.Frente, IntPtr.Zero); }); });
            });
        }

        // ---------- un monitor que vuelve ----------

        class Recuerdo { public List<Pantallita> Mons; public Dictionary<IntPtr, Tuple<Puesto, uint>> V; public DateTime Cuando; }

        static readonly Dictionary<string, Recuerdo> recuerdos = new Dictionary<string, Recuerdo>();      // uno por cada combinación de monitores
        static readonly HashSet<string> idos = new HashSet<string>();
        static Recuerdo ultimo, nuevo;
        static string clave = "", claveNuevo = "", ultima = "";
        static DateTime desde = DateTime.MinValue, pausa = DateTime.MinValue;
        static bool quieto = true;
        internal static int Vueltas;            // cuántas ventanas volvieron, para las pruebas

        // Windows avisó que cambió algo de las pantallas: lo que se vea ahora ya puede estar corrido.
        public static void Cambiaron() { desde = DateTime.Now; quieto = false; nuevo = null; }

        // En cada repaso de Shoreglass, que ya sabe qué hay abierto. Anota dónde está cada ventana; si volvió un monitor, las devuelve.
        public static void Mirar(Jefe j, List<Programa> abiertas)
        {
            if (abiertas == null) return;
            DateTime ya = DateTime.Now;
            var ms = LeerMonitores();
            string k = string.Join(";", ms.Select(m => m.Id + "|" + Texto(m.Total) + "|" + m.Ppp).OrderBy(s => s, StringComparer.Ordinal));
            if (k != clave)
            {
                bool primera = clave == "";
                clave = k; Cambiaron();
                if (primera) quieto = true;
            }
            if (ultimo != null) foreach (var m in ultimo.Mons) if (!ms.Any(z => z.Id == m.Id)) idos.Add(m.Id);
            if (ms.Count == 0) return;
            double lleva = (ya - desde).TotalMilliseconds;
            if (!quieto && lleva < Calma) { j.Pronto((int)(Calma - lleva) + 30); return; }       // Windows todavía está acomodando
            if (!quieto) { quieto = true; Volver(ms, k); return; }
            if (ya < pausa) return;

            // Se anota en dos tiempos: lo último visto recién vale si un rato después las pantallas siguen igual.
            if (nuevo != null && claveNuevo == k && (ya - nuevo.Cuando).TotalMilliseconds < 1000) return;
            if (nuevo != null && claveNuevo == k)
            {
                if (recuerdos.Count > 8 && !recuerdos.ContainsKey(k)) recuerdos.Clear();
                recuerdos[k] = ultimo = nuevo; ultima = k;
            }
            nuevo = new Recuerdo { Mons = ms, Cuando = ya, V = new Dictionary<IntPtr, Tuple<Puesto, uint>>() }; claveNuevo = k;
            foreach (IntPtr h in abiertas.SelectMany(a => a.Ventanas)) { var p = Leer(h, ms); if (p != null) nuevo.V[h] = Tuple.Create(p, PidDe(h)); }
        }

        static void Volver(List<Pantallita> ms, string k)
        {
            Recuerdo r;
            var vuelven = new HashSet<string>(ms.Select(m => m.Id).Where(idos.Contains));
            idos.ExceptWith(vuelven);
            if (!recuerdos.TryGetValue(k, out r)) return;
            bool parpadeo = vuelven.Count == 0 && ultima == k;           // se fue y volvió tan rápido que no se llegó a ver
            ultima = k; ultimo = r;
            if (vuelven.Count == 0 && !parpadeo) return;
            var l = new List<Orden>();
            foreach (var x in r.V)
            {
                if (!Nativo.IsWindow(x.Key) || PidDe(x.Key) != x.Value.Item2) continue;
                var p = x.Value.Item1; var hoy = Leer(x.Key, ms);
                if (hoy == null || (parpadeo ? hoy.Mon.Id == p.Mon.Id || hoy.Abajo : !vuelven.Contains(p.Mon.Id))) continue;
                l.Add(new Orden { H = x.Key, A = p });
            }
            if (l.Count == 0) return;
            pausa = DateTime.Now.AddSeconds(4); nuevo = null;
            int este = turno;
            IntPtr frente = Nativo.LeerFrente();
            Task.Run(delegate
            {
                Ui.Probar(delegate { Acomodar(l, este, frente); });
                Vueltas = l.Count(o => o.Movio);
                Registro.Uso("volvió un monitor: " + Vueltas + " ventanas a su lugar");
            });
        }

        internal static void EmpezarDeCero() { recuerdos.Clear(); idos.Clear(); ultimo = nuevo = null; clave = claveNuevo = ultima = ""; quieto = true; pausa = desde = DateTime.MinValue; Vueltas = 0; }

        // ---------- textos ----------

        internal static string Juntar(List<string> l, int tope)
        {
            l = l.Where(s => s != "").Distinct().ToList();
            if (l.Count == 0) return "";
            if (l.Count == 1) return l[0];
            if (l.Count <= tope) return string.Join(", ", l.Take(l.Count - 1)) + Tr.E(" y ", " and ") + l.Last();
            return string.Join(", ", l.Take(tope)) + Tr.E(" y ", " and ") + (l.Count - tope) + Tr.E(" más", " more");
        }

        internal static string Programas(Escena e, int tope) { return e.Apps.Count == 0 ? Tr.E("Sin ventanas abiertas", "No open windows") : Juntar(e.Apps.OrderBy(a => a.Ventanas.Min(v => v.Z)).Select(a => a.A.Nombre).ToList(), tope); }

        internal static string Contar(Marcha m)
        {
            if (!m.Acomodada) return m.Abriendo.Count > 0 ? Tr.E("Abriendo ", "Opening ") + Juntar(m.Abriendo, 2) : Tr.E("Acomodando las ventanas", "Arranging the windows");
            var l = new List<string>();
            if (m.Abriendo.Count > 0) l.Add(Tr.E("Abriendo ", "Opening ") + Juntar(m.Abriendo, 2));
            if (m.NoAbrieron.Count > 0) l.Add(Tr.E("No pude abrir ", "Could not open ") + Juntar(m.NoAbrieron, 2));
            if (m.Admin.Count > 0) l.Add(Tr.E("Windows no deja mover ", "Windows does not allow moving ") + Juntar(m.Admin, 2));
            if (m.Lejos.Count > 0) l.Add(Juntar(m.Lejos, 2) + (m.Lejos.Count == 1 ? Tr.E(" está", " is") : Tr.E(" están", " are")) + Tr.E(" en otro escritorio", " on another desktop"));
            if (m.SinSalida) l.Add(m.E.SalidaNombre == "" ? Tr.E("El sonido quedó igual", "Sound was left as it was") : Tr.E("Sin ", "Without ") + Ui.Corto(m.E.SalidaNombre, 26) + Tr.E(", el sonido quedó igual", ", sound was left as it was"));
            if (m.SinMonitor) l.Add(Tr.E("Falta un monitor, usé los que hay", "A monitor is missing, used the ones available"));
            return l.Count > 0 ? string.Join(". ", l) : Tr.E("Todo en su lugar", "Everything in place");
        }
    }
}
