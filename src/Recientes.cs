using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;

namespace Shoreglass
{
    public class Reciente
    {
        public string Nombre = "", Ruta = "";      // Ruta: solo para el cartel, puede venir vacía
        public Action Abrir;
    }

    public class GrupoReciente
    {
        public string Titulo = "";
        public List<Reciente> Cosas = new List<Reciente>();
    }

    // Lo que Windows muestra con clic derecho en un programa de la barra: anclados, recientes y tareas como "Nueva ventana".
    // Sale de los dos archivos que Windows guarda por programa. Solo se leen.
    public static class Recientes
    {
        const int Maximo = 10;

        // ---------- lo que se usa desde afuera ----------

        static readonly ConcurrentDictionary<string, List<GrupoReciente>> sabidos = new ConcurrentDictionary<string, List<GrupoReciente>>(StringComparer.OrdinalIgnoreCase);
        static readonly BlockingCollection<Action> cola = new BlockingCollection<Action>();
        static int empezado;

        // Vuelve a leer siempre, en otro hilo. Si tarda más de 25 ms, da lo último que se sabía: la interfaz nunca espera más que eso.
        public static List<GrupoReciente> De(Programa a)
        {
            var listo = new ManualResetEventSlim(false);       // sin Dispose: el otro hilo puede avisar más tarde
            Leer(a, listo);
            listo.Wait(25);
            List<GrupoReciente> l;
            return sabidos.TryGetValue(a.Clave, out l) ? l : new List<GrupoReciente>();
        }

        // Para tenerlo listo antes del primer clic derecho. Vuelve enseguida.
        public static void Preparar(IEnumerable<Programa> programas)
        {
            foreach (var a in programas) if (!sabidos.ContainsKey(a.Clave)) Leer(a, null);
        }

        static void Leer(Programa a, ManualResetEventSlim listo)
        {
            if (Interlocked.Exchange(ref empezado, 1) == 0)
            {
                var t = new Thread(delegate() { foreach (var x in cola.GetConsumingEnumerable()) Ui.Probar(x); }) { IsBackground = true, Name = "Recientes" };
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
            }
            var b = new Programa { Id = a.Id, Exe = a.Exe, Abrir = a.Abrir, Nombre = a.Nombre };
            cola.Add(delegate
            {
                try { if (b.Clave != "") sabidos[b.Clave] = Armar(b); }
                finally { if (listo != null) listo.Set(); }
            });
        }

        // ---------- abrir ----------

        internal class Orden
        {
            public string Que = "", Con = "", Carpeta = "", Paquete = "";
            public byte[] Id;            // cuando no es un archivo sino algo del Explorador
        }

