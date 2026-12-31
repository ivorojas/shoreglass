using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Shoreglass
{
    // Con un menú o un panel abierto, el clic de afuera solo lo cierra: no le llega a lo que hay abajo (un video, un botón).
    // Vale para lo de Shoreglass y para los menús que abren los programas desde los íconos ocultos, que muchas veces quedan colgados.
    // El teclado queda en la ventana que tocaste, no en la que estabas. Y si venías de un juego en pantalla completa ese clic sí llega: no es para cerrar, es para irte ahí.
    // El gancho del mouse existe únicamente mientras hay algo abierto.
    public static class Afuera
    {
        delegate IntPtr Gancho(int n, IntPtr w, IntPtr l);
        delegate bool Enumerar(IntPtr h, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct Hilo_ { public int Mide, Como; public IntPtr Activa, Foco, Captura, DuenioMenu, Moviendo, Cursor; public Rectangulo Caja; }
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookExW(int que, Gancho f, IntPtr m, uint hilo);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr g);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr g, int n, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string n);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Punto p);
        [DllImport("user32.dll")] static extern bool EnumWindows(Enumerar f, IntPtr l);
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint hilo, ref Hilo_ i);

        internal static bool Real = true;
        internal static Func<Punto, IntPtr> Bajo = WindowFromPoint;
        static readonly Gancho gancho = AlTocar;                 // guardado para que no lo borre el recolector
        static Dispatcher hilo;
        static IntPtr puesto;
        static volatile bool hay;
        static int soltar;                                       // botones cuyo "soltar" también se traga
        static Action<Punto> aviso;

        // Desde el hilo que mira el mouse: si hay algo de Shoreglass abierto. Es barato cuando nada cambia.
        public static void Mirar(bool abierto, Action<Punto> tocaron)
        {
            aviso = tocaron;
            bool quiere = abierto || ajeno != IntPtr.Zero;
            if (quiere == hay) return;
            hay = quiere;
            if (!Real) return;
            if (hilo == null)
            {
                if (!quiere) return;
                var listo = new ManualResetEventSlim(false);
                new Thread(delegate() { hilo = Dispatcher.CurrentDispatcher; listo.Set(); Dispatcher.Run(); }) { IsBackground = true, Name = "Afuera", Priority = ThreadPriority.Highest }.Start();
                listo.Wait(1000);
            }
            if (hilo != null) hilo.BeginInvoke((Action)Poner, DispatcherPriority.Send);
        }

        static void Poner()
        {
            if (hay && puesto == IntPtr.Zero) { soltar = 0; puesto = SetWindowsHookExW(14, gancho, GetModuleHandleW(null), 0); }
            // Si se está tragando un clic, espera a que sueltes el botón: un "soltar" suelto confunde a los programas.
            else if (!hay && puesto != IntPtr.Zero && soltar == 0) { UnhookWindowsHookEx(puesto); puesto = IntPtr.Zero; }
        }

        static IntPtr AlTocar(int n, IntPtr w, IntPtr l)
        {
            int m = (int)w;
            if (n == 0 && m != 0x200 && m != 0x20A && m != 0x20E)
            {
                try { if (Traga(m, new Punto { X = Marshal.ReadInt32(l), Y = Marshal.ReadInt32(l, 4) })) return (IntPtr)1; } catch { }
            }
            return CallNextHookEx(puesto, n, w, l);
        }

        // Si ese clic hay que comérselo.
        internal static bool Traga(int m, Punto p)
        {
            int boton = m == 0x201 || m == 0x202 ? 1 : m == 0x204 || m == 0x205 ? 2 : m == 0x207 || m == 0x208 ? 4 : m == 0x20B || m == 0x20C ? 8 : 0;
            if (boton == 0) return false;
            bool baja = m == 0x201 || m == 0x204 || m == 0x207 || m == 0x20B;
            if (!baja)
            {
                if ((soltar & boton) == 0) return false;
                soltar &= ~boton;
                if (!hay && hilo != null) hilo.BeginInvoke((Action)Poner);
                return true;
            }
            if (!hay) return false;
            IntPtr h = Bajo(p);
            if (h != IntPtr.Zero && !Nativo.DeOtroPrograma(h)) return false;            // tocaste el menú, el panel o la barra
            if (h != IntPtr.Zero && ajeno != IntPtr.Zero && EsDelMenu(h)) return false;
            IntPtr v = Nativo.LeerFrente();
            tocada = Nativo.Raiz(h);
            bool pasa = tocada != IntPtr.Zero && DeUnJuego(Nativo.DeOtroPrograma(v) ? v : ultima, tocada);
            if (!pasa) soltar |= boton;
            var a = aviso;
            if (a != null) Task.Run(delegate { a(p); });
            return !pasa;
        }

        // ---------- dónde queda el teclado ----------

        static volatile IntPtr ultima_ = IntPtr.Zero, tocada_ = IntPtr.Zero;
        static IntPtr ultima { get { return ultima_; } set { ultima_ = value; } }        // la última ventana de otro programa que usaste
        static IntPtr tocada { get { return tocada_; } set { tocada_ = value; } }
        internal static volatile List<Pantalla> Monitores = new List<Pantalla>();

        internal static void Usaste(IntPtr v) { if (v != IntPtr.Zero && Nativo.DeOtroPrograma(v)) ultima = v; }

        // Venías de algo en pantalla completa (o que se minimizó solo al perder el teclado, como hacen algunos juegos) y tocaste otra ventana.
        static bool DeUnJuego(IntPtr de, IntPtr a)
        {
            if (de == IntPtr.Zero || !Nativo.IsWindow(de) || Nativo.Raiz(de) == a) return false;
            return Nativo.IsIconic(de) || Monitores.Any(m => Nativo.EsCompleta(de, m.Total));
        }

        // Al cerrar lo nuestro, Windows (o el propio panel) le daría el teclado a la ventana de antes: va a la que tocaste.
        internal static void IrALaTocada()
        {
            IntPtr h = tocada, v = Nativo.LeerFrente();
            tocada = IntPtr.Zero;
            if (h == IntPtr.Zero || v == IntPtr.Zero || Nativo.DeOtroPrograma(v)) return;          // el teclado no lo teníamos nosotros
            if (Nativo.IsWindow(h) && Nativo.IsWindowVisible(h) && Nativo.DeOtroPrograma(h) && (Nativo.GetWindowLong(h, -20) & 0x8000000) == 0) Nativo.PonerFrente(h);
        }

        // ---------- menús de otros programas, abiertos desde los íconos ocultos ----------

        static volatile IntPtr ajeno_ = IntPtr.Zero;
        static IntPtr ajeno { get { return ajeno_; } set { ajeno_ = value; } }
        static uint programa;
        static IntPtr volver;
        static int turno;
        internal static bool HayAjeno { get { return ajeno != IntPtr.Zero; } }

        static List<IntPtr> Carteles_(uint pid)
        {
            var l = new List<IntPtr>();
            EnumWindows(delegate(IntPtr h, IntPtr z) { uint p; if (Nativo.IsWindowVisible(h)) { Nativo.GetWindowThreadProcessId(h, out p); if (p == pid && EsCartel(h)) l.Add(h); } return true; }, IntPtr.Zero);
            return l;
        }

        // Un menú o una ventanita suelta: sin barra de título y chica. Las ventanas de verdad del programa no cuentan.
        static bool EsCartel(IntPtr h)
        {
            if (Nativo.Clase(h) == "#32768") return true;
            Rectangulo r;
            int e = Nativo.GetWindowLong(h, -16);
            return (e & 0xC00000) != 0xC00000 && (e & 0x40000000) == 0 && !Nativo.Fantasma(h) && Nativo.GetWindowRect(h, out r) && r.Ancho > 30 && r.Alto > 20 && r.Ancho < 900 && r.Alto < 1100;
        }

        static bool EsDelMenu(IntPtr h) { uint p; Nativo.GetWindowThreadProcessId(h, out p); return p == programa && (h == ajeno || Nativo.Clase(h) == "#32768" || EsCartel(Nativo.Raiz(h))); }

        // Se tocó un ícono oculto: si ese programa saca un menú, me hago cargo de que se cierre.
        public static void Esperar(uint pid, IntPtr antes)
        {
            int este = Interlocked.Increment(ref turno);
            var habia = new HashSet<IntPtr>(Carteles_(pid));
            volver = antes;
            Task.Run(delegate
            {
                IntPtr h = IntPtr.Zero;
                for (int i = 0; i < 80 && este == turno && h == IntPtr.Zero; i++) { h = Carteles_(pid).FirstOrDefault(z => !habia.Contains(z)); if (h == IntPtr.Zero) Thread.Sleep(25); }
                if (h == IntPtr.Zero || este != turno) return;
                programa = pid; ajeno = h;
                while (este == turno && Vive(h, pid)) Thread.Sleep(60);
                if (este == turno) ajeno = IntPtr.Zero;
            });
        }

        static bool Vive(IntPtr h, uint pid) { uint p; if (!Nativo.IsWindowVisible(h) || Nativo.Fantasma(h)) return false; Nativo.GetWindowThreadProcessId(h, out p); return p == pid; }

        // Lo cierra de verdad: primero por las buenas, y si no hace caso, insistiendo.
        public static void CerrarAjeno()
        {
            IntPtr h = ajeno, v = volver;
            uint pid = programa;
            if (h == IntPtr.Zero) return;
            Task.Run(delegate
            {
                uint nada;
                var i = new Hilo_ { Mide = Marshal.SizeOf(typeof(Hilo_)) };
                GetGUIThreadInfo(Nativo.GetWindowThreadProcessId(h, out nada), ref i);
                bool menu = Nativo.Clase(h) == "#32768";
                int paso = 0;
                for (int n = 0; n < 40 && Vive(h, pid); n++)
                {
                    if (n % 5 == 0)
                    {
                        paso++;
                        if (paso == 1 && i.DuenioMenu != IntPtr.Zero) Nativo.PostMessage(i.DuenioMenu, 0x1F, IntPtr.Zero, IntPtr.Zero);       // cancelar lo que esté haciendo
                        else if (paso <= 2 && menu) Nativo.PostMessage(h, 0x1E6, IntPtr.Zero, IntPtr.Zero);                                     // cerrar todos los menús
                        else if (paso <= 3) { Nativo.PostMessage(h, 0x100, (IntPtr)0x1B, (IntPtr)0x00010001); Nativo.PostMessage(h, 0x101, (IntPtr)0x1B, unchecked((IntPtr)(int)0xC0010001)); }
                        else if (paso <= 4) { Nativo.PostMessage(h, 0x6, IntPtr.Zero, IntPtr.Zero); Nativo.PostMessage(h, 0x8, IntPtr.Zero, IntPtr.Zero); }        // perdiste el foco
                        else if (paso == 5) { Nativo.SetForegroundWindow(h); Thread.Sleep(40); if (v != IntPtr.Zero && Nativo.IsWindow(v)) Nativo.SetForegroundWindow(v); }
                    }
                    Thread.Sleep(20);
                }
                if (Vive(h, pid)) Registro.Uso("un menú de otro programa no se cerró"); 
                if (ajeno == h) ajeno = IntPtr.Zero;
                if (v != IntPtr.Zero && Nativo.IsWindow(v) && !Nativo.IsIconic(v) && !Nativo.DeOtroPrograma(Nativo.GetForegroundWindow())) Nativo.SetForegroundWindow(v);
            });
        }
    }
}
