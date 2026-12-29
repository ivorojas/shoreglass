using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Shoreglass
{
    // Un toque corto por la salida de sonido elegida, para saber al instante por dónde suena y qué tan fuerte.
    // Va directo al aparato: el de Windows usa los "sonidos del sistema", que a veces están mudos y por eso no siempre se oye.
    public static class Timbre
    {
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct Formato { public short tipo, canales; public int muestras, porSegundo; public short bloque, bits, extra; }

        [StructLayout(LayoutKind.Sequential)]
        struct Cabeza { public IntPtr datos; public int largo, grabado; public IntPtr usuario; public int que, vueltas; public IntPtr otro, reservado; }

        [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int aparato, ref Formato f, IntPtr c, IntPtr i, int que);
        [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr c, int n);
        [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr c, int n);
        [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr c, int n);
        [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

        internal static Action Tocar = delegate { new Thread(Sonar_) { IsBackground = true, Name = "Timbre" }.Start(); };       // las pruebas lo reemplazan: no suenan
        static int turno;
        static readonly object uno = new object();

        public static void Sonar() { Tocar(); }

        const int Hz = 48000;
        static readonly byte[] toque = Armar();

        // Dos notas de campana que se apagan solas. Arranca con un instante de silencio porque muchos auriculares se comen el principio.
        internal static byte[] Armar()
        {
            int calla = Hz * 7 / 100, n = calla + Hz / 2;
            var b = new byte[n * 4];
            for (int i = 0; i < n - calla; i++)
            {
                double t = i / (double)Hz, sube = Math.Min(1, t / 0.004), baja = Math.Min(1, (0.5 - t) / 0.03);
                double v = Math.Sin(2 * Math.PI * 880 * t) * Math.Exp(-t * 9) + 0.55 * Math.Sin(2 * Math.PI * 1318.5 * t) * Math.Exp(-t * 11) + 0.18 * Math.Sin(2 * Math.PI * 2637 * t) * Math.Exp(-t * 20);
                short s = (short)(v * sube * baja * 0.26 * short.MaxValue);
                int o = (calla + i) * 4;
                b[o] = b[o + 2] = (byte)s; b[o + 1] = b[o + 3] = (byte)(s >> 8);
            }
            return b;
        }

        static void Sonar_()
        {
            int mio = Interlocked.Increment(ref turno);
            lock (uno)              // si pedís otro, el anterior se corta y arranca el nuevo
            {
                if (mio != turno) return;
                IntPtr h;
                var f = new Formato { tipo = 1, canales = 2, muestras = Hz, porSegundo = Hz * 4, bloque = 4, bits = 16 };
                int e = waveOutOpen(out h, -1, ref f, IntPtr.Zero, IntPtr.Zero, 0);
                if (e != 0) { Registro.Uso("timbre: NO FUNCIONÓ, error " + e); return; }
                var datos = GCHandle.Alloc(toque, GCHandleType.Pinned);
                int n = Marshal.SizeOf(typeof(Cabeza));
                IntPtr c = Marshal.AllocHGlobal(n);
                try
                {
                    Marshal.StructureToPtr(new Cabeza { datos = datos.AddrOfPinnedObject(), largo = toque.Length }, c, false);
                    waveOutPrepareHeader(h, c, n);
                    e = waveOutWrite(h, c, n);
                    if (e != 0) Registro.Uso("timbre: NO FUNCIONÓ, error " + e);
                    for (int i = 0; e == 0 && i < 150 && mio == turno && (((Cabeza)Marshal.PtrToStructure(c, typeof(Cabeza))).que & 1) == 0; i++) Thread.Sleep(10);
                }
                finally
                {
                    waveOutReset(h); waveOutUnprepareHeader(h, c, n); waveOutClose(h);
                    Marshal.FreeHGlobal(c); datos.Free();
                }
            }
        }
    }
}
