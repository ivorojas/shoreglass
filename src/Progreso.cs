using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace Shoreglass
{
    // Lo que un programa le pide mostrar a su ícono de la barra: el avance de una descarga o un dibujito encima (ITaskbarList3).
    // Windows manda esos pedidos a la ventana anotada en la propiedad "TaskbandHWND" de Shell_TrayWnd, que ahora es la nuestra.
    public class Marca_ { public double Valor; public int Estado; public ImageSource Encima; }      // Estado: 0 nada, 1 sin fin, 2 normal, 4 error, 8 pausa

    public static class Progreso
    {
        static readonly ConcurrentDictionary<IntPtr, Marca_> marcas = new ConcurrentDictionary<IntPtr, Marca_>();
        public static event Action Cambio;

        internal static bool Recibir(uint m, IntPtr h, IntPtr l)
        {
            if (m != 0x440 && m != 0x441 && m != 0x44F) return false;
            Marca_ v;
            marcas.TryGetValue(h, out v);
            var n = v == null ? new Marca_() : new Marca_ { Valor = v.Valor, Estado = v.Estado, Encima = v.Encima };
            if (m == 0x440) { n.Valor = Math.Min(1, l.ToInt64() / 65534.0); if (n.Estado < 2) n.Estado = 2; }
            else if (m == 0x441) { n.Estado = l.ToInt32() & 15; if (n.Estado == 0) n.Valor = 0; }
            else n.Encima = Bandeja.Imagen(l);
            marcas[h] = n;
            if (v == null || v.Estado != n.Estado || v.Encima != n.Encima || (int)(v.Valor * 100) != (int)(n.Valor * 100)) { var c = Cambio; if (c != null) c(); }
            return true;
        }

        internal static void Limpiar() { Marca_ v; foreach (IntPtr h in marcas.Keys) if (!Nativo.IsWindow(h)) marcas.TryRemove(h, out v); }

        // Lo de todas las ventanas de un programa, junto: manda el error, después la pausa y después el que va más adelantado.
        public static Marca_ De(List<IntPtr> ventanas)
        {
            if (marcas.IsEmpty) return null;
            var l = new List<Marca_>(); Marca_ v;
            foreach (IntPtr h in ventanas) if (marcas.TryGetValue(h, out v)) l.Add(v);
            if (l.Count == 0) return null;
            var a = l.OrderByDescending(z => z.Estado == 4 ? 3 : z.Estado == 8 ? 2 : z.Estado > 0 ? 1 : 0).ThenByDescending(z => z.Valor).First();
            return new Marca_ { Valor = a.Valor, Estado = a.Estado, Encima = l.Select(z => z.Encima).LastOrDefault(z => z != null) };
        }
    }
}
