using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Shoreglass
{
    // La foto cruda de una pantalla, con todo lo que se ve.
    static class SacarFoto
    {
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint op);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, int[] info, uint uso, out IntPtr px, IntPtr s, uint o);

        internal static int EsperaHdr = 110;

        public static Foto De(Pantalla p)
        {
            var c = Task.Run(() => Comun(p.Total));
            var h = Task.Run(() => Hdr.De(p.Total));
            // Con HDR la foto común sale quemada en algunas ventanas. Si la buena falla o tarda, queda la común.
            try { if (h.Wait(EsperaHdr) && h.Result != null) return h.Result; } catch (Exception e) { Registro.Error(e); }
            return c.Result;
        }

        internal static Foto Comun(Rectangulo r)
        {
            var f = new Foto { X = r.Izq, Y = r.Arr, W = r.Ancho, H = r.Alto, Px = new int[r.Ancho * r.Alto] };
            IntPtr dc = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(dc), px;
            IntPtr b = CreateDIBSection(dc, new[] { 40, f.W, -f.H, 32 << 16 | 1, 0, 0, 0, 0, 0, 0 }, 0, out px, IntPtr.Zero, 0);
            try
            {
                if (b == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
                IntPtr viejo = SelectObject(mem, b);
                BitBlt(mem, 0, 0, f.W, f.H, dc, f.X, f.Y, 0x00CC0020);
                GdiFlush();
                SelectObject(mem, viejo);
                Marshal.Copy(px, f.Px, 0, f.Px.Length);
            }
            finally { if (b != IntPtr.Zero) DeleteObject(b); DeleteDC(mem); ReleaseDC(IntPtr.Zero, dc); }
            return f;
        }

        // Deja lista la placa de video si hay una pantalla en HDR: armarla en el momento demora demasiado.
        internal static void Preparar() { Task.Run(delegate { try { Hdr.Preparar(); } catch (Exception e) { Registro.Error(e); } }); }
    }

    // En HDR, Windows arma la pantalla con más brillo del que entra en una foto común. Acá se le pide la imagen con toda su luz y se la lleva a la común:
    // lo que es blanco en la pantalla queda blanco, y solo lo que brilla más que eso (un video HDR) se recorta sin cambiar de color.
    static class Hdr
    {
        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid id, out IntPtr f);
        [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr placa, int tipo, IntPtr soft, uint op, IntPtr niveles, uint n, uint sdk, out IntPtr disp, IntPtr nivel, out IntPtr ctx);
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint f, out uint p, out uint m);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint f, ref uint p, IntPtr pa, ref uint m, IntPtr ma, IntPtr t);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(IntPtr r);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);

        delegate int DaObjeto(IntPtr o, uint i, out IntPtr r);
        delegate int DaDatos(IntPtr o, IntPtr d);
        delegate void DaMedidas(IntPtr o, uint[] d);
        delegate int Duplica(IntPtr o, IntPtr disp, uint op, uint n, int[] formatos, out IntPtr r);
        delegate int Toma(IntPtr o, uint ms, long[] info, out IntPtr r);
        delegate int Suelta_(IntPtr o);
        internal delegate int HaceTextura(IntPtr o, uint[] d, IntPtr datos, out IntPtr t);
        internal delegate void Copia(IntPtr o, IntPtr a, IntPtr de);
        delegate int Abre(IntPtr o, IntPtr t, uint sub, int como, uint op, out Mapa m);
        delegate void Cierra(IntPtr o, IntPtr t, uint sub);
        [StructLayout(LayoutKind.Sequential)] struct Mapa { public IntPtr Px; public uint Paso, Hondo; }

        // Una función de un objeto de Windows, por su lugar en la lista.
        internal static T F<T>(IntPtr o, int lugar) { return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), lugar * IntPtr.Size), typeof(T)); }

        static void Soltar(ref IntPtr o) { if (o != IntPtr.Zero) Marshal.Release(o); o = IntPtr.Zero; }

        static readonly object turno = new object();
        internal static IntPtr disp, ctx;                // la placa, que queda armada
        static long deQuien;
        internal static bool Apagada;
        internal static int UltimoError;

        // El brillo del blanco común de cada pantalla que está en HDR, en múltiplos de 80 nits, por su nombre de Windows. Vacío: ninguna.
        internal static Dictionary<string, double> Blancos()
        {
            var r = new Dictionary<string, double>();
            uint p, m;
            if (GetDisplayConfigBufferSizes(2, out p, out m) != 0 || p == 0) return r;
            IntPtr pa = Marshal.AllocHGlobal((int)p * 72), ma = Marshal.AllocHGlobal((int)m * 64), q = Marshal.AllocHGlobal(128);
            try
            {
                if (QueryDisplayConfig(2, ref p, pa, ref m, ma, IntPtr.Zero) != 0) return r;
                for (int i = 0; i < p; i++)
                {
                    Func<int, int, int, bool> pide = delegate(int que, int largo, int de)      // de: 0 la salida, 20 el monitor
                    {
                        for (int k = 0; k < 128; k += 4) Marshal.WriteInt32(q, k, 0);
                        Marshal.WriteInt32(q, 0, que); Marshal.WriteInt32(q, 4, largo);
                        for (int k = 0; k < 12; k += 4) Marshal.WriteInt32(q, 8 + k, Marshal.ReadInt32(pa, i * 72 + de + k));
                        return DisplayConfigGetDeviceInfo(q) == 0;
                    };
                    if (!pide(9, 32, 20) || (Marshal.ReadInt32(q, 20) & 2) == 0) continue;
                    if (!pide(11, 24, 20)) continue;
                    double b = Marshal.ReadInt32(q, 20) / 1000.0;
                    if (b > 0 && pide(1, 84, 0)) r[Marshal.PtrToStringUni(new IntPtr(q.ToInt64() + 20))] = b;
                }
            }
            finally { Marshal.FreeHGlobal(pa); Marshal.FreeHGlobal(ma); Marshal.FreeHGlobal(q); }
            return r;
        }

        // Recorre las salidas de video. Si f devuelve true, corta.
        static void Salidas(Func<IntPtr, IntPtr, string, Rectangulo, int, bool> f)
        {
            var id = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); var id5 = new Guid("80a07424-ab52-42eb-833c-0c42fd282d98");
            IntPtr fabrica, placa = IntPtr.Zero, salida = IntPtr.Zero, s5 = IntPtr.Zero, d = Marshal.AllocHGlobal(256);
            if (CreateDXGIFactory1(ref id, out fabrica) != 0) { Marshal.FreeHGlobal(d); return; }
            try
            {
                for (uint a = 0; F<DaObjeto>(fabrica, 12)(fabrica, a, out placa) == 0; a++)
                {
                    for (uint o = 0; F<DaObjeto>(placa, 7)(placa, o, out salida) == 0; o++)
                    {
                        if (F<DaDatos>(salida, 7)(salida, d) == 0 && Marshal.QueryInterface(salida, ref id5, out s5) == 0)
                        {
                            var r = (Rectangulo)Marshal.PtrToStructure(new IntPtr(d.ToInt64() + 64), typeof(Rectangulo));
                            if (f(placa, s5, Marshal.PtrToStringUni(d), r, Marshal.ReadInt32(d, 84))) return;
                            Soltar(ref s5);
                        }
                        Soltar(ref salida);
                    }
                    Soltar(ref placa);
                }
            }
            finally { Soltar(ref s5); Soltar(ref salida); Soltar(ref placa); Soltar(ref fabrica); Marshal.FreeHGlobal(d); }
        }

        internal static bool Armar(IntPtr placa)
        {
            // Cuál es: por su número, que sigue igual mientras la PC esté prendida.
            IntPtr d = Marshal.AllocHGlobal(512);
            long cual;
            try { if (F<DaDatos>(placa, 8)(placa, d) != 0) return false; cual = Marshal.ReadInt64(d, 296); } finally { Marshal.FreeHGlobal(d); }
            if (disp != IntPtr.Zero && deQuien == cual) return true;
            Tirar();
            if (D3D11CreateDevice(placa, 0, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out disp, IntPtr.Zero, out ctx) != 0) { disp = ctx = IntPtr.Zero; return false; }
            deQuien = cual;
            return true;
        }

        internal static void Tirar() { Soltar(ref ctx); Soltar(ref disp); }

        internal static void Preparar()
        {
            var b = Blancos();
            if (b.Count == 0 || Apagada) return;
            lock (turno) Salidas(delegate(IntPtr placa, IntPtr s, string n, Rectangulo r, int giro) { return b.ContainsKey(n) && Armar(placa); });
        }

        static string Marca_ { get { return Path.Combine(Registro.Carpeta, "captura_hdr.txt"); } }
        static bool probada;

        // Null: esta pantalla no está en HDR o no se pudo.
        public static Foto De(Rectangulo total)
        {
            if (Apagada) return null;
            var b = Blancos();
            if (b.Count == 0) return null;
            Foto f = null;
            lock (turno)
            {
                Salidas(delegate(IntPtr placa, IntPtr s, string n, Rectangulo r, int giro)
                {
                    double blanco;
                    if (!r.Equals(total)) return false;
                    if (!b.TryGetValue(n, out blanco) || giro > 1) return true;
                    // Si la primera vez Shoreglass se cerró de golpe acá adentro, no se intenta nunca más: queda la foto común.
                    if (!probada)
                    {
                        if (File.Exists(Marca_)) { Apagada = true; Registro.Uso("captura hdr: apagada, la vez pasada no terminó"); return true; }
                        File.WriteAllText(Marca_, "probando");
                    }
                    try { if (Armar(placa)) f = Tomar(s, r, blanco); }
                    finally { if (!probada) { probada = true; try { File.Delete(Marca_); } catch { } } }
                    return true;
                });
                if (f == null) { Registro.Uso("captura hdr: no se pudo " + UltimoError.ToString("X8")); if ((uint)UltimoError == 0x887A0005 || (uint)UltimoError == 0x887A0007) Tirar(); }
            }
            return f;
        }

        // Pide permiso para mirar cada pantalla y lo devuelve sin sacar ninguna foto. Para las pruebas.
        internal static string Permiso()
        {
            string r = "";
            IntPtr antes = SetThreadDpiAwarenessContext((IntPtr)(-4));
            Salidas(delegate(IntPtr placa, IntPtr s, string n, Rectangulo z, int giro)
            {
                IntPtr dup = IntPtr.Zero;
                if (Armar(placa)) { r += F<Duplica>(s, 26)(s, disp, 0, 1, new[] { 10 }, out dup).ToString("X8") + " "; Soltar(ref dup); }
                return false;
            });
            SetThreadDpiAwarenessContext(antes);
            return r;
        }

        static Foto Tomar(IntPtr salida, Rectangulo r, double blanco)
        {
            IntPtr dup = IntPtr.Zero, cuadro = IntPtr.Zero, t = IntPtr.Zero;
            IntPtr antes = SetThreadDpiAwarenessContext((IntPtr)(-4));            // Windows solo la da a un hilo que ve los píxeles de verdad
            try
            {
                UltimoError = F<Duplica>(salida, 26)(salida, disp, 0, 1, new[] { 10 }, out dup);
                if (UltimoError != 0) return null;
                var id = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
                for (int i = 0; i < 4; i++)
                {
                    var info = new long[8];
                    UltimoError = F<Toma>(dup, 8)(dup, 60, info, out cuadro);
                    if (UltimoError != 0) return null;
                    if (Marshal.QueryInterface(cuadro, ref id, out t) != 0) return null;
                    var f = Leer(t, r, blanco);
                    Soltar(ref t); Soltar(ref cuadro);
                    F<Suelta_>(dup, 14)(dup);
                    if (f == null || !Vacia(f)) return f;           // la primera a veces viene en negro
                }
                return null;
            }
            finally { Soltar(ref t); Soltar(ref cuadro); Soltar(ref dup); SetThreadDpiAwarenessContext(antes); }
        }

        static bool Vacia(Foto f) { for (int i = 0; i < f.Px.Length; i += 97) if ((f.Px[i] & 0xFFFFFF) != 0) return false; return true; }

        // De la placa a la memoria. Los colores vienen en números de 16 bits con coma.
        internal static Foto Leer(IntPtr textura, Rectangulo r, double blanco)
        {
            var d = new uint[11];
            F<DaMedidas>(textura, 10)(textura, d);
            if (d[4] != 10 || d[0] != r.Ancho || d[1] != r.Alto) return null;
            var c = new uint[] { d[0], d[1], 1, 1, 10, 1, 0, 3, 0, 0x20000, 0 };
            IntPtr copia;
            if ((UltimoError = F<HaceTextura>(disp, 5)(disp, c, IntPtr.Zero, out copia)) != 0) return null;
            try
            {
                F<Copia>(ctx, 47)(ctx, copia, textura);
                Mapa m;
                if ((UltimoError = F<Abre>(ctx, 14)(ctx, copia, 0, 1, 0, out m)) != 0) return null;
                try { return new Foto { X = r.Izq, Y = r.Arr, W = r.Ancho, H = r.Alto, Px = Bajar(m.Px, (int)m.Paso, r.Ancho, r.Alto, blanco) }; }
                finally { F<Cierra>(ctx, 15)(ctx, copia, 0); }
            }
            finally { Soltar(ref copia); }
        }

        static byte[] tabla; static double tablaDe;

        internal static float Media(int h)
        {
            int e = h >> 10 & 31, m = h & 1023;
            double v = e == 0 ? m * Math.Pow(2, -24) : e == 31 ? 65504 : (1 + m / 1024.0) * Math.Pow(2, e - 15);
            return (float)((h & 0x8000) != 0 ? -v : v);
        }

        static byte Curva(double v) { v = v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055; return (byte)(Math.Max(0, Math.Min(1, v)) * 255 + 0.5); }

        internal static int[] Bajar(IntPtr px, int paso, int w, int h, double blanco)
        {
            var t = tabla;
            if (t == null || tablaDe != blanco)
            {
                t = new byte[65536];
                Parallel.For(0, 65536, i => { t[i] = Curva(Media(i) / blanco); });
                tabla = t; tablaDe = blanco;
            }
            int uno = Mitad(blanco);                    // desde acá brilla más que el blanco común
            var r = new int[w * h];
            Parallel.For(0, h, () => new short[w * 4], (y, s, f) =>
            {
                Marshal.Copy(new IntPtr(px.ToInt64() + (long)y * paso), f, 0, w * 4);
                int o = y * w;
                for (int x = 0, i = 0; x < w; x++, i += 4)
                {
                    int a = f[i] & 0xFFFF, b = f[i + 1] & 0xFFFF, c = f[i + 2] & 0xFFFF;
                    if (a > uno && a < 0x8000 || b > uno && b < 0x8000 || c > uno && c < 0x8000)
                    {
                        // Más brillante que el blanco: se baja la luz sin cambiar el color, y cuanto más brilla más se va al blanco.
                        double R = Math.Max(0, Media(a) / blanco), G = Math.Max(0, Media(b) / blanco), B = Math.Max(0, Media(c) / blanco), m = Math.Max(R, Math.Max(G, B)), k = Math.Min(0.6, (m - 1) * 0.15);
                        r[o + x] = Curva(R / m * (1 - k) + k) << 16 | Curva(G / m * (1 - k) + k) << 8 | Curva(B / m * (1 - k) + k);
                    }
                    else r[o + x] = t[a] << 16 | t[b] << 8 | t[c];
                }
                return f;
            }, f => { });
            return r;
        }

        // El número de 16 bits más cercano. Solo para positivos.
        internal static int Mitad(double v)
        {
            if (v <= 0) return 0;
            int e = (int)Math.Floor(Math.Log(v, 2));
            if (e < -14) return (int)Math.Round(v * Math.Pow(2, 24));
            int m = (int)Math.Round((v / Math.Pow(2, e) - 1) * 1024);
            return Math.Min(0x7BFF, (e + 15 << 10) + m);
        }
    }
}