        // Se puede reemplazar para probar sin abrir nada.
        internal static Action<Orden> Ejecutar = delegate(Orden o)
        {
            var t = new Thread(delegate() { Ui.Probar(delegate { Hacer(o); }); }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        };

        static void Hacer(Orden o)
        {
            try
            {
                if (o.Paquete != "")
                {
                    if (ConPaquete(o)) return;
                    o = new Orden { Que = o.Que };          // que lo abra el programa de siempre
                }
                if (o.Id != null) { PorId(o); return; }
                Process.Start(new ProcessStartInfo(o.Que, o.Con) { UseShellExecute = true, WorkingDirectory = o.Carpeta });
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                if (e.NativeErrorCode == 1223) return;      // cancelaste el permiso de administrador
                Registro.Uso("reciente no abre, error " + e.NativeErrorCode);
                System.Windows.MessageBox.Show(Tr.E("No se pudo abrir. Puede que ya no exista o que lo hayan movido.", "Could not open it. It may no longer exist or it may have been moved."), "Shoreglass");
            }
        }

        static bool ConPaquete(Orden o)
        {
            object x = null, lista = null;
            try
            {
                Guid g = typeof(IListaItems).GUID, gi = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
                object item;
                if (SHCreateItemFromParsingName(o.Que, IntPtr.Zero, ref gi, out item) != 0) return false;
                if (SHCreateShellItemArrayFromShellItem(item, ref g, out lista) != 0) return false;
                x = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")));
                uint pid;
                return ((IActivador)x).ActivateForFile(o.Paquete, lista, null, out pid) == 0;
            }
            catch (COMException) { return false; }
            finally { if (x != null) Marshal.ReleaseComObject(x); if (lista != null) Marshal.ReleaseComObject(lista); }
        }

        static void PorId(Orden o)
        {
            IntPtr p = Marshal.AllocCoTaskMem(o.Id.Length);
            try
            {
                Marshal.Copy(o.Id, 0, p, o.Id.Length);
                var e = new Ejecucion { f = 0x4 | 0x100, con = o.Con == "" ? null : o.Con, dir = o.Carpeta == "" ? null : o.Carpeta, como = 1, id = p };
                e.cb = Marshal.SizeOf(e);
                if (!ShellExecuteExW(ref e)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            finally { Marshal.FreeCoTaskMem(p); }
        }

        // Un archivo de la lista de un programa se abre con ese programa, aunque no sea el predeterminado.
        static Orden Abrir(Programa a, string ruta)
        {
            if (!EsArchivo(ruta)) return ruta.StartsWith("::") || ruta.StartsWith("shell:") ? new Orden { Que = "explorer.exe", Con = ruta.StartsWith("::") ? "shell:" + ruta : ruta } : new Orden { Que = ruta };
            if (a.Id.Contains("!")) return new Orden { Que = ruta, Paquete = a.Id };
            string exe = Ultimo(a.Exe).ToLowerInvariant();
            // "update.exe" es el que arranca Discord y parecidos, no el programa.
            if (exe == "" || exe == "explorer.exe" || exe == "update.exe" || !exe.EndsWith(".exe")) return new Orden { Que = ruta };
            return new Orden { Que = a.Exe, Con = "\"" + ruta + "\"" };
        }

        // ---------- qué archivo es de cada programa ----------

        internal static string Carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Recent");
        static readonly ulong[] tabla = Tabla();

        static ulong[] Tabla()
        {
            var t = new ulong[256];
            for (uint i = 0; i < 256; i++)
            {
                ulong c = i;
                for (int j = 0; j < 8; j++) c = (c & 1) != 0 ? c >> 1 ^ 0x92C64265D32139A4 : c >> 1;
                t[i] = c;
            }
            return t;
        }

        internal static string Hash(string id)
        {
            ulong c = ulong.MaxValue;
            foreach (byte b in Encoding.Unicode.GetBytes(id.ToUpperInvariant())) c = c >> 8 ^ tabla[(byte)c ^ b];
            return c.ToString("x");
        }

        static readonly string[][] conocidas =
        {
            new[] { "%SystemRoot%\\System32", "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}" }, new[] { "%SystemRoot%\\SysWOW64", "{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}" },
            new[] { "%ProgramW6432%", "{6D809377-6AF0-444B-8957-A3773F02200E}" }, new[] { "%ProgramFiles(x86)%", "{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}" }, new[] { "%SystemRoot%", "{F38BF404-1D43-42F2-9305-67DE0B28FC23}" }
        };

        // Los que no declaran identificador usan la ruta del .exe, con las carpetas de Windows reemplazadas por su código.
        internal static IEnumerable<string> Identidades(Programa a)
        {
            if (a.Id != "") yield return a.Id;
            if (a.Exe == "" || a.Id.Contains("!")) yield break;
            foreach (var c in conocidas)
            {
                string d = Environment.ExpandEnvironmentVariables(c[0]) + "\\";
                if (a.Exe.StartsWith(d, StringComparison.OrdinalIgnoreCase)) { yield return c[1] + "\\" + a.Exe.Substring(d.Length); break; }
            }
            yield return a.Exe;
            if (a.Exe.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase)) yield return "Microsoft.Windows.Explorer";
        }

        static byte[] Bytes(string f)
        {
            try
            {
                using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (s.Length == 0 || s.Length > 30000000) return null;
                    var b = new byte[s.Length];
                    int n = 0, k;
                    while (n < b.Length && (k = s.Read(b, n, b.Length - n)) > 0) n += k;
                    return n == b.Length ? b : null;
                }
            }
            catch (IOException) { return null; }                    // no hay lista, o Windows la está escribiendo
            catch (UnauthorizedAccessException) { return null; }
        }

        // ---------- armar ----------

        internal class Entrada { public string Ruta; public int Numero, Ancla, Veces; public float Uso; public DateTime Cuando; }

        static List<GrupoReciente> Armar(Programa a)
        {
            byte[] auto = null, propia = null;
            foreach (string id in Identidades(a))
            {
                string h = Hash(id);
                auto = Bytes(Path.Combine(Carpeta, "AutomaticDestinations", h + ".automaticDestinations-ms"));
                propia = Bytes(Path.Combine(Carpeta, "CustomDestinations", h + ".customDestinations-ms"));
                if (auto != null || propia != null) break;
            }
            var anclados = new GrupoReciente { Titulo = Tr.E("Anclado", "Pinned") };
            var recientes = new GrupoReciente { Titulo = Tr.E("Reciente", "Recent") };
            bool carpetas = a.Id.Equals("Microsoft.Windows.Explorer", StringComparison.OrdinalIgnoreCase) || a.Exe.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase);
            if (auto != null)
                try { Automatica(a, auto, carpetas, anclados, recientes); }
                catch (Exception e) { Registro.Uso("recientes: lista que no se entiende, " + e.GetType().Name); }
            if (carpetas) recientes.Titulo = Tr.E("Frecuente", "Frequent");

            var l = new List<GrupoReciente>();
            if (anclados.Cosas.Count > 0) l.Add(anclados);
            bool propias = false;
            var tareas = new GrupoReciente { Titulo = Tr.E("Tareas", "Tasks") };
            if (propia != null)
                try { Propia(propia, l, recientes, tareas, ref propias); }
                catch (Exception e) { Registro.Uso("recientes: tareas que no se entienden, " + e.GetType().Name); }
            // Como en Windows: si el programa arma su propia lista, manda la suya, y los recientes van solo si él los pidió.
            if (!propias && !l.Contains(recientes)) l.Add(recientes);
            int quedan = Maximo;
            foreach (var g in l.Where(z => z != anclados)) { g.Cosas = g.Cosas.Take(quedan).ToList(); quedan -= g.Cosas.Count; }
            anclados.Cosas = anclados.Cosas.Take(Maximo).ToList();
            tareas.Cosas = tareas.Cosas.Take(Maximo).ToList();
            l.Add(tareas);
            l.RemoveAll(g => g.Cosas.Count == 0);
            foreach (var g in l) { Distinguir(g.Cosas); foreach (var x in g.Cosas) x.Nombre = Ui.Corto(x.Nombre, 60); }
            return l;
        }

