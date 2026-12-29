using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shoreglass
{
    // Lo que se ve detrás del vidrio: la foto nítida y una apenas esmerilada.
    // Cada foto del fondo ocupa varios megas. Se reusan los mismos bloques: pedir memoria nueva cada vez obligaba a limpiarla, y eso se siente.
    static class Reuso
    {
        const int Tope = 7;
        static readonly List<int[]> enteros = new List<int[]>();
        static readonly List<float[]> decimales = new List<float[]>();

        static T Sacar<T>(List<T> l, int n) where T : class
        {
            lock (l) for (int i = l.Count - 1; i >= 0; i--) if ((l[i] as Array).Length == n) { var r = l[i]; l.RemoveAt(i); return r; }
            return null;
        }

        static void Poner<T>(List<T> l, T a) where T : class { if (a != null) lock (l) { if (l.Contains(a)) return; l.Add(a); if (l.Count > Tope) l.RemoveAt(0); } }

        // Vienen con lo que tenían: quien los pide los escribe enteros.
        public static int[] Enteros(int n) { return Sacar(enteros, n) ?? new int[n]; }
        public static float[] Decimales(int n) { return Sacar(decimales, n) ?? new float[n]; }
        public static void Soltar(int[] a) { Poner(enteros, a); }
        public static void Soltar(float[] a) { Poner(decimales, a); }
    }

    public class Fondo
    {
        // Ya no lo mira nadie.
        internal void Soltar() { var a = Px; var b = Suave; Px = Suave = null; Reuso.Soltar(a); if (b != a) Reuso.Soltar(b); }

        public int W, H;
        public int[] Px, Suave;
        public long Huella;
        public float Luz;           // brillo medio, de 0 a 255

        static readonly object turno = new object();

        // Devuelve null si atrás no cambió nada desde la huella anterior.
        public static Fondo Sacar(int x, int y, int w, int h, int esmeril, long huella)
        {
            var f = new Fondo { W = w, H = h };
            lock (turno)
            {
                int[] o = Nativo.LeerFondo(x, y, w, h);
                int n = w * h;
                long a = 17;
                for (int i = 0; i < n; i++) a = a * 1000003 ^ o[i];
                if (a == huella) return null;
                f.Huella = a;
                f.Px = Reuso.Enteros(n);
                Array.Copy(o, f.Px, n);
            }
            return f.Esmerilar(esmeril);
        }

        // De una foto ya sacada.
        public static Fondo De(int[] px, int w, int h, int esmeril) { return new Fondo { W = w, H = h, Px = px }.Esmerilar(esmeril); }

        Fondo Esmerilar(int esmeril)
        {
            var f = this;
            int w = W, h = H;
            f.Suave = f.Px;
            if (esmeril > 0)
            {
                int[] a = Reuso.Enteros(f.Px.Length), b = Reuso.Enteros(a.Length);
                Array.Copy(f.Px, a, a.Length);
                for (int v = 0; v < 2; v++) { Pasada(a, b, w, h, esmeril); Pasada(b, a, h, w, esmeril); }
                f.Suave = a;
                Reuso.Soltar(b);
            }
            double s = 0; int c = 0;
            for (int j = h / 3; j < h; j += 5) for (int i = 0; i < w; i += 7) { int p = f.Suave[j * w + i]; s += 0.299 * (p >> 16 & 255) + 0.587 * (p >> 8 & 255) + 0.114 * (p & 255); c++; }
            f.Luz = c == 0 ? 0 : (float)(s / c);
            return f;
        }

        // Promedio móvil por filas, girando la imagen: dos llamadas esmerilan en los dos sentidos.
        internal static void Pasada(int[] o, int[] d, int w, int h, int r)
        {
            int n = 2 * r + 1;
            Parallel.For(0, h, y =>
            {
                int b = y * w, R = 0, G = 0, B = 0;
                for (int i = -r; i <= r; i++)
                {
                    int p = o[b + Math.Max(0, Math.Min(w - 1, i))];
                    R += p >> 16 & 255; G += p >> 8 & 255; B += p & 255;
                }
                for (int x = 0; x < w; x++)
                {
                    d[x * h + y] = R / n << 16 | G / n << 8 | B / n;
                    int sale = o[b + Math.Max(0, x - r)], entra = o[b + Math.Min(w - 1, x + r + 1)];
                    R += (entra >> 16 & 255) - (sale >> 16 & 255);
                    G += (entra >> 8 & 255) - (sale >> 8 & 255);
                    B += (entra & 255) - (sale & 255);
                }
            });
        }

        public float Canal(int[] f, float x, float y, int corre)
        {
            x -= 0.5f; y -= 0.5f;
            x = x < 0 ? 0 : x > W - 1.01f ? W - 1.01f : x; y = y < 0 ? 0 : y > H - 1.01f ? H - 1.01f : y;
            int i = (int)x, j = (int)y, p = j * W + i;
            float u = x - i, v = y - j;
            float a = f[p] >> corre & 255, b = f[p + 1] >> corre & 255, c = f[p + W] >> corre & 255, d = f[p + W + 1] >> corre & 255;
            return (a + (b - a) * u) * (1 - v) + (c + (d - c) * u) * v;
        }
    }

    // Un bloque de vidrio macizo: cara de arriba curva en los bordes, canto a la vista, sombra y reflejos.
    // El borde de arriba se levanta como un líquido debajo de lo que señalás (la onda).
    public class Bloque
    {
        // Luz de arriba, apenas a la izquierda.
        const float LuzX = -0.38f, LuzY = -0.925f;

        public Fondo F;
        public float X, Y, An, Al, Radio, K;     // en píxeles; K es el tamaño del diseño en esta pantalla
        public bool Panel;
        public float Texto = float.MaxValue;     // desde acá hay letras: el vidrio se oscurece para que se lean
        public float OndaX, Onda;                // dónde está la onda y cuánto se levanta (0 a 1)
        public int[] Px;
        int[] calmo;                             // el bloque sin onda: casi todo lo que hay debajo de la onda sale de acá
        Fondo calmoDe;
        float[] campo, campoCalmo;               // distancia al borde en cada punto, para no calcularla siete veces

        static readonly ParallelOptions pocos = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2)) };

        public float Canto { get { return (Panel ? 6 : 8) * K; } }

        // El vidrio queda del color de atrás y lo que cambia es la letra: blanca sobre oscuro, oscura sobre claro.
        // Hay que darle el valor anterior: en el medio se queda como estaba, para que no parpadee con un video.
        public bool LetraClara = true;

        void MirarLetra()
        {
            if (Panel || Texto > X + An) return;
            double s = 0; int c = 0;
            for (int j = Math.Max(0, (int)Y); j < Math.Min(F.H, Y + Al); j += 4)
                for (int i = Math.Max(0, (int)Texto); i < Math.Min(F.W, X + An); i += 5) { int p = F.Suave[j * F.W + i]; s += 0.299 * (p >> 16 & 255) + 0.587 * (p >> 8 & 255) + 0.114 * (p & 255); c++; }
            if (c > 0) LetraClara = s / c < (LetraClara ? 138 : 118);
        }

        // e elevado a menos v, de una tabla: se usa varias veces por punto y calcularla era lo más caro.
        static readonly float[] tabla = Tabla();
        static float[] Tabla() { var t = new float[2049]; for (int i = 0; i < 2048; i++) t[i] = (float)Math.Exp(-i / 256.0); return t; }
        static float Caida(float v) { return v >= 7.99f ? 0 : tabla[(int)(v * 256 + 0.5f)]; }

        static float Entre(float v, float a, float b) { return v < a ? a : v > b ? b : v; }
        static float Escalon(float a, float b, float v) { v = Entre((v - a) / (b - a), 0, 1); return v * v * (3 - 2 * v); }

        // Distancia al borde: negativa adentro. La onda es un círculo fundido con el bloque, como dos gotas que se tocan.
        float Forma(float x, float y)
        {
            float mw = An / 2, mh = Al / 2, dx = Math.Abs(x - X - mw) - mw + Radio, dy = Math.Abs(y - Y - mh) - mh + Radio;
            float ax = dx > 0 ? dx : 0, ay = dy > 0 ? dy : 0;
            float d = (float)Math.Sqrt(ax * ax + ay * ay) + Math.Min(Math.Max(dx, dy), 0) - Radio;
            if (Onda < 0.01f) return d;
            float r = 34 * K, ex = x - OndaX, ey = y - (Y + r - 15 * K * Onda);
            if (Math.Abs(ex) > r * 3 || y > Y + Al * 0.6f) return d;
            float c = (float)Math.Sqrt(ex * ex + ey * ey) - r, junta = 34 * K * Math.Min(1, Onda);
            float h = Math.Max(junta - Math.Abs(d - c), 0) / junta;
            float unido = Math.Min(d, c) - h * h * junta * 0.25f;
            // Ni la mitad de abajo ni las esquinas se deforman.
            unido = d + (unido - d) * Escalon(0, 26 * K, Math.Min(x - X, X + An - x));
            return unido + (d - unido) * Escalon(Y + Al * 0.2f, Y + Al * 0.58f, y);
        }

        // Cambia el lugar y el ancho del bloque sin sacar otra foto. Devuelve false si ya estaba así.
        public bool Medida(float x, float an, float texto)
        {
            if (Math.Abs(X - x) < 0.01f && Math.Abs(An - an) < 0.01f && Math.Abs(Texto - texto) < 0.01f) return false;
            X = x; An = an; Texto = texto;
            calmoDe = null;
            return true;
        }

        // La parte de arriba que la onda puede cambiar, en filas.
        public int HastaFila { get { return Math.Min(F.H, (int)(Y + Al * 0.6f) + 1); } }

        public void Dibujar(int desde, int hasta)
        {
            int W = F.W, H = F.H;
            if (Px == null || Px.Length != W * H) { Px = Reuso.Enteros(W * H); desde = 0; hasta = W; }
            if (calmoDe != F)
            {
                float o = Onda;
                MirarLetra();
                Onda = 0; Calcular(0, W, H, false);
                Onda = o;
                if (calmo == null || calmo.Length != Px.Length) calmo = Reuso.Enteros(Px.Length);
                Array.Copy(Px, calmo, Px.Length);
                var otro = campoCalmo; campoCalmo = campo; campo = otro != null && otro.Length == Px.Length ? otro : null;
                calmoDe = F;
                if (o < 0.01f) return;
            }
            else if (Onda < 0.01f) { Array.Copy(calmo, Px, W * HastaFila); return; }
            Calcular(desde, hasta, HastaFila, true);
        }

        void Calcular(int desde, int hasta, int filas, bool copiar)
        {
            int W = F.W;
            desde = Math.Max(0, desde); hasta = Math.Min(W, hasta);
            float bisel = Math.Min(20 * K, Al * 0.3f), canto = Canto, sombra = 30 * K, alza = Onda > 0.01f ? 22 * K * Onda : 0;
            int[] adentro = F.Suave;
            int bajo = (int)(canto + 0.5f) * W, corrida = (int)(canto + 7 * K + 0.5f) * W;
            if (campo == null || campo.Length != Px.Length) campo = Reuso.Decimales(Px.Length);
            float[] D = campo, C = campoCalmo;
            int a0 = Math.Max(0, desde - 1), a1 = Math.Min(W, hasta + 1), f1 = Math.Min(F.H, filas + 1);
            Parallel.For(0, f1, pocos, j => { for (int i = a0, p = j * W + a0; i < a1; i++, p++) D[p] = Forma(i + 0.5f, j + 0.5f); });
            Parallel.For(0, filas, pocos, j =>
            {
                float y = j + 0.5f;
                for (int i = desde; i < hasta; i++)
                {
                    int donde = j * W + i;
                    Px[donde] = 0;
                    float x = i + 0.5f;
                    if (x < X - sombra || x > X + An + sombra || y < Y - alza - 6 * K || y > Y + Al + canto + sombra + 10 * K) continue;
                    float d = D[donde];
                    int izq = i > 0 ? donde - 1 : donde, der = i < W - 1 ? donde + 1 : donde, arr = j > 0 ? donde - W : donde, aba = donde + W < D.Length ? donde + W : donde;
                    int enCanto = donde >= bajo ? donde - bajo : i, enSombra = donde >= corrida ? donde - corrida : i;
                    // Donde la onda no llega, o bien adentro, queda como estaba.
                    if (copiar && (d < -bisel - 1.5f && y > Y + bisel + 1.5f || d == C[donde] && D[izq] == C[izq] && D[der] == C[der] && D[arr] == C[arr] && D[aba] == C[aba] && D[enCanto] == C[enCanto] && D[enSombra] == C[enSombra])) { Px[donde] = calmo[donde]; continue; }
                    float dc = d < -canto - 2 ? -9 : D[enCanto];

                    // Sombra sobre lo que hay atrás
                    float A = 0, R = 0, G = 0, B = 0;
                    if (d > -1)
                    {
                        float s = Math.Max(D[enSombra], 0);
                        A = 0.46f * Caida(s / (9 * K)) * (1 - Escalon(sombra * 0.7f, sombra, s));
                    }
                    float cara = Entre(0.5f - d, 0, 1), lado = Entre(0.5f - dc, 0, 1);
                    if (cara <= 0 && lado <= 0) { Px[donde] = (int)(A * 255) << 24; continue; }

                    float nx = 0, ny = 0;
                    if (d > -bisel - 1)
                    {
                        nx = D[der] - D[izq]; ny = D[aba] - D[arr];
                        float l = (float)Math.Sqrt(nx * nx + ny * ny) + 1e-5f;
                        nx /= l; ny /= l;
                    }

                    // Canto: se ve el fondo muy doblado, más oscuro, con un filo de luz abajo
                    if (lado > 0 && cara < 1)
                    {
                        float t = Entre(d / canto, 0, 1), c = (20 + 34 * t) * K, os = 0.86f - 0.40f * t;
                        float filo = 255 * (0.60f * Caida(Math.Abs(dc + 1.4f * K) / (0.9f * K)) + 0.34f * Caida(Math.Abs(d - 0.8f) / 0.8f));
                        float r = F.Canal(F.Px, x - nx * c * 0.86f, y - ny * c * 0.86f, 16) * os + filo;
                        float g = F.Canal(F.Px, x - nx * c, y - ny * c, 8) * os + filo;
                        float b = F.Canal(F.Px, x - nx * c * 1.14f, y - ny * c * 1.14f, 0) * os + filo + 6;
                        Sumar(ref A, ref R, ref G, ref B, lado, r, g, b);
                    }

                    if (cara > 0)
                    {
                        float t = 1 - Entre(-d / bisel, 0, 1), curva = 1 - (float)Math.Sqrt(Math.Max(0, 1 - t * t));
                        float c = curva * 62 * K, arco = 0.05f + 0.09f * t;       // el arcoíris crece hacia el filo
                        float r = F.Canal(adentro, x - nx * c * (1 - arco), y - ny * c * (1 - arco), 16);
                        float g = F.Canal(adentro, x - nx * c, y - ny * c, 8);
                        float b = F.Canal(adentro, x - nx * c * (1 + arco), y - ny * c * (1 + arco), 0);

                        // Tinte: lo justo para que se lea
                        float os, bl;
                        if (Panel) { os = 0.60f - 0.32f * F.Luz / 255; bl = 0.04f; }
                        else
                        {
                            float e = Escalon(Texto - 40 * K, Texto + 10 * K, x);
                            os = 0.96f; bl = 0.015f;                 // el color de atrás, tal cual
                            if (e > 0)
                            {
                                // Solo los puntos que se confunden con la letra se corren un poco, por ejemplo una franja oscura en una página blanca.
                                float l = 0.299f * r + 0.587f * g + 0.114f * b;
                                if (LetraClara) { if (l > 120) os *= 1 + (120 / l - 1) * e; }
                                else if (l < 118) { float m = (118 - l) * e; r += m; g += m; b += m; }
                            }
                        }
                        os *= 1 - 0.20f * curva * t;

                        // Reflejos: filo que mira a la luz, su rebote del otro lado, una segunda línea adentro y el brillo de arriba
                        float hacia = nx * LuzX + ny * LuzY, pega = Math.Max(hacia, 0), rebote = Math.Max(-hacia, 0);
                        float brillo = (0.14f + 0.95f * pega * pega + 0.45f * rebote * rebote * rebote) * Caida(Math.Abs(-d - 1.3f * K) / (1.05f * K))
                            + 0.20f * pega * pega * Caida(Math.Abs(-d - 8 * K) / (2.6f * K));
                        float techo = Entre(1 - (y - Y) / Math.Min(Al * 0.5f, 46 * K), 0, 1);
                        brillo = 255 * (brillo + (Panel ? 0.085f : 0.045f) * techo * techo);
                        r = (r + (255 - r) * bl) * os + brillo; g = (g + (255 - g) * bl) * os + brillo; b = (b + (255 - b) * bl) * os + brillo;
                        Sumar(ref A, ref R, ref G, ref B, cara, r, g, b);
                    }
                    int a = (int)(A * 255 + 0.5f);
                    Px[donde] = a << 24 | Tope(R, a) << 16 | Tope(G, a) << 8 | Tope(B, a);
                }
            });
        }

        static int Tope(float v, int max) { int i = (int)(v + 0.5f); return i < 0 ? 0 : i > max ? max : i; }

        static void Sumar(ref float A, ref float R, ref float G, ref float B, float a, float r, float g, float b)
        {
            R = R * (1 - a) + Math.Min(r, 255) * a; G = G * (1 - a) + Math.Min(g, 255) * a; B = B * (1 - a) + Math.Min(b, 255) * a;
            A += (1 - A) * a;
        }

        internal void Soltar()
        {
            if (F != null) F.Soltar();
            Reuso.Soltar(Px); Reuso.Soltar(calmo); Reuso.Soltar(campo); Reuso.Soltar(campoCalmo);
            Px = calmo = null; campo = campoCalmo = null; calmoDe = null;
        }

        // Los puntos ya dibujados, para copiarlos a una imagen que se reusa. Quien los recibe los devuelve.
        internal int[] Puntos() { Dibujar(0, F.W); var r = Px; Px = null; return r; }

        public BitmapSource Imagen()
        {
            Dibujar(0, F.W);
            var b = BitmapSource.Create(F.W, F.H, 96, 96, PixelFormats.Pbgra32, null, Px, F.W * 4);
            b.Freeze();
            return b;
        }
    }

    // Una gota de agua de verdad: por cada punto calcula hacia dónde dobla la luz una esfera (ley de Snell) y mira qué hay ahí.
    public class Gota
    {
        public delegate void Mirar(float x, float y, out float r, out float g, out float b);

        const float Agua = 1 / 1.36f;
        static readonly ParallelOptions pocos = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(3, Environment.ProcessorCount / 2)) };

        // cx, cy, radio en píxeles; estira y (ux, uy): cuánto y hacia dónde se deforma al moverse.
        public static void Dibujar(int[] d, int lado, int ox, int oy, float cx, float cy, float radio, float estira, float ux, float uy, Mirar ver)
        {
            float largo = 1 + estira, angosto = 1 / (1 + estira * 0.8f);
            // Dirección del brillo principal: mitad de camino entre la luz y los ojos.
            const float hx = -0.33f, hy = -0.42f, hz = 0.845f;
            Parallel.For(0, lado, pocos, j =>
            {
                for (int i = 0; i < lado; i++)
                {
                    float px = ox + i + 0.5f - cx, py = oy + j + 0.5f - cy;
                    float a = (px * ux + py * uy) / largo / radio, b = (-px * uy + py * ux) / angosto / radio;
                    float n2 = a * a + b * b, n = (float)Math.Sqrt(n2), A = 0, R = 0, G = 0, B = 0;

                    // Sombra corrida hacia abajo, con la luz que la gota concentra en el medio
                    float sx = px / radio - 0.12f, sy = py / radio - 0.42f, sd = (float)Math.Sqrt(sx * sx + sy * sy);
                    if (n > 0.92f && sd < 2.1f)
                    {
                        A = 0.40f * (float)Math.Exp(-Math.Max(0, sd - 0.62f) * 3.6f) * Math.Max(0, Math.Min(1, (2.1f - sd) * 2));
                        float foco = 150 * (float)Math.Exp(-((sx - 0.3f) * (sx - 0.3f) + (sy - 0.62f) * (sy - 0.62f)) * 9);
                        R = G = B = Math.Min(255, foco) * A;
                    }
                    float cob = Math.Max(0, Math.Min(1, (1 - n) * radio + 0.5f));
                    if (cob > 0)
                    {
                        float nx = (a * ux - b * uy), ny = (a * uy + b * ux);
                        if (n > 0.995f) { nx *= 0.995f / n; ny *= 0.995f / n; }
                        float nz = (float)Math.Sqrt(Math.Max(0.0001f, 1 - nx * nx - ny * ny));
                        float r, g, z, nada, nada2;
                        Rayo(px, py, nx, ny, nz, radio, cx, cy, 1, ver, out r, out g, out z);
                        if (n > 0.55f)            // los colores se separan solo cerca del borde
                        {
                            Rayo(px, py, nx, ny, nz, radio, cx, cy, 0.985f, ver, out r, out nada, out nada2);
                            Rayo(px, py, nx, ny, nz, radio, cx, cy, 1.015f, ver, out nada, out nada2, out z);
                        }

                        float borde = (1 - nz) * (1 - nz);
                        float os = 1.04f - 0.62f * borde;
                        float p1 = nx * hx + ny * hy + nz * hz, p2 = nx * 0.42f + ny * 0.55f + nz * 0.72f;
                        float brillo = 255 * ((p1 < 0.93f ? 0 : (float)Math.Pow(p1, 130)) * 1.1f + 0.42f * (float)Math.Pow(Math.Max(p2, 0), 34)
                            + 0.55f * borde * Math.Max(0, -(nx * 0.38f + ny * 0.925f)) + 0.30f * borde * Math.Max(0, nx * 0.38f + ny * 0.925f));
                        r = Math.Min(255, r * os + brillo); g = Math.Min(255, g * os + brillo); z = Math.Min(255, z * os + brillo);
                        R = R * (1 - cob) + r * cob; G = G * (1 - cob) + g * cob; B = B * (1 - cob) + z * cob;
                        A = A * (1 - cob) + cob;
                    }
                    int q = (int)(A * 255 + 0.5f);
                    d[j * lado + i] = q << 24 | Math.Min(q, (int)R) << 16 | Math.Min(q, (int)G) << 8 | Math.Min(q, (int)B);
                }
            });
        }

        // La luz entra derecha desde los ojos, se dobla en la superficie y cae ahí nomás: apoyada sobre el ícono, lo agranda.
        static void Rayo(float px, float py, float nx, float ny, float nz, float radio, float cx, float cy, float color, Mirar ver, out float r, out float g, out float b)
        {
            float e = Agua / color, t = e * nz - (float)Math.Sqrt(1 - e * e * (1 - nz * nz));
            float tx = t * nx, ty = t * ny, tz = -e + t * nz;
            float baja = radio * (nz + 0.45f) / -tz;
            ver(cx + px + tx * baja, cy + py + ty * baja, out r, out g, out b);
        }
    }
}
