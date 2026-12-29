using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shoreglass
{
    // El ícono al lado del reloj. Va por el camino oficial, así que anda igual con la barra de Windows y con cualquier otra.
    static class Icono
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Datos
        {
            public int cb; public IntPtr h; public uint id, que, mensaje; public IntPtr icono;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string texto;
            public uint estado, mascara;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string cartel;
            public uint version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string titulo;
            public uint como; public Guid guid; public IntPtr grande;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint que, ref Datos d);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string s);
        [DllImport("user32.dll")] static extern IntPtr CreateIconFromResourceEx(byte[] b, int n, bool icono, uint version, int w, int h, uint f);

        static HwndSource ventana;
        static IntPtr dibujo;
        static uint volvio;
        static bool puesto, quiero;
        static DispatcherTimer insiste;

        internal static IntPtr Mango { get { return ventana == null ? IntPtr.Zero : ventana.Handle; } }
        internal static bool Puesto { get { return puesto; } }

        static IntPtr Hacer(BitmapSource b)
        {
            var e = new PngBitmapEncoder();
            e.Frames.Add(BitmapFrame.Create(b));
            var m = new MemoryStream();
            e.Save(m);
            var px = m.ToArray();
            return CreateIconFromResourceEx(px, px.Length, true, 0x30000, b.PixelWidth, b.PixelHeight, 0);
        }

        static Datos Nuevo(uint que)
        {
            var n = new Datos { h = Mango, id = 1, que = que, mensaje = 0x8001, icono = dibujo, texto = Texto, cartel = "", titulo = "", version = 4 };
            n.cb = Marshal.SizeOf(n);
            return n;
        }

        static string Texto { get { return Esta.Visible; } }

        public static void Empezar(Func<int, BitmapSource> como, Action menu)
        {
            quiero = true;
            if (ventana != null) { Agregar(); return; }           // ya estuvo antes
            dibujo = Hacer(como(48));
            // Una ventana común escondida: a las "solo de mensajes" Windows no les avisa que la bandeja volvió.
            ventana = new HwndSource(new HwndSourceParameters(Esta.Visible) { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80, Width = 0, Height = 0 });
            volvio = RegisterWindowMessageW("TaskbarCreated");
            ventana.AddHook(delegate(IntPtr h, int m, IntPtr w, IntPtr l, ref bool ok)
            {
                if (m == volvio && quiero) { puesto = false; Agregar(); }
                if (m == 0x8001)
                {
                    int q = (int)(l.ToInt64() & 0xFFFF);
                    if (q == 0x7B || q == 0x400 || q == 0x401) menu();          // clic derecho, izquierdo o con el teclado
                }
                return IntPtr.Zero;
            });
            insiste = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            insiste.Tick += delegate { Agregar(); };
            Agregar();
        }

        // Al prender la PC la bandeja puede no estar lista todavía.
        static void Agregar()
        {
            if (!quiero) { insiste.Stop(); return; }
            var n = Nuevo(1 | 2 | 4 | 0x80);
            puesto = Shell_NotifyIconW(0, ref n);
            if (!puesto) { n = Nuevo(1 | 2 | 4 | 0x80); puesto = Shell_NotifyIconW(1, ref n); }         // ya estaba
            if (puesto) { n = Nuevo(0); Shell_NotifyIconW(4, ref n); insiste.Stop(); } else insiste.Start();
        }

        public static void Nombrar() { if (!puesto) return; var n = Nuevo(4 | 0x80); Shell_NotifyIconW(1, ref n); }

        public static void Cartel(string s)
        {
            if (string.IsNullOrEmpty(s)) return;
            var n = Nuevo(0x10);
            n.titulo = Esta.Visible; n.cartel = s; n.como = 4 | 0x10 | 0x20; n.grande = dibujo;          // con su ícono y sin sonido
            Shell_NotifyIconW(1, ref n);
        }

        public static void Terminar() { quiero = false; if (ventana == null) return; insiste.Stop(); var n = Nuevo(0); Shell_NotifyIconW(2, ref n); puesto = false; }
    }
}
