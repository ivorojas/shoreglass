using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Shoreglass
{
    public class Conexion
    {
        public int Tipo;                    // 1: Wi-Fi. 2: cable. 3: VPN.
        public string Nombre = "", Ip = "";
        public long Velocidad;              // bits por segundo; 0: no se sabe

        public string Texto
        {
            get
            {
                string t = Tipo == 1 ? "Wi-Fi" : Tipo == 2 ? Tr.E("Por cable", "Wired") : "VPN";
                if (Tipo != 3 && Velocidad >= 1000000000) t += "  ·  " + (Velocidad / 1e9).ToString("0.#") + " Gbps";
                else if (Tipo != 3 && Velocidad >= 1000000) t += "  ·  " + (Velocidad / 1e6).ToString("0") + " Mbps";
                return t;
            }
        }
    }

    // A qué está conectada la PC.
    public static class Redes
    {
        public static volatile List<Conexion> Lista;        // null: todavía no se leyó
        public static event Action Cambio;                  // llega desde otro hilo
        internal static Func<List<Conexion>> LeerDeWindows = Reales;

        static int empezo, pedido;

        public static void Empezar()
        {
            if (Interlocked.Exchange(ref empezo, 1) == 1) return;
            NetworkChange.NetworkAddressChanged += delegate { Refrescar(); };
            NetworkChange.NetworkAvailabilityChanged += delegate { Refrescar(); };
            Refrescar();
        }

        public static void Refrescar()
        {
            if (Interlocked.Exchange(ref pedido, 1) == 1) return;
            Task.Delay(Lista == null ? 0 : 150).ContinueWith(delegate
            {
                Volatile.Write(ref pedido, 0);
                try
                {
                    var l = LeerDeWindows();
                    var v = Lista;
                    Lista = l;
                    var c = Cambio;
                    if (c != null && (v == null || v.Count != l.Count || v.Where((a, i) => a.Tipo != l[i].Tipo || a.Nombre != l[i].Nombre || a.Ip != l[i].Ip || a.Velocidad != l[i].Velocidad).Any())) c();
                }
                catch (Exception e) { Registro.Error(e); }
            });
        }

        static List<Conexion> Reales()
        {
            var l = new List<Conexion>();
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                try
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var p = n.GetIPProperties();
                    int t = (int)n.NetworkInterfaceType;
                    bool vpn = t == 23 || t == 53 || t == 131 && p.GatewayAddresses.Count > 0;
                    if (!vpn && p.GatewayAddresses.Count == 0) continue;            // adaptadores de mentira (máquinas virtuales)
                    var ips = p.UnicastAddresses.Select(u => u.Address).ToList();
                    var ip = ips.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? ips.FirstOrDefault(a => !a.IsIPv6LinkLocal);
                    l.Add(new Conexion { Tipo = vpn ? 3 : n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 1 : 2, Nombre = n.Name, Velocidad = Math.Max(0, n.Speed), Ip = ip == null ? "" : ip.ToString() });
                }
                catch (NetworkInformationException) { }     // se desconectó mientras se leía
            }
            return l.OrderBy(c => c.Tipo == 2 ? 0 : c.Tipo).ToList();
        }
    }

    public class RedWifi { public string Nombre = "", Perfil = ""; public int Senal, Tipo = 1; public bool Clave, Guardada, Conectada; internal Guid Placa; }

    // Redes Wi-Fi cercanas. Solo trabaja mientras la página de Red está abierta: Windows 11 trata esa lista como si fuera tu ubicación.
    public static class Wifi
    {
        delegate void Aviso(IntPtr datos, IntPtr nada);
        [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint version, IntPtr r, out uint acordada, out IntPtr h);
        [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr h, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr h, IntPtr r, out IntPtr l);
        [DllImport("wlanapi.dll")] static extern int WlanGetAvailableNetworkList(IntPtr h, ref Guid placa, uint f, IntPtr r, out IntPtr l);
        [DllImport("wlanapi.dll")] static extern int WlanScan(IntPtr h, ref Guid placa, IntPtr ssid, IntPtr ie, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanConnect(IntPtr h, ref Guid placa, ref Pedido p, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanRegisterNotification(IntPtr h, uint fuente, bool sinRepetir, Aviso a, IntPtr ctx, IntPtr r, IntPtr previa);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Pedido { public int modo; [MarshalAs(UnmanagedType.LPWStr)] public string perfil; public IntPtr ssid, bssid; public int tipo; public uint f; }

        static readonly List<RedWifi> nada = new List<RedWifi>();
        public static volatile List<RedWifi> Cercanas = nada;
        public static volatile bool Hay, SinPermiso;
        public static volatile string Conectando, Falla;
        public static event Action Cambio;                  // llega desde otro hilo

        // Se pueden reemplazar para probar. Entrar: si hay Wi-Fi. LeerRedes: null si Windows no da permiso.
        internal static Func<bool> Entrar = EntrarDeVerdad;
        internal static Action Salir = SalirDeVerdad;
        internal static Func<List<RedWifi>> LeerRedes = Reales;
        internal static Func<RedWifi, bool> PedirConexion = ConectarDeVerdad;

        static readonly object llave = new object();
        static readonly Aviso aviso = AlAvisar;             // guardado: Windows lo llama más tarde
        static IntPtr mango;
        static bool abierta;
        static int quieren;                 // un panel puede abrirse mientras el otro se está yendo

        static void Avisar() { var c = Cambio; if (c != null) c(); }

        // Al abrir y al cerrar la página de Red: un Cerrar por cada Abrir.
        public static void Abrir()
        {
            Falla = Conectando = null;
            Interlocked.Increment(ref quieren);
            Task.Run(delegate
            {
                try
                {
                    lock (llave)
                    {
                        if (Volatile.Read(ref quieren) <= 0) return;            // ya la cerraron
                        if (!abierta) { Hay = Entrar(); abierta = Hay; }
                    }
                    if (!Hay) Cercanas = nada;
                    Avisar();
                    if (Hay) Listar();
                }
                catch (Exception e) { Registro.Error(e); Hay = false; Avisar(); }
            });
            var t = Antena.Wifi.Leer();
        }

        public static void Cerrar()
        {
            if (Interlocked.Decrement(ref quieren) > 0) return;
            Task.Run(delegate { lock (llave) { if (!abierta || Volatile.Read(ref quieren) > 0) return; abierta = false; try { Salir(); } catch (Exception e) { Registro.Error(e); } } });
        }

        static int pedido;

        static void Listar()
        {
            if (Interlocked.Exchange(ref pedido, 1) == 1) return;
            Task.Delay(200).ContinueWith(delegate
            {
                Volatile.Write(ref pedido, 0);
                try
                {
                    lock (llave)
                    {
                        if (!abierta) return;
                        var l = LeerRedes();
                        SinPermiso = l == null;
                        Cercanas = l == null ? nada : Ordenar(l);
                    }
                    Avisar();
                }
                catch (Exception e) { Registro.Error(e); }
            });
        }

        // La misma red llega repetida (una por antena, una por perfil): queda la mejor de cada nombre.
        internal static List<RedWifi> Ordenar(List<RedWifi> l)
        {
            return l.Where(r => r.Nombre.Trim() != "").GroupBy(r => r.Nombre)
                .Select(g => g.OrderBy(r => r.Conectada ? 0 : r.Guardada ? 1 : 2).ThenByDescending(r => r.Senal).First())
                .OrderBy(r => r.Conectada ? 0 : 1).ThenByDescending(r => r.Senal).ThenBy(r => r.Nombre, StringComparer.CurrentCultureIgnoreCase).Take(60).ToList();
        }

        public static void Conectar(RedWifi r)
        {
            Falla = null; Conectando = r.Nombre;
            Avisar();
            Task.Run(delegate
            {
                bool ok = false;
                try { lock (llave) ok = abierta && PedirConexion(r); }
                catch (Exception e) { Registro.Error(e); }
                if (!ok) { Termino(false); return; }
                Task.Delay(25000).ContinueWith(delegate { if (Conectando == r.Nombre) Termino(false); });       // por si Windows no avisa
            });
        }

        internal static void Termino(bool bien)
        {
            string r = Conectando;
            Conectando = null;
            if (!bien && r != null) Falla = Tr.E("No se pudo conectar a ", "Could not connect to ") + r + ".";
            Avisar();
            Listar();
            Redes.Refrescar();
        }

        // Lo llama Windows desde su hilo: acá no se puede cerrar ni pedir nada, solo anotar.
        static void AlAvisar(IntPtr d, IntPtr x)
        {
            try
            {
                if (d == IntPtr.Zero || (Marshal.ReadInt32(d) & 8) == 0) return;
                int que = Marshal.ReadInt32(d, 4);
                if (que == 7 || que == 8 || que == 26 || que == 21) Task.Run((Action)Listar);               // terminó de buscar, o se desconectó
                if (que == 10 || que == 11)
                {
                    IntPtr p = Marshal.ReadIntPtr(d, 32);
                    bool bien = que == 10 && (p == IntPtr.Zero || Marshal.ReadInt32(d, 24) < 564 || Marshal.ReadInt32(p, 560) == 0);
                    Task.Run(delegate { Termino(bien); });
                }
            }
            catch (Exception e) { Registro.Error(e); }
        }

        static List<Guid> Placas()
        {
            var l = new List<Guid>();
            IntPtr p;
            if (WlanEnumInterfaces(mango, IntPtr.Zero, out p) != 0) return l;
            try { for (int i = 0, n = Marshal.ReadInt32(p); i < n; i++) l.Add((Guid)Marshal.PtrToStructure(IntPtr.Add(p, 8 + i * 532), typeof(Guid))); }
            finally { WlanFreeMemory(p); }
            return l;
        }

        static bool EntrarDeVerdad()
        {
            uint v;
            IntPtr h;
            try { if (WlanOpenHandle(2, IntPtr.Zero, out v, out h) != 0) return false; }        // 1062: el servicio está apagado
            catch (DllNotFoundException) { return false; }
            mango = h;
            var l = Placas();
            if (l.Count == 0) { SalirDeVerdad(); return false; }
            WlanRegisterNotification(h, 8, true, aviso, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            foreach (var g in l) { var x = g; WlanScan(h, ref x, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); }       // avisa al terminar
            return true;
        }

        static void SalirDeVerdad()
        {
            IntPtr h = mango;
            mango = IntPtr.Zero;
            if (h != IntPtr.Zero) WlanCloseHandle(h, IntPtr.Zero);
        }

        static List<RedWifi> Reales()
        {
            var l = new List<RedWifi>();
            foreach (var g in Placas())
            {
                var x = g;
                IntPtr p;
                int e = WlanGetAvailableNetworkList(mango, ref x, 0, IntPtr.Zero, out p);
                if (e == 5) return null;            // la ubicación está apagada para los programas
                if (e != 0) continue;               // antena apagada
                try { l.AddRange(Desarmar(p, g)); }
                finally { WlanFreeMemory(p); }
            }
            return l;
        }

        // WLAN_AVAILABLE_NETWORK_LIST: 8 bytes de encabezado y fichas de 628.
        internal static List<RedWifi> Desarmar(IntPtr p, Guid placa)
        {
            var l = new List<RedWifi>();
            for (int i = 0, n = Marshal.ReadInt32(p); i < n; i++)
            {
                IntPtr f = IntPtr.Add(p, 8 + i * 628);
                var b = new byte[Math.Max(0, Math.Min(32, Marshal.ReadInt32(f, 512)))];
                Marshal.Copy(IntPtr.Add(f, 516), b, 0, b.Length);
                int marcas = Marshal.ReadInt32(f, 620);
                l.Add(new RedWifi
                {
                    Perfil = Marshal.PtrToStringUni(f), Nombre = Encoding.UTF8.GetString(b), Tipo = Marshal.ReadInt32(f, 548), Senal = Marshal.ReadInt32(f, 604),
                    Clave = Marshal.ReadInt32(f, 608) != 0, Conectada = (marcas & 1) != 0, Guardada = (marcas & 2) != 0, Placa = placa
                });
            }
            return l;
        }

        static bool ConectarDeVerdad(RedWifi r)
        {
            if (r.Perfil == "") return false;
            var g = r.Placa;
            var p = new Pedido { perfil = r.Perfil, tipo = r.Tipo };
            int e = WlanConnect(mango, ref g, ref p, IntPtr.Zero);
            if (e != 0) Registro.Error(new Win32Exception(e));
            return e == 0;
        }
    }
}
