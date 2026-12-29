using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Shoreglass
{
    // Le pide a Windows que las demás ventanas no usen la franja de abajo, como hace su propia barra.
    // Es el mecanismo oficial para barras de escritorio (AppBar): el Explorador lleva la cuenta y achica las ventanas maximizadas.
    //
    // El pedido lo hace la guardia, que es otro proceso. Desde acá no se puede: Windows busca la bandeja (que es la nuestra), ve que está
    // en el mismo programa y le pasa una dirección de memoria propia. El Explorador no la puede leer y descarta el pedido sin avisar.
    public static class Lugar
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Datos { public int cb; public IntPtr h; public uint mensaje, lado; public Rectangulo r; public IntPtr l; }

        [StructLayout(LayoutKind.Sequential)]
        struct Info { public int cb; public Rectangulo todo, util; public int que; }

        [StructLayout(LayoutKind.Sequential)]
        struct Copia { public IntPtr que; public int cb; public IntPtr p; }

        delegate bool Ver(IntPtr h, IntPtr dc, ref Rectangulo r, IntPtr l);
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint que, ref Datos d);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string s);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr r, Ver f, IntPtr l);
        [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr h, ref Info i);
        [DllImport("user32.dll")] static extern bool SystemParametersInfoW(uint que, uint a, ref Rectangulo r, uint avisar);

        const string Titulo = "Shoreglass guarda el lugar";

        // ---------- del lado de la barra ----------

        class Pedido { public Rectangulo Mon; public int Alto; public DateTime Desde; public bool Dicho; }

        internal static bool Real = true;           // las pruebas no tocan la pantalla de nadie
        internal static Action<IntPtr, int> AlPedir = null;  // para las pruebas

        static readonly Dictionary<IntPtr, Pedido> pedidos = new Dictionary<IntPtr, Pedido>();
        static readonly object llave = new object();
        static Task fila = Task.FromResult(0);

        // Puede tardar en contestar: siempre en otro hilo y de a uno.
        static Task Aparte(Action a) { lock (llave) return fila = fila.ContinueWith(delegate { Ui.Probar(a); }, TaskScheduler.Default); }

        // alto en píxeles; cero devuelve el lugar.
        public static void Pedir(IntPtr h, Rectangulo mon, int alto)
        {
            if (AlPedir != null) AlPedir(h, alto);
            if (!Real || h == IntPtr.Zero) return;
            Aparte(delegate
            {
                Pedido p;
                pedidos.TryGetValue(h, out p);
                if (alto <= 0 ? p == null : p != null && p.Alto == alto && p.Mon.Equals(mon)) return;
                if (alto <= 0) pedidos.Remove(h); else pedidos[h] = new Pedido { Mon = mon, Alto = alto, Desde = DateTime.Now };
                Mandar();
                if (alto <= 0) Registro.Uso("lugar de abajo devuelto en " + mon.Ancho + "x" + mon.Alto);
            });
        }

        // La lista entera cada vez: así no importa si la guardia es nueva o se perdió algún aviso.
        static bool Mandar()
        {
            string s = string.Join(";", pedidos.Values.Select(p => string.Join(",", p.Mon.Izq, p.Mon.Arr, p.Mon.Der, p.Mon.Aba, p.Alto)));
            IntPtr v = Nativo.FindWindowEx(IntPtr.Zero, IntPtr.Zero, null, Titulo), r;
            if (v == IntPtr.Zero) return false;
            IntPtr t = Marshal.StringToHGlobalUni(s), m = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Copia)));
            try
            {
                Marshal.StructureToPtr(new Copia { que = (IntPtr)77, cb = (s.Length + 1) * 2, p = t }, m, false);
                return Nativo.SendMessageTimeout(v, 0x4A, IntPtr.Zero, m, 2, 2000, out r) != IntPtr.Zero && r == (IntPtr)1;
            }
            finally { Marshal.FreeHGlobal(t); Marshal.FreeHGlobal(m); }
        }

        // Cada dos segundos confirma que las ventanas de verdad tengan el lugar libre, y si no, insiste. Nunca se da por vencida.
        public static void Revisar()
        {
            if (!Real || pedidos.Count == 0) return;
            Aparte(delegate
            {
                bool falta = false;
                foreach (var p in pedidos.Values)
                {
                    string donde = p.Alto + " px en " + p.Mon.Ancho + "x" + p.Mon.Alto;
                    if (Bien(p.Mon, p.Alto)) { if (!p.Dicho) Registro.Uso("lugar reservado abajo: " + donde); p.Dicho = true; continue; }
                    falta = true;
                    if (p.Dicho) { Registro.Uso("se perdió el lugar reservado: " + donde); p.Dicho = false; p.Desde = DateTime.Now; }
                    else if ((DateTime.Now - p.Desde).TotalSeconds > 20) { Registro.Uso("TODAVÍA SIN LUGAR: " + donde); p.Desde = DateTime.Now; }
                }
                if (falta) Mandar();
            });
        }

        public static void SoltarTodo()
        {
            if (!Real) return;
            Aparte(delegate { if (pedidos.Count == 0) return; pedidos.Clear(); Mandar(); }).Wait(3000);
        }

        // ---------- del lado de la guardia ----------

        class Franja { public Rectangulo Mon; public int Alto, Intentos; public HwndSource V; public DateTime Cuando; }

        static readonly List<Franja> franjas = new List<Franja>();
        internal static Action<uint, IntPtr, Rectangulo> AlExplorador = Oficial;        // se puede reemplazar para probar
        internal static Func<Rectangulo, int, bool> Listo = Bien;
        static uint aviso, renacio;

        // Corre hasta que se cierra Shoreglass, y ahí devuelve todo.
        internal static void Servir(Process orilla)
        {
            var d = Dispatcher.CurrentDispatcher;
            aviso = RegisterWindowMessageW("OrillaLugar"); renacio = RegisterWindowMessageW("TaskbarCreated");
            var oido = new HwndSource(new HwndSourceParameters(Titulo) { WindowStyle = unchecked((int)0x80000000), Width = 0, Height = 0 });
            oido.AddHook(delegate(IntPtr h, int m, IntPtr w, IntPtr l, ref bool ok)
            {
                if ((uint)m == renacio) d.BeginInvoke((Action)delegate { foreach (var f in franjas) f.Intentos = 1; Insistir(true); });      // el Explorador se reinició y no se acuerda de nada
                if (m != 0x4A) return IntPtr.Zero;
                var c = (Copia)Marshal.PtrToStructure(l, typeof(Copia));
                if (c.que != (IntPtr)77) return IntPtr.Zero;
                string s = Marshal.PtrToStringUni(c.p, c.cb / 2 - 1);
                d.BeginInvoke((Action)delegate { Aplicar(s); });          // contesto ya y trabajo después
                ok = true;
                return (IntPtr)1;
            });
            Correr(true);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            t.Tick += delegate { Insistir(false); };
            t.Start();
            Task.Run(delegate { try { orilla.WaitForExit(); } catch { } d.BeginInvoke((Action)d.InvokeShutdown); });
            Dispatcher.Run();
            foreach (var f in franjas) AlExplorador(1, f.V.Handle, f.Mon);
            franjas.Clear();
            if (!Instalador.Cambiando) Correr(false);
        }

        // La barra de Windows, aunque esté escondida, sigue guardándose su franja si no está puesta en "ocultar automáticamente":
        // quedaría un hueco vacío abajo de las ventanas. Mientras corre Shoreglass se la pone así, y al cerrar vuelve como la tenías.
        static string Nota { get { return Path.Combine(Registro.Carpeta, "barra_de_windows.txt"); } }
        internal static Func<int> LeerDeWindows = delegate { var d = new Datos(); d.cb = Marshal.SizeOf(d); return (int)SHAppBarMessage(4, ref d); };
        internal static Action<int> PonerEnWindows = delegate(int n)
        {
            var d = new Datos { h = Nativo.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null), l = (IntPtr)n };
            d.cb = Marshal.SizeOf(d);
            SHAppBarMessage(10, ref d);
        };

        internal static void Correr(bool si)
        {
            Ui.Probar(delegate
            {
                int era;
                if (si)
                {
                    int hoy = LeerDeWindows();
                    if ((hoy & 1) != 0) return;                  // ya se ocultaba sola: no hay nada que tocar
                    File.WriteAllText(Nota, hoy.ToString());     // primero la nota: si se corta la luz, igual se puede devolver
                    PonerEnWindows(hoy | 1);
                    return;
                }
                if (!File.Exists(Nota)) return;
                if (int.TryParse(File.ReadAllText(Nota), out era)) PonerEnWindows(era);
                File.Delete(Nota);
            });
        }

        internal static void Aplicar(string s)
        {
            var l = s.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(',').Select(int.Parse).ToArray())
                .Select(n => new Franja { Mon = new Rectangulo { Izq = n[0], Arr = n[1], Der = n[2], Aba = n[3] }, Alto = n[4] }).ToList();
            foreach (var f in franjas.Where(f => !l.Any(z => z.Mon.Equals(f.Mon) && z.Alto == f.Alto)).ToList())
            {
                franjas.Remove(f);
                AlExplorador(1, f.V.Handle, f.Mon);
                f.V.Dispose();
            }
            foreach (var n in l.Where(n => !franjas.Any(f => f.Mon.Equals(n.Mon))))
            {
                n.V = new HwndSource(new HwndSourceParameters("Shoreglass lugar") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x8000080, Width = 0, Height = 0 });
                franjas.Add(n);
                Anotar(n);
            }
        }

        static void Anotar(Franja f)
        {
            var r = f.Mon;
            r.Arr = r.Aba - f.Alto;
            f.Cuando = DateTime.Now;
            AlExplorador(0, f.V.Handle, r);
            AlExplorador(3, f.V.Handle, r);
        }

        // El Explorador tarda hasta medio segundo en acomodar las ventanas. Si no lo hizo, se empieza de cero: a los 1,5 s, y después cada vez más espaciado.
        static void Insistir(bool ya)
        {
            foreach (var f in franjas)
            {
                if (Listo(f.Mon, f.Alto)) { f.Intentos = 0; continue; }
                if (!ya && (DateTime.Now - f.Cuando).TotalMilliseconds < Math.Min(10000, 1500 * (1 + f.Intentos))) continue;
                f.Intentos++;
                AlExplorador(1, f.V.Handle, f.Mon);
                Anotar(f);
            }
        }

        static void Oficial(uint que, IntPtr h, Rectangulo r)
        {
            var d = new Datos { h = h, mensaje = aviso, lado = 3, r = r };
            d.cb = Marshal.SizeOf(d);
            SHAppBarMessage(que, ref d);
        }

        static bool Bien(Rectangulo mon, int alto)
        {
            // Si ya no existe ese monitor, no hay nada que corregir: las barras se rehacen solas.
            foreach (var i in Monitores()) if (i.todo.Equals(mon)) return i.util.Aba <= mon.Aba - alto + 1;
            return true;
        }

        static List<Info> Monitores()
        {
            var l = new List<Info>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr h, IntPtr dc, ref Rectangulo r, IntPtr x)
            {
                var i = new Info(); i.cb = Marshal.SizeOf(i);
                if (GetMonitorInfoW(h, ref i)) l.Add(i);
                return true;
            }, IntPtr.Zero);
            return l;
        }
    }
}