        // Para las pruebas: cuántas cosas entiende de un archivo suelto. -1 si no se pudo leer.
        internal static int Probar(string f)
        {
            var a = new Programa { Id = "prueba" };
            var l = new List<GrupoReciente>();
            var anclados = new GrupoReciente(); var recientes = new GrupoReciente(); var tareas = new GrupoReciente();
            bool propias = false;
            try
            {
                var b = Bytes(f);
                if (b == null) return 0;
                if (f.EndsWith(".automaticDestinations-ms")) Automatica(a, b, false, anclados, recientes); else Propia(b, l, recientes, tareas, ref propias);
                return anclados.Cosas.Count + recientes.Cosas.Count + tareas.Cosas.Count + l.Where(z => z != recientes).Sum(z => z.Cosas.Count);
            }
            catch (Exception e) { Console.WriteLine(e.GetType().Name + " " + e.Message); return -1; }
        }

        // Dos con el mismo nombre: se agrega la carpeta.
        static void Distinguir(List<Reciente> l)
        {
            foreach (var g in l.GroupBy(z => z.Nombre, StringComparer.CurrentCultureIgnoreCase).Where(z => z.Count() > 1).ToList())
                foreach (var x in g)
                {
                    if (!EsArchivo(x.Ruta)) continue;
                    int i = x.Ruta.TrimEnd('\\').LastIndexOf('\\');
                    if (i > 0) x.Nombre += " (" + Ultimo(x.Ruta.Substring(0, i)) + ")";
                }
        }

