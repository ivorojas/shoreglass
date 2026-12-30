using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shoreglass
{
    public class IconoOculto
    {
        public IntPtr Ventana;
        public uint Id, Mensaje, Version;
        public Guid Guid_;
        public string Texto = "";
        public ImageSource Imagen;
        public bool Escondido;
        public Action<bool, bool> Tocado;       // solo el de Shoreglass: derecho, doble
        internal int Cambio_, Pedido_;          // cuándo cambió su dibujo por última vez, y cuándo se le pidió repetirlo
        internal string Exe;                    // el archivo del programa, sin la carpeta

        // Con qué se lo reconoce la próxima vez que se prenda la PC.
        internal string Clave
        {
            get
            {
                if (Tocado != null) return "orilla";
                if (Exe == null)
                {
                    uint pid; string e, id;
                    Nativo.GetWindowThreadProcessId(Ventana, out pid);
                    Nativo.Proceso(pid, out e, out id);
                    Exe = System.IO.Path.GetFileName(e).ToLowerInvariant();
                }
                return Exe + "|" + (Guid_ != Guid.Empty ? Guid_.ToString() : Id.ToString());
            }
        }

        // Estos íconos vienen chicos (16 píxeles): se dibujan a su tamaño real, porque agrandados se ven borrosos. Los grandes se achican.
        internal ImageSource Dibujo(int px)
        {
            if (Tocado != null) return Logo_(px);
            if (hecho == null || hechoDe != Imagen || hechoPx != px) { hechoDe = Imagen; hechoPx = px; hecho = Nitido.Achicar(Imagen, px); }
            return hecho;
        }

        ImageSource hecho, hechoDe; int hechoPx;

        static readonly Dictionary<int, ImageSource> logos = new Dictionary<int, ImageSource>();
        static ImageSource Logo_(int px) { ImageSource s; if (!logos.TryGetValue(px, out s)) logos[px] = s = Logo.Dibujar(px); return s; }
    }

    // Los programas ponen su ícono junto al reloj mandándole un mensaje a la ventana "Shell_TrayWnd".
    // Acá hay una con ese nombre que anota lo que llega y se lo reenvía a la barra verdadera, así Windows sigue igual.
    public static partial class Bandeja
    {
        delegate IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ClaseVentana
        {
            public int cb, estilo; public Proc proc; public int x1, x2; public IntPtr inst, icono, cursor, fondo;
            public string menu, nombre; public IntPtr chico;
        }

        [StructLayout(LayoutKind.Sequential)] struct Copia { public IntPtr que; public int cb; public IntPtr p; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassExW(ref ClaseVentana c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowExW(int ex, string c, string t, uint e, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string s);
        [DllImport("user32.dll")] static extern bool SendNotifyMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr CopyIcon(IntPtr h);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string s);

        static readonly List<IconoOculto> lista = new List<IconoOculto>();
        static readonly Proc proc = Recibir;          // guardado acá para que no lo borre el recolector
        static Dispatcher hilo;
        static IntPtr ventana;
        static Rect ultimo = Rect.Empty;

        public static event Action Cambio;
        public static IconoOculto Propio;       // el de Shoreglass, siempre primero

        public static void Empezar()
        {
            var t = new Thread(delegate()
            {
                hilo = Dispatcher.CurrentDispatcher;
                hilo.UnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e) { Registro.Error(e.Exception); e.Handled = true; };
                try
                {
                    IntPtr yo = GetModuleHandleW(null);
                    foreach (string n in new[] { "Shell_TrayWnd", "TrayNotifyWnd", "ShoreglassTasks" })
                    {
                        var c = new ClaseVentana { proc = proc, inst = yo, nombre = n };
                        c.cb = Marshal.SizeOf(c);
                        if (RegisterClassExW(ref c) == 0 && Marshal.GetLastWin32Error() != 1410) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                    }
                    // Invisible para vos (sin estilo visible) y primera en la fila para los programas.
                    ventana = CreateWindowExW(0x8 | 0x80 | 0x8000000, "Shell_TrayWnd", "", 0x80000000, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, yo, IntPtr.Zero);
                    if (ventana == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                    CreateWindowExW(0, "TrayNotifyWnd", "", 0x40000000, 0, 0, 0, 0, ventana, IntPtr.Zero, yo, IntPtr.Zero);
                    Nativo.SetPropW(ventana, "TaskbandHWND", CreateWindowExW(0, "ShoreglassTasks", "", 0, 0, 0, 0, 0, (IntPtr)(-3), IntPtr.Zero, yo, IntPtr.Zero));
                    Adelante();
                    creada = RegisterWindowMessageW("TaskbarCreated");
                    repetir = new DispatcherTimer(); repetir.Interval = TimeSpan.FromMilliseconds(120);
                    repetir.Tick += delegate { repetir.Stop(); Ui.Probar(QueRepitan); };
                    PrepararBusqueda();
                    // Primero los ganchos y después el pedido: mientras contestan hay que defender el lugar.
                    gancho1 = SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, algoPaso, 0, 0, 0);
                    gancho2 = SetWinEventHook(0x8004, 0x8004, IntPtr.Zero, algoPaso, 0, 0, 0);
                    // Le pide a cada programa que vuelva a mandar su ícono.
                    SendNotifyMessageW((IntPtr)0xFFFF, creada, IntPtr.Zero, IntPtr.Zero);
                    var reloj = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                    reloj.Tick += delegate { if (Atenta) Primera(); Adelante(); Limpiar(); Progreso.Limpiar(); };
                    reloj.Start();
                }
                catch (Exception e) { Registro.Error(e); }
                Dispatcher.Run();
                if (gancho1 != IntPtr.Zero) UnhookWinEvent(gancho1);
                if (gancho2 != IntPtr.Zero) UnhookWinEvent(gancho2);
                if (ventana != IntPtr.Zero) { DestroyWindow(ventana); ventana = IntPtr.Zero; }
            }) { IsBackground = true, Name = "Bandeja" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        public static void Terminar()
        {
            if (hilo == null) return;
            hilo.InvokeShutdown(); hilo = null;
            lock (lista) lista.Clear();
            Avisar();
        }

        static void Adelante() { Nativo.SetWindowPos(ventana, (IntPtr)(-1), 0, 0, 0, 0, 0x413); }

        // ---------- seguir primera en la fila ----------

        // Cuando un programa muestra algo por encima de todo (el cartel de una grabación, por ejemplo), Windows trae su barra al frente
        // y queda antes que esta. Lo que los programas digan de su ícono en ese rato le llega solo a Windows, y acá quedaría el dibujo viejo.
        delegate void AlgoPaso(IntPtr g, uint que, IntPtr h, int objeto, int hijo, uint hilo_, uint cuando);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint desde, uint hasta, IntPtr m, AlgoPaso f, uint pid, uint hilo_, uint modo);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr g);
        static readonly AlgoPaso algoPaso = Paso;
        static IntPtr gancho1, gancho2;
        static uint creada;
        static readonly Dictionary<uint, int> movidos = new Dictionary<uint, int>();       // qué programa mostró algo, y cuándo
        static DispatcherTimer repetir;
        internal static bool Atenta = true;          // para comparar en las pruebas
        internal static int Adelantadas;             // cuántas veces hubo que recuperar el lugar

        static void Paso(IntPtr g, uint que, IntPtr h, int objeto, int hijo, uint hilo_, uint cuando)
        {
            if (que == 0x8002 && objeto == 0 && hijo == 0)
            {
                uint pid;
                Nativo.GetWindowThreadProcessId(h, out pid);
                if (movidos.Count > 200) movidos.Clear();
                movidos[pid] = Environment.TickCount;
            }
            if (Atenta) Primera();
        }

        static void Primera()
        {
            if (ventana == IntPtr.Zero || Nativo.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null) == ventana) return;
            Adelante();
            Adelantadas++;
            repetir.Stop(); repetir.Start();
            buscar.Stop(); buscar.Start();
        }

        // Pudo haberse perdido un cambio de cualquiera. Se le pide que lo mande otra vez al que se movió recién y a todos los que vienen cambiando su ícono
        // (grabando o no, mensajes sin leer, conectado o no). Es el mismo pedido que hace Windows cuando su barra se reinicia: todos lo saben contestar.
        // Al que siempre tiene el mismo dibujo no hay nada que preguntarle.
        static void QueRepitan()
        {
            int ya = Environment.TickCount;
            var v = new HashSet<IntPtr>();
            lock (lista)
                foreach (var i in lista)
                {
                    uint pid; int cuando;
                    Nativo.GetWindowThreadProcessId(i.Ventana, out pid);
                    bool semovio = movidos.TryGetValue(pid, out cuando) && ya - cuando < 2000;
                    if (!semovio && (i.Cambio_ == 0 || ya - i.Cambio_ > 3600000 || ya - i.Pedido_ < 1500)) continue;
                    i.Pedido_ = ya;
                    v.Add(i.Ventana);
                }
            foreach (var h in v) SendNotifyMessageW(h, creada, IntPtr.Zero, IntPtr.Zero);
        }

        static void Limpiar()
        {
            int n;
            lock (lista) n = lista.RemoveAll(i => !Nativo.IsWindow(i.Ventana));
            if (n > 0) Avisar();
        }

        static void Avisar() { var c = Cambio; if (c != null) c(); }

        public static List<IconoOculto> Lista()
        {
            List<IconoOculto> l;
            lock (lista) l = lista.Where(i => !i.Escondido && i.Imagen != null && Nativo.IsWindow(i.Ventana)).ToList();
            if (Propio != null) l.Insert(0, Propio);
            return l;
        }

        // ---------- cuáles van a la vista en la barra y cuáles en el cuadro ----------

        internal static readonly List<string> Vistos = new List<string>(), Guardados = new List<string>();      // claves, en su orden
        internal static Action AlOrdenar;
        static IconoOculto llevado; static bool ensayoVista, antesVista; static int ensayoEn, antesEn;

        public static List<IconoOculto> ALaVista() { return Repartir(true); }
        public static List<IconoOculto> Ocultos() { return Repartir(false); }

        static List<IconoOculto> Repartir(bool vista)
        {
            var l = Lista();
            lock (Vistos)
            {
                Casar(l);
                var orden = vista ? Vistos : Guardados;
                var r = l.Where(i => i != llevado && Vistos.Contains(i.Clave) == vista).OrderBy(i => { int n = orden.IndexOf(i.Clave); return n < 0 ? int.MaxValue : n; }).ToList();
                if (llevado != null && ensayoVista == vista && l.Contains(llevado)) r.Insert(Math.Min(ensayoEn, r.Count), llevado);
                return r;
            }
        }

        // Hay programas que cambian el número de su ícono cada vez que arrancan. Si es el único de ese programa, es el mismo.
        static void Casar(List<IconoOculto> l)
        {
            var hay = l.Select(i => i.Clave).ToList();
            foreach (var i in l)
            {
                string k = i.Clave;
                if (i.Tocado != null || Vistos.Contains(k) || Guardados.Contains(k) || i.Exe == "" || l.Count(z => z.Exe == i.Exe) != 1) continue;
                foreach (var orden in new[] { Vistos, Guardados })
                {
                    var suyas = orden.Where(z => z.StartsWith(i.Exe + "|", StringComparison.Ordinal)).ToList();
                    if (suyas.Count == 1 && !hay.Contains(suyas[0])) { orden[orden.IndexOf(suyas[0])] = k; break; }
                }
            }
        }

        // Empieza a llevarse uno (o ninguno). Los demás se corren según dónde quedaría.
        internal static void Llevar(IconoOculto i)
        {
            if (i != null)
            {
                antesVista = ALaVista().Contains(i);
                antesEn = Math.Max(0, (antesVista ? ALaVista() : Ocultos()).IndexOf(i));
                ensayoVista = antesVista; ensayoEn = antesEn;
            }
            llevado = i;
        }

        // en: -1 es donde estaba. Devuelve si cambió algo.
        internal static bool Ensayar(bool vista, int en)
        {
            if (en < 0) { vista = antesVista; en = antesEn; }
            if (vista == ensayoVista && en == ensayoEn) return false;
            ensayoVista = vista; ensayoEn = en;
            return true;
        }

        // Queda donde está ahora, y se guarda.
        internal static bool Dejar()
        {
            var i = llevado;
            if (i == null) return false;
            var otros = Repartir(ensayoVista).Where(z => z != i).Select(z => z.Clave).ToList();
            int en = Math.Min(ensayoEn, otros.Count);
            bool cambio = ensayoVista != antesVista || en != antesEn;
            llevado = null;
            if (!cambio) return false;
            lock (Vistos)
            {
                string k = i.Clave;
                Vistos.Remove(k); Guardados.Remove(k);
                var orden = ensayoVista ? Vistos : Guardados;
                foreach (string z in otros) if (!orden.Contains(z)) orden.Add(z);
                // Los de programas que ahora están cerrados conservan su lugar.
                orden.Insert(en < otros.Count ? orden.IndexOf(otros[en]) : en > 0 ? orden.IndexOf(otros[en - 1]) + 1 : orden.Count, k);
                if (Guardados.Count > 150) Guardados.RemoveRange(0, Guardados.Count - 150);
            }
            if (AlOrdenar != null) AlOrdenar();
            return true;
        }

        static IntPtr Reenviar(uint m, IntPtr w, IntPtr l, uint espera = 1500)
        {
            IntPtr h = IntPtr.Zero, r = IntPtr.Zero;
            while ((h = Nativo.FindWindowEx(IntPtr.Zero, h, "Shell_TrayWnd", null)) != IntPtr.Zero)
                if (Nativo.DeOtroPrograma(h)) { Nativo.SendMessageTimeout(h, m, w, l, 2, espera, out r); break; }
            return r;
        }

        static IntPtr Recibir(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            try
            {
                if (m == 0x4A)      // WM_COPYDATA
                {
                    var c = (Copia)Marshal.PtrToStructure(l, typeof(Copia));
                    int que = c.que.ToInt32();
                    if (que == 1 && c.cb >= 32)
                    {
                        bool mio = Anotar(c.p, c.cb);
                        IntPtr r = Reenviar(m, w, l);
                        return mio ? (IntPtr)1 : r;
                    }
                    // "¿Dónde está mi ícono?": algunos abren su menú al lado.
                    if (que == 3 && c.cb >= 8 && !ultimo.IsEmpty)
                    {
                        bool esquina = Marshal.ReadInt32(c.p, 4) == 1;
                        int x = (int)(esquina ? ultimo.Left : ultimo.Right), y = (int)(esquina ? ultimo.Top : ultimo.Bottom);
                        return (IntPtr)(y << 16 | x & 0xFFFF);
                    }
                    return Reenviar(m, w, l, que == 0 ? 8000u : 1500u);           // 0: reservar lugar. El Explorador contesta recién cuando acomodó las ventanas
                }
                if (m >= 0x400 && h != ventana && Progreso.Recibir(m, w, l)) return IntPtr.Zero;
                if (h == ventana && m >= 0x400) return Reenviar(m, w, l);
                if (m == 0x10 || m == 0x12) return IntPtr.Zero;
            }
            catch (Exception e) { Registro.Error(e); }
            return DefWindowProcW(h, m, w, l);
        }

        static string Cadena(IntPtr p, int largo)
        {
            string s = Marshal.PtrToStringUni(p, largo);
            int i = s.IndexOf('\0');
            return i < 0 ? s : s.Substring(0, i);
        }

        // Volumen, red y batería: ya están en la barra. El de quitar los USB (7820ae78) es de la misma familia y sí va.
        static readonly HashSet<Guid> YaEstan = new HashSet<Guid> { new Guid("7820ae73-23e3-4229-82c1-e41cb67d5b9c"), new Guid("7820ae74-23e3-4229-82c1-e41cb67d5b9c"), new Guid("7820ae75-23e3-4229-82c1-e41cb67d5b9c") };

        // Formato de NOTIFYICONDATA de 32 bits, igual para todos los programas. Antes van la firma y la orden.
        static bool Anotar(IntPtr p, int cb)
        {
            if ((uint)Marshal.ReadInt32(p) != 0x34753423) return false;
            int orden = Marshal.ReadInt32(p, 4);
            IntPtr v = (IntPtr)(uint)Marshal.ReadInt32(p, 12);
            uint id = (uint)Marshal.ReadInt32(p, 16), que = (uint)Marshal.ReadInt32(p, 20);
            Guid g = Guid.Empty;
            if ((que & 0x20) != 0 && cb >= 960)
            {
                var b = new byte[16];
                Marshal.Copy(IntPtr.Add(p, 944), b, 0, 16);
                g = new Guid(b);
            }
            if (YaEstan.Contains(g)) return false;

            lock (lista)
            {
                var i = lista.FirstOrDefault(z => g != Guid.Empty ? z.Guid_ == g : z.Ventana == v && z.Id == id);
                if (orden == 2) { if (i == null) return false; lista.Remove(i); }
                else if (orden == 4) { if (i == null) return false; i.Version = (uint)Marshal.ReadInt32(p, 808); return true; }
                else if (orden > 1) return i != null;
                else
                {
                    if (i == null)
                    {
                        if (v == IntPtr.Zero || orden == 1 && (que & 2) == 0) return false;
                        lista.Add(i = new IconoOculto { Ventana = v, Id = id, Guid_ = g });
                    }
                    if (v != IntPtr.Zero) i.Ventana = v;
                    i.Id = id;
                    if ((que & 1) != 0) i.Mensaje = (uint)Marshal.ReadInt32(p, 24);
                    if ((que & 2) != 0) { var im = Imagen((IntPtr)Marshal.ReadInt32(p, 28)); if (im != null) i.Imagen = im; if (orden == 1) i.Cambio_ = Environment.TickCount | 1; }
                    if ((que & 4) != 0 && cb >= 288) i.Texto = Cadena(IntPtr.Add(p, 32), 128);
                    if ((que & 8) != 0 && cb >= 296 && (Marshal.ReadInt32(p, 292) & 1) != 0) i.Escondido = (Marshal.ReadInt32(p, 288) & 1) != 0;
                }
            }
            Avisar();
            return true;
        }

        internal static ImageSource Imagen(IntPtr icono)
        {
            IntPtr c = icono == IntPtr.Zero ? IntPtr.Zero : CopyIcon(icono);
            if (c == IntPtr.Zero) return null;
            try
            {
                var s = Imaging.CreateBitmapSourceFromHIcon(c, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                s.Freeze();
                return s;
            }
            catch { return null; }
            finally { DestroyIcon(c); }
        }

        static void Mandar(IconoOculto i, int m, Punto p)
        {
            if (i.Version >= 4) Nativo.PostMessage(i.Ventana, i.Mensaje, (IntPtr)(p.Y << 16 | p.X & 0xFFFF), (IntPtr)((int)(i.Id << 16) | m & 0xFFFF));
            else Nativo.PostMessage(i.Ventana, i.Mensaje, (IntPtr)i.Id, (IntPtr)m);
        }

        // Le avisa al programa que tocaron su ícono, como lo haría Windows.
        internal static IntPtr Duenia;       // la barra que está recibiendo los clics

        public static void Clic(IconoOculto i, bool derecho, bool doble, Rect donde)
        {
            if (i.Tocado != null) { i.Tocado(derecho, doble); return; }
            ultimo = donde;
            uint pid;
            Nativo.GetWindowThreadProcessId(i.Ventana, out pid);
            // Un menú solo se cierra solo si su programa quedó adelante, y Windows deja pasar adelante únicamente al que está adelante. Por eso primero voy yo y le cedo el lugar.
            IntPtr frente = Nativo.GetForegroundWindow();
            if (derecho && Duenia != IntPtr.Zero) Nativo.SetForegroundWindow(Duenia);
            AllowSetForegroundWindow(pid);
            Afuera.Esperar(pid, Nativo.DeOtroPrograma(frente) ? frente : IntPtr.Zero);
            Punto p = Nativo.LeerMouse();
            if (derecho)
            {
                Mandar(i, 0x204, p); Mandar(i, 0x205, p);
                if (i.Version >= 3) Mandar(i, 0x7B, p);
            }
            else
            {
                Mandar(i, doble ? 0x203 : 0x201, p); Mandar(i, 0x202, p);
                if (i.Version >= 3 && !doble) Mandar(i, 0x400, p);
            }
        }
    }
}
