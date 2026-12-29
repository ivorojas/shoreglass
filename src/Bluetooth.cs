using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Foundation;

namespace Shoreglass
{
    // La antena de Bluetooth o de Wi-Fi: si hay, si está prendida, y prenderla o apagarla.
    public class Antena
    {
        public static readonly Antena Bluetooth = new Antena(RadioKind.Bluetooth), Wifi = new Antena(RadioKind.WiFi);

        public volatile bool Sabe, Hay, Prendida;
        public volatile string Falla;                   // null: todo bien
        public event Action Cambio;                     // llega desde otro hilo

        // Se pueden reemplazar para probar sin tocar la PC. null: no hay antena.
        internal Func<Task<bool?>> LeerDeWindows;
        internal Func<bool, Task<bool>> MandarAWindows;

        readonly RadioKind tipo;
        readonly TypedEventHandler<Radio, object> aviso;
        Radio radio;

        Antena(RadioKind t)
        {
            tipo = t;
            aviso = delegate { var nada = Leer(); };
            LeerDeWindows = Real;
            MandarAWindows = Mandar;
        }

        async Task<bool?> Real()
        {
            Radio r = null;
            foreach (var x in await Radio.GetRadiosAsync().Tarea()) if (x.Kind == tipo && (r == null || x.State == RadioState.On)) r = x;
            lock (aviso)
            {
                if (radio != null) try { radio.StateChanged -= aviso; } catch { }
                radio = r;
                if (r != null) r.StateChanged += aviso;
            }
            if (r == null) return null;
            return r.State == RadioState.On;
        }

        public async Task Leer()
        {
            bool? x = null;
            try { x = await Shoreglass.Bluetooth.Hasta(LeerDeWindows(), 8000); }
            catch (Exception e) { Registro.Error(e); }
            bool igual = Sabe && Hay == x.HasValue && Prendida == (x == true);
            Hay = x.HasValue; Prendida = x == true; Sabe = true;
            if (!igual) Avisar();
        }

        void Avisar() { var c = Cambio; if (c != null) c(); }

        public void Poner(bool prender)
        {
            Falla = null;
            Task.Run(async delegate
            {
                bool ok = false;
                try { ok = await MandarAWindows(prender); }
                catch (Exception e) { Registro.Error(e); }
                if (!ok) Falla = Tr.E("Windows no dejó ", "Windows did not allow turning it ") + (prender ? Tr.E("prenderlo.", "on.") : Tr.E("apagarlo.", "off."));
                await Leer();
                Avisar();
            });
        }

        async Task<bool> Mandar(bool prender)
        {
            await Radio.RequestAccessAsync().Tarea();
            var r = radio;
            return r != null && await r.SetStateAsync(prender ? RadioState.On : RadioState.Off).Tarea() == RadioAccessStatus.Allowed;
        }
    }

    public class Aparato { public string Nombre; public ulong Direccion; public bool Conectado; public int Clase; }      // Clase: 1 teclado, 2 mouse, 3 audio, 4 celular, 5 joystick

