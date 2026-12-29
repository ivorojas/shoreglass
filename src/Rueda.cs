using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Shoreglass
{
    // La rueda sobre la barra mueve lo que está atrás, como si la barra no estuviera.
    public static class Rueda
    {
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Punto p);

        static DateTime ultima = DateTime.MinValue;

        // Si venías moviendo la página y el mouse pasa por el ícono de sonido, sigue la página: no te cambia el volumen de golpe.
        static bool Venia { get { return (DateTime.Now - ultima).TotalMilliseconds < 700; } }

        // propia: hace lo de Shoreglass en ese punto (el volumen) y devuelve true, o false si ahí no hay nada suyo.
        public static void Atender(IntPtr mango, Func<Rectangulo> pantalla, Func<int, bool> propia)
        {
            HwndSource.FromHwnd(mango).AddHook(delegate(IntPtr h, int m, IntPtr w, IntPtr l, ref bool ok)
            {
                if (m != 0x20A && m != 0x20E) return IntPtr.Zero;                    // vertical y horizontal
                if (m == 0x20A && !Venia && propia((short)(w.ToInt64() >> 16 & 0xFFFF))) { ok = true; return IntPtr.Zero; }
                long v = l.ToInt64();
                ultima = DateTime.Now;
                ok = true;
                Pasar(new Punto { X = (short)(v & 0xFFFF), Y = (short)(v >> 16 & 0xFFFF) }, m, w, l, pantalla());
                return IntPtr.Zero;
            });
        }

        // Los navegadores vuelven a mirar qué hay en el punto que dice el mensaje: si ahí está la barra, lo tiran.
        // Por eso se busca el punto más cercano donde no hay nada de Shoreglass: primero derecho para arriba (puede haber
        // una miniatura o un panel abierto) y si está todo tapado, a los costados. La ventana es la que elegiría Windows.
        static IntPtr Libre(ref Punto p, Rectangulo i)
        {
            for (int lado = 0; lado <= i.Ancho; lado += 60)
                foreach (int x in lado == 0 ? new[] { p.X } : new[] { p.X - lado, p.X + lado })
                    for (int y = p.Y; x >= i.Izq && x < i.Der && y > i.Arr; y -= 12)
                    {
                        var q = new Punto { X = x, Y = y };
                        IntPtr h = WindowFromPoint(q);
                        if (h != IntPtr.Zero && Nativo.DeOtroPrograma(h)) { p = q; return h; }
                    }
            return IntPtr.Zero;
        }

        static DateTime anotada = DateTime.MinValue;

        // Devuelve a qué ventana se la mandó.
        internal static IntPtr Pasar(Punto p, int m, IntPtr w, IntPtr l, Rectangulo pantalla)
        {
            IntPtr d = Libre(ref p, pantalla);
            bool ok = d != IntPtr.Zero && Nativo.PostMessage(d, (uint)m, w, (IntPtr)(((p.Y & 0xFFFF) << 16) | (p.X & 0xFFFF)));
            if ((DateTime.Now - anotada).TotalSeconds > 20) { anotada = DateTime.Now; Registro.Uso("rueda a " + (d == IntPtr.Zero ? "nadie" : Nativo.Clase(d)) + (ok ? "" : ", no la acepta")); }
            return d;
        }
    }
}