        static bool EsArchivo(string r) { return r.Length > 2 && (r[1] == ':' && r[2] == '\\' || r.StartsWith("\\\\")) && r.IndexOfAny(Path.GetInvalidPathChars()) < 0; }

        // Path.GetFileName explota con las direcciones web que traen caracteres raros.
        static string Ultimo(string r)
        {
            string s = r.TrimEnd('\\', '/');
            s = s.Substring(s.LastIndexOfAny(new[] { '\\', '/' }) + 1);
            return s == "" ? r : s;
        }

        // Solo se mira si existe en discos de esta PC. La red y los pendrives no se tocan: podrían tardar segundos.
        static bool EsLocal(string r)
        {
            try { return r[1] == ':' && new DriveInfo(r.Substring(0, 1)).DriveType == DriveType.Fixed; }
            catch { return false; }
        }

        internal static List<Entrada> LeerLista(byte[] b)
        {
            var l = new List<Entrada>();
            if (b.Length < 32) return l;
            int version = BitConverter.ToInt32(b, 0), i = 32, fijo = version >= 3 ? 130 : 114;
            while (i + fijo <= b.Length)
            {
                int n = BitConverter.ToUInt16(b, i + fijo - 2) * 2;
                if (i + fijo + n > b.Length) break;
                l.Add(new Entrada
                {
                    Numero = BitConverter.ToInt32(b, i + 88), Uso = BitConverter.ToSingle(b, i + 96), Ancla = BitConverter.ToInt32(b, i + 108),
                    Veces = version >= 3 ? BitConverter.ToInt32(b, i + 116) : 0, Cuando = DateTime.FromFileTimeUtc(Math.Max(0, Math.Min(BitConverter.ToInt64(b, i + 100), 2650467743990000000))),
                    Ruta = Encoding.Unicode.GetString(b, i + fijo, n)
                });
                i += fijo + n + (version >= 3 ? 4 : 0);
            }
            return l;
        }

        static IStorage Copia(byte[] b, out ILockBytes caja)
        {
            // Se abre una copia en memoria: el archivo queda libre para Windows.
            IStorage s = null;
            uint x;
            IntPtr mem = Marshal.AllocHGlobal(b.Length);
            try
            {
                Marshal.Copy(b, 0, mem, b.Length);
                if (CreateILockBytesOnHGlobal(IntPtr.Zero, true, out caja) != 0) return null;
                caja.WriteAt(0, mem, (uint)b.Length, out x);
                return StgOpenStorageOnILockBytes(caja, null, 0x10, IntPtr.Zero, 0, out s) == 0 ? s : null;
            }
            finally { Marshal.FreeHGlobal(mem); }
        }

        internal static List<Entrada> ListaDe(string f) { ILockBytes c; return LeerLista(Flujo(Copia(Bytes(f), out c), "DestList")); }

