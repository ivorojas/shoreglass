using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Shoreglass
{
    // Las ventanas nuestras no se minimizan, no se esconden ni cambian de tamaño desde afuera.
    public static class Blindaje
    {
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int n);

        class Ficha { public Window W; public IntPtr H; public int An, Al; public Func<int[]> Debe; public Action AlVolver; }
        static readonly List<Ficha> todas = new List<Ficha>();

        // Otro programa la minimizó o la escondió (al tomar el control de la pantalla, por ejemplo): vuelve en el acto y como estaba.
        // debe: cuánto tiene que medir, en píxeles. Sin eso vale el último tamaño bueno que tuvo.
        public static void Blindar(Window w, IntPtr h, Action alVolver = null, Func<int[]> debe = null)
        {
            var f = new Ficha { W = w, H = h, Debe = debe, AlVolver = alVolver };
            Rectangulo r;
            if (Nativo.GetWindowRect(h, out r)) Anotar(f, r.Ancho, r.Alto);
            lock (todas) todas.Add(f);
            w.Closed += delegate { lock (todas) todas.Remove(f); };
            bool pedido = false;
            int seguidas = 0, ultima = 0;
            HwndSource.FromHwnd(h).AddHook(delegate(IntPtr v, int m, IntPtr a, IntPtr l, ref bool ok)
            {
                if (m == 5 && a == IntPtr.Zero && !Nativo.IsIconic(h)) Anotar(f, (int)(l.ToInt64() & 0xFFFF), (int)(l.ToInt64() >> 16 & 0xFFFF));
                bool otroTam = m == 5 && a == IntPtr.Zero && debe != null && !Mide(debe(), (int)(l.ToInt64() & 0xFFFF), (int)(l.ToInt64() >> 16 & 0xFFFF));
                if (pedido || !(m == 5 && a == (IntPtr)1 || otroTam || m == 0x18 && a == IntPtr.Zero && l == IntPtr.Zero)) return IntPtr.Zero;
                pedido = true;
                int ya = Environment.TickCount;
                seguidas = ya - ultima < 1000 ? seguidas + 1 : 0; ultima = ya;
                Action volver = delegate { pedido = false; Ui.Probar(delegate { if (Volver(f)) { if (seguidas == 0) Registro.Uso("otro programa la minimizó, la escondió o la achicó: " + w.Title); if (alVolver != null) alVolver(); } }); };
                // Si alguien insiste, no me pongo a pelear sin parar: espero un segundo entre una y otra.
                if (seguidas < 8) w.Dispatcher.BeginInvoke(volver, DispatcherPriority.Normal);
                else Task.Delay(1000).ContinueWith(delegate { w.Dispatcher.BeginInvoke(volver); });
                return IntPtr.Zero;
            });
        }

        // El tamaño de una ventana minimizada nunca es el bueno, aunque Windows diga que ya no lo está.
        static bool DeMinimizada(int an, int al) { return an <= GetSystemMetrics(57) && al <= GetSystemMetrics(58); }
        static void Anotar(Ficha f, int an, int al) { if (!DeMinimizada(an, al)) { f.An = an; f.Al = al; } }

        // Verdadero si hacía falta. Las que escondimos nosotros quedan escondidas.
        internal static bool Volver(Window w, IntPtr h) { Ficha f; lock (todas) f = todas.FirstOrDefault(z => z.H == h); return f != null && Volver(f); }

        static bool Volver(Ficha f)
        {
            if (f.H == IntPtr.Zero || !Nativo.IsWindow(f.H) || f.W.Visibility != Visibility.Visible) return false;
            bool baja = Nativo.IsIconic(f.H), oculta = !Nativo.IsWindowVisible(f.H);
            if (baja || oculta) Nativo.ShowWindow(f.H, baja ? 4 : 8);             // las dos sin sacarte del programa en el que estás
            return Enderezar(f) || baja || oculta;
        }

        static bool Mide(int[] d, int an, int al) { return d == null || Math.Abs(an - d[0]) <= 2 && Math.Abs(al - d[1]) <= 2; }

        static bool Enderezar(Ficha f)
        {
            Rectangulo r;
            int[] d = f.Debe == null ? new[] { f.An, f.Al } : f.Debe();
            if (d == null || d[0] <= 0 || d[1] <= 0 || Nativo.IsIconic(f.H) || !Nativo.GetWindowRect(f.H, out r)) return false;
            if (Mide(d, r.Ancho, r.Alto)) return false;
            Nativo.SetWindowPos(f.H, IntPtr.Zero, 0, 0, d[0], d[1], 0x16);        // solo el tamaño
            return true;
        }

        // Una vez por segundo, por si alguna quedó mal sin que Windows avisara. Dice cuáles arregló.
        internal static List<string> Revisar()
        {
            var r = new List<string>();
            List<Ficha> l;
            lock (todas) l = todas.ToList();
            foreach (var f in l) if (f.W.CheckAccess() && Volver(f)) { r.Add(f.W.Title); if (f.AlVolver != null) f.AlVolver(); }
            return r;
        }
    }
}
