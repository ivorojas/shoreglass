using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Shoreglass
{
    // Brillo de cada pantalla. Con HDR prendido es el de Windows (Configuración, Pantalla, HDR, brillo del contenido SDR) y el monitor no se toca.
    // Sin HDR Windows no tiene brillo para un monitor: ahí es el del monitor mismo, por su cable (DDC/CI). En las notebooks, WMI.
    // Hablar con un monitor tarda hasta medio segundo: siempre en otro hilo.
    // Shoreglass nunca cambia el brillo por su cuenta: solo cuando movés la barrita.
    public static class Brillo
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        struct Fisico { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string nombre; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct InfoMonitor { public int cb; public Rectangulo total, trabajo; public uint f; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string nombre; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct InfoPlaca
        {
            public int cb; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string nombre; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string texto;
            public int estado; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string clave;
        }

        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Punto p, uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr h, ref InfoMonitor i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string d, uint n, ref InfoPlaca i, uint f);
        [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr h, out int n);
        [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr h, int n, [In, Out] Fisico[] l);
        [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(int n, [In] Fisico[] l);
        [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint ahora, out uint max);
        [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(IntPtr h, uint v);

        // Lo que se sabe de una pantalla.
        internal class Dato { public volatile bool Leido, Leyendo, Sirve, Notebook; public volatile int Valor = -1; public int Min, Max = 100; public volatile string Modo = ""; public DateTime Cuando; public volatile int Pedido = -1; public int Mandando, Intentos; }

        static readonly Dictionary<string, Dato> datos = new Dictionary<string, Dato>();
        static readonly object cable = new object();            // de a uno por vez: los monitores se marean
        public static event Action Cambio;                      // llega desde otro hilo
        internal static int Espera = 80;

        // Se pueden reemplazar para probar sin tocar el monitor.
        internal static Action<Rectangulo, Dato> LeerDeWindows = Leer;
        internal static Action<Rectangulo, Dato, int> MandarAWindows = Mandar;

        // La manija cambia si se conecta otro monitor en el mismo lugar.
        static string Clave(Rectangulo r) { return Manija(r) + " " + r.Izq + "," + r.Arr + " " + r.Ancho + "x" + r.Alto; }
        static IntPtr Manija(Rectangulo r) { return MonitorFromPoint(new Punto { X = r.Izq + r.Ancho / 2, Y = r.Arr + r.Alto / 2 }, 0); }

        static Dato De(Pantalla p)
        {
            Dato d;
            string k = Clave(p.Total);
            lock (datos)
            {
                if (datos.Count > 40) datos.Clear();
                if (!datos.TryGetValue(k, out d)) datos[k] = d = new Dato();
                return d;
            }
        }

        // En los números de cada uno: el de Windows va de 0 a 100, y cada monitor tiene su tope. -1: no se puede, o todavía no se sabe.
        public static int Valor(Pantalla p) { var d = De(p); return d.Sirve ? d.Valor : -1; }
        public static int Minimo(Pantalla p) { return De(p).Min; }
        public static int Tope(Pantalla p) { return De(p).Max; }
        public static bool DeWindows(Pantalla p) { return De(p).Modo == "windows"; }

        // El de fábrica. El de Windows es 40 (240 nits). Cada monitor tiene el suyo y no hay forma de preguntárselo: -1.
        public static int PorDefecto(Pantalla p) { return DeWindows(p) ? 40 : -1; }

        // ---------- el brillo de Windows, solo con HDR ----------

        [StructLayout(LayoutKind.Sequential)]
        struct Cabeza { public uint que; public int largo; public uint placaA; public int placaB; public uint id; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NombreSalida { public Cabeza c; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string nombre; }
        [StructLayout(LayoutKind.Sequential)]
        struct ColorSalida { public Cabeza c; public uint v; public int codigo, bits, modo; }
        [StructLayout(LayoutKind.Sequential)]
        struct Blanco { public Cabeza c; public uint v; public byte final; }

        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint f, out uint p, out uint m);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint f, ref uint p, byte[] pa, ref uint m, byte[] ma, IntPtr z);
        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")] static extern int Pedir(ref NombreSalida n);
        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")] static extern int Pedir(ref ColorSalida n);
        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")] static extern int Pedir(IntPtr n);
        [DllImport("user32.dll", EntryPoint = "DisplayConfigSetDeviceInfo")] static extern int Mandar(ref Blanco n);

        // La salida de video de esa pantalla, si tiene el HDR prendido.
        static bool ConHdr(Rectangulo r, out Cabeza salida)
        {
            salida = new Cabeza();
            var i = new InfoMonitor();
            i.cb = Marshal.SizeOf(i);
            uint np, nm;
            if (!GetMonitorInfoW(Manija(r), ref i) || GetDisplayConfigBufferSizes(2, out np, out nm) != 0) return false;
            var pa = new byte[np * 72];
            var ma = new byte[nm * 64];
            if (QueryDisplayConfig(2, ref np, pa, ref nm, ma, IntPtr.Zero) != 0) return false;
            for (int k = 0; k < np; k++)
            {
                int o = k * 72;
                var n = new NombreSalida { c = Parte(pa, o, 1) };
                n.c.largo = Marshal.SizeOf(n);
                if (Pedir(ref n) != 0 || n.nombre != i.nombre) continue;
                salida = Parte(pa, o + 20, 15);
                var c = new ColorSalida { c = salida };
                c.c.largo = Marshal.SizeOf(c);
                if (Pedir(ref c) == 0) return c.modo == 2;                    // Windows 11 nuevo: dice el modo exacto
                c = new ColorSalida { c = salida };
                c.c.que = 9; c.c.largo = Marshal.SizeOf(c) - 4;
                return Pedir(ref c) == 0 && (c.v & 2) != 0;
            }
            return false;
        }

        static Cabeza Parte(byte[] b, int o, uint que) { return new Cabeza { que = que, placaA = BitConverter.ToUInt32(b, o), placaB = BitConverter.ToInt32(b, o + 4), id = BitConverter.ToUInt32(b, o + 8) }; }

        // La barrita de Windows de 0 a 100 son 80 a 480 nits. Acá viene en milésimos de 80 nits: 1000 a 6000.
        static int LeerBlanco(Cabeza salida)
        {
            var b = new Blanco { c = salida };
            b.c.que = 11; b.c.largo = 24;
            IntPtr m = Marshal.AllocHGlobal(Marshal.SizeOf(b));
            try
            {
                Marshal.StructureToPtr(b, m, false);
                if (Pedir(m) != 0) return -1;
                return Math.Max(0, Math.Min(100, (int)Math.Round((Marshal.ReadInt32(m, 20) - 1000) / 50.0)));
            }
            finally { Marshal.FreeHGlobal(m); }
        }

        static void PonerBlanco(Rectangulo r, int v)
        {
            Cabeza salida;
            if (!ConHdr(r, out salida)) return;                               // apagaron el HDR en el medio: no se toca nada
            var b = new Blanco { c = salida, v = (uint)(1000 + Math.Max(0, Math.Min(100, v)) * 50), final = 1 };
            b.c.que = 0xFFFFFFEE; b.c.largo = Marshal.SizeOf(b);
            int e = Mandar(ref b), quedo = e == 0 ? LeerBlanco(salida) : -1;
            if (quedo != v) Registro.Uso("brillo de Windows: pedido " + v + ", quedo " + quedo + ", error " + e);
        }

        static void Ser(Dato d, string modo, int min, int max, int v)
        {
            d.Min = min; d.Max = max; d.Valor = v; d.Notebook = modo == "notebook"; d.Modo = modo; d.Sirve = true;
        }

        // Se relee cada vez que abrís el panel, porque también se cambia con los botones del monitor o el teclado.
        // Si no contesta (puede estar dormida), se prueba en total tres veces y se da por hecho que no se puede.
        public static void Preparar(IEnumerable<Pantalla> l)
        {
            foreach (var p in l)
            {
                var d = De(p);
                var r = p.Total;
                lock (d) { if (d.Leyendo || d.Mandando != 0 || d.Leido && (d.Sirve ? (DateTime.Now - d.Cuando).TotalMilliseconds < 800 : d.Intentos >= 3)) continue; d.Leyendo = true; d.Intentos++; }
                Task.Factory.StartNew(delegate
                {
                    int antes = d.Valor;
                    string modo = d.Modo;
                    var reloj = Stopwatch.StartNew();
                    bool primera = !d.Leido;
                    try { lock (cable) LeerDeWindows(r, d); }
                    catch (Exception e) { Registro.Error(e); }
                    d.Leido = true; d.Leyendo = false; d.Cuando = DateTime.Now;
                    if (primera) Registro.Uso("brillo " + (d.Sirve ? "de " + d.Modo + " " + d.Valor + " de " + d.Max : "no se puede"), reloj.Elapsed.TotalMilliseconds);
                    var c = Cambio;
                    if (c != null && d.Sirve && (antes != d.Valor || modo != d.Modo)) c();
                }, TaskCreationOptions.LongRunning);
            }
        }

        // Al arrastrar llegan decenas por segundo: se manda uno cada 80 ms, y siempre el último.
        public static void Poner(Pantalla p, int v)
        {
            var d = De(p);
            var r = p.Total;
            if (!d.Sirve) return;
            d.Valor = d.Pedido = Math.Max(d.Min, Math.Min(d.Max, v));
            if (Interlocked.CompareExchange(ref d.Mandando, 1, 0) == 0) Task.Factory.StartNew(delegate { Vaciar(r, d); }, TaskCreationOptions.LongRunning);
        }

        static void Vaciar(Rectangulo r, Dato d)
        {
            int ultimo = -1;
            while (true)
            {
                int v = d.Pedido;
                if (v != ultimo)
                {
                    ultimo = v;
                    var t = Stopwatch.StartNew();
                    try { lock (cable) MandarAWindows(r, d, v); }
                    catch (Exception e) { Registro.Error(e); }
                    Thread.Sleep(Math.Max(1, Espera - (int)t.ElapsedMilliseconds));
                    continue;
                }
                if (ultimo >= 0) Registro.Uso("moviste el brillo de " + d.Modo + " a " + ultimo + " en " + r.Ancho + "x" + r.Alto);
                Interlocked.Exchange(ref d.Mandando, 0);
                if (d.Pedido == ultimo || Interlocked.CompareExchange(ref d.Mandando, 1, 0) != 0) return;
            }
        }

        static void Leer(Rectangulo r, Dato d)
        {
            Cabeza salida;
            int blanco = ConHdr(r, out salida) ? LeerBlanco(salida) : -1;
            if (blanco >= 0) { Ser(d, "windows", 0, 100, blanco); return; }
            bool leido = false;
            if (!d.Notebook)
                ConMonitor(r, delegate(IntPtr h)
                {
                    uint min, v, max;
                    for (int i = 0; i < 3; i++)             // a veces el monitor no contesta a la primera
                    {
                        if (GetMonitorBrightness(h, out min, out v, out max) && max > min)
                        {
                            Ser(d, "monitor", (int)min, (int)max, (int)v);
                            return leido = true;
                        }
                        Thread.Sleep(60);
                    }
                    return false;
                });
            if (leido || d.Modo == "monitor") return;                        // si esta vez no contestó, queda lo último que se supo
            string yo = Instancia(r);
            if (yo == "") return;
            using (var b = new ManagementObjectSearcher(@"root\WMI", "SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness WHERE Active = TRUE"))
            using (var l = b.Get())
                foreach (ManagementObject o in l)
                    using (o)
                        if (Es(yo, (string)o["InstanceName"])) { Ser(d, "notebook", 0, 100, Convert.ToInt32(o["CurrentBrightness"])); return; }
        }

        static void Mandar(Rectangulo r, Dato d, int v)
        {
            if (d.Modo == "windows") { PonerBlanco(r, v); return; }
            if (!d.Notebook)
            {
                ConMonitor(r, delegate(IntPtr h) { return SetMonitorBrightness(h, (uint)v); });
                return;
            }
            string yo = Instancia(r);
            using (var b = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active = TRUE"))
            using (var l = b.Get())
                foreach (ManagementObject o in l)
                    using (o) if (Es(yo, (string)o["InstanceName"])) o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)v });
        }

        static void ConMonitor(Rectangulo r, Func<IntPtr, bool> f)
        {
            IntPtr m = Manija(r);
            int n;
            if (m == IntPtr.Zero || !GetNumberOfPhysicalMonitorsFromHMONITOR(m, out n) || n < 1) return;
            var l = new Fisico[n];
            if (!GetPhysicalMonitorsFromHMONITOR(m, n, l)) return;
            try { foreach (var x in l) if (f(x.h)) return; }
            finally { DestroyPhysicalMonitors(n, l); }
        }

        // "\\?\DISPLAY#BOE0812#4&1&0&UID0#{...}" es la misma pantalla que "DISPLAY\BOE0812\4&1&0&UID0_0".
        static string Instancia(Rectangulo r)
        {
            var i = new InfoMonitor();
            i.cb = Marshal.SizeOf(i);
            var p = new InfoPlaca();
            p.cb = Marshal.SizeOf(p);
            if (!GetMonitorInfoW(Manija(r), ref i) || !EnumDisplayDevicesW(i.nombre, 0, ref p, 1)) return "";
            return Instancia(p.id);
        }

        internal static string Instancia(string id)
        {
            string[] t = (id ?? "").Split('#');
            return t.Length < 3 ? "" : "DISPLAY\\" + t[1] + "\\" + t[2];
        }

        internal static bool Es(string yo, string wmi) { return yo != "" && wmi != null && (wmi.Equals(yo, StringComparison.OrdinalIgnoreCase) || wmi.StartsWith(yo + "_", StringComparison.OrdinalIgnoreCase)); }
    }

    public static class LuzNocturna
    {
        const string Donde = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";

        // Windows no tiene una forma oficial de preguntarlo. null: no se sabe.
        internal static Func<bool?> Prendida = delegate
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Donde))
                {
                    var b = k == null ? null : k.GetValue("Data") as byte[];
                    if (b == null || b.Length < 19) return null;
                    if (b[18] == 0x15) return true;
                    if (b[18] == 0x13) return false;
                    return null;
                }
            }
            catch { return null; }
        };
    }
}
