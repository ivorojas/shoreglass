using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Administrador = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Sesion = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Estado = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Shoreglass
{
    // Para poder esperar con await lo que Windows hace aparte. El de .NET pide un archivo que esta PC no trae.
    static class Puente
    {
        public static Task<T> Tarea<T>(this IAsyncOperation<T> o)
        {
            var t = new TaskCompletionSource<T>();
            o.Completed = delegate(IAsyncOperation<T> x, AsyncStatus e)
            {
                try
                {
                    if (e == AsyncStatus.Completed) t.TrySetResult(x.GetResults());
                    else if (e == AsyncStatus.Canceled) t.TrySetCanceled();
                    else t.TrySetException(x.ErrorCode ?? new Exception("Windows no contestó"));
                }
                catch (Exception f) { t.TrySetException(f); }
            };
            return t.Task;
        }
    }

    // Lo que está sonando. No cambia después de armado: cada novedad trae uno nuevo.
    public class Tema
    {
        public string Titulo = "", Artista = "", App = "";       // App: qué programa lo reproduce
        public BitmapSource Tapa;
        public bool Sonando, Anterior, Siguiente, Pausa;
        public DateTime Sono = DateTime.MinValue;                 // de las otras: la última vez que se la vio sonando
        internal Action Tocar;                                    // de las otras: pausa o sigue
    }

    // Música y videos de cualquier programa, con los avisos de Windows (sin preguntar en bucle).
    public static class Musica
    {
        public static volatile Tema Actual;             // null: no hay nada
        public static volatile List<Tema> Otras = new List<Tema>();       // lo demás que suena al mismo tiempo
        public static event Action Cambio;              // llega desde otro hilo

        // Se puede reemplazar para probar sin tocar la música: -1 anterior, 0 pausa o sigue, 1 siguiente.
        internal static Action<int> Mandar = MandarAWindows;

        public static void Anterior() { Mandar(-1); }
        public static void Pausa() { Mandar(0); }
        public static void Siguiente() { Mandar(1); }

        static int empezo;

        public static void Empezar()
        {
            if (Interlocked.Exchange(ref empezo, 1) == 1) return;
            Task.Run(async delegate { try { await Arrancar(); } catch (Exception e) { Registro.Error(e); } });
        }

        internal static void Fijar(Tema t, List<Tema> otras = null)
        {
            Actual = t; Otras = otras ?? new List<Tema>();
            var c = Cambio;
            if (c != null) c();
        }

        static Administrador jefe;
        static readonly object llave = new object();
        static List<Sesion> oidas = new List<Sesion>();
        static readonly TypedEventHandler<Sesion, MediaPropertiesChangedEventArgs> alCambiarTema = delegate { Interlocked.Increment(ref version); Pedir(); };
        static readonly TypedEventHandler<Sesion, PlaybackInfoChangedEventArgs> alCambiarEstado = delegate { Pedir(); };

        static async Task Arrancar()
        {
            jefe = await Con(Administrador.RequestAsync());
            if (jefe == null) return;
            jefe.SessionsChanged += delegate { Escuchar(); Pedir(); };
            jefe.CurrentSessionChanged += delegate { Pedir(); };
            Escuchar();
            Pedir();
        }

        // Hay programas que nunca contestan: a los 3 segundos se sigue sin ellos.
        static async Task<T> Con<T>(IAsyncOperation<T> o) where T : class
        {
            var t = o.Tarea();
            if (await Task.WhenAny(t, Task.Delay(3000)) == t) return await t;
            var nada = t.ContinueWith(delegate(Task<T> x) { var e = x.Exception; });
            return null;
        }

        static void Escuchar()
        {
            try
            {
                lock (llave)
                {
                    foreach (var s in oidas) try { s.MediaPropertiesChanged -= alCambiarTema; s.PlaybackInfoChanged -= alCambiarEstado; } catch { }
                    oidas = jefe.GetSessions().ToList();
                    foreach (var s in oidas) { s.MediaPropertiesChanged += alCambiarTema; s.PlaybackInfoChanged += alCambiarEstado; }
                }
            }
            catch (Exception e) { Registro.Error(e); }
        }

        static int pedidos, andando, version;

        // Los avisos llegan de a varios: se juntan y se lee una sola vez, de a uno.
        static void Pedir()
        {
            Interlocked.Increment(ref pedidos);
            if (Interlocked.CompareExchange(ref andando, 1, 0) == 0) Task.Run((Func<Task>)Leer);
        }

        static async Task Leer()
        {
            int visto = 0;
            try
            {
                do
                {
                    await Task.Delay(120);
                    visto = Volatile.Read(ref pedidos);
                    var t = await Armar();
                    if (t == null && Actual != null) { await Task.Delay(700); t = await Armar(); }      // entre tema y tema algunos desaparecen un instante
                    var a = Actual;
                    if (t == null ? a != null : a == null || a.Titulo != t.Titulo || a.Artista != t.Artista || a.Tapa != t.Tapa || a.Sonando != t.Sonando || a.Anterior != t.Anterior || a.Siguiente != t.Siguiente || a.Pausa != t.Pausa) Fijar(t, t == null ? null : Otras.Where(z => z.App != t.App).ToList());
                    var otras = t == null ? new List<Tema>() : await ArmarOtras();            // aparte: si una de las otras no contesta, la principal no espera
                    if (Firma(otras) != Firma(Otras)) Fijar(t, otras);
                }
                while (visto != Volatile.Read(ref pedidos));
            }
            catch (Exception e) { Registro.Error(e); }
            Volatile.Write(ref andando, 0);
            if (visto != Volatile.Read(ref pedidos) && Interlocked.CompareExchange(ref andando, 1, 0) == 0) { var nada = Task.Run((Func<Task>)Leer); }
        }

        static volatile Sesion elegida;
        static string deQuien = "";

        static Estado Como(Sesion s) { try { return s.GetPlaybackInfo().PlaybackStatus; } catch { return Estado.Closed; } }

        // Manda la que suena. Si se pausa, sigue siendo esa hasta que suene otra.
        static Sesion Elegir()
        {
            var actual = jefe.GetCurrentSession();
            var todas = jefe.GetSessions().ToList();
            var misma = todas.FirstOrDefault(s => s.SourceAppUserModelId == deQuien);
            foreach (var s in new[] { actual, misma }.Concat(todas)) if (s != null && Como(s) == Estado.Playing) return s;
            foreach (var s in new[] { misma, actual }) if (s != null && (Como(s) == Estado.Paused || Como(s) == Estado.Changing)) return s;
            return null;
        }

        static string leido;
        static int versionLeida = -1;
        static Tema ficha;

        static async Task<Tema> Armar()
        {
            var s = Elegir();
            if (s == null) { elegida = null; ficha = null; leido = null; return null; }
            string quien = s.SourceAppUserModelId;
            int v = Volatile.Read(ref version);
            if (ficha == null || leido != quien || versionLeida != v)            // pausar o seguir no vuelve a leer la tapa
            {
                var p = await Con(s.TryGetMediaPropertiesAsync());
                var f = new Tema();
                if (p != null)
                {
                    f.Titulo = (p.Title ?? "").Trim();
                    f.Artista = (p.Artist ?? "").Trim();
                    if (f.Artista == "") f.Artista = (p.AlbumArtist ?? "").Trim();
                    if (p.Thumbnail != null) f.Tapa = await LeerTapa(p.Thumbnail);
                }
                ficha = f; leido = quien; versionLeida = v;
            }
            var c = s.GetPlaybackInfo().Controls;
            deQuien = quien; elegida = s;
            return new Tema
            {
                App = quien ?? "",
                Titulo = ficha.Titulo == "" ? Tr.E("Sin título", "Untitled") : ficha.Titulo, Artista = ficha.Artista, Tapa = ficha.Tapa, Sonando = Como(s) == Estado.Playing,
                Anterior = c.IsPreviousEnabled, Siguiente = c.IsNextEnabled, Pausa = c.IsPlayPauseToggleEnabled || c.IsPauseEnabled || c.IsPlayEnabled
            };
        }

        // Lo que suena además de la principal: dos videos, música y una llamada con sonido... Va el nombre y el botón, sin la tapa.
        static readonly Dictionary<string, DateTime> sonaron = new Dictionary<string, DateTime>();

        static async Task<List<Tema>> ArmarOtras()
        {
            var l = new List<Tema>();
            var principal = elegida; string esa = deQuien;
            foreach (var s in jefe.GetSessions().ToList())
            {
                string quien = s.SourceAppUserModelId ?? "";
                bool suena = Como(s) == Estado.Playing;
                if (suena) sonaron[quien] = DateTime.Now;
                DateTime ultima;
                if (principal != null && quien == esa || !sonaron.TryGetValue(quien, out ultima) || (DateTime.Now - ultima).TotalSeconds > 30 || l.Count == 3) continue;
                Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties p = null;
                try { p = await Con(s.TryGetMediaPropertiesAsync()); } catch { }          // hay programas que no se dejan leer: que no arrastren a los demás
                if (p == null) continue;
                var c = s.GetPlaybackInfo().Controls;
                var de = s;
                l.Add(new Tema { App = quien, Titulo = (p.Title ?? "").Trim() == "" ? Tr.E("Sin título", "Untitled") : p.Title.Trim(), Artista = (p.Artist ?? "").Trim(), Sonando = suena, Sono = ultima, Pausa = c.IsPlayPauseToggleEnabled || c.IsPauseEnabled || c.IsPlayEnabled, Tocar = delegate { try { var nada = de.TryTogglePlayPauseAsync(); } catch (Exception e) { Registro.Error(e); } } });
            }
            return l;
        }

        static string Firma(List<Tema> l) { return string.Join("|", l.Select(z => z.App + z.Titulo + z.Artista + z.Sonando)); }

        static byte[] bytes;
        static BitmapSource tapa;

        static async Task<BitmapSource> LeerTapa(Windows.Storage.Streams.IRandomAccessStreamReference r)
        {
            try
            {
                var a = await Con(r.OpenReadAsync());
                if (a == null) return null;
                byte[] b;
                if (a.Size == 0 || a.Size > 12000000) { a.Dispose(); return null; }
                using (var lector = new Windows.Storage.Streams.DataReader(a))              // al cerrarse cierra también lo que lee
                {
                    var carga = lector.LoadAsync((uint)a.Size).Tarea();
                    if (await Task.WhenAny(carga, Task.Delay(3000)) != carga) return null;
                    b = new byte[await carga];
                    lector.ReadBytes(b);
                }
                if (bytes != null && tapa != null && b.Length == bytes.Length && b.SequenceEqual(bytes)) return tapa;
                BitmapSource t = null;
                // En un hilo propio que se cierra bien: WPF deja cosas abiertas en cada hilo que toca una imagen.
                var h = new Thread(delegate()
                {
                    try { t = Cuadrada(b); } catch { }          // hay programas que mandan tapas rotas
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }) { IsBackground = true, Name = "Tapa" };
                h.SetApartmentState(ApartmentState.STA);
                h.Start();
                h.Join(4000);
                bytes = b; tapa = t;
                return t;
            }
            catch (Exception e) { Registro.Error(e); return null; }
        }

        // Recorta el centro y la deja de 170 píxeles como mucho: alcanza para cualquier pantalla y ocupa poco.
        internal static BitmapSource Cuadrada(byte[] b)
        {
            var d = BitmapDecoder.Create(new MemoryStream(b), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BitmapSource s = d.Frames[0];
            int l = Math.Min(s.PixelWidth, s.PixelHeight);
            if (l < 1) return null;
            s = new CroppedBitmap(s, new Int32Rect((s.PixelWidth - l) / 2, (s.PixelHeight - l) / 2, l, l));
            if (l > 170) s = new TransformedBitmap(s, new ScaleTransform(170.0 / l, 170.0 / l));
            s = new FormatConvertedBitmap(s, PixelFormats.Pbgra32, null, 0);
            var px = new int[s.PixelWidth * s.PixelHeight];
            s.CopyPixels(px, s.PixelWidth * 4, 0);
            var r = BitmapSource.Create(s.PixelWidth, s.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, px, s.PixelWidth * 4);
            r.Freeze();
            return r;
        }

        // Por dónde va, en segundos. Falso si ese programa no lo dice (los vivos, por ejemplo).
        internal delegate bool Lugar_(out double donde, out double dura);
        internal static Lugar_ Donde = delegate(out double donde, out double dura)
        {
            donde = dura = 0;
            var s = elegida;
            if (s == null) return false;
            try
            {
                var t = s.GetTimelineProperties();
                dura = (t.EndTime - t.StartTime).TotalSeconds;
                if (dura < 1 || dura > 86400) return false;
                donde = (t.Position - t.StartTime).TotalSeconds;
                double hace = (DateTimeOffset.Now - t.LastUpdatedTime).TotalSeconds;            // Windows avisa cada tanto: en el medio se calcula
                if (Como(s) == Estado.Playing && hace > 0 && hace < 86400) donde += hace;
                donde = Math.Max(0, Math.Min(dura, donde));
                return true;
            }
            catch { return false; }
        };

        static void MandarAWindows(int que)
        {
            var s = elegida;
            if (s == null) return;
            Task.Run(async delegate
            {
                try
                {
                    if (que < 0) await s.TrySkipPreviousAsync().Tarea();
                    else if (que > 0) await s.TrySkipNextAsync().Tarea();
                    else await s.TryTogglePlayPauseAsync().Tarea();
                }
                catch (Exception e) { Registro.Error(e); }
                Pedir();
            });
        }
    }
}
