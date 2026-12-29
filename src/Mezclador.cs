using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Shoreglass
{
    // Un programa que usa el audio, con su propio volumen.
    public class AppSonido
    {
        public string Clave, Nombre;
        public Programa Programa;            // de acá sale el ícono. Null en los sonidos de Windows
        public int Nivel;
        public bool Mudo, Suena;
    }

    // El volumen de cada app por separado, el mismo del mezclador de Windows.
    public static partial class Sonido
    {
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISesiones { [PreserveSig] int a(IntPtr g, int f, out IntPtr o); [PreserveSig] int b(IntPtr g, int f, out IntPtr o); [PreserveSig] int GetSessionEnumerator(out IListaSesiones l); }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IListaSesiones { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, out ISesion s); }

        [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISesion
        {
            [PreserveSig] int GetState(out int s);
            [PreserveSig] int a(out IntPtr s); [PreserveSig] int b(IntPtr p, IntPtr g); [PreserveSig] int c(out IntPtr s); [PreserveSig] int d(IntPtr p, IntPtr g);
            [PreserveSig] int e(out Guid g); [PreserveSig] int f(IntPtr p, IntPtr g); [PreserveSig] int h(IntPtr p); [PreserveSig] int i(IntPtr p);
            [PreserveSig] int j(out IntPtr s); [PreserveSig] int k(out IntPtr s);
            [PreserveSig] int GetProcessId(out uint p);
            [PreserveSig] int IsSystemSoundsSession();
        }

        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolumenSesion
        {
            [PreserveSig] int SetMasterVolume(float v, IntPtr g); [PreserveSig] int GetMasterVolume(out float v);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr g); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Proceso { public int largo, uso; public uint id; public IntPtr pila; public uint modulo, hilos, padre; public int prioridad; public uint f; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string exe; }
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint f, uint p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr h, ref Proceso p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr h, ref Proceso p);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        const string DeWindows = "sonidos de windows";

        public static volatile List<AppSonido> PorApp;                       // null: todavía no se leyó

        // Se pueden reemplazar para probar sin tocar la PC.
        internal static Func<List<AppSonido>> LeerApps = AppsDeWindows;
        internal static Action<string, int> PonerApp = delegate(string k, int v)
        {
            EnSesiones(delegate(string c, AppSonido a, IVolumenSesion s, bool suena) { if (c != k) return; s.SetMasterVolume(v / 100f, IntPtr.Zero); if (v > 0) s.SetMute(false, IntPtr.Zero); });
        };
        internal static Action<string, bool> CallarApp = delegate(string k, bool m)
        {
            EnSesiones(delegate(string c, AppSonido a, IVolumenSesion s, bool suena) { if (c == k) s.SetMute(m, IntPtr.Zero); });
        };

        static int pedidoApps;

        // Avisa solo si algo cambió.
        public static void RefrescarApps()
        {
            if (Interlocked.Exchange(ref pedidoApps, 1) == 1) return;
            lock (avisoVolumen) fila = fila.ContinueWith(delegate
            {
                Volatile.Write(ref pedidoApps, 0);
                try
                {
                    var antes = PorApp;
                    var l = LeerApps();
                    PorApp = l;
                    if (antes == null || Firma(antes) != Firma(l)) Avisar();
                }
                catch (Exception e) { Registro.Error(e); }
            }, System.Threading.Tasks.TaskScheduler.Default);
        }

        static string Firma(List<AppSonido> l) { return string.Join("\n", l.Select(a => a.Clave + " " + a.Nivel + a.Mudo + a.Suena)); }

        static readonly Dictionary<string, int> porMandar = new Dictionary<string, int>();

        // Al arrastrar llegan decenas por segundo: solo se manda el último.
        public static void VolumenDe(string clave, int v)
        {
            lock (porMandar) { bool ya = porMandar.ContainsKey(clave); porMandar[clave] = Math.Max(0, Math.Min(100, v)); if (ya) return; }
            Aparte(delegate
            {
                int n;
                lock (porMandar) { n = porMandar[clave]; porMandar.Remove(clave); }
                PonerApp(clave, n);
            });
        }

        public static void Callar(string clave, bool m) { Aparte(delegate { CallarApp(clave, m); }); RefrescarApps(); }

        // Un programa puede tener varias sesiones, y en distintas salidas: se muestran y se mueven juntas.
        static List<AppSonido> AppsDeWindows()
        {
            var r = new Dictionary<string, AppSonido>();
            EnSesiones(delegate(string k, AppSonido a, IVolumenSesion s, bool suena)
            {
                float v; bool m;
                if (s.GetMasterVolume(out v) != 0 || s.GetMute(out m) != 0) return;
                AppSonido x;
                bool nueva = !r.TryGetValue(k, out x);
                if (nueva) r[k] = x = new AppSonido { Clave = k, Nombre = a.Nombre, Programa = a.Programa, Mudo = true };
                // Si no coinciden, vale lo que se está escuchando.
                if (nueva || suena && !x.Suena) x.Nivel = (int)Math.Round(v * 100);
                x.Mudo &= m; x.Suena |= suena;
            });
            return r.Values.OrderBy(a => a.Clave == DeWindows).ThenBy(a => !a.Suena).ThenBy(a => a.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static void EnSesiones(Action<string, AppSonido, IVolumenSesion, bool> f, int flujo = 0)
        {
            IColeccion c;
            int n, k;
            if (((IEnumerador)new Enumerador()).EnumAudioEndpoints(flujo, 1, out c) != 0 || c.GetCount(out n) != 0) return;
            var vivos = new HashSet<uint>();
            for (int i = 0; i < n; i++)
            {
                IDispositivo d; object o; IListaSesiones l;
                Guid g = typeof(ISesiones).GUID;
                if (c.Item(i, out d) != 0 || d.Activate(ref g, 23, IntPtr.Zero, out o) != 0) continue;
                if (((ISesiones)o).GetSessionEnumerator(out l) != 0 || l.GetCount(out k) != 0) continue;
                for (int j = 0; j < k; j++)
                {
                    ISesion s; int estado; uint pid;
                    if (l.GetSession(j, out s) != 0 || s.GetState(out estado) != 0 || estado == 2) continue;         // 2: ese programa ya se cerró
                    s.GetProcessId(out pid);
                    AppSonido a;
                    if (s.IsSystemSoundsSession() == 0) a = new AppSonido { Clave = DeWindows, Nombre = Tr.E("Sonidos de Windows", "Windows sounds") };
                    else if (pid == 0 || pid == yo) continue;
                    else { vivos.Add(pid); a = Quien(pid); }
                    if (a != null) f(a.Clave, a, (IVolumenSesion)s, estado == 1);
                }
            }
            if (flujo == 0) foreach (uint p in quienes.Keys.Where(p => !vivos.Contains(p)).ToList()) quienes.Remove(p);
        }

        static readonly uint yo = (uint)Process.GetCurrentProcess().Id;
        static readonly Dictionary<uint, Tuple<string, AppSonido>> quienes = new Dictionary<uint, Tuple<string, AppSonido>>();      // solo se usa desde la fila de órdenes

        static AppSonido Quien(uint pid)
        {
            lock (quienes) return Quien_(pid);
        }

        static AppSonido Quien_(uint pid)
        {
            Tuple<string, AppSonido> ya;
            string exe, id;
            Nativo.Proceso(pid, out exe, out id);
            if (quienes.TryGetValue(pid, out ya) && ya.Item1 == exe) return ya.Item2;        // Windows le puede dar el mismo número a otro programa
            string de = exe;
            // Quien suena puede ser un ayudante sin nombre propio: el de verdad es el que lo abrió.
            uint p = pid;
            for (int i = 0; i < 6 && Ayudante(de); i++)
            {
                p = Padre(p);
                string e2, i2;
                if (p == 0) break;
                Nativo.Proceso(p, out e2, out i2);
                if (e2 == "") break;
                de = e2; id = i2;
            }
            string nombre = "";
            try { if (de != "") nombre = FileVersionInfo.GetVersionInfo(de).FileDescription; } catch { }
            var cat = id == "" || Catalogo.Todas == null ? null : Catalogo.Todas.FirstOrDefault(z => z.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (cat != null) nombre = cat.Nombre;
            if (string.IsNullOrWhiteSpace(nombre)) nombre = de != "" ? Path.GetFileNameWithoutExtension(de) : NombreSuelto(pid);
            if (nombre == "") return null;
            var r = new AppSonido { Clave = (id != "" ? id : de != "" ? de : nombre).ToLowerInvariant(), Nombre = Ui.UnaLinea(nombre.Trim()),
                Programa = new Programa { Id = id, Exe = de, Nombre = nombre, Abrir = id.Contains("!") ? "shell:AppsFolder\\" + id : de } };
            quienes[pid] = Tuple.Create(exe, r);
            return r;
        }

        static string NombreSuelto(uint pid) { try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName; } catch { return ""; } }

        static bool Ayudante(string exe)
        {
            string n = Path.GetFileName(exe);
            return n.Equals("msedgewebview2.exe", StringComparison.OrdinalIgnoreCase) || n.Equals("steamwebhelper.exe", StringComparison.OrdinalIgnoreCase);
        }

        static uint Padre(uint pid)
        {
            IntPtr h = CreateToolhelp32Snapshot(2, 0);
            if (h == (IntPtr)(-1)) return 0;
            try
            {
                var p = new Proceso();
                p.largo = Marshal.SizeOf(p);
                for (bool si = Process32FirstW(h, ref p); si; si = Process32NextW(h, ref p)) if (p.id == pid) return p.padre;
                return 0;
            }
            finally { CloseHandle(h); }
        }
    }
}
