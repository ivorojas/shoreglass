using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using Microsoft.Win32;

namespace Shoreglass
{
    // Quién mandó el aviso.
    public class Remitente
    {
        public string Id = "", Nombre = "";
        public string Abrir = "";        // shell:AppsFolder\..., o vacío si Windows no la tiene en el Inicio
        public ImageSource Icono;
        internal bool Firme, Buscado;    // Firme: el nombre se buscó con la lista de apps ya cargada. Buscado: el ícono ya se buscó
    }

    public class Aviso
    {
        public long Id, Llego, Vence;    // Llego y Vence: FILETIME
        public Remitente De;
        public string Titulo = "", Texto = "", Extra = "", Lanza = "";
        public bool PorProtocolo;
        public ImageSource Foto;         // la cara o el logo que trae el aviso, si es un archivo de esta PC
        public string Escena = "";       // incomingCall, alarm, reminder: necesitan los botones de Windows
        public bool Callado;             // el programa pidió que no suene: hace su propio sonido
        internal string Archivo = "", Clave = "", Huella = "";

        public DateTime Cuando { get { return Llego <= 0 || Llego > 2650467743990000000 ? DateTime.Now : DateTime.FromFileTime(Llego); } }
    }

    // Las notificaciones de Windows, leídas de su base sin modificarla. Lo que se borra acá se anota en un archivo propio.
    public static class Avisos
    {
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)] static extern int sqlite3_open_v2(byte[] f, out IntPtr db, int modo, IntPtr vfs);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)] static extern int sqlite3_close_v2(IntPtr db);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)] static extern int sqlite3_prepare_v2(IntPtr db, byte[] q, int n, out IntPtr s, IntPtr resto);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)] static extern int sqlite3_step(IntPtr s);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)] static extern int sqlite3_finalize(IntPtr s);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)] static extern long sqlite3_column_int64(IntPtr s, int c);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)] static extern IntPtr sqlite3_column_blob(IntPtr s, int c);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.StdCall)] static extern int sqlite3_column_bytes(IntPtr s, int c);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string s, StringBuilder r, int n, IntPtr x);

        [DllImport("advapi32.dll")] static extern int RegNotifyChangeKeyValue(Microsoft.Win32.SafeHandles.SafeRegistryHandle k, bool todo, int que, Microsoft.Win32.SafeHandles.SafeWaitHandle e, bool despues);

        const int Tope = 500;                    // Windows guarda unos 20 por app: esto sobra

        // Se pueden reemplazar para probar sin tocar la PC (ver pruebas).
        internal static string Base = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Notifications\wpndatabase.db");
        internal static string Llegadas = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings";
        internal static Action<string> Abridor = Apps.Abrir;
        internal static Action<IntPtr> Traedor = Apps.Traer;
        internal static Func<List<Programa>> LeerAbiertas = Apps.Abiertas;
        internal static int Lecturas;

        static readonly object llave = new object(), turno = new object(), escribe = new object();
        static volatile List<Aviso> todos = new List<Aviso>();
        static readonly Dictionary<string, Remitente> remitentes = new Dictionary<string, Remitente>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> borrados = new HashSet<string>();     // "Id|Llego": si Windows rehace su base y repite un Id, no se confunden
        static long borradoHasta, visto;
        static bool empezado, cargado;
        static volatile FileSystemWatcher guardia;
        static RegistryKey llegadas;
        static readonly AutoResetEvent llego = new AutoResetEvent(false);
        static Timer pronto;
        static int citado, fallas;

        // Salta en un hilo cualquiera: para dibujar hay que pasar por el Dispatcher.
        public static event Action Cambio;

        // Cambia cada vez que cambia algo de la lista.
        public static int Version { get { return version; } }
        static volatile int version;

        // Los que llegaron desde la última vez que se abrió el panel.
        public static int SinVer { get { lock (llave) return Quedan().Count(a => a.Llego > visto); } }

        // Del más nuevo al más viejo, sin los borrados ni los vencidos.
        public static List<Aviso> Lista() { lock (llave) return Quedan().ToList(); }

        static IEnumerable<Aviso> Quedan()
        {
            long ya = DateTime.UtcNow.ToFileTimeUtc();
            return todos.Where(a => (a.Vence <= 0 || a.Vence > ya) && a.Llego > borradoHasta && !borrados.Contains(a.Clave));
        }

        // Se puede llamar las veces que haga falta.
        public static void Empezar()
        {
            lock (llave)
            {
                if (empezado) return;
                empezado = true;
                pronto = new Timer(delegate { citado = 0; Leer(); });
            }
            Task.Run(delegate { Escuchar(); Vigilar(); Pedir(0); });
        }

        // Pide otra lectura, por si se perdió un aviso de Windows. No espera.
        public static void Repasar() { Empezar(); if (guardia == null) Task.Run((Action)Vigilar); Pedir(0); }

        // Junta ráfagas: aunque lleguen cien cambios seguidos, se lee a lo sumo unas pocas veces por segundo.
        static void Pedir(int ms) { if (Interlocked.Exchange(ref citado, 1) == 0) pronto.Change(ms, Timeout.Infinite); }

        // Por cada notificación, Windows anota la hora en el registro (LastNotificationAddedTime): ese cambio sí avisa en el acto.
        static void Escuchar()
        {
            try
            {
                llegadas = Registry.CurrentUser.OpenSubKey(Llegadas);
                if (llegadas == null || !Anotarse()) return;
                ThreadPool.RegisterWaitForSingleObject(llego, delegate
                {
                    Anotarse();                       // sirve para un solo aviso: hay que volver a pedirlo
                    Pedir(250);
                    Task.Delay(1500).ContinueWith(delegate { Pedir(0); });       // por si la base se escribió un poco después
                }, null, -1, false);
            }
            catch (Exception e) { Registro.Error(e); }
        }

        // 1 | 4: claves nuevas y valores. 0x10000000: sigue valiendo aunque termine el hilo que lo pidió.
        static bool Anotarse() { return RegNotifyChangeKeyValue(llegadas.Handle, true, 0x10000005, llego.SafeWaitHandle, true) == 0; }

        // La base también se mira, para enterarse de lo que Windows saca. Como la tiene siempre abierta, esto solo puede tardar
        // en avisar: por eso el panel vuelve a leer al abrirse. El archivo -shm no se mira: lo toca cualquiera que lee, también nosotros.
        static void Vigilar()
        {
            lock (turno)
            {
                if (guardia != null) return;
                try
                {
                    string d = Path.GetDirectoryName(Base), f = Path.GetFileName(Base);
                    if (!Directory.Exists(d)) return;
                    var g = new FileSystemWatcher(d, f + "*") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName };
                    FileSystemEventHandler h = delegate(object o, FileSystemEventArgs e) { if (e.Name != null && !e.Name.EndsWith("-shm", StringComparison.OrdinalIgnoreCase)) Pedir(250); };
                    g.Changed += h; g.Created += h;
                    g.Error += delegate { g.Dispose(); guardia = null; Task.Delay(3000).ContinueWith(delegate { Repasar(); }); };
                    g.EnableRaisingEvents = true;
                    guardia = g;
                }
                catch (Exception e) { Registro.Error(e); }
            }
        }

        // ---------- lectura ----------

        class Fila { public long Id, Llego, Vence, Dato; public string App; public byte[] Xml; }

        static byte[] Utf8(string s) { return Encoding.UTF8.GetBytes(s + "\0"); }

        static byte[] Bytes(IntPtr s, int c)
        {
            IntPtr p = sqlite3_column_blob(s, c);
            int n = sqlite3_column_bytes(s, c);
            if (p == IntPtr.Zero || n <= 0 || n > 1000000) return new byte[0];
            var b = new byte[n];
            Marshal.Copy(p, b, 0, n);
            return b;
        }

        // Devuelve el código de SQLite: 0 si salió todo bien.
        static int Consultar(string q, Action<IntPtr> fila)
        {
            IntPtr db, s = IntPtr.Zero;
            int r = sqlite3_open_v2(Utf8(Base), out db, 1, IntPtr.Zero);          // 1: solo lectura
            try
            {
                if (r != 0) return r;
                sqlite3_busy_timeout(db, 400);
                r = sqlite3_prepare_v2(db, Utf8(q), -1, out s, IntPtr.Zero);
                if (r != 0) return r;
                while ((r = sqlite3_step(s)) == 100) fila(s);
                return r == 101 ? 0 : r;
            }
            finally { if (s != IntPtr.Zero) sqlite3_finalize(s); if (db != IntPtr.Zero) sqlite3_close_v2(db); }
        }

        static void Leer()
        {
            lock (turno)
            {
                try
                {
                    Lecturas++;
                    LeerLoNuestro();
                    var l = new List<Fila>();
                    int r = !File.Exists(Base) ? 14 : Consultar("SELECT n.Id, n.ArrivalTime, n.ExpiryTime, n.DataVersion, h.PrimaryId, n.Payload FROM Notification n JOIN NotificationHandler h ON h.RecordId = n.HandlerId " +
                        "WHERE n.Type = 'toast' AND n.PayloadType = 'Xml' ORDER BY n.ArrivalTime DESC, n.Id DESC LIMIT " + Tope,
                        delegate(IntPtr s)
                        {
                            l.Add(new Fila { Id = sqlite3_column_int64(s, 0), Llego = sqlite3_column_int64(s, 1), Vence = sqlite3_column_int64(s, 2), Dato = sqlite3_column_int64(s, 3), App = Encoding.UTF8.GetString(Bytes(s, 4)), Xml = Bytes(s, 5) });
                        });
                    if (r != 0)
                    {
                        // Ocupada, dañada o no está: queda lo que ya se sabía y se prueba unas veces más.
                        if (fallas++ == 0) Registro.Uso("avisos: la base no se pudo leer (" + r + ")");
                        if (fallas < 6) Pedir(2000);
                        return;
                    }
                    fallas = 0;
                    Procesar(l);
                }
                catch (Exception e) { if (fallas++ == 0) Registro.Error(e); }
            }
        }

        static void Procesar(List<Fila> l)
        {
            var antes = new Dictionary<string, Aviso>();
            foreach (var a in todos) antes[a.Huella] = a;
            var ahora = new List<Aviso>();
            foreach (var f in l)
            {
                string huella = f.Id + "|" + f.Llego + "|" + f.Dato + "|" + f.Xml.Length;
                Aviso a;
                if (!antes.TryGetValue(huella, out a))
                {
                    a = Interpretar(f);
                    if (a == null) continue;            // no se entiende: no se muestra
                    a.Huella = huella; a.Clave = f.Id + "|" + f.Llego;
                }
                ahora.Add(a);
            }
            bool cambio = !ahora.SequenceEqual(todos);
            foreach (var r in ahora.Select(a => a.De).Distinct()) if (!r.Firme && Nombrar(r)) cambio = true;
            if (cambio)
            {
                bool limpio;
                lock (llave)
                {
                    todos = ahora;
                    // Lo borrado que Windows ya sacó de su base no hace falta recordarlo.
                    var estan = new HashSet<string>(l.Select(f => f.Id + "|" + f.Llego));
                    limpio = l.Count < Tope && borrados.RemoveWhere(k => !estan.Contains(k)) > 0;
                }
                if (limpio) Guardar();
                Avisar();
            }
            if (ahora.Any(a => !a.De.Buscado || a.Archivo != "")) Vestir(ahora);
        }

        static void Avisar() { version++; var c = Cambio; if (c != null) Ui.Probar(c); }

        // ---------- texto del aviso ----------
        // Lo escribe otro programa: es solo texto, nunca se ejecuta ni se toma como formato.

        class Dibujo { public string Molde = "", Foto = "", Firma = "", Avance = ""; public readonly List<string> Textos = new List<string>(); }

        static Aviso Interpretar(Fila f)
        {
            if (f.App == "" || f.Xml.Length == 0) return null;
            var a = new Aviso { Id = f.Id, Llego = f.Llego, Vence = f.Vence };
            var todosLosDibujos = new List<Dibujo>();
            string grupo = "";
            try
            {
                var como = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false, IgnoreComments = true, IgnoreProcessingInstructions = true, MaxCharactersInDocument = 1000000 };
                using (var x = XmlReader.Create(new StringReader(Encoding.UTF8.GetString(f.Xml).TrimStart('\uFEFF', ' ', '\r', '\n', '\t').TrimEnd('\0')), como))
                {
                    Dibujo d = null;
                    StringBuilder t = null;
                    bool firma = false;
                    while (x.Read())
                    {
                        if (x.NodeType == XmlNodeType.Element)
                        {
                            string n = x.LocalName;
                            if (n == "toast") { a.Lanza = x.GetAttribute("launch") ?? ""; a.PorProtocolo = x.GetAttribute("activationType") == "protocol"; a.Escena = x.GetAttribute("scenario") ?? ""; }
                            else if (n == "audio") a.Callado = x.GetAttribute("silent") == "true";
                            else if (n == "header") grupo = x.GetAttribute("title") ?? "";
                            else if (n == "binding") todosLosDibujos.Add(d = new Dibujo { Molde = x.GetAttribute("template") ?? "" });
                            else if (d != null && n == "text" && !x.IsEmptyElement) { t = new StringBuilder(); firma = x.GetAttribute("placement") == "attribution"; }
                            else if (d != null && n == "image" && x.GetAttribute("placement") == "appLogoOverride") d.Foto = x.GetAttribute("src") ?? "";
                            else if (d != null && n == "progress") d.Avance = ((x.GetAttribute("title") ?? "") + " " + (x.GetAttribute("status") ?? "")).Trim();
                        }
                        else if (t != null && (x.NodeType == XmlNodeType.Text || x.NodeType == XmlNodeType.CDATA || x.NodeType == XmlNodeType.SignificantWhitespace)) t.Append(x.Value);
                        else if (x.NodeType == XmlNodeType.EndElement)
                        {
                            if (x.LocalName == "text" && t != null) { if (firma) d.Firma = t.ToString(); else d.Textos.Add(t.ToString()); t = null; }
                            else if (x.LocalName == "binding") d = null;
                        }
                    }
                }
            }
            catch (XmlException) { }        // vino cortado: sirve lo que se alcanzó a leer

            var e = todosLosDibujos.FirstOrDefault(d => d.Molde == "ToastGeneric") ?? todosLosDibujos.FirstOrDefault();
            if (e == null) return null;
            if (e.Avance != "") e.Textos.Add(e.Avance);
            if (e.Textos.Any(t => t.IndexOf('{') >= 0)) Completar(f.Id, e.Textos);
            var l = e.Textos.Select(t => Limpio(t, 400)).Where(t => t != "").ToList();
            string extra = Limpio(e.Firma != "" ? e.Firma : grupo, 80);
            if (l.Count == 0 && extra == "") return null;
            if (l.Count == 0) { l.Add(extra); extra = ""; }
            if (l.Count > 1) { a.Titulo = l[0]; a.Texto = string.Join(" · ", l.Skip(1)); } else a.Texto = l[0];
            if (a.Titulo.IndexOf(extra, StringComparison.CurrentCultureIgnoreCase) < 0 && a.Texto.IndexOf(extra, StringComparison.CurrentCultureIgnoreCase) < 0) a.Extra = extra;
            a.Archivo = Local(e.Foto);
            a.De = Quien(f.App);
            return a;
        }

        // Algunos avisos dejan huecos como {estado} y mandan los valores aparte.
        static void Completar(long id, List<string> textos)
        {
            var v = new Dictionary<string, string>();
            Consultar("SELECT Key, Value FROM NotificationData WHERE NotificationId = " + id, delegate(IntPtr s) { v[Encoding.UTF8.GetString(Bytes(s, 0))] = Encoding.UTF8.GetString(Bytes(s, 1)); });
            if (v.Count == 0) return;
            for (int i = 0; i < textos.Count; i++)
                textos[i] = Regex.Replace(textos[i], @"\{(\w+)\}", delegate(Match m) { string r; return v.TryGetValue(m.Groups[1].Value, out r) ? r : m.Value; });
        }

        // En un renglón, sin caracteres invisibles que den vuelta el texto y sin cortar un emoji al medio.
        internal static string Limpio(string s, int tope)
        {
            var r = new StringBuilder();
            foreach (char c in s ?? "")
            {
                if (char.IsWhiteSpace(c)) { if (r.Length > 0 && r[r.Length - 1] != ' ') r.Append(' '); }
                else if (!char.IsControl(c) && !(c >= '\u202A' && c <= '\u202E') && !(c >= '\u2066' && c <= '\u2069') && c != '\u200E' && c != '\u200F' && c != '\uFEFF') r.Append(c);
                if (r.Length <= tope) continue;
                int n = tope - 1;
                if (char.IsHighSurrogate(r[n - 1])) n--;
                return r.ToString(0, n).TrimEnd() + "…";
            }
            return r.ToString().Trim();
        }

        // Solo archivos de un disco de esta PC: nada de internet ni de la red.
        static string Local(string s)
        {
            Uri u;
            if (string.IsNullOrEmpty(s) || !Uri.TryCreate(s, UriKind.Absolute, out u) || !u.IsFile || u.IsUnc) return "";
            return Regex.IsMatch(u.LocalPath, @"^[A-Za-z]:\\") ? u.LocalPath : "";
        }

        // ---------- de quién es ----------

        static Remitente Quien(string id)
        {
            Remitente r;
            if (!remitentes.TryGetValue(id, out r)) { remitentes[id] = r = new Remitente { Id = id }; Nombrar(r); }
            return r;
        }

        static Programa EnElCatalogo(Remitente r)
        {
            var l = Catalogo.Todas;
            if (l == null) return null;
            return l.FirstOrDefault(z => z.Id.Equals(r.Id, StringComparison.OrdinalIgnoreCase)) ?? (r.Nombre == "" ? null : l.FirstOrDefault(z => Catalogo.Plano(z.Nombre) == Catalogo.Plano(r.Nombre)));
        }

        // Devuelve si cambió el nombre.
        static bool Nombrar(Remitente r)
        {
            string antes = r.Nombre, n = "";
            r.Firme = Catalogo.Todas != null;
            var a = Catalogo.Todas == null ? null : Catalogo.Todas.FirstOrDefault(z => z.Id.Equals(r.Id, StringComparison.OrdinalIgnoreCase));
            if (a != null) n = a.Nombre;
            if (n == "") n = Limpio(Indirecto(EnElRegistro(r.Id, "DisplayName")), 60);
            if (n == "") n = DelId(r.Id);
            r.Nombre = n;
            if (n != antes && antes != "") r.Buscado = false;
            return n != antes && antes != "";
        }

        internal static string DelId(string id)
        {
            string s = id.Substring(id.LastIndexOf('!') + 1);
            if (id.Contains("!") && s.Equals("App", StringComparison.OrdinalIgnoreCase)) { s = id.Substring(0, id.IndexOf('!')); if (s.LastIndexOf('_') > 0) s = s.Substring(0, s.LastIndexOf('_')); }
            s = s.Substring(s.LastIndexOf('\\') + 1);
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            s = Limpio(s.Substring(s.TrimEnd('.').LastIndexOf('.') + 1), 40).Trim('.', ' ');
            return s == "" || s.Contains("{") || Regex.IsMatch(s, @"^[\dA-Fa-f_-]{8,}$") ? Tr.E("Otra app", "Other app") : char.ToUpper(s[0]) + s.Substring(1);
        }

        static string EnElRegistro(string id, string que)
        {
            if (id.Contains("\\")) return "";
            foreach (var raiz in new[] { Registry.CurrentUser, Registry.LocalMachine })
                try
                {
                    using (var k = raiz.OpenSubKey(@"Software\Classes\AppUserModelId\" + id))
                    {
                        string s = k == null ? null : k.GetValue(que) as string;
                        if (!string.IsNullOrWhiteSpace(s)) return s;
                    }
                }
                catch (Exception e) { Registro.Error(e); }
            return "";
        }

        // Windows guarda muchos nombres como "@archivo.dll,-300": el texto está adentro de ese archivo.
        static string Indirecto(string s)
        {
            if (!s.StartsWith("@")) return s;
            if (s.Contains(@"\\")) return "";
            var r = new StringBuilder(600);
            return SHLoadIndirectString(s, r, 600, IntPtr.Zero) == 0 && !r.ToString().StartsWith("@") ? r.ToString() : "";
        }

        // ---------- íconos y fotos ----------

        // Van después del texto y en su propio hilo, así la lista nunca los espera.
        static void Vestir(List<Aviso> l)
        {
            var t = new Thread(delegate()
            {
                bool cambio = false;
                lock (turno)
                {
                    foreach (var r in l.Select(a => a.De).Distinct())
                    {
                        if (r.Buscado) continue;
                        r.Buscado = true;
                        try { Dibujar(r); } catch (Exception e) { Registro.Error(e); }
                        cambio = true;
                    }
                    foreach (var a in l)
                    {
                        if (a.Archivo == "") continue;
                        a.Foto = Imagen(a.Archivo);
                        a.Archivo = "";
                        cambio |= a.Foto != null;
                    }
                }
                if (cambio) Avisar();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();       // lo crean las imágenes y quedaría vivo
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Íconos de avisos" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        static void Dibujar(Remitente r)
        {
            var a = EnElCatalogo(r);
            ImageSource i = null;
            if (a != null) { r.Abrir = a.Abrir; i = a.Chico ?? Apps.Cargar(a.Abrir, 96); }
            if (i == null)
            {
                string s = Indirecto(EnElRegistro(r.Id, "IconUri"));
                if (s != "") i = Imagen(Local(Environment.ExpandEnvironmentVariables(s)));
            }
            if (r.Abrir == "" && r.Id.IndexOfAny(new[] { '"', '/', ',' }) < 0)
            {
                var suyo = Apps.Cargar("shell:AppsFolder\\" + r.Id, 96);              // null: no está en el Inicio
                if (suyo != null) { r.Abrir = "shell:AppsFolder\\" + r.Id; i = i ?? suyo; }
            }
            r.Icono = i;
        }

        internal static ImageSource Imagen(string f)
        {
            try
            {
                if (f == "" || !File.Exists(f) || new FileInfo(f).Length > 8000000) return null;
                var d = BitmapDecoder.Create(new MemoryStream(File.ReadAllBytes(f)), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                BitmapSource s = d.Frames.OrderByDescending(z => z.PixelWidth).First();
                int m = Math.Max(s.PixelWidth, s.PixelHeight);
                if (m > 6000) return null;
                if (m > 192) s = new TransformedBitmap(s, new ScaleTransform(192.0 / m, 192.0 / m));
                var c = new CachedBitmap(new FormatConvertedBitmap(s, PixelFormats.Pbgra32, null, 0), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                c.Freeze();
                return c;
            }
            catch { return null; }          // no es una imagen, o la app ya la borró
        }

        // ---------- lo nuestro: qué se vio y qué se borró ----------

        static string Nuestro { get { return Path.Combine(Registro.Carpeta, "avisos.txt"); } }

        static void LeerLoNuestro()
        {
            lock (escribe)
            {
                if (cargado) return;
                long ya = DateTime.UtcNow.ToFileTimeUtc(), v = 0, h = 0, n;
                var b = new List<string>();
                if (File.Exists(Nuestro))
                    foreach (string x in File.ReadAllLines(Nuestro))
                    {
                        string[] p = x.Split('\t');
                        if (p.Length == 2 && p[0] == "visto" && long.TryParse(p[1], out n)) v = n;
                        if (p.Length == 2 && p[0] == "hasta" && long.TryParse(p[1], out n)) h = n;
                        if (p.Length == 3 && p[0] == "borrado" && long.TryParse(p[1], out n) && long.TryParse(p[2], out n)) b.Add(p[1] + "|" + p[2]);
                    }
                if (v <= 0) v = ya;                    // la primera vez, lo que ya estaba no cuenta como nuevo
                lock (llave)
                {
                    visto = Math.Max(visto, Math.Min(v, ya + Dia));       // si el reloj de la PC estuvo adelantado, que no quede ciego
                    borradoHasta = Math.Max(borradoHasta, Math.Min(h, ya + Dia));
                    borrados.UnionWith(b);
                }
                cargado = true;
                if (!File.Exists(Nuestro)) Guardar();
            }
        }

        const long Dia = 864000000000;

        static void Guardar()
        {
            Task.Run(delegate
            {
                try
                {
                    lock (escribe)
                    {
                        LeerLoNuestro();              // nunca pisar el archivo sin haberlo leído
                        var l = new List<string>();
                        lock (llave)
                        {
                            l.Add("visto\t" + visto); l.Add("hasta\t" + borradoHasta);
                            l.AddRange(borrados.Select(k => "borrado\t" + k.Replace('|', '\t')));
                        }
                        string t = Nuestro + ".tmp";
                        File.WriteAllLines(t, l);
                        if (File.Exists(Nuestro)) File.Replace(t, Nuestro, null); else File.Move(t, Nuestro);
                    }
                }
                catch (Exception e) { Registro.Error(e); }
            });
        }

        // Se está mirando la lista: no queda nada sin ver.
        public static void Visto()
        {
            lock (llave)
            {
                if (SinVer == 0) return;
                long ya = DateTime.UtcNow.ToFileTimeUtc();
                visto = Math.Max(ya, Math.Min(Quedan().Max(a => a.Llego), ya + Dia));
            }
            Guardar();
            Avisar();
        }

        public static void Borrar(Aviso a)
        {
            lock (llave) if (!borrados.Add(a.Clave)) return;
            Guardar();
            Avisar();
        }

        // Borra lo que se ve ahora. Lo que llegue un instante después queda.
        public static void BorrarTodo(List<Aviso> l)
        {
            lock (llave)
            {
                long ya = DateTime.UtcNow.ToFileTimeUtc();
                foreach (var a in l) if (a.Llego <= ya) borradoHasta = Math.Max(borradoHasta, a.Llego); else borrados.Add(a.Clave);
                foreach (var a in todos) if (a.Llego <= borradoHasta) borrados.Remove(a.Clave);
            }
            Guardar();
            Avisar();
        }

        // ---------- abrir ----------

        // Esquemas que ejecutan algo o abren archivos, no una pantalla de la app.
        static readonly HashSet<string> prohibidos = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "file", "javascript", "vbscript", "cmd", "shell", "data", "about", "res", "mk", "its", "ms-its", "hcp", "ldap", "search", "search-ms", "ms-msdt", "ms-officecmd", "ms-appinstaller", "view-source"
        };

        // El enlace listo para abrir, o null si no es de fiar.
        internal static string Enlace(string s)
        {
            s = (s ?? "").Trim();
            var m = Regex.Match(s, @"^([A-Za-z][A-Za-z0-9+.\-]+):");          // de dos letras o más: "C:" es un disco
            if (!m.Success || s.Length > 8000 || s.Any(char.IsControl) || prohibidos.Contains(m.Groups[1].Value)) return null;
            try { using (var k = Registry.ClassesRoot.OpenSubKey(m.Groups[1].Value)) if (k == null || k.GetValue("URL Protocol") == null) return null; }
            catch { return null; }
            return s.Replace("\"", "%22").Replace(" ", "%20");             // así no se le cuelan opciones al programa
        }

        static IntPtr Ventana(Remitente r)
        {
            var l = LeerAbiertas();
            string n = Catalogo.Plano(r.Nombre);
            var a = l.FirstOrDefault(z => z.Id.Equals(r.Id, StringComparison.OrdinalIgnoreCase)) ??
                (r.Abrir == "" ? null : l.FirstOrDefault(z => ("shell:AppsFolder\\" + z.Id).Equals(r.Abrir, StringComparison.OrdinalIgnoreCase))) ??
                l.FirstOrDefault(z => Catalogo.Plano(z.Nombre) == n);
            return a == null ? IntPtr.Zero : a.Ventanas.FirstOrDefault(Nativo.IsWindow);
        }

        // Desde el hilo de la interfaz. Devuelve false si no hay nada que abrir.
        public static bool Abrir(Aviso a)
        {
            string u = a.PorProtocolo ? Enlace(a.Lanza) : null;
            if (u == null)
            {
                IntPtr v = Ventana(a.De);
                if (v != IntPtr.Zero) { Traedor(v); return true; }
                u = a.De.Abrir;
            }
            if (u == "") return false;
            Task.Run(delegate { Abridor(u); });
            return true;
        }
    }
}