    // Los aparatos Bluetooth vinculados. Nunca busca nuevos: eso gasta batería y corta el audio.
    public static class Bluetooth
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Busqueda { public int cb; public int autenticados, recordados, desconocidos, conectados, buscar; public byte tiempo; public IntPtr radio; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Ficha
        {
            public int cb; public ulong dir; public uint clase; public int conectado, recordado, autenticado;
            public long visto1, visto2, usado1, usado2;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string nombre;
        }

        [DllImport("bthprops.cpl", CharSet = CharSet.Unicode)] static extern IntPtr BluetoothFindFirstDevice(ref Busqueda b, ref Ficha f);
        [DllImport("bthprops.cpl", CharSet = CharSet.Unicode)] static extern bool BluetoothFindNextDevice(IntPtr h, ref Ficha f);
        [DllImport("bthprops.cpl")] static extern bool BluetoothFindDeviceClose(IntPtr h);

        public static volatile List<Aparato> Lista;     // null: todavía no se leyó
        public static event Action Cambio;              // llega desde otro hilo
        internal static Func<Task<List<Aparato>>> LeerDeWindows = Reales;

        public static int Conectados { get { var l = Lista; return l == null ? 0 : l.Count(a => a.Conectado); } }

        static int empezo;

        public static void Empezar()
        {
            if (Interlocked.Exchange(ref empezo, 1) == 1) return;
            Antena.Bluetooth.Cambio += Refrescar;
            Refrescar();
        }

        static int pedidos, andando;

        // Se llama al abrir el panel y con cada aviso. Varios seguidos se juntan.
        public static void Refrescar()
        {
            Interlocked.Increment(ref pedidos);
            if (Interlocked.CompareExchange(ref andando, 1, 0) == 0) Task.Run((Func<Task>)Leer);
        }

        // Si Windows no contesta nunca, la próxima vez se vuelve a preguntar en vez de quedar trabado para siempre.
        internal static int Paciencia = 40000;
        internal static async Task<T> Hasta<T>(Task<T> t, int ms)
        {
            if (await Task.WhenAny(t, Task.Delay(ms)) != t) throw new TimeoutException();
            return await t;
        }

        static async Task Leer()
        {
            int visto;
            do
            {
                visto = Volatile.Read(ref pedidos);
                try
                {
                    await Antena.Bluetooth.Leer();
                    var l = Antena.Bluetooth.Hay ? await Hasta(LeerDeWindows(), Paciencia) : new List<Aparato>();
                    if (!Antena.Bluetooth.Prendida) foreach (var a in l) a.Conectado = false;
                    l = l.OrderBy(a => a.Conectado ? 0 : 1).ThenBy(a => a.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
                    var v = Lista;
                    Lista = l;
                    var c = Cambio;
                    if (c != null && (v == null || v.Count != l.Count || v.Where((a, i) => a.Direccion != l[i].Direccion || a.Nombre != l[i].Nombre || a.Conectado != l[i].Conectado).Any())) c();
                }
                catch (Exception e) { Registro.Error(e); }
                await Task.Delay(150);
            }
            while (visto != Volatile.Read(ref pedidos));
            Volatile.Write(ref andando, 0);
            if (visto != Volatile.Read(ref pedidos)) Refrescar();
        }

        internal static int DeClase(uint c)
        {
            uint mayor = c >> 8 & 31, menor = c >> 2 & 63;
            if (mayor == 2) return 4;
            if (mayor == 4) return 3;
            if (mayor != 5) return 0;
            if ((menor & 16) != 0) return 1;
            if ((menor & 32) != 0) return 2;
            return (menor & 15) == 1 || (menor & 15) == 2 ? 5 : 0;
        }

        // Los de bajo consumo dicen qué son con otro número: categoría en los 10 bits de arriba.
        internal static int DeAspecto(ushort v)
        {
            if (v == 961) return 1;
            if (v == 962) return 2;
            if (v == 963 || v == 964) return 5;
            int c = v >> 6;
            return c == 1 ? 4 : c == 33 || c == 34 || c == 37 ? 3 : 0;
        }

        // Si un aparato no contesta en 2 segundos, se sigue con los demás.
        static async Task<T> ConPaciencia<T>(Task<T> t) where T : class
        {
            if (await Task.WhenAny(t, Task.Delay(2000)) == t) return await t;
            var nada = t.ContinueWith(delegate(Task<T> x) { var e = x.Exception; });
            return null;
        }

        static List<Aparato> Clasicos()
        {
            var l = new List<Aparato>();
            var b = new Busqueda { autenticados = 1, recordados = 1, conectados = 1 };
            b.cb = Marshal.SizeOf(b);
            var f = new Ficha();
            f.cb = Marshal.SizeOf(f);
            IntPtr h = BluetoothFindFirstDevice(ref b, ref f);
            if (h == IntPtr.Zero) return l;
            try
            {
                do l.Add(new Aparato { Nombre = f.nombre ?? "", Direccion = f.dir, Conectado = f.conectado != 0, Clase = DeClase(f.clase) });
                while (l.Count < 200 && BluetoothFindNextDevice(h, ref f));
            }
            finally { BluetoothFindDeviceClose(h); }
            return l;
        }

        static readonly object llave = new object();
        static readonly List<IDisposable> mirados = new List<IDisposable>();
        static int mirones;                 // un panel puede abrirse mientras el otro se está yendo
        static bool mirando { get { return Volatile.Read(ref mirones) > 0; } }

        // Con el panel abierto se escucha si algo se conecta o se va; al cerrarlo se sueltan todos.
        public static void Mirar(bool si)
        {
            Empezar();
            int n = si ? Interlocked.Increment(ref mirones) : Interlocked.Decrement(ref mirones);
            if (si) Refrescar(); else if (n <= 0) Task.Run((Action)Soltar);
        }

        static void Soltar()
        {
            lock (llave) { foreach (var d in mirados) try { d.Dispose(); } catch { } mirados.Clear(); }
        }

        static void Guardar(IDisposable d) { lock (llave) if (mirando) { mirados.Add(d); return; } d.Dispose(); }

        // Teclados y mouse modernos (Bluetooth de bajo consumo) no salen en la lista clásica: Windows los da por otro lado.
        // Se piden por su ficha ya guardada: preguntar por los "vinculados" tarda 30 segundos porque sale a buscarlos.
        static async Task<List<Aparato>> Reales()
        {
            List<Aparato> l;
            try { l = Clasicos(); }
            catch (Exception e) { Registro.Error(e); l = new List<Aparato>(); }
            Soltar();
            foreach (var a in l)
            {
                if (!mirando) break;
                try
                {
                    var d = await ConPaciencia(BluetoothDevice.FromBluetoothAddressAsync(a.Direccion).Tarea());
                    if (d == null) continue;
                    d.ConnectionStatusChanged += delegate { Refrescar(); };
                    Guardar(d);
                }
                catch (Exception e) { Registro.Error(e); }
            }
            foreach (var i in await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelector()).Tarea())
            {
                try
                {
                    var d = await ConPaciencia(BluetoothLEDevice.FromIdAsync(i.Id).Tarea());
                    if (d == null) continue;
                    var a = l.FirstOrDefault(z => z.Direccion == d.BluetoothAddress);
                    if (a == null) l.Add(a = new Aparato { Nombre = d.Name ?? "", Direccion = d.BluetoothAddress });
                    a.Conectado |= d.ConnectionStatus == BluetoothConnectionStatus.Connected;
                    if (a.Clase == 0) a.Clase = DeAspecto(d.Appearance.RawValue);
                    d.ConnectionStatusChanged += delegate { Refrescar(); };
                    Guardar(d);
                }
                catch (Exception e) { Registro.Error(e); }
            }
            foreach (var a in l) { a.Nombre = a.Nombre.Trim(); if (a.Nombre == "") a.Nombre = Tr.E("Aparato sin nombre", "Unnamed device"); }
            return l;
        }
    }
}
