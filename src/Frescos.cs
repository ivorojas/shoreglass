using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shoreglass
{
    // Que el ícono sea siempre el que el programa tiene ahora. Cambia por dos lados: la ventana se pone otro (un juego que corre con el .exe de su motor,
    // un programa que avisa algo con su ícono), o el archivo se actualizó. Se mira en el hilo de los íconos, así nunca frena a la barra.
    public static partial class Apps
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern void SHChangeNotify(int que, uint como, string a, IntPtr b);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIconsW(string f, int cual, int an, int al, out IntPtr ic, out uint id, uint n, uint como);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        // Programas que se actualizaron con la barra abierta. Windows puede seguir dando el ícono viejo hasta que se reinicie: esos se leen del archivo.
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> actualizados = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        // Null si no es uno de esos: se pide a Windows, como siempre.
        static ImageSource DelArchivo(string ruta, int lado)
        {
            if (actualizados.IsEmpty || !ruta.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !actualizados.ContainsKey(ruta)) return null;
            IntPtr ic; uint id;
            uint n = PrivateExtractIconsW(ruta, 0, lado, lado, out ic, out id, 1, 0);
            if (n == 0 || n == uint.MaxValue || ic == IntPtr.Zero) return null;
            try { return DeIcono(ic); } finally { DestroyIcon(ic); }
        }

        class Nota { public string Sello; public int Huella; public bool Abierta; }
        static readonly Dictionary<string, Nota> notas = new Dictionary<string, Nota>();        // solo la usa el hilo de los íconos
        static int mirando, vueltas;
        static long mirados;

        // La llama la barra cada vez que repasa qué hay abierto.
        internal static void MirarIconos(List<Programa> l)
        {
            long ya = Environment.TickCount;
            if (Math.Abs(ya - Interlocked.Read(ref mirados)) < 900 || Interlocked.Exchange(ref mirando, 1) == 1) return;
            Interlocked.Exchange(ref mirados, ya);
            var c = l.Where(a => !a.Cargando).Select(Copia).ToList();
            Aparte_(delegate { try { Mirar_(c); } finally { mirando = 0; } });
        }

        static Programa Copia(Programa a) { return new Programa { Id = a.Id, Exe = a.Exe, Abrir = a.Abrir, Nombre = a.Nombre, Fijado = a.Fijado, Ventanas = a.Ventanas.ToList() }; }

        static void Mirar_(List<Programa> l)
        {
            bool todos = ++vueltas % 10 == 0, cambio = false;
            var estan = new HashSet<string>(l.Select(Clave));
            foreach (var x in notas) if (!estan.Contains(x.Key)) x.Value.Abierta = false;         // se cerró: si vuelve, puede ser otra versión
            foreach (var a in l)
            {
                string k = Clave(a);
                ImageSource r;
                if (!iconos.TryGetValue(k, out r) || r == null) continue;           // todavía no se pidió, o no tiene: de eso se ocupa el que lo dibuja
                Nota n;
                bool nueva = !notas.TryGetValue(k, out n);
                if (nueva) notas[k] = n = new Nota { Sello = Sello(a), Huella = HuellaDe(DeLaVentana(a)) };
                bool otro = false;
                if (!nueva && a.Ventanas.Count > 0) { int h = HuellaDe(DeLaVentana(a)); if (h != n.Huella) { n.Huella = h; otro = true; } }
                // El archivo, al abrirse de nuevo y cada tanto.
                if (!nueva && (todos || otro || a.Ventanas.Count > 0 != n.Abierta))
                {
                    string s = Sello(a);
                    if (s != n.Sello) { n.Sello = s; Olvidar(a); otro = true; }
                }
                n.Abierta = a.Ventanas.Count > 0;
                if (!otro) continue;
                var ahora = Elegir(a);
                if (ahora == null || HuellaDe(ahora) == HuellaDe(r)) continue;
                iconos[k] = ahora; cambio = true;
                Registro.Uso("ícono nuevo de " + Path.GetFileName(a.Exe));
            }
            var c = IconoListo;
            if (cambio && c != null) c();
        }

        // Cuándo se escribieron los archivos de los que sale su ícono. Cambia al actualizarse el programa.
        internal static string Sello(Programa a)
        {
            string s = "";
            foreach (string f in new[] { a.Abrir, a.Exe }.Distinct())
                try { if (Programa.EsRuta(f)) { var i = new FileInfo(f); s += f + i.LastWriteTimeUtc.Ticks + "/" + (i.Exists ? i.Length : 0) + "|"; } } catch { }
            return s;
        }

        // Windows también guarda los íconos, y si no se le avisa sigue dando el viejo.
        internal static void Olvidar(Programa a)
        {
            ImageSource nada;
            foreach (string f in new[] { a.Abrir, a.Exe }.Distinct())
            {
                if (Programa.EsRuta(f)) { SHChangeNotify(0x2000, 0x1005, f, IntPtr.Zero); actualizados[f] = true; }          // se actualizó este archivo, y esperar a que se entere
                iconos.TryRemove(f, out nada);
            }
        }

        // Los que se abren con un acceso fijado o instalado muestran el de ese acceso, como en Windows. Los demás, el de su ventana.
        static bool MandaLaVentana(Programa a) { return !a.Fijado && a.Ventanas.Count > 0 && (a.Abrir == "" || a.Abrir == a.Exe); }

        // El que se puso la ventana ella misma. Siempre la misma ventana mientras exista: si no, con dos distintas iría y vendría.
        static BitmapSource DeLaVentana(Programa a)
        {
            if (!MandaLaVentana(a)) return null;
            foreach (IntPtr h in a.Ventanas.OrderBy(z => z.ToInt64()))
            {
                IntPtr ic;
                Nativo.SendMessageTimeout(h, 0x7F, (IntPtr)1, IntPtr.Zero, 2, 100, out ic);
                var s = ic == IntPtr.Zero ? null : DeIcono(ic);
                if (s != null) return s;
            }
            return null;
        }

        static BitmapSource DeIcono(IntPtr ic)
        {
            try
            {
                int w, h;
                var px = Nitido.Pixeles(Imaging.CreateBitmapSourceFromHIcon(ic, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), out w, out h);
                return px.All(p => p == 0) ? null : Imagen(px, w, h) as BitmapSource;
            }
            catch { return null; }          // el programa lo borró justo ahora
        }

        // Para la lista del Inicio.
        internal static ImageSource CargarChico(Programa a, int lado) { return (SigueAlPrograma(a.Abrir, a.Exe, lado) ? DelArchivo(a.Exe, lado) : null) ?? Cargar(a.Abrir, lado); }

        static int HuellaDe(ImageSource s)
        {
            var b = s as BitmapSource;
            if (b == null) return 0;
            int w, h, r = 17;
            foreach (int p in Nitido.Pixeles(b, out w, out h)) r = unchecked(r * 31 + p);
            return unchecked(r * 31 + w);
        }

        // Si la ventana usa el mismo dibujo que su archivo, mejor el del archivo: viene más grande y se ve nítido.
        static ImageSource Elegir(Programa a)
        {
            var v = DeLaVentana(a);
            if (v != null && !(a.Exe != "" && Parecidos(v, a.Exe))) return v;
            ImageSource r = null;
            if (a.Abrir != "" && (a.Abrir != a.Exe || a.Id == "")) r = Icono(a.Abrir);
            if (SigueAlPrograma(a.Abrir, a.Exe, 256)) r = Icono(a.Exe) ?? r;
            if (r == null && a.Ventanas.Count > 0 && a.Id == "") r = IconoVentana(a.Ventanas[0]);
            if (r == null && a.Exe != "") r = Icono(a.Exe);
            return r ?? (a.Ventanas.Count > 0 ? IconoVentana(a.Ventanas[0]) : null);
        }

        // Un acceso que muestra el ícono de su programa, y ese programa se actualizó: va el nuevo del programa. Si eligió uno propio, no se toca.
        static bool SigueAlPrograma(string abrir, string exe, int lado)
        {
            if (exe == "" || abrir == exe || !actualizados.ContainsKey(exe)) return false;
            int h = HuellaDe(DeWindows(abrir, lado));
            return h != 0 && h == HuellaDe(DeWindows(exe, lado));
        }

        static bool Parecidos(BitmapSource v, string exe)
        {
            int w, h, w2, h2;
            int[] a = Nitido.Pixeles(v, out w, out h);
            foreach (var otro in new[] { Cargar(exe, w), Nitido.Achicar(Icono(exe), w) })
            {
                var b = otro as BitmapSource;
                if (b == null) continue;
                int[] p = Nitido.Pixeles(b, out w2, out h2);
                if (w2 != w || h2 != h) continue;
                long d = 0;
                for (int i = 0; i < a.Length; i++) for (int c = 0; c < 32; c += 8) d += Math.Abs((a[i] >> c & 255) - (p[i] >> c & 255));
                if (d / (a.Length * 4.0) < 18) return true;
            }
            return false;
        }
    }
}