        static void Automatica(Programa a, byte[] b, bool carpetas, GrupoReciente anclados, GrupoReciente recientes)
        {
            ILockBytes caja = null;
            IStorage s = null;
            try
            {
                s = Copia(b, out caja);
                if (s == null) return;
                var l = LeerLista(Flujo(s, "DestList"));
                IEnumerable<Entrada> sueltas = l.Where(z => z.Ancla < 0);
                if (carpetas) sueltas = sueltas.Where(z => z.Veces >= 3).OrderByDescending(z => z.Uso);       // una carpeta es "frecuente" desde la tercera vez
                foreach (var e in l.Where(z => z.Ancla >= 0).OrderBy(z => z.Ancla)) Sumar(a, s, e, anclados.Cosas);
                foreach (var e in sueltas) { if (recientes.Cosas.Count >= Maximo) break; Sumar(a, s, e, recientes.Cosas); }
            }
            finally
            {
                if (s != null) Marshal.ReleaseComObject(s);
                if (caja != null) Marshal.ReleaseComObject(caja);
            }
        }

        static byte[] Flujo(IStorage s, string n)
        {
            IStream f;
            if (s.OpenStream(n, IntPtr.Zero, 0x10, 0, out f) != 0) return new byte[0];
            try
            {
                System.Runtime.InteropServices.ComTypes.STATSTG t;
                f.Stat(out t, 1);
                var b = new byte[Math.Min(t.cbSize, 20000000)];
                f.Read(b, b.Length, IntPtr.Zero);
                return b;
            }
            finally { Marshal.ReleaseComObject(f); }
        }

        static void Sumar(Programa a, IStorage s, Entrada e, List<Reciente> l)
        {
            if (l.Count >= Maximo) return;
            string ruta = e.Ruta;
            // Algunos programas anotan un acceso con argumentos (Escritorio remoto, por ejemplo): ahí el nombre y la orden salen del acceso.
            if (!EsArchivo(ruta) || ruta.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                byte[] b = Flujo(s, e.Numero.ToString("x"));
                if (b.Length > 0)
                {
                    IStream f = SHCreateMemStream(b, (uint)b.Length);
                    try { var r = Acceso(f); if (r != null) l.Add(r); return; }
                    catch (COMException) { }
                    finally { Marshal.ReleaseComObject(f); }
                }
            }
            string nombre = "";
            if (EsArchivo(ruta) && EsLocal(ruta))
            {
                if (!File.Exists(ruta) && !Directory.Exists(ruta)) return;       // ya no está
                nombre = Visible(ruta);
            }
            if (nombre == "") nombre = Ultimo(ruta);
            if (l.Any(z => z.Ruta.Equals(ruta, StringComparison.OrdinalIgnoreCase))) return;
            l.Add(new Reciente { Nombre = Ui.UnaLinea(nombre), Ruta = ruta, Abrir = delegate { Ejecutar(Abrir(a, ruta)); } });
        }

        // El nombre como lo muestra el Explorador: "Documentos" en vez de "Documents", y sin extensión si así lo tenés.
        static string Visible(string ruta)
        {
            string s;
            if (visibles.TryGetValue(ruta, out s)) return s;
            if (visibles.Count > 2000) visibles.Clear();
            var i = new InfoArchivo();
            return visibles[ruta] = SHGetFileInfoW(ruta, 0, ref i, Marshal.SizeOf(i), 0x200) == IntPtr.Zero ? "" : i.nombre ?? "";
        }

        static readonly ConcurrentDictionary<string, string> visibles = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // ---------- la lista que arma el programa ----------

        static readonly Guid clsAcceso = new Guid("00021401-0000-0000-C000-000000000046");

