using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shoreglass
{
    // ---------- el portapapeles de Windows ----------

    // Todo lo que se le pide a Windows pasa por acá, así las pruebas usan uno de mentira y nunca miran el de verdad.
    public abstract class Mesa
    {
        public const string Letras = "#13", Foto = "#8", Lista = "#15", Html = "HTML Format", Rtf = "Rich Text Format", Png = "PNG", Efecto = "Preferred DropEffect";

        public abstract bool Abrir();                               // false: lo tiene ocupado otro programa
        public abstract void Cerrar();
        public abstract bool Tiene(string formato);
        public abstract byte[] Traer(string formato, long tope);    // null si no está, si no lo entrega o si pesa más que el tope
        public abstract uint Sello { get; }                         // cambia cada vez que alguien copia algo
        public abstract bool EsNuestro { get; }                     // lo que hay lo puso Shoreglass
        public abstract bool Poner(List<KeyValuePair<string, byte[]>> que);      // con el portapapeles ya abierto
    }

    // La de verdad. Se usa siempre desde el hilo de la ventana que la escucha.
    public class MesaDeWindows : Mesa
    {
        [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr h);
        [DllImport("user32.dll")] static extern bool CloseClipboard();
        [DllImport("user32.dll")] static extern bool EmptyClipboard();
        [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint f);
        [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint f);
        [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint f, IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormatW(string n);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
        [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint f, UIntPtr n);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr h);

        readonly IntPtr mango;
        readonly Dictionary<string, uint> numeros = new Dictionary<string, uint>();
        public MesaDeWindows(IntPtr h) { mango = h; }

        uint Numero(string f)
        {
            uint n;
            if (!numeros.TryGetValue(f, out n)) numeros[f] = n = f[0] == '#' ? uint.Parse(f.Substring(1)) : RegisterClipboardFormatW(f);
            return n;
        }

        public override bool Abrir() { return OpenClipboard(mango); }
        public override void Cerrar() { CloseClipboard(); }
        public override bool Tiene(string f) { return IsClipboardFormatAvailable(Numero(f)); }
        public override uint Sello { get { return GetClipboardSequenceNumber(); } }
        public override bool EsNuestro { get { return GetClipboardOwner() == mango; } }

        public override byte[] Traer(string f, long tope)
        {
            if (!Tiene(f)) return null;
            IntPtr h = GetClipboardData(Numero(f));
            if (h == IntPtr.Zero) return null;
            long n = (long)GlobalSize(h).ToUInt64();
            if (n <= 0 || n > tope) return null;
            IntPtr p = GlobalLock(h);
            if (p == IntPtr.Zero) return null;
            try { var b = new byte[n]; Marshal.Copy(p, b, 0, (int)n); return b; }
            finally { GlobalUnlock(h); }
        }

        public override bool Poner(List<KeyValuePair<string, byte[]>> que)
        {
            if (!EmptyClipboard()) return false;
            bool alguno = false;
            foreach (var x in que)
            {
                IntPtr h = GlobalAlloc(2, (UIntPtr)(uint)x.Value.Length), p = h == IntPtr.Zero ? h : GlobalLock(h);
                if (p == IntPtr.Zero) { if (h != IntPtr.Zero) GlobalFree(h); continue; }
                Marshal.Copy(x.Value, 0, p, x.Value.Length);
                GlobalUnlock(h);
                if (SetClipboardData(Numero(x.Key), h) == IntPtr.Zero) GlobalFree(h); else alguno = true;       // si lo acepta, la memoria pasa a ser de Windows
            }
            return alguno;
        }
    }

    // ---------- una cosa copiada ----------

    public class Copiado
    {
        public enum Clase { Texto, Link, Archivos, Imagen }

        public long Id;
        public Clase Que;
        public string Texto = "", Huella = "";
        public string[] Rutas = new string[0];
        public byte[] Html, Rtf, Mini, Png;         // Png: solo mientras no está guardada en el disco
        public int W, H;
        public long PesoFoto;
        public DateTime Cuando, Fijo;               // en hora universal. Fijo: cuándo se fijó, o vacío
        internal double Alto;                       // cuánto ocupa en la lista, para no medirlo a cada letra
        public uint Sello;                          // con cuál entró: si es el de ahora, ya está puesto

        public bool Fijado { get { return Fijo != DateTime.MinValue; } }
        public long Peso { get { return 200 + Texto.Length * 2L + Largo(Html) + Largo(Rtf) + Largo(Mini) + Rutas.Sum(r => r.Length * 2L); } }
        static long Largo(byte[] b) { return b == null ? 0 : b.Length; }

        string plano;
        // Lo que mira el buscador: sin tildes ni mayúsculas, y solo el principio de los textos muy largos.
        public string Plano
        {
            get
            {
                if (plano != null) return plano;
                string s = Que == Clase.Imagen ? Tr.E("imagen foto captura ", "image photo picture screenshot ") + W + "x" + H : Que == Clase.Archivos ? Tr.E("archivo ", "file ") + string.Join(" ", Rutas) : (Que == Clase.Link ? "link " : "") + (Texto.Length > 20000 ? Texto.Substring(0, 20000) : Texto);
                return plano = Catalogo.Plano(s);
            }
        }

        public bool Coincide(string[] palabras) { string p = Plano; return palabras.All(z => p.Contains(z)); }
    }

    // ---------- leer y escribir ----------

    public static class Lector
    {
        public const int TopeTexto = 1000000, TopeRico = 300000, TopeFoto = 100000000, TopePng = 20000000, TopeRutas = 200000;

        static readonly string[] nunca = { "ExcludeClipboardContentFromMonitorProcessing", "Clipboard Viewer Ignore" }, siDiceCero = { "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" };

        // Lo que un programa marcó para que no quede en ningún lado (las contraseñas). Ante la duda, es secreto.
        public static bool Secreto(Mesa m)
        {
            if (nunca.Any(m.Tiene)) return true;
            foreach (string f in siDiceCero)
            {
                if (!m.Tiene(f)) continue;
                byte[] b = m.Traer(f, 4096);
                if (b == null || b.Length < 4 || BitConverter.ToInt32(b, 0) == 0) return true;
            }
            return false;
        }

        internal static int Intentos = 14, Espera = 25;

        // Null si no hay nada para guardar. Lo de las imágenes viene crudo en "foto": se achica y se comprime después, con el portapapeles ya cerrado.
        public static Copiado Leer(Mesa m, out byte[] foto, out bool esPng)
        {
            foto = null; esPng = false;
            bool abierto = false;
            for (int i = 0; i < Intentos && !(abierto = m.Abrir()); i++) Thread.Sleep(Espera);
            if (!abierto) return null;
            try
            {
                if (m.EsNuestro || Secreto(m)) return null;
                var c = new Copiado { Cuando = Historial.Ahora() };
                byte[] b;
                if (m.Tiene(Mesa.Lista))
                {
                    if ((b = m.Traer(Mesa.Lista, TopeRutas)) == null) return null;
                    c.Rutas = Rutas(b);
                    if (c.Rutas.Length == 0) return null;
                    c.Que = Copiado.Clase.Archivos;
                    c.Huella = Huella("a", Encoding.Unicode.GetBytes(string.Join("\n", c.Rutas)));
                }
                else if (m.Tiene(Mesa.Letras))
                {
                    if ((b = m.Traer(Mesa.Letras, TopeTexto * 2L + 2)) == null) return null;
                    string s = Encoding.Unicode.GetString(b, 0, b.Length / 2 * 2);
                    int fin = s.IndexOf('\0');
                    if (fin >= 0) s = s.Substring(0, fin);
                    if (string.IsNullOrWhiteSpace(s)) return null;
                    c.Texto = s; c.Que = EsLink(s) ? Copiado.Clase.Link : Copiado.Clase.Texto;
                    c.Html = m.Traer(Mesa.Html, TopeRico); c.Rtf = m.Traer(Mesa.Rtf, TopeRico);         // para pegar con negritas, links y tablas
                    c.Huella = Huella("t", Encoding.Unicode.GetBytes(s));
                }
                else
                {
                    b = m.Traer(Mesa.Png, TopePng);
                    esPng = b != null;
                    if (b == null) b = m.Traer(Mesa.Foto, TopeFoto);
                    if (b == null) return null;
                    foto = b; c.Que = Copiado.Clase.Imagen;
                }
                c.Sello = m.Sello;
                return c;
            }
            finally { m.Cerrar(); }
        }

        static bool EsLink(string s)
        {
            s = s.Trim();
            Uri u;
            return s.Length < 2100 && !s.Any(char.IsWhiteSpace) && (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) && Uri.TryCreate(s, UriKind.Absolute, out u);
        }

        internal static string Huella(string que, byte[] b) { using (var h = SHA256.Create()) return que + Convert.ToBase64String(h.ComputeHash(b)); }

        // La lista de archivos que usa Windows: dónde empieza, y los nombres separados por ceros.
        static string[] Rutas(byte[] b)
        {
            if (b.Length < 20) return new string[0];
            int de = BitConverter.ToInt32(b, 0);
            if (de < 20 || de >= b.Length) return new string[0];
            bool ancho = BitConverter.ToInt32(b, 16) != 0;
            string s = ancho ? Encoding.Unicode.GetString(b, de, (b.Length - de) / 2 * 2) : Encoding.Default.GetString(b, de, b.Length - de);
            int fin = s.IndexOf("\0\0", StringComparison.Ordinal);
            return (fin >= 0 ? s.Substring(0, fin) : s).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }

        internal static byte[] DeRutas(string[] r)
        {
            byte[] n = Encoding.Unicode.GetBytes(string.Join("\0", r) + "\0\0"), b = new byte[20 + n.Length];
            b[0] = 20; b[16] = 1;
            Buffer.BlockCopy(n, 0, b, 20, n.Length);
            return b;
        }

        const int MiniAn = 330, MiniAl = 210;           // alcanza para verse nítida con mucho zoom

        // Completa una imagen: medidas, miniatura y el original comprimido. False si no se entiende.
        public static bool Revelar(Copiado c, byte[] foto, bool esPng)
        {
            BitmapSource s = Decodificar(esPng ? foto : ConEncabezado(foto));
            if (s == null) return false;
            c.W = s.PixelWidth; c.H = s.PixelHeight;
            c.Huella = Huella("i", foto);
            c.Png = esPng ? foto : Comprimir(s);
            if (c.Png.Length > TopePng) return false;
            c.PesoFoto = c.Png.Length;
            double k = Math.Min(1, Math.Min((double)MiniAn / c.W, (double)MiniAl / c.H));
            if (k < 1)
            {
                double x = Math.Max(k, 1.0 / c.W), y = Math.Max(k, 1.0 / c.H);
                s = new TransformedBitmap(s, new ScaleTransform(x, y));
            }
            c.Mini = Comprimir(s);
            return true;
        }

        internal static BitmapSource Decodificar(byte[] b)
        {
            if (b == null) return null;
            using (var f = new MemoryStream(b))
            {
                var d = BitmapDecoder.Create(f, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                var s = d.Frames[0];
                if (s.CanFreeze) s.Freeze();
                return s;
            }
        }

        static byte[] Comprimir(BitmapSource s)
        {
            var e = new PngBitmapEncoder();
            e.Frames.Add(BitmapFrame.Create(s));
            using (var f = new MemoryStream()) { e.Save(f); return f.ToArray(); }
        }

        // El portapapeles entrega la imagen como un .bmp sin su encabezado de archivo.
        static byte[] ConEncabezado(byte[] d)
        {
            if (d.Length < 40) return null;
            int cab = BitConverter.ToInt32(d, 0), bits = BitConverter.ToInt16(d, 14), comp = BitConverter.ToInt32(d, 16), usados = BitConverter.ToInt32(d, 32);
            if (cab < 40 || cab > d.Length || usados < 0 || usados > 256) return null;
            int empieza = cab + (cab == 40 && comp == 3 ? 12 : cab == 40 && comp == 6 ? 16 : 0) + (usados > 0 ? usados : bits <= 8 ? 1 << bits : 0) * 4;
            if (empieza >= d.Length) return null;
            var b = new byte[14 + d.Length];
            b[0] = (byte)'B'; b[1] = (byte)'M';
            BitConverter.GetBytes(b.Length).CopyTo(b, 2);
            BitConverter.GetBytes(14 + empieza).CopyTo(b, 10);
            Buffer.BlockCopy(d, 0, b, 14, d.Length);
            return b;
        }

        // Para los programas que no entienden PNG: sin transparencia, sobre blanco.
        internal static byte[] SinEncabezado(BitmapSource s)
        {
            var p = new FormatConvertedBitmap(s, PixelFormats.Pbgra32, null, 0);
            int w = p.PixelWidth, h = p.PixelHeight, fila = (w * 3 + 3) & ~3;
            if ((long)fila * h > TopeFoto) return null;
            var px = new byte[w * 4];
            var d = new byte[40 + fila * h];
            BitConverter.GetBytes(40).CopyTo(d, 0); BitConverter.GetBytes(w).CopyTo(d, 4); BitConverter.GetBytes(h).CopyTo(d, 8);
            d[12] = 1; d[14] = 24; BitConverter.GetBytes(fila * h).CopyTo(d, 20);
            for (int y = 0; y < h; y++)
            {
                p.CopyPixels(new Int32Rect(0, y, w, 1), px, w * 4, 0);
                int z = 40 + (h - 1 - y) * fila;                    // de abajo hacia arriba
                for (int x = 0; x < w; x++)
                {
                    int blanco = 255 - px[x * 4 + 3];
                    for (int q = 0; q < 3; q++) d[z++] = (byte)Math.Min(255, px[x * 4 + q] + blanco);
                }
            }
            return d;
        }

        // Vuelve a dejar algo en el portapapeles, con todo lo que tenía. False si no se pudo.
        public static bool Escribir(Mesa m, Copiado c)
        {
            if (c.Sello != 0 && m.Sello == c.Sello) return true;        // es lo último que copiaste: ya está, con todos sus formatos
            var l = new List<KeyValuePair<string, byte[]>>();
            Action<string, byte[]> suma = delegate(string f, byte[] b) { if (b != null) l.Add(new KeyValuePair<string, byte[]>(f, b)); };
            if (c.Que == Copiado.Clase.Imagen)
            {
                byte[] png = Historial.Foto(c);
                if (png == null) return false;
                suma(Mesa.Png, png); suma(Mesa.Foto, SinEncabezado(Decodificar(png)));
            }
            else if (c.Que == Copiado.Clase.Archivos) { suma(Mesa.Lista, DeRutas(c.Rutas)); suma(Mesa.Efecto, new byte[] { 1, 0, 0, 0 }); }        // siempre copia, nunca mueve
            else { suma(Mesa.Letras, Encoding.Unicode.GetBytes(c.Texto + "\0")); suma(Mesa.Html, c.Html); suma(Mesa.Rtf, c.Rtf); }
            bool abierto = false;
            for (int i = 0; i < Intentos && !(abierto = m.Abrir()); i++) Thread.Sleep(Espera);
            if (!abierto) return false;
            try { bool ok = m.Poner(l); if (ok) c.Sello = m.Sello; return ok; } finally { m.Cerrar(); }
        }
    }

    // ---------- lo que se guarda ----------

    // En memoria, y en el disco cifrado con la clave de tu usuario de Windows: en otra cuenta u otra PC no se puede abrir.
    public static class Historial
    {
        public const int TopeCosas = 100, TopeFijados = 40;
        const long TopePeso = 12000000, TopeFotos = 150000000;
        static readonly TimeSpan vence = TimeSpan.FromDays(15);

        internal static Func<DateTime> Ahora = delegate { return DateTime.UtcNow; };
        static readonly object llave = new object(), disco = new object();
        static List<Copiado> cosas = new List<Copiado>();
        static bool ajeno;                      // no se pudo leer el archivo: no se escribe encima
        static long ultimo;
        static Timer guardar;
        public static event Action Cambio;      // llega desde otro hilo

        static string Carpeta { get { return Directory.CreateDirectory(Path.Combine(Registro.Carpeta, "portapapeles")).FullName; } }
        static string Archivo { get { return Path.Combine(Carpeta, "lista.dat"); } }
        static string DeFoto(long id) { return Path.Combine(Carpeta, id + ".img"); }

        // Las fallas se anotan sin su texto, por si trae algo de lo copiado.
        internal static void Falla(string donde, Exception e) { Registro.Uso("portapapeles, falló " + donde + ": " + e.GetType().Name); }

        // Primero los fijados y después lo demás, lo más nuevo arriba.
        public static List<Copiado> Todo()
        {
            lock (llave) return cosas.Where(c => c.Fijado).OrderByDescending(c => c.Fijo).Concat(cosas.Where(c => !c.Fijado).OrderByDescending(c => c.Cuando)).ToList();
        }

        public static void Sumar(Copiado n)
        {
            lock (llave)
            {
                var ya = cosas.FirstOrDefault(c => c.Huella == n.Huella);
                if (ya != null)                 // lo mismo otra vez: sube, no se repite
                {
                    if (n.Cuando >= ya.Cuando) { ya.Cuando = n.Cuando; ya.Sello = n.Sello; if (n.Html != null || n.Rtf != null) { ya.Html = n.Html; ya.Rtf = n.Rtf; } }
                }
                else
                {
                    n.Id = ultimo = Math.Max(ultimo + 1, Ahora().Ticks);
                    if (n.Png != null) try { Escribir(DeFoto(n.Id), n.Png); n.Png = null; } catch (Exception e) { Falla("guardar una imagen", e); }        // queda en memoria
                    cosas.Add(n);
                }
                Podar();
            }
            Cambiaron();
        }

        // Los topes son para lo común. Lo fijado queda hasta que lo saques.
        static void Podar()
        {
            DateTime ya = Ahora();
            long peso = 0, fotos = 0; int n = 0;
            foreach (var c in cosas.Where(z => !z.Fijado).OrderByDescending(z => z.Cuando).ToList())
            {
                n++;
                bool entra = n <= TopeCosas && ya - c.Cuando < vence && peso + c.Peso <= TopePeso && fotos + c.PesoFoto <= TopeFotos;
                if (entra) { peso += c.Peso; fotos += c.PesoFoto; } else { n--; Sacar(c); }
            }
        }

        static void Sacar(Copiado c)
        {
            cosas.Remove(c);
            if (c.Que == Copiado.Clase.Imagen) try { File.Delete(DeFoto(c.Id)); } catch (Exception e) { Falla("borrar una imagen", e); }
        }

        public static void Borrar(Copiado c) { lock (llave) Sacar(c); Cambiaron(); }
        public static void BorrarTodo() { lock (llave) foreach (var c in cosas.Where(z => !z.Fijado).ToList()) Sacar(c); Cambiaron(); }
        public static void Subir(Copiado c) { lock (llave) c.Cuando = Ahora(); Cambiaron(); }

        // False: ya hay demasiados fijados.
        public static bool Fijar(Copiado c)
        {
            lock (llave)
            {
                if (c.Fijado) { c.Fijo = DateTime.MinValue; c.Cuando = Ahora(); Podar(); }        // suelto vuelve arriba de todo, no a perderse abajo
                else
                {
                    var l = cosas.Where(z => z.Fijado).ToList();
                    if (l.Count >= TopeFijados || l.Sum(z => z.Peso) + c.Peso > TopePeso || l.Sum(z => z.PesoFoto) + c.PesoFoto > TopeFotos) return false;
                    c.Fijo = Ahora();
                }
            }
            Cambiaron();
            return true;
        }

        public static byte[] Foto(Copiado c)
        {
            if (c.Png != null) return c.Png;
            try { return Descifrar(File.ReadAllBytes(DeFoto(c.Id))); } catch (Exception e) { Falla("abrir una imagen", e); return null; }
        }

        static void Cambiaron()
        {
            lock (llave) { if (guardar == null) guardar = new Timer(delegate { GuardarYa(); }); guardar.Change(1200, -1); }       // varias seguidas, una sola escritura
            var f = Cambio;
            if (f != null) f();
        }

        // Al desinstalar.
        public static void Eliminar() { Directory.Delete(Carpeta, true); }

        // Lo vencido se borra aunque no copies nada, y también con el historial apagado.
        public static void Vencer()
        {
            int antes;
            lock (llave) { antes = cosas.Count; Podar(); if (cosas.Count == antes) return; }
            Cambiaron();
        }

        // ---------- disco ----------

        const int Version = 1;

        public static void GuardarYa()
        {
            try
            {
                lock (disco)
                {
                    byte[] b;
                    lock (llave)
                    {
                        if (ajeno) return;
                        using (var f = new MemoryStream())
                        using (var w = new BinaryWriter(f, Encoding.UTF8))
                        {
                            w.Write(Version); w.Write(cosas.Count);
                            foreach (var c in cosas)
                            {
                                w.Write(c.Id); w.Write((int)c.Que); w.Write(c.Huella); w.Write(c.Cuando.Ticks); w.Write(c.Fijo.Ticks);
                                w.Write(c.W); w.Write(c.H); w.Write(c.PesoFoto);
                                Bytes(w, Encoding.Unicode.GetBytes(c.Texto)); Bytes(w, c.Html); Bytes(w, c.Rtf); Bytes(w, c.Mini);
                                w.Write(c.Rutas.Length); foreach (string r in c.Rutas) w.Write(r);
                            }
                            w.Flush();
                            b = f.ToArray();
                        }
                    }
                    Escribir(Archivo, b);
                    Array.Clear(b, 0, b.Length);
                }
            }
            catch (Exception e) { Falla("guardar", e); }
        }

        static void Bytes(BinaryWriter w, byte[] b) { w.Write(b == null ? -1 : b.Length); if (b != null) w.Write(b); }
        static byte[] Bytes(BinaryReader r) { int n = r.ReadInt32(); return n < 0 ? null : r.ReadBytes(n); }

        public static void Cargar()
        {
            try
            {
                byte[] b = null;
                for (int i = 0; File.Exists(Archivo) && b == null; i++)
                    try { b = File.ReadAllBytes(Archivo); }
                    catch (Exception e) { if (i < 15) { Thread.Sleep(100); continue; } Falla("leer", e); ajeno = true; return; }
                var l = new List<Copiado>();
                if (b != null)
                    try { l = Interpretar(Descifrar(b)); }
                    catch (Exception e) { Falla("descifrar", e); }          // dañado, o de otra cuenta: no se puede recuperar
                lock (llave)
                {
                    l.RemoveAll(c => cosas.Any(z => z.Huella == c.Huella) || c.Que == Copiado.Clase.Imagen && !File.Exists(DeFoto(c.Id)));
                    cosas.AddRange(l);
                    if (cosas.Count > 0) ultimo = Math.Max(ultimo, cosas.Max(c => c.Id));
                    var valen = new HashSet<string>(cosas.Select(c => DeFoto(c.Id)), StringComparer.OrdinalIgnoreCase);
                    foreach (string f in Directory.GetFiles(Carpeta)) if (!valen.Contains(f) && !f.Equals(Archivo, StringComparison.OrdinalIgnoreCase)) File.Delete(f);       // sueltas de un corte de luz
                }
                Vencer();
            }
            catch (Exception e) { Falla("cargar", e); }
        }

        static List<Copiado> Interpretar(byte[] b)
        {
            var l = new List<Copiado>();
            using (var r = new BinaryReader(new MemoryStream(b), Encoding.UTF8))
            {
                if (r.ReadInt32() != Version) return l;
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    var c = new Copiado { Id = r.ReadInt64(), Que = (Copiado.Clase)r.ReadInt32(), Huella = r.ReadString(), Cuando = new DateTime(r.ReadInt64(), DateTimeKind.Utc), Fijo = new DateTime(r.ReadInt64()), W = r.ReadInt32(), H = r.ReadInt32(), PesoFoto = r.ReadInt64() };
                    c.Texto = Encoding.Unicode.GetString(Bytes(r)); c.Html = Bytes(r); c.Rtf = Bytes(r); c.Mini = Bytes(r);
                    c.Rutas = new string[r.ReadInt32()];
                    for (int i = 0; i < c.Rutas.Length; i++) c.Rutas[i] = r.ReadString();
                    l.Add(c);
                }
            }
            Array.Clear(b, 0, b.Length);
            return l;
        }

        // Se escribe al lado y se cambia de una. Sin copia de respaldo: lo que borrás se borra.
        static void Escribir(string f, byte[] b)
        {
            string t = f + ".tmp";
            File.WriteAllBytes(t, Cifrar(b));
            if (File.Exists(f)) File.Replace(t, f, null); else File.Move(t, f);
        }

        [StructLayout(LayoutKind.Sequential)] struct Trozo { public int n; public IntPtr p; }
        [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CryptProtectData(ref Trozo de, string que, ref Trozo sal, IntPtr r, IntPtr v, int como, out Trozo a);
        [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CryptUnprotectData(ref Trozo de, IntPtr que, ref Trozo sal, IntPtr r, IntPtr v, int como, out Trozo a);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        static readonly byte[] sal_ = Encoding.ASCII.GetBytes("Orilla portapapeles");

        internal static byte[] Cifrar(byte[] b) { return Pasar(b, true); }
        internal static byte[] Descifrar(byte[] b) { return Pasar(b, false); }

        static byte[] Pasar(byte[] b, bool cifrar)
        {
            GCHandle x = GCHandle.Alloc(b, GCHandleType.Pinned), y = GCHandle.Alloc(sal_, GCHandleType.Pinned);
            var a = new Trozo();
            try
            {
                Trozo de = new Trozo { n = b.Length, p = x.AddrOfPinnedObject() }, sal = new Trozo { n = sal_.Length, p = y.AddrOfPinnedObject() };
                // 1: nunca muestra carteles
                if (!(cifrar ? CryptProtectData(ref de, null, ref sal, IntPtr.Zero, IntPtr.Zero, 1, out a) : CryptUnprotectData(ref de, IntPtr.Zero, ref sal, IntPtr.Zero, IntPtr.Zero, 1, out a))) throw new CryptographicException(Marshal.GetLastWin32Error());
                var r = new byte[a.n];
                Marshal.Copy(a.p, r, 0, a.n);
                if (!cifrar) Marshal.Copy(new byte[a.n], 0, a.p, a.n);          // no queda una copia legible suelta en la memoria
                return r;
            }
            finally { x.Free(); y.Free(); if (a.p != IntPtr.Zero) LocalFree(a.p); }
        }

        internal static void Olvidar() { lock (llave) { cosas = new List<Copiado>(); ajeno = false; } }       // para las pruebas
    }

    // ---------- quien coordina ----------

    public static class Portapapeles
    {
        [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr h);

        internal static Mesa Mesa;
        static Dispatcher hilo;                 // el que habla con el portapapeles: si un programa tarda en contestar, la barra ni se entera
        static HwndSource oreja;
        static bool escuchando, pendiente;
        static volatile bool prendido;
        static Timer limpieza;

        // Solo lo llama el programa de verdad: en las pruebas nunca se escucha el portapapeles de Windows.
        public static void Empezar(bool si)
        {
            if (hilo != null) return;
            var listo = new ManualResetEventSlim();
            var t = new Thread(delegate()
            {
                hilo = Dispatcher.CurrentDispatcher;
                listo.Set();
                try
                {
                    oreja = new HwndSource(new HwndSourceParameters("Shoreglass portapapeles") { WindowStyle = 0, ParentWindow = (IntPtr)(-3) });     // solo recibe mensajes, no se ve
                    oreja.AddHook(delegate(IntPtr h, int m, IntPtr w, IntPtr l, ref bool ok) { if (m == 0x31D) Copiaron(); return IntPtr.Zero; });
                    Mesa = new MesaDeWindows(oreja.Handle);
                }
                catch (Exception e) { Historial.Falla("empezar", e); return; }
                Historial.Cargar();
                Dispatcher.Run();
            }) { IsBackground = true, Name = "Portapapeles", Priority = ThreadPriority.BelowNormal };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            listo.Wait();
            limpieza = new Timer(delegate { Historial.Vencer(); }, null, TimeSpan.FromHours(6), TimeSpan.FromHours(6));
            if (Application.Current != null) Application.Current.Exit += delegate { Historial.GuardarYa(); };
            Prender(si);
        }

        // Apagado no escucha nada y Win+V vuelve a ser la de Windows. Lo que ya estaba guardado vence solo.
        public static void Prender(bool si)
        {
            if (hilo == null) return;
            prendido = si; TeclaWindows.ConPorta = si;
            if (!si) Cerrar();
            hilo.BeginInvoke((Action)delegate
            {
                if (oreja == null || escuchando == si) return;
                escuchando = si ? AddClipboardFormatListener(oreja.Handle) : !RemoveClipboardFormatListener(oreja.Handle);
                if (escuchando != si) Registro.Uso("portapapeles: Windows no dejó " + (si ? "escuchar" : "dejar de escuchar"));
            });
        }

        // Muchos programas copian en varios pasos: espera un instante y lee una sola vez.
        static void Copiaron()
        {
            if (pendiente) return;
            pendiente = true;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            t.Tick += delegate { t.Stop(); pendiente = false; if (prendido) Anotar(); };
            t.Start();
        }

        static readonly object cuarto = new object();

        internal static Task Anotar()
        {
            try
            {
                byte[] foto; bool png;
                var c = Lector.Leer(Mesa, out foto, out png);
                if (c == null) return Task.FromResult(0);
                if (foto == null) { Historial.Sumar(c); return Task.FromResult(0); }
                // Comprimir una captura grande tarda: aparte, y de a una.
                return Task.Run(delegate { try { lock (cuarto) if (Lector.Revelar(c, foto, png)) Historial.Sumar(c); } catch (Exception e) { Historial.Falla("leer una imagen", e); } });
            }
            catch (Exception e) { Historial.Falla("leer lo copiado", e); return Task.FromResult(0); }
        }

        // ---------- el panel ----------

        static PanelPorta panel;
        static IntPtr destino;                  // la ventana donde estabas
        internal static bool Abierto { get { return panel != null; } }
        internal static PanelPorta Panel { get { return panel; } }

        // Win+V: abre, y si ya estaba abierto lo cierra.
        public static void Tocar(Jefe j)
        {
            if (panel != null) { Cerrar(); return; }
            var r = System.Diagnostics.Stopwatch.StartNew();
            Historial.Vencer();
            IntPtr v = Nativo.LeerFrente();
            destino = Nativo.DeOtroPrograma(v) ? v : j.Activa;
            Rectangulo donde = DondeEscribo.Buscar(v);
            j.CerrarPaneles();
            var m = j.Barras.OrderBy(b => Lejos(b.Monitor.Total, donde)).FirstOrDefault();
            if (m == null) return;
            var p = panel = new PanelPorta(m.Monitor, donde, m.Reserva);
            p.Closing += delegate { if (panel == p) panel = null; };
            p.Show();
            p.Dispatcher.BeginInvoke((Action)delegate { Registro.Uso("abrió el portapapeles", r.Elapsed.TotalMilliseconds); }, DispatcherPriority.Loaded);
        }

// Cero si está en ese monitor. Si cae en un hueco entre pantallas, vale la más cercana.
        static long Lejos(Rectangulo m, Rectangulo r)
        {
            long y = (r.Arr + r.Aba) / 2, x = r.Izq, a = Math.Max(0, Math.Max(m.Izq - x, x - m.Der + 1)), b = Math.Max(0, Math.Max(m.Arr - y, y - m.Aba + 1));
            return a * a + b * b;
        }

        public static void Cerrar() { var p = panel; if (p != null) p.Close(); }

        // La llama Jefe con el mouse, mientras está abierto.
        public static void Vigilar(Punto? clic) { var p = panel; if (p != null && (clic != null && !p.Contiene(clic.Value) || p.PerdioElFoco || !p.IsActive && Nativo.Apretada(0x1B))) p.Close(); }

        // ---------- pegar ----------

        // Se pueden reemplazar para probar sin tocar la PC.
        internal static Func<IntPtr, bool> Enfocar = delegate(IntPtr h) { return Nativo.SetForegroundWindow(h); };
        internal static Action Teclear = CtrlV;
        internal static Func<Func<bool>, Task<bool>> EnSuHilo = delegate(Func<bool> f) { return hilo.InvokeAsync(f).Task; };
        internal static string Quedo = "";      // cómo terminó lo último, para las pruebas

        public static async void Pegar(Copiado c)
        {
            IntPtr h = destino;
            try
            {
                if (h != IntPtr.Zero) Enfocar(h);               // ya mismo, mientras Shoreglass es la de adelante: después Windows no la deja
                Cerrar();
                bool ok = await EnSuHilo(delegate { try { return Lector.Escribir(Mesa, c); } catch (Exception e) { Historial.Falla("copiar", e); return false; } });
                if (!ok) { Quedo = "no se pudo copiar"; Registro.Uso("portapapeles: no se pudo copiar"); return; }
                Historial.Subir(c);
                // Pega recién cuando tu ventana está adelante y soltaste las teclas. Si no se da, no escribe en ningún lado: queda copiado.
                for (int i = 0; i < 90; i++)
                {
                    if (h != IntPtr.Zero && Nativo.LeerFrente() == h && !manos.Any(Nativo.Apretada)) { await Task.Delay(25); if (Nativo.LeerFrente() != h) break; Teclear(); Quedo = "pegado"; Registro.Uso("pegó del portapapeles"); return; }
                    if (i == 15 && h != IntPtr.Zero && Nativo.LeerFrente() != h) Enfocar(h);
                    await Task.Delay(10);
                }
                Quedo = "copiado sin pegar"; Registro.Uso("portapapeles: quedó copiado sin pegar");
            }
            catch (Exception e) { Historial.Falla("pegar", e); }
        }

        static readonly int[] manos = { 0x5B, 0x5C, 0x10, 0x11, 0x12, 0x0D };       // Windows, Mayúsculas, Ctrl, Alt y Enter

        [StructLayout(LayoutKind.Sequential)] struct Tecla_ { public int tipo, nada; public ushort vk, scan; public uint f, t; public IntPtr e; public long relleno; }
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, Tecla_[] t, int cb);
        [DllImport("user32.dll")] static extern uint MapVirtualKeyW(uint k, uint como);

        // Las cuatro de una, para que no se mezcle lo que estés tocando.
        static void CtrlV()
        {
            var l = new[] { Una(0x11, 0), Una(0x56, 0), Una(0x56, 2), Una(0x11, 2) };
            if (SendInput(4, l, Marshal.SizeOf(typeof(Tecla_))) != 4) Registro.Uso("portapapeles: Windows no dejó pegar");
        }

        static Tecla_ Una(ushort k, uint f) { return new Tecla_ { tipo = 1, vk = k, scan = (ushort)MapVirtualKeyW(k, 0), f = f }; }
        internal static int LargoDeTecla { get { return Marshal.SizeOf(typeof(Tecla_)); } }
    }

    // ---------- dónde está el cursor de texto ----------

    public static class DondeEscribo
    {
        [StructLayout(LayoutKind.Sequential)] struct InfoHilo { public int cb, f; public IntPtr activa, foco, captura, menu, mover, cursor; public Rectangulo r; }
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint hilo, ref InfoHilo i);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Punto p);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint como);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr h, int que, out uint x, out uint y);
        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h, uint que, ref Guid i, [MarshalAs(UnmanagedType.Interface)] out IAcceso o);

        // Solo se usa la última: las demás están para que quede en su lugar.
        [ComImport, Guid("618736e0-3c3d-11cf-810c-00aa00389b71"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface IAcceso
        {
            void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9(); void _10(); void _11(); void _12(); void _13(); void _14(); void _15();
            [PreserveSig] int Lugar(out int x, out int y, out int an, out int al, [MarshalAs(UnmanagedType.Struct)] object cual);
        }

        internal static Func<IntPtr, Rectangulo?> Cursor = Leer;

        // Un rectángulo en píxeles de pantalla: el cursor de texto o, si no se sabe, el punto donde está el mouse.
        public static Rectangulo Buscar(IntPtr v)
        {
            Rectangulo? r = null;
            try { r = v == IntPtr.Zero ? null : Cursor(v); } catch (Exception e) { Historial.Falla("buscar el cursor", e); }
            if (r != null) return r.Value;
            Punto p = Nativo.LeerMouse();
            return new Rectangulo { Izq = p.X, Der = p.X, Arr = p.Y, Aba = p.Y };
        }

        static Rectangulo? Leer(IntPtr v)
        {
            uint pid;
            var i = new InfoHilo();
            i.cb = Marshal.SizeOf(i);
            if (!GetGUIThreadInfo(Nativo.GetWindowThreadProcessId(v, out pid), ref i)) return null;
            Rectangulo? r = null;
            if (i.cursor != IntPtr.Zero && i.r.Alto > 0)
            {
                // Viene en las medidas de esa ventana: si Windows la está agrandando, hay que llevarlo a píxeles de verdad.
                double k = 1;
                try { uint x, y, w = GetDpiForWindow(i.cursor); if (w > 0 && GetDpiForMonitor(MonitorFromWindow(i.cursor, 2), 0, out x, out y) == 0) k = (double)x / w; } catch (EntryPointNotFoundException) { }
                var o = new Punto();
                if (ClientToScreen(i.cursor, ref o)) r = new Rectangulo { Izq = o.X + (int)(i.r.Izq * k), Der = o.X + (int)(i.r.Der * k), Arr = o.Y + (int)(i.r.Arr * k), Aba = o.Y + (int)(i.r.Aba * k) };
            }
            else if (i.foco != IntPtr.Zero)
            {
                // Chrome y los programas hechos con él lo dicen por otra vía. Si no contesta enseguida, vale el mouse.
                IntPtr f = i.foco;
                var t = Task.Run(delegate { return PorAcceso(f); });
                if (t.Wait(70)) r = t.Result;
            }
            Rectangulo z;
            if (r == null || !Nativo.GetWindowRect(v, out z)) return null;
            // Un cursor afuera de su ventana es un dato viejo.
            return r.Value.Izq < z.Izq || r.Value.Izq > z.Der || r.Value.Aba < z.Arr || r.Value.Arr > z.Aba ? null : r;
        }

        static Rectangulo? PorAcceso(IntPtr h)
        {
            IAcceso a = null;
            try
            {
                Guid g = typeof(IAcceso).GUID;
                int x, y, an, al;
                if (AccessibleObjectFromWindow(h, 0xFFFFFFF8, ref g, out a) != 0 || a == null || a.Lugar(out x, out y, out an, out al, 0) != 0 || al <= 0 || al > 400) return null;
                return new Rectangulo { Izq = x, Der = x + an, Arr = y, Aba = y + al };
            }
            catch { return null; }
            finally { if (a != null) Marshal.ReleaseComObject(a); }
        }
    }
}
