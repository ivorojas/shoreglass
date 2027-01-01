using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shoreglass
{
    // Achica íconos sin que queden lavados: filtro de Lanczos, en vez del promedio que usa WPF.
    public static class Nitido
    {
        static readonly Dictionary<Tuple<ImageSource, int>, ImageSource> hechos = new Dictionary<Tuple<ImageSource, int>, ImageSource>();

        internal static int[] Pixeles(BitmapSource s, out int w, out int h)
        {
            BitmapSource b = s.Format == PixelFormats.Pbgra32 ? s : new FormatConvertedBitmap(s, PixelFormats.Pbgra32, null, 0);
            w = b.PixelWidth; h = b.PixelHeight;
            var px = new int[w * h];
            b.CopyPixels(px, w * 4, 0);
            return px;
        }

        static readonly Dictionary<ImageSource, int[]> crudos = new Dictionary<ImageSource, int[]>();

        // Los píxeles de un ícono ya achicado, para que la gota pueda doblarlos.
        public static int[] Crudo(ImageSource s)
        {
            int[] p;
            int w, h;
            if (crudos.TryGetValue(s, out p)) return p;
            if (crudos.Count > 300) crudos.Clear();
            return crudos[s] = Pixeles((BitmapSource)s, out w, out h);
        }

        // Lado del cuadrado que ocupa lo que se ve.
        public static int Contenido(BitmapSource s)
        {
            int w, h, x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            int[] p = Pixeles(s, out w, out h);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if ((p[y * w + x] >> 24 & 255) > 20) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
            return x1 < 0 ? 0 : Math.Max(x1 - x0, y1 - y0) + 1;
        }

        // El que ya está achicado, o null si todavía hay que hacerlo.
        internal static ImageSource Hecho(ImageSource o, int lado)
        {
            var b = o as BitmapSource; ImageSource r;
            if (b == null || lado < 1 || Math.Max(b.PixelWidth, b.PixelHeight) <= lado) return o;
            lock (hechos) return hechos.TryGetValue(Tuple.Create(o, lado), out r) ? r : null;
        }

        public static ImageSource AMedida(ImageSource o, int lado)
        {
            var b = o as BitmapSource;
            if (b == null || lado < 1 || Math.Max(b.PixelWidth, b.PixelHeight) <= lado) return o;
            var k = Tuple.Create(o, lado);
            ImageSource r;
            lock (hechos) if (hechos.TryGetValue(k, out r)) return r;
            r = Achicar(o, lado);
            lock (hechos)
            {
                // Se van los más viejos, no todos: rehacerlos juntos trababa el dibujo.
                if (hechos.Count > 600) foreach (var v in orden.Take(200).ToList()) hechos.Remove(v);
                if (orden.Count > 600) orden.RemoveRange(0, 200);
                orden.Add(k);
                return hechos[k] = r;
            }
        }

        static readonly List<Tuple<ImageSource, int>> orden = new List<Tuple<ImageSource, int>>();

        // Sin guardar el resultado: para lo que cambia seguido.
        internal static ImageSource Achicar(ImageSource o, int lado)
        {
            var b = o as BitmapSource;
            if (b == null || lado < 1 || Math.Max(b.PixelWidth, b.PixelHeight) <= lado) return o;
            int w, h;
            int[] p = Pixeles(b, out w, out h);
            double esc = (double)lado / Math.Max(w, h);
            int nw = Math.Max(1, (int)Math.Round(w * esc)), nh = Math.Max(1, (int)Math.Round(h * esc));
            float[] f = Eje(Eje(Separar(p), w, h, nw), h, nw, nh);         // primero a lo ancho, después a lo alto
            var d = new int[lado * lado];
            int ox = (lado - nw) / 2, oy = (lado - nh) / 2;
            for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    int i = (y * nw + x) * 4, a = Tope(f[i], 255);
                    d[(y + oy) * lado + x + ox] = a << 24 | Tope(f[i + 1], a) << 16 | Tope(f[i + 2], a) << 8 | Tope(f[i + 3], a);
                }
            var s = BitmapSource.Create(lado, lado, 96, 96, PixelFormats.Pbgra32, null, d, lado * 4);
            s.Freeze();
            return s;
        }

        static int Tope(float v, int max) { int i = (int)(v + 0.5f); return i < 0 ? 0 : i > max ? max : i; }

        static float[] Separar(int[] p)
        {
            var f = new float[p.Length * 4];
            for (int i = 0; i < p.Length; i++) { f[i * 4] = p[i] >> 24 & 255; f[i * 4 + 1] = p[i] >> 16 & 255; f[i * 4 + 2] = p[i] >> 8 & 255; f[i * 4 + 3] = p[i] & 255; }
            return f;
        }

        static double Lanczos(double x)
        {
            if (Math.Abs(x) < 1e-6) return 1;
            if (Math.Abs(x) >= 3) return 0;
            double t = Math.PI * x;
            return 3 * Math.Sin(t) * Math.Sin(t / 3) / (t * t);
        }

        // Achica a lo ancho y gira la imagen: llamado dos veces, achica en los dos sentidos.
        static float[] Eje(float[] o, int w, int h, int nw)
        {
            var d = new float[nw * h * 4];
            double paso = (double)w / nw;
            for (int x = 0; x < nw; x++)
            {
                double c = (x + 0.5) * paso - 0.5, suma = 0;
                int a = (int)Math.Ceiling(c - 3 * paso), b = (int)Math.Floor(c + 3 * paso);
                var peso = new double[b - a + 1];
                for (int i = a; i <= b; i++) suma += peso[i - a] = Lanczos((i - c) / paso);
                for (int y = 0; y < h; y++)
                {
                    double s0 = 0, s1 = 0, s2 = 0, s3 = 0;
                    for (int i = a; i <= b; i++)
                    {
                        int q = (y * w + (i < 0 ? 0 : i >= w ? w - 1 : i)) * 4;
                        double g = peso[i - a];
                        s0 += o[q] * g; s1 += o[q + 1] * g; s2 += o[q + 2] * g; s3 += o[q + 3] * g;
                    }
                    int z = (x * h + y) * 4;
                    d[z] = (float)(s0 / suma); d[z + 1] = (float)(s1 / suma); d[z + 2] = (float)(s2 / suma); d[z + 3] = (float)(s3 / suma);
                }
            }
            return d;
        }
    }
}
