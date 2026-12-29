using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Shoreglass
{
    // Las ventanas nuestras no se minimizan ni se esconden desde afuera.
    public static class Blindaje
    {
        // Otro programa minimizó o escondió una ventana nuestra (al tomar el control de la pantalla, por ejemplo): vuelve en el acto.
        public static void Blindar(Window w, IntPtr h, Action alVolver = null)
        {
            bool pedido = false;
            int seguidas = 0, ultima = 0;
            HwndSource.FromHwnd(h).AddHook(delegate(IntPtr v, int m, IntPtr a, IntPtr l, ref bool ok)
            {
                if (pedido || !(m == 5 && a == (IntPtr)1 || m == 0x18 && a == IntPtr.Zero && l == IntPtr.Zero)) return IntPtr.Zero;
                pedido = true;
                int ya = Environment.TickCount;
                seguidas = ya - ultima < 1000 ? seguidas + 1 : 0; ultima = ya;
                Action volver = delegate { pedido = false; Ui.Probar(delegate { if (Volver(w, h)) { if (seguidas == 0) Registro.Uso("otro programa la minimizó o la escondió: " + w.Title); if (alVolver != null) alVolver(); } }); };
                // Si alguien insiste, no me pongo a pelear sin parar: espero un segundo entre una y otra.
                if (seguidas < 8) w.Dispatcher.BeginInvoke(volver, DispatcherPriority.Normal);
                else Task.Delay(1000).ContinueWith(delegate { w.Dispatcher.BeginInvoke(volver); });
                return IntPtr.Zero;
            });
        }

        // Verdadero si hacía falta. Las que escondimos nosotros quedan escondidas.
        internal static bool Volver(Window w, IntPtr h)
        {
            if (h == IntPtr.Zero || !Nativo.IsWindow(h)) return false;
            bool baja = Nativo.IsIconic(h), oculta = !Nativo.IsWindowVisible(h);
            if (w.Visibility != Visibility.Visible || !baja && !oculta) return false;
            Nativo.ShowWindow(h, baja ? 4 : 8);             // las dos sin sacarte del programa en el que estás
            return true;
        }
    }
}
