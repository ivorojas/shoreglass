using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Shoreglass
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rectangulo
    {
        public int Izq, Arr, Der, Aba;
        public int Ancho { get { return Der - Izq; } }
        public int Alto { get { return Aba - Arr; } }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Punto { public int X, Y; }

    public class Pantalla
    {
        public Rectangulo Total;
        public double Factor;       // cuánto agrandar el diseño para que mida lo mismo en centímetros que en las demás

        public bool Igual(Pantalla o) { return Total.Equals(o.Total) && Factor == o.Factor; }
    }

    // Llamadas a Windows que .NET no trae.
    public static class Nativo
    {
        public delegate bool ProcVentana(IntPtr h, IntPtr l);
        public delegate bool ProcMonitor(IntPtr h, IntPtr dc, ref Rectangulo r, IntPtr l);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct InfoMonitor
        {
            public int cb; public Rectangulo Total; public Rectangulo Trabajo; public uint flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Nombre;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct EncabezadoBitmap
        {
            public int size, w, h; public short planos, bits;
            public int compresion, tam, px, py, usados, importantes;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DatosBitmap { public int tipo, w, h, fila; public short planos, bits; public IntPtr px; }

        [DllImport("user32.dll")] public static extern bool EnumWindows(ProcVentana p, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cual);
        [DllImport("user32.dll")] public static extern IntPtr GetLastActivePopup(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SetPropW(IntPtr h, string n, IntPtr v);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetPropW(IntPtr h, string n);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rectangulo r);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool EnableWindow(IntPtr h, bool si);
        [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr h, bool alt);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int como);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int como);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr tras, int x, int y, int w, int a, uint f);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Punto p);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateDC(string d, string n, string o, IntPtr i);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr e);
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr c, ProcMonitor p, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr h, ref InfoMonitor i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] public static extern IntPtr GetClassLongPtr(IntPtr h, int i);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);

        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint op);
        [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr b, int s, int n, [Out] int[] px, ref EncabezadoBitmap i, int u);
        [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] static extern int GetObject(IntPtr h, int n, out DatosBitmap b);

        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        [DllImport("dwmapi.dll")] public static extern int DwmFlush();
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr h, ref int n, StringBuilder s);

        [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc, int i);

        internal static double Escala { get { return escala; } }
        static readonly double escala = EscalaDeWindows();
        public static double EscalaDeWindows()
        {
            IntPtr dc = GetDC(IntPtr.Zero);
            int ppp = GetDeviceCaps(dc, 88);
            ReleaseDC(IntPtr.Zero, dc);
            return ppp / 96.0;
        }

        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint que);
        public static IntPtr Raiz(IntPtr h) { IntPtr r = GetAncestor(h, 2); return r == IntPtr.Zero ? h : r; }

        public static string Clase(IntPtr h)
        {
            var s = new StringBuilder(200);
            GetClassName(h, s, 200);
            return s.ToString();
        }

        static readonly uint yo = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

        public static bool DeOtroPrograma(IntPtr h)
        {
            uint p;
            GetWindowThreadProcessId(h, out p);
            return h != IntPtr.Zero && p != yo;
        }

        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);

        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Punto p);

        // Si en ese punto de la pantalla hay algo de Shoreglass.
        public static bool Propio(Punto p) { IntPtr h = WindowFromPoint(p); return h != IntPtr.Zero && !DeOtroPrograma(h); }

        public static bool Apretada(int tecla) { return LeerTecla(tecla); }

        public static string Titulo(IntPtr h)
        {
            var s = new StringBuilder(300);
            GetWindowText(h, s, 300);
            return s.ToString();
        }

        // Windows deja "abiertas" pero invisibles algunas apps de la Tienda.
        public static bool Fantasma(IntPtr h)
        {
            int v;
            return DwmGetWindowAttribute(h, 14, out v, 4) == 0 && v != 0;
        }

        public static void Proceso(uint pid, out string exe, out string id)
        {
            exe = ""; id = "";
            IntPtr p = OpenProcess(0x1000, false, pid);
            if (p == IntPtr.Zero) return;
            try
            {
                var s = new StringBuilder(1024);
                int n = 1024;
                if (QueryFullProcessImageName(p, 0, s, ref n)) exe = s.ToString();
                n = 512;
                var a = new StringBuilder(512);
                if (GetApplicationUserModelId(p, ref n, a) == 0) id = a.ToString();
            }
            finally { CloseHandle(p); }
        }

        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint color, out byte alfa, out uint que);

        // La ventana "siempre arriba" y opaca que tapa un monitor entero (una pantalla negra, un protector). Cero si no hay.
        public static IntPtr TapaTodo(Rectangulo m)
        {
            IntPtr r = IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr x)
            {
                if (!IsWindowVisible(h)) return true;
                int ex = GetWindowLong(h, -20);
                if ((ex & 8) == 0) return false;                 // vienen de arriba hacia abajo: acá empiezan las comunes
                Rectangulo z; uint c, q; byte a;
                if (DeOtroPrograma(h) && GetWindowRect(h, out z) && z.Izq <= m.Izq && z.Arr <= m.Arr && z.Der >= m.Der && z.Aba >= m.Aba && !Fantasma(h)
                    && ((ex & 0x80000) == 0 || GetLayeredWindowAttributes(h, out c, out a, out q) && q == 2 && a == 255)) r = h;
                return true;
            }, IntPtr.Zero);
            return r;
        }

        // Un juego o un video en pantalla completa en ese monitor.
        public static bool HayCompleta(Rectangulo mon)
        {
            return EsCompleta(GetForegroundWindow(), mon);
        }

        public static bool EsCompleta(IntPtr v, Rectangulo mon)
        {
            if (v == IntPtr.Zero || !DeOtroPrograma(v) || v == GetShellWindow() || IsZoomed(v)) return false;
            string c = Clase(v);
            if (c == "Progman" || c == "WorkerW" || c == "Windows.UI.Core.CoreWindow" || c == "XamlExplorerHostIslandWindow") return false;
            Rectangulo r;
            return GetWindowRect(v, out r) && r.Izq <= mon.Izq && r.Arr <= mon.Arr && r.Der >= mon.Der && r.Aba >= mon.Aba
                && (GetWindowLong(v, -16) & 0xC00000) != 0xC00000;
        }

        // A un programa de administrador Windows no le deja pasar la orden directa, pero sí la misma orden del menú de su ventana.
        public static void Minimizar(IntPtr h) { if (!ShowWindowAsync(h, 6)) PostMessage(h, 0x112, (IntPtr)0xF020, IntPtr.Zero); }
        public static void Restaurar(IntPtr h) { if (!ShowWindowAsync(h, 9)) PostMessage(h, 0x112, (IntPtr)0xF120, IntPtr.Zero); }
        public static void Cerrar(IntPtr h) { if (!PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero)) PostMessage(h, 0x112, (IntPtr)0xF060, IntPtr.Zero); }

        public static void Teclas(params byte[] t)
        {
            foreach (byte k in t) keybd_event(k, 0, 0, UIntPtr.Zero);
            for (int i = t.Length - 1; i >= 0; i--) keybd_event(t[i], 0, 2, UIntPtr.Zero);
        }

        // Se pueden reemplazar para probar sin tocar la PC (ver pruebas).
        internal static Func<Punto> LeerMouse = delegate { Punto p; return GetCursorPos(out p) ? p : new Punto { X = int.MinValue }; };
        internal static Func<int, bool> LeerTecla = delegate(int k) { return (GetAsyncKeyState(k) & 0x8000) != 0; };
        // El 1 del final dice si se apretó desde la última vez que se preguntó: así un toque más corto que la espera no se pierde.
        internal static Func<int, bool> LeerBoton = delegate(int k) { return (GetAsyncKeyState(k) & 0x8001) != 0; };
        internal static Func<IntPtr> LeerFrente = GetForegroundWindow;
        internal static Func<IntPtr, bool> PonerFrente = SetForegroundWindow;
        internal static Func<List<Pantalla>> LeerPantallas = Monitores;
        internal static Func<int, int, int, int, int[]> LeerFondo = Lupa.Sacar;

        // El diseño está pensado a 4,28 píxeles por milímetro (un 27" de 2560x1440).
        // Al suspender o apagar, un monitor deja de decir cuánto mide por un rato: vale lo último que dijo.
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, double> medidos = new System.Collections.Concurrent.ConcurrentDictionary<string, double>();

        static double Factor(IntPtr h, string monitor, Rectangulo total)
        {
            string k = monitor + "|" + total.Ancho + "x" + total.Alto;
            double antes, r = 0;
            IntPtr dc = CreateDC(null, monitor, null, IntPtr.Zero);
            if (dc != IntPtr.Zero)
            {
                r = Factor(total.Ancho, total.Alto, GetDeviceCaps(dc, 4), GetDeviceCaps(dc, 6));
                DeleteDC(dc);
            }
            if (r > 0) return medidos[k] = r;
            if (medidos.TryGetValue(k, out antes)) return antes;
            // Proyectores y televisores mienten o no dicen su tamaño: vale la escala que elegiste en Windows para esa pantalla.
            uint x, y;
            return Tope(total.Alto, GetDpiForMonitor(h, 0, out x, out y) == 0 ? x / 96.0 : EscalaDeWindows());
        }

        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr h, int que, out uint x, out uint y);

        // Se usa la diagonal, así da igual si el monitor está girado. Cero: lo que dice el monitor no tiene sentido.
        internal static double Factor(int ancho, int alto, int mmAncho, int mmAlto)
        {
            double mm = Math.Sqrt((double)mmAncho * mmAncho + (double)mmAlto * mmAlto), porMm = mm < 1 ? 0 : Math.Sqrt((double)ancho * ancho + (double)alto * alto) / mm;
            return mm < 180 || mm > 1300 || porMm < 2 || porMm > 16 ? 0 : Tope(alto, porMm / 4.28);
        }

        // En una notebook, el mismo tamaño que en un monitor de 27" se come la pantalla: la barra nunca pasa del 7,5 % del alto.
        static double Tope(int alto, double f) { return Math.Max(0.7, Math.Min(Math.Min(4, alto * 0.075 / 66), f)); }

        static List<Pantalla> Monitores()
        {
            var l = new List<Pantalla>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr h, IntPtr dc, ref Rectangulo r, IntPtr x)
            {
                var i = new InfoMonitor();
                i.cb = Marshal.SizeOf(i);
                if (GetMonitorInfo(h, ref i)) l.Add(new Pantalla { Total = i.Total, Factor = Factor(h, i.Nombre, i.Total) });
                return true;
            }, IntPtr.Zero);
            return l;
        }

        internal static int[] Capturar(int x, int y, int w, int h)
        {
            IntPtr dc = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(dc), bmp = CreateCompatibleBitmap(dc, w, h);
            IntPtr viejo = SelectObject(mem, bmp);
            BitBlt(mem, 0, 0, w, h, dc, x, y, 0x00CC0020);
            SelectObject(mem, viejo);
            if (foto.Length < w * h || foto.Length > 4 * w * h + 400000) foto = new int[w * h];
            Copiar(bmp, w, h, foto);
            DeleteObject(bmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, dc);
            return foto;
        }

        static int[] foto = new int[0];       // solo la usa Vidrio, de a uno por vez

        public static bool Medir(IntPtr bmp, out int w, out int h)
        {
            DatosBitmap d;
            bool ok = GetObject(bmp, Marshal.SizeOf(typeof(DatosBitmap)), out d) != 0;
            w = d.w; h = Math.Abs(d.h);
            return ok && w > 0 && h > 0;
        }

        public static int[] Pixeles(IntPtr bmp, int w, int h)
        {
            var px = new int[w * h];
            Copiar(bmp, w, h, px);
            return px;
        }

        static void Copiar(IntPtr bmp, int w, int h, int[] px)
        {
            var i = new EncabezadoBitmap { size = 40, w = w, h = -h, planos = 1, bits = 32 };
            IntPtr dc = GetDC(IntPtr.Zero);
            GetDIBits(dc, bmp, 0, h, px, ref i, 0);
            ReleaseDC(IntPtr.Zero, dc);
        }
    }
}