        static void Propia(byte[] b, List<GrupoReciente> l, GrupoReciente recientes, GrupoReciente tareas, ref bool propias)
        {
            if (b.Length < 12) return;
            int grupos = BitConverter.ToInt32(b, 4), i = 12;
            IStream f = SHCreateMemStream(b, (uint)b.Length);
            IntPtr donde = Marshal.AllocCoTaskMem(8);
            try
            {
                for (int g = 0; g < grupos && i + 8 <= b.Length; g++)
                {
                    int tipo = BitConverter.ToInt32(b, i);
                    i += 4;
                    if (tipo == 1)               // "acá van los recientes de Windows"
                    {
                        if (!l.Contains(recientes)) l.Add(recientes);
                        if (BitConverter.ToInt32(b, i) == 1) recientes.Titulo = Tr.E("Frecuente", "Frequent");
                        i += 8;                  // y la marca del final
                        propias = true;
                        continue;
                    }
                    GrupoReciente destino = tareas;
                    if (tipo == 0)
                    {
                        int n = BitConverter.ToUInt16(b, i) * 2;
                        destino = new GrupoReciente { Titulo = Texto(Encoding.Unicode.GetString(b, i + 2, n)) };
                        i += 2 + n;
                        l.Add(destino);
                        propias = true;
                    }
                    else if (tipo == 2) propias = true;
                    else return;
                    int cuantos = BitConverter.ToInt32(b, i);
                    i += 4;
                    for (int k = 0; k < cuantos; k++)
                    {
                        var id = new byte[16];
                        Array.Copy(b, i, id, 0, 16);
                        if (new Guid(id) != clsAcceso) return;      // de otro tipo no se sabe dónde termina
                        f.Seek(i + 16, 0, IntPtr.Zero);
                        var r = Acceso(f);
                        f.Seek(0, 1, donde);
                        i = (int)Marshal.ReadInt64(donde);
                        if (r != null) destino.Cosas.Add(r);
                    }
                    i += 4;                      // marca del final
                }
            }
            finally { Marshal.FreeCoTaskMem(donde); Marshal.ReleaseComObject(f); }
        }

        static string Texto(string s)
        {
            if (!s.StartsWith("@")) return s;
            var r = new StringBuilder(500);
            return SHLoadIndirectString(s, r, r.Capacity, IntPtr.Zero) == 0 ? r.ToString() : "";
        }

        // Un acceso directo guardado adentro de la lista. Devuelve null si es una raya separadora o no sirve.
        static Reciente Acceso(IStream f)
        {
            object x = Activator.CreateInstance(Type.GetTypeFromCLSID(clsAcceso));
            try
            {
                ((IPersistStream)x).Load(f);
                var p = (IPropiedadesR)x;
                string nombre = Texto(Propiedad(p, new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), 2));
                var a = (IAcceso)x;
                var s = new StringBuilder(2000);
                var o = new Orden();
                if (a.GetPath(s, s.Capacity, IntPtr.Zero, 0) == 0) o.Que = s.ToString();
                s.Length = 0;
                if (a.GetArguments(s, s.Capacity) == 0) o.Con = s.ToString();
                s.Length = 0;
                if (a.GetWorkingDirectory(s, s.Capacity) == 0) o.Carpeta = Environment.ExpandEnvironmentVariables(s.ToString());
                if (nombre == "") { s.Length = 0; if (a.GetDescription(s, s.Capacity) == 0) nombre = Texto(s.ToString()); }
                if (nombre == "" && o.Que != "") nombre = Ultimo(o.Que);
                if (o.Que == "")
                {
                    IntPtr id;
                    if (a.GetIDList(out id) != 0 || id == IntPtr.Zero) return null;
                    try
                    {
                        int n = ILGetSize(id);
                        if (n <= 2) return null;
                        o.Id = new byte[n];
                        Marshal.Copy(id, o.Id, 0, n);
                        IntPtr t;
                        if (nombre == "" && SHGetNameFromIDList(id, 0, out t) == 0) { nombre = Marshal.PtrToStringUni(t); Marshal.FreeCoTaskMem(t); }
                    }
                    finally { Marshal.FreeCoTaskMem(id); }
                }
                if (string.IsNullOrWhiteSpace(nombre)) return null;
                return new Reciente { Nombre = Ui.UnaLinea(nombre.Trim()), Ruta = o.Con == "" ? o.Que : "", Abrir = delegate { Ejecutar(o); } };
            }
            finally { Marshal.ReleaseComObject(x); }
        }

