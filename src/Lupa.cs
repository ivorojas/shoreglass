using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace Shoreglass
{
    // La foto de lo que hay detrás del vidrio, sin las ventanas de Shoreglass. Usa la Lupa de Windows, que las saltea solo para esta foto:
    // para todo lo demás (capturas, compartir la pantalla) se ven como cualquier ventana, igual que la barra de Windows.
    public static class Lupa
    {
        [StructLayout(LayoutKind.Sequential)] struct Cabeza { public uint W, H; public Guid Formato; public uint Paso, Desde; public UIntPtr Bytes; }
        delegate bool Recibir(IntPtr h, IntPtr de, Cabeza c, IntPtr a, Cabeza d, Rectangulo sin, Rectangulo con, IntPtr sucio);
        delegate bool Enumerar(IntPtr h, IntPtr l);
        [DllImport("Magnification.dll")] static extern bool MagInitialize();
        [DllImport("Magnification.dll")] static extern bool MagSetWindowSource(IntPtr h, Rectangulo r);
        [DllImport("Magnification.dll")] static extern bool MagSetWindowFilterList(IntPtr h, uint modo, int n, IntPtr[] l);
        [DllImport("Magnification.dll")] static extern bool MagSetImageScalingCallback(IntPtr h, Recibir f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(uint ex, string c, string t, uint s, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint c, byte a, uint f);
        [DllImport("user32.dll")] static extern bool EnumWindows(Enumerar f, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);

        class Lente { public IntPtr H; public long Medida, Uso; public IntPtr[] Fuera; }

        internal static readonly object turno = new object();
        static readonly Recibir recibir = AlRecibir;             // guardado para que no lo borre el recolector
        static readonly List<Lente> lentes = new List<Lente>();
        static Dispatcher hilo;
        static IntPtr caja;
        static int[] foto, libreta = new int[0];
        static int fw, fh, fallas;
        static long usos;
        internal static bool Anda { get { return hilo != null && caja != IntPtr.Zero && fallas < 5; } }

        static void Arrancar()
        {
            var listo = new ManualResetEventSlim(false);
            var t = new Thread(delegate()
            {
                try
                {
                    SetThreadDpiAwarenessContext((IntPtr)(-4));
                    if (MagInitialize()) { caja = CreateWindowExW(0x08080080, "Static", "", 0x80000000, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); SetLayeredWindowAttributes(caja, 0, 255, 2); }
                    hilo = Dispatcher.CurrentDispatcher;
                }
                catch (Exception e) { Registro.Error(e); }
                listo.Set();
                if (hilo != null) Dispatcher.Run();
            }) { IsBackground = true, Name = "Lupa" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            listo.Wait(3000);
            if (caja == IntPtr.Zero) { fallas = 5; Registro.Uso("lupa: no arrancó, uso la foto común"); }
        }

        // Una copia propia, para quien la usa después o desde varios hilos.
        public static int[] Copia(int x, int y, int w, int h) { lock (turno) { int[] o = Sacar(x, y, w, h); if (o == null) return null; var c = new int[w * h]; Array.Copy(o, c, c.Length); return c; } }

        public static int[] Sacar(int x, int y, int w, int h)
        {
            int[] r = null;
            lock (turno)
            {
                if (hilo == null && fallas < 5) Arrancar();
                if (Anda)
                {
                    try { hilo.Invoke((Action)delegate { r = Mirar(x, y, w, h); }, DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromMilliseconds(400)); }
                    catch (TimeoutException) { }
                    catch (Exception e) { Registro.Error(e); }
                    if (r != null) { fallas = 0; return r; }
                    if (++fallas == 5) Registro.Uso("lupa: no anda, uso la foto común");
                }
            }
            return Comun(x, y, w, h);
        }

        static List<IntPtr> Nuestras()
        {
            var l = new List<IntPtr>();
            EnumWindows(delegate(IntPtr h, IntPtr z) { if (!Nativo.DeOtroPrograma(h) && Nativo.IsWindowVisible(h) && h != caja) l.Add(h); return true; }, IntPtr.Zero);
            l.Sort((a, b) => a.ToInt64().CompareTo(b.ToInt64()));
            return l;
        }

        static int[] Mirar(int x, int y, int w, int h)
        {
            long medida = (long)w << 32 | (uint)h;
            var l = lentes.FirstOrDefault(z => z.Medida == medida);
            if (l == null)
            {
                // A una lente no se le cambia el tamaño: Windows se cae. Se hace una por medida y se guardan las últimas.
                if (lentes.Count >= 6) { var vieja = lentes.OrderBy(z => z.Uso).First(); lentes.Remove(vieja); DestroyWindow(vieja.H); }
                l = new Lente { Medida = medida, H = CreateWindowExW(0, "Magnifier", "", 0x50000000, 0, 0, w, h, caja, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) };
                if (l.H == IntPtr.Zero || !MagSetImageScalingCallback(l.H, recibir)) { if (l.H != IntPtr.Zero) DestroyWindow(l.H); return null; }
                lentes.Add(l);
            }
            l.Uso = ++usos;
            var r = new Rectangulo { Izq = x, Arr = y, Der = x + w, Aba = y + h };
            var fuera = Nuestras().ToArray();
            if (l.Fuera == null || !l.Fuera.SequenceEqual(fuera))
            {
                if (!MagSetWindowFilterList(l.H, 0, fuera.Length, fuera.Length == 0 ? new IntPtr[1] : fuera)) return Tirar(l);
                l.Fuera = fuera;
                MagSetWindowSource(l.H, r);             // el cambio recién vale en la foto que sigue
                Nativo.DwmFlush();
            }
            foto = null;
            if (!MagSetWindowSource(l.H, r) || foto == null || fw != w || fh != h) return Tirar(l);
            var f = foto; foto = null;
            return f;
        }

        static int[] Tirar(Lente l) { lentes.Remove(l); DestroyWindow(l.H); return null; }

        static bool AlRecibir(IntPtr h, IntPtr de, Cabeza c, IntPtr a, Cabeza d, Rectangulo sin, Rectangulo con, IntPtr sucio)
        {
            try
            {
                int w = (int)c.W, alto = (int)c.H;
                if (w <= 0 || alto <= 0 || c.Paso < w * 4 || (ulong)c.Bytes < (ulong)c.Paso * c.H) return false;
                // El mismo lugar de siempre: pedir un megabyte nuevo por foto hacía crecer la memoria. Quien la recibe se queda con una copia.
                int n = w * alto;
                if (libreta.Length < n || libreta.Length > 4 * n + 400000) libreta = new int[n];
                var o = libreta;
                for (int y = 0; y < alto; y++) Marshal.Copy(new IntPtr(de.ToInt64() + c.Desde + (long)y * c.Paso), o, y * w, w);
                for (int i = 0; i < n; i++) o[i] &= 0xFFFFFF;
                fw = w; fh = alto; foto = o;
            }
            catch { }
            return true;
        }

        // La de siempre: esconde las ventanas de Shoreglass un instante, para todos.
        static int[] Comun(int x, int y, int w, int h)
        {
            var l = Nuestras();
            try
            {
                foreach (var v in l) Nativo.SetWindowDisplayAffinity(v, 0x11);
                if (l.Count > 0) { Nativo.DwmFlush(); Nativo.DwmFlush(); }
                return Nativo.Capturar(x, y, w, h);
            }
            finally { foreach (var v in l) Nativo.SetWindowDisplayAffinity(v, 0); }
        }
    }
}