        static string Propiedad(IPropiedadesR p, Guid g, int n)
        {
            var k = new ClaveR { g = g, n = n };
            ValorR v;
            if (p.GetValue(ref k, out v) != 0) return "";
            string s = v.tipo == 31 && v.p != IntPtr.Zero ? Marshal.PtrToStringUni(v.p) : "";
            PropVariantClear(ref v);
            return s;
        }

        // ---------- Windows ----------

        [StructLayout(LayoutKind.Sequential)] struct ClaveR { public Guid g; public int n; }
        [StructLayout(LayoutKind.Sequential)] struct ValorR { public ushort tipo, a, b, c; public IntPtr p, q; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct InfoArchivo
        {
            public IntPtr icono; public int i; public uint atributos;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string nombre;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string tipo;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Ejecucion
        {
            public int cb; public uint f; public IntPtr h; public string verbo, que, con, dir; public int como; public IntPtr inst, id;
            public string clase; public IntPtr clave; public uint tecla; public IntPtr icono, proceso;
        }

        [ComImport, Guid("0000000a-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ILockBytes
        {
            [PreserveSig] int ReadAt(long i, IntPtr p, uint n, out uint x);
            [PreserveSig] int WriteAt(long i, IntPtr p, uint n, out uint x);
        }

        [ComImport, Guid("0000000b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IStorage
        {
            void CreateStream();
            [PreserveSig] int OpenStream([MarshalAs(UnmanagedType.LPWStr)] string n, IntPtr r, uint modo, uint r2, out IStream s);
        }

        [ComImport, Guid("00000109-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPersistStream { void GetClassID(out Guid g); [PreserveSig] int IsDirty(); void Load(IStream s); }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropiedadesR { void GetCount(); void GetAt(); [PreserveSig] int GetValue(ref ClaveR k, out ValorR v); }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAcceso
        {
            [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n, IntPtr d, uint f);
            [PreserveSig] int GetIDList(out IntPtr id);
            void SetIDList();
            [PreserveSig] int GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
            void SetDescription();
            [PreserveSig] int GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
            void SetWorkingDirectory();
            [PreserveSig] int GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
        }

        [ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IListaItems { }

        [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IActivador
        {
            void ActivateApplication();
            [PreserveSig] int ActivateForFile([MarshalAs(UnmanagedType.LPWStr)] string app, [MarshalAs(UnmanagedType.IUnknown)] object items, [MarshalAs(UnmanagedType.LPWStr)] string verbo, out uint pid);
        }

        [DllImport("ole32.dll")] static extern int CreateILockBytesOnHGlobal(IntPtr h, bool borrar, out ILockBytes b);
        [DllImport("ole32.dll", CharSet = CharSet.Unicode)] static extern int StgOpenStorageOnILockBytes(ILockBytes b, IStorage p, uint modo, IntPtr ex, uint r, out IStorage s);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref ValorR v);
        [DllImport("shlwapi.dll")] static extern IStream SHCreateMemStream(byte[] b, uint n);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string s, StringBuilder r, int n, IntPtr x);
        [DllImport("shell32.dll")] static extern int ILGetSize(IntPtr id);
        [DllImport("shell32.dll")] static extern int SHGetNameFromIDList(IntPtr id, uint forma, out IntPtr s);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfoW(string f, uint a, ref InfoArchivo i, int n, uint que);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ShellExecuteExW(ref Ejecucion e);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string r, IntPtr c, ref Guid g, [MarshalAs(UnmanagedType.IUnknown)] out object i);
        [DllImport("shell32.dll")] static extern int SHCreateShellItemArrayFromShellItem([MarshalAs(UnmanagedType.IUnknown)] object i, ref Guid g, [MarshalAs(UnmanagedType.IUnknown)] out object l);
    }
}
