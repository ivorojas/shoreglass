using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Shoreglass
{
    // Un timer, uno solo por vez.
    public static class Cuenta
    {
        static DateTime fin;
        static TimeSpan quedaba;
        public static bool Hay { get; private set; }
        public static bool Pausada { get; private set; }
        internal static Func<DateTime> Ahora = delegate { return DateTime.Now; };

        public static TimeSpan Queda { get { if (!Hay) return TimeSpan.Zero; var q = Pausada ? quedaba : fin - Ahora(); return q < TimeSpan.Zero ? TimeSpan.Zero : q; } }
        public static bool Lista { get { return Hay && !Pausada && fin <= Ahora(); } }

        public static void Poner(int minutos) { fin = Ahora().AddMinutes(minutos); Hay = true; Pausada = false; }
        public static void Sumar(int minutos) { if (!Hay) Poner(minutos); else if (Pausada) quedaba += TimeSpan.FromMinutes(minutos); else fin = fin.AddMinutes(minutos); }
        public static void Pausar() { if (!Hay) return; if (Pausada) { fin = Ahora() + quedaba; Pausada = false; } else { quedaba = Queda; Pausada = true; } }
        public static void Sacar() { Hay = Pausada = false; }
        public static string Texto { get { var q = Queda + TimeSpan.FromMilliseconds(Pausada ? 0 : 999); return (q.TotalHours >= 1 ? (int)q.TotalHours + ":" + q.Minutes.ToString("00") : q.Minutes.ToString()) + ":" + q.Seconds.ToString("00"); } }
    }

    // La isla: una pieza de vidrio arriba al medio, solo cuando hay algo que contar.
    // Ahí arriba están las pestañas del navegador, así que en reposo es apenas una rayita pegada al borde. Se abre con algo nuevo o al acercar el mouse.
    public class Isla : Window
    {
        public enum Modo { Nada, Rayita, Chica, Aviso, Grande }

        const double Ancho = 460, Alto = 600, Aire = 40, Techo = 8, AnRaya = 86;
        readonly NucleoIsla jefe;
        public readonly Pantalla Pant;
        readonly double k, e = Nativo.Escala;
        readonly int px, py, pw, ph;                    // la ventana, en píxeles
        IntPtr mango;

        readonly Image vidrio = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false, Opacity = 0 };
        readonly Border raya = new Border { Width = AnRaya, Height = 5, CornerRadius = new CornerRadius(0, 0, 2.5, 2.5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Opacity = 0 };
        readonly Border cuerpo = new Border { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), ClipToBounds = true };
        readonly Grid adentro = new Grid();
        FrameworkElement contenido;

        public Modo Es { get; private set; }
        double an = AnRaya, al = 5, va, vl, metaAn = AnRaya, metaAl = 5, luz, metaLuz;       // tamaño y cuánto se ve el vidrio
        bool animando, cerrada, tapada;
        Fondo fondo;
        bool sacando;                                   // se está sacando la foto de atrás
        DateTime foto, hasta = DateTime.MinValue, entro = DateTime.MinValue;
        bool encima, soltando, afuera;                  // soltando: traés un archivo. afuera: te estás llevando uno de acá
        TimeSpan antes;

        // Se pueden reemplazar para probar.
        internal static Func<bool> HayArrastre = delegate { IntPtr h = Nativo.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "SysDragImage", null); return h != IntPtr.Zero && Nativo.IsWindowVisible(h); };
        internal static Func<string> QuienEscucha = delegate { return Sonido.QuienEscucha(); };
        internal static Func<string> Adelante = delegate { uint pid; string exe, id; Nativo.GetWindowThreadProcessId(Nativo.GetForegroundWindow(), out pid); Nativo.Proceso(pid, out exe, out id); return System.IO.Path.GetFileNameWithoutExtension(exe).ToLowerInvariant(); };
        internal static Func<List<Aviso>> LeerAvisos = Avisos.Lista;
        // Jugando, el cursor suele estar escondido y puede quedar en cualquier lado: ahí hay que insistir más para que no salte sola.
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Flecha { public int Mide, Como; public IntPtr Cual; public Punto Donde; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetCursorInfo(ref Flecha f);
        internal static Func<bool> Cursor_ = delegate { var f = new Flecha { Mide = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Flecha)) }; return !GetCursorInfo(ref f) || (f.Como & 1) != 0; };
        bool Llamable { get { return HayMusica || HayMic || Cuenta.Hay || archivos.Count > 0; } }
        DateTime desdeEncima = DateTime.MinValue;
        bool llamada;                                  // la abriste vos con algo en pantalla completa
        internal static int EsperaJuego = 600, EsperaBorde = 85, EsperaTema = 2500, EsperaMic = 12;

        public Isla(NucleoIsla j, Pantalla p)
        {
            jefe = j; Pant = p; k = p.Factor;
            pw = (int)Math.Round((Ancho + Aire * 2) * k); ph = (int)Math.Round((Alto + Aire + Techo) * k);
            px = p.Total.Izq + (p.Total.Ancho - pw) / 2; py = p.Total.Arr;
            Title = "Isla";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; WindowStartupLocation = WindowStartupLocation.Manual;
            FontFamily = Ui.Letra;
            Width = pw / e; Height = ph / e; Left = Lejos / e; Top = Lejos / e;
            Resources.MergedDictionaries.Add(Ui.r);
            cuerpo.Child = adentro;
            cuerpo.AllowDrop = true;
            cuerpo.DragEnter += Arrastran; cuerpo.DragOver += Arrastran; cuerpo.Drop += Soltaron;
            var escena = new Grid { LayoutTransform = new ScaleTransform(k / e, k / e), Width = Ancho + Aire * 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            escena.Children.Add(raya); escena.Children.Add(cuerpo);
            var todo = new Grid();
            todo.Children.Add(vidrio); todo.Children.Add(escena);
            Content = todo;
            SourceInitialized += delegate
            {
                mango = Ui.SinFoco(this, delegate { if (!cerrada) { Ubicar(Es != Modo.Nada); Rehacer(); } }, delegate { return new[] { pw, ph }; });
                Atravesar(true);
            };
            Musica.Cambio += AlMusica; Avisos.Cambio += AlAviso; Comun += AlComun; Sacado += AlSacar; Apps.IconoListo += AlIcono;
            Closed += delegate { cerrada = true; Frenar(); Comun -= AlComun; Sacado -= AlSacar; Musica.Cambio -= AlMusica; Avisos.Cambio -= AlAviso; Apps.IconoListo -= AlIcono; CompositionTarget.Rendering -= Cuadro; };
            visto = Nuevo();
            tema = Musica.Actual;                       // lo que ya venía sonando no se anuncia, pero está
            if (tema != null) titulo = tema.Titulo + "|" + tema.Artista;
            Loaded += delegate { Decidir(); };
        }

        const int Lejos = 30000;

        // Lo que responde a tu mano va antes que todo lo demás.
        void Ya(Action a) { Dispatcher.BeginInvoke((Action)delegate { if (!cerrada) Ui.Probar(a); }, DispatcherPriority.Normal); }

        void Hilo(Action a) { Dispatcher.BeginInvoke((Action)delegate { if (!cerrada) Ui.Probar(a); }, DispatcherPriority.Background); }

        // ---------- qué hay para mostrar ----------

        Tema tema;
        string titulo = "";
        DateTime desdePausa = DateTime.MinValue, ultimaMusica = DateTime.MinValue;
        int vueltaTema;

        // Lo que quedó en pausa se muestra un rato, y con un juego adelante un poco más, por si querés seguirla. Un video de hace horas no le importa a nadie.
        bool HayMusica { get { return tema != null && (tema.Sonando || (DateTime.Now - desdePausa).TotalSeconds < (tapada ? 1800 : 30)); } }
        bool Suena { get { return tema != null && tema.Sonando; } }

        void AlMusica() { Hilo(CambioMusica); }

        void CambioMusica()
        {
            var t = Musica.Actual;
            bool sonaba = tema != null && tema.Sonando;
            tema = t;
            if (sonaba && (t == null || !t.Sonando)) desdePausa = DateTime.Now;
            string cual = t == null ? "" : t.Titulo + "|" + t.Artista;
            if (t != null && t.Sonando && cual != titulo)
            {
                titulo = cual;
                // Los videos cortos cambian a cada rato, y si estás mirando ese programa ya lo sabés: solo aviso de un tema que se queda, y de tanto en tanto.
                int esta = ++vueltaTema;
                Task.Delay(EsperaTema).ContinueWith(delegate
                {
                    Hilo(delegate
                    {
                        if (esta != vueltaTema || tema == null || !tema.Sonando || (DateTime.Now - ultimaMusica).TotalSeconds < 15) return;
                        string a = Adelante();
                        if (a != "" && tema.App.ToLowerInvariant().Contains(a)) return;
                        ultimaMusica = DateTime.Now;
                        Asomar(4000);
                    });
                });
            }
            Rehacer(); Decidir();
        }

        Aviso aviso;
        long visto;
        static long sonado;                          // sale en todos los monitores, pero suena una vez
        int mas;
        string fin;                                  // el cartel de un timer que terminó

        static long Nuevo() { var l = LeerAvisos(); return l.Count == 0 ? DateTime.UtcNow.ToFileTimeUtc() : Math.Max(l.Max(a => a.Llego), DateTime.UtcNow.ToFileTimeUtc()); }

        void AlAviso() { Hilo(LlegoAviso); }

        internal void LlegoAviso()
        {
            var l = LeerAvisos().Where(a => a.Llego > visto).ToList();
            if (l.Count == 0) return;
            visto = l.Max(a => a.Llego);
            bool calla = Silencio.Prendido == true, solo = calla && Silencio.Solo();
            if (calla && !solo) return;                             // en No molestar los avisos quedan en la lista, y todo lo demás sigue
            long recien = DateTime.UtcNow.AddSeconds(-15).ToFileTimeUtc();
            l.RemoveAll(a => a.Llego < recien);
            if (l.RemoveAll(a => a.Escena == "incomingCall" || a.Escena == "alarm" || a.Escena == "reminder") > 0) Carteles.Dejar();       // atender o posponer se hace en el de Windows
            if (l.Count == 0 || !Recibe) return;
            llamada = tapada;                                       // con un juego en pantalla completa también sale, un ratito y sin sacarte de él
            Carteles.Mostrado();
            if (solo && l.Any(a => !a.Callado) && sonado < visto) Carteles.Sonar();       // acá Windows no suena; si no, el sonido lo hace él
            sonado = visto;
            mas = Es == Modo.Aviso && aviso != null ? mas + l.Count : l.Count - 1;
            aviso = l.OrderByDescending(a => a.Llego).First(); fin = null;
            hasta = DateTime.Now.AddMilliseconds(5500);
            Ir(Modo.Aviso, true);
        }

        // Lo que guardaste y quién usa el micrófono es lo mismo en todos los monitores.
        static event Action Comun;
        static void Contar() { var c = Comun; if (c != null) c(); }
        // Un aviso sale en todos los monitores: si lo sacás en uno, se va de todos.
        static event Action<Isla> Sacado;
        void Sacar_() { var c = Sacado; if (Es == Modo.Aviso && c != null) c(this); }
        void AlSacar(Isla de) { if (de == this || Es != Modo.Aviso) return; encima = false; hasta = DateTime.MinValue; Decidir(); }

        void AlComun() { Rehacer(); Decidir(); }

        static string mic = "";
        static DateTime micDesde;
        bool HayMic { get { return mic != "" && (DateTime.Now - micDesde).TotalSeconds >= EsperaMic; } }

        static readonly List<string> archivos = new List<string>();

        // Cada segundo.
        internal bool? Tapar = null;
        internal static bool? Fingida = null;                 // para las pruebas

        void Terminar()
        {
            aviso = null; mas = 0; fin = Tr.E("Se terminó el timer", "Timer finished"); llamada = tapada;
            hasta = DateTime.Now.AddMilliseconds(12000);
            Ir(Modo.Aviso, true);
        }

        public void Tic(bool completa)
        {
            completa = Tapar ?? Fingida ?? completa;
            if (completa != tapada) { tapada = completa; if (tapada && Es == Modo.Aviso) llamada = true; else if (tapada) { encima = false; hasta = DateTime.MinValue; } Decidir(); }
            if (Cuenta.Lista)
            {
                Cuenta.Sacar();
                Timbre.Sonar();
                Task.Delay(900).ContinueWith(delegate { Timbre.Sonar(); });
                foreach (var i in jefe.Islas) if (i.Recibe) i.Terminar();
            }
            if (DateTime.Now.Second % 4 == 0 && jefe.Isla == this) MirarMic();
            if (alTic != null) alTic();
            Decidir();
        }

        // Quiénes usan el micrófono, menos los que elegiste no ver (un dictado, por ejemplo, lo prende todo el tiempo). Se saca solo a ese: los demás quedan.
        void MirarMic()
        {
            Task.Run(delegate
            {
                string q = string.Join(Tr.E(" y ", " and "), QuienEscucha().Split('\n').Where(x => x != "" && !Sonido.SinAviso.Any(z => x.IndexOf(z, StringComparison.OrdinalIgnoreCase) >= 0)));
                Hilo(delegate { if (q == mic) return; mic = q; micDesde = DateTime.Now; Contar(); });
            });
        }

        Action alTic;                                // lo que hay que ir cambiando en lo que se está viendo

        // ---------- cuándo se ve ----------

        public void Asomar(int ms)
        {
            if (tapada || Es == Modo.Grande || Es == Modo.Aviso) return;
            var h = DateTime.Now.AddMilliseconds(ms);
            if (h > hasta) hasta = h;
            Ir(Modo.Chica);
        }

        // Si llega un aviso ahora, lo muestra la isla.
        internal bool Recibe { get { return !cerrada && !soltando && !afuera && Es != Modo.Grande; } }

        bool Algo { get { return HayMusica || Cuenta.Hay || HayMic || archivos.Count > 0; } }

        void Decidir()
        {
            if (cerrada) return;
            Colorear();
            bool vale = encima || DateTime.Now < hasta;
            if (tapada)
            {
                // Con un juego en pantalla completa no se dibuja nada encima, salvo que la llames llevando el mouse arriba.
                soltando = false;
                if (!llamada || !vale || Es < Modo.Chica) { llamada = false; aviso = null; fin = null; mas = 0; Ir(Modo.Nada); }
                return;
            }
            llamada = false;
            if (soltando || afuera) { Ir(Modo.Grande); return; }
            if (Es == Modo.Grande && vale) return;
            if (Es == Modo.Aviso && vale) return;
            if (Es == Modo.Chica && vale && Algo) return;
            if (Es == Modo.Aviso) { aviso = null; fin = null; mas = 0; }
            Ir(Algo ? Modo.Rayita : Modo.Nada);
        }

        // Verde: están usando el micrófono. Naranja: hay un timer. Azul: guardaste archivos. Blanca: música.
        void Colorear()
        {
            Color c = HayMic ? Color.FromRgb(92, 214, 128) : Cuenta.Hay ? Color.FromRgb(255, 176, 64) : archivos.Count > 0 && !HayMusica ? Ui.Azul : Colors.White;
            c.A = 215;
            if (color == c) return;
            color = c;
            raya.Background = new SolidColorBrush(c);
        }
        Color color;

        void Ir(Modo m, bool denuevo = false)
        {
            if (m == Es && !denuevo) return;
            Es = m;
            Colorear();
            Atravesar(m < Modo.Chica);
            Rehacer();
            if (m == Modo.Nada || m == Modo.Rayita) { metaAn = AnRaya; metaAl = 5; metaLuz = 0; encima = false; }
            else metaLuz = 1;
            if (m != Modo.Nada) { Ubicar(true); Fotografiar(true); }
            Animar();
        }

        // En reposo los clics pasan de largo: abajo de la rayita suele haber una pestaña del navegador.
        void Atravesar(bool si)
        {
            if (mango == IntPtr.Zero) return;
            int ex = Nativo.GetWindowLong(mango, -20), n = si ? ex | 0x20 : ex & ~0x20;
            if (n != ex) Nativo.SetWindowLong(mango, -20, n);
        }

        void Ubicar(bool aca)
        {
            if (mango == IntPtr.Zero) return;
            if (Nativo.IsIconic(mango)) Blindaje.Volver(this, mango);           // moverla minimizada le arruina el tamaño
            IntPtr tapa = aca ? Nativo.TapaTodo(Pant.Total) : IntPtr.Zero;       // una pantalla negra, o la foto congelada de una captura
            Nativo.SetWindowPos(mango, tapa != IntPtr.Zero ? tapa : (IntPtr)(-1), aca ? px : Lejos, aca ? py : Lejos, 0, 0, 0x11);
        }

        // ---------- el mouse, que mira Jefe ----------

        Rectangulo Pieza { get { double cx = px + pw / 2.0; return new Rectangulo { Izq = (int)(cx - an * k / 2), Der = (int)(cx + an * k / 2), Arr = py, Aba = py + (int)((Techo + al) * k) }; } }

        // Si vale la pena avisarle dónde está el mouse. La llama otro hilo.
        public bool Cerca(Punto m, bool apretado)
        {
            if (cerrada) return false;
            if (Es >= Modo.Chica) return true;
            if (tapada) return Llamable && m.Y >= py && m.Y < py + 70 * k && Math.Abs(m.X - (px + pw / 2.0)) < 270 * k;
            double cx = px + pw / 2.0;
            return m.Y >= py && m.Y < py + 70 * k && Math.Abs(m.X - cx) < 270 * k && (Es == Modo.Rayita || apretado);
        }

        public void Vigilar(Punto m, Punto? clic, bool apretado)
        {
            if (cerrada) return;
            DateTime ya = DateTime.Now;
            double cx = px + pw / 2.0;
            // Traés un archivo hacia arriba: abro el estante para recibirlo.
            if (apretado && !tapada && !soltando && !afuera && m.Y >= py && m.Y < py + 46 * k && Math.Abs(m.X - cx) < 250 * k && HayArrastre()) { soltando = true; Ir(Modo.Grande, true); return; }
            if (soltando && !apretado) { soltando = false; hasta = ya.AddMilliseconds(archivos.Count > 0 ? 1800 : 200); Rehacer(); Decidir(); return; }
            if (soltando && (m.Y > py + (Techo + al + 90) * k || Math.Abs(m.X - cx) > (an / 2 + 90) * k)) { soltando = false; hasta = DateTime.MinValue; Decidir(); return; }
            if (soltando || afuera) return;

            if (Es == Modo.Rayita || tapada && Es == Modo.Nada)
            {
                if (tapada && !Llamable) return;
                bool borde = m.Y >= py && m.Y <= py + 3 * k && Math.Abs(m.X - cx) <= AnRaya / 2 * k;
                if (!borde) { entro = DateTime.MinValue; return; }
                if (entro == DateTime.MinValue)
                {
                    entro = ya;             // un toque al pasar no la abre: hay que quedarse un instante
                    Fotografiar(true);      // así el vidrio ya está listo cuando aparece
                    int espera = tapada && !Cursor_() ? EsperaJuego : EsperaBorde;
                    Task.Delay(espera).ContinueWith(delegate { Ya(delegate { if (Es > Modo.Rayita || Es == Modo.Nada && !tapada || entro == DateTime.MinValue) return; var p = Nativo.LeerMouse(); if (p.Y <= py + 3 * k && p.Y >= py && Math.Abs(p.X - cx) <= AnRaya / 2 * k && !Nativo.Apretada(1) && !Nativo.Apretada(2)) { encima = true; llamada = tapada; MirarMic(); Ir(Modo.Grande); } }); });
                }
                return;
            }
            entro = DateTime.MinValue;
            if (Es < Modo.Chica) return;
            var r = Pieza;
            int aire = (int)(6 * k);
            bool dentro = m.X >= r.Izq - aire && m.X < r.Der + aire && m.Y >= r.Arr && m.Y < r.Aba + aire;
            if (clic != null && Es == Modo.Grande && !(clic.Value.X >= r.Izq && clic.Value.X < r.Der && clic.Value.Y < r.Aba)) { encima = false; hasta = DateTime.MinValue; Decidir(); return; }
            if (dentro != encima)
            {
                encima = dentro; desdeEncima = ya;
                if (!dentro) Sacar_();
                if (!dentro) hasta = DateTime.MinValue;           // sacaste el mouse: se va en el acto, como la barra
            }
            // Salió sola a avisar algo y fuiste hacia ella: se abre entera, sin clic.
            if (dentro && Es == Modo.Chica && (ya - desdeEncima).TotalMilliseconds > 110) { MirarMic(); Ir(Modo.Grande); }
            if (!dentro) Decidir();
            if ((ya - foto).TotalMilliseconds > 200) Fotografiar(false);
        }

        // ---------- dibujo ----------

        void Fotografiar(bool ya)
        {
            if (sacando || Es == Modo.Nada && !tapada) return;
            sacando = true; foto = DateTime.Now;
            long huella = fondo == null ? 0 : fondo.Huella;
            Task.Run(delegate { Fondo f = null; try { f = Fondo.Sacar(px, py, pw, ph, Math.Max(1, (int)(17 * k)), huella); } catch (Exception x) { Registro.Error(x); } Ya(delegate { sacando = false; if (f == null) return; fondo = f; Pintar(); }); });
        }

        void Animar()
        {
            if (animando || cerrada) return;
            animando = true; antes = TimeSpan.Zero;
            CompositionTarget.Rendering += Cuadro;
        }

        static void Resorte(ref double x, ref double v, double meta, double f, double r, double dt) { for (int i = 0; i < 6; i++) { v += ((meta - x) * f - v * r) * dt / 6; x += v * dt / 6; } }

        void Cuadro(object s, EventArgs ev)
        {
            TimeSpan t = ((RenderingEventArgs)ev).RenderingTime;
            if (t == antes) return;
            double dt = antes == TimeSpan.Zero ? 0.016 : Math.Min(0.03, (t - antes).TotalSeconds);
            antes = t;
            bool crece = metaLuz > 0;
            Resorte(ref an, ref va, metaAn, crece ? 1500 : 1900, crece ? 74 : 86, dt);       // los mismos tiempos que la barra
            Resorte(ref al, ref vl, metaAl, crece ? 1500 : 1900, crece ? 74 : 86, dt);
            luz += (metaLuz - luz) * Math.Min(1, dt * (crece ? 34 : 30));
            bool quieto = Math.Abs(an - metaAn) < 0.4 && Math.Abs(al - metaAl) < 0.4 && Math.Abs(va) < 8 && Math.Abs(vl) < 8 && Math.Abs(luz - metaLuz) < 0.01;
            if (quieto) { an = metaAn; al = metaAl; luz = metaLuz; va = vl = 0; }
            Pintar();
            if (!quieto) return;
            CompositionTarget.Rendering -= Cuadro;
            animando = false;
            if (Es == Modo.Nada) { Ubicar(false); fondo = null; vidrio.Source = null; }
            if (Es <= Modo.Rayita && contenido != null) { adentro.Children.Clear(); contenido = null; alTic = null; Frenar(); }
        }

        double Radio { get { return Math.Min(al / 2, 32); } }

        void Pintar()
        {
            double a = Math.Max(4, an), b = Math.Max(4, al);
            cuerpo.Width = a; cuerpo.Height = b; cuerpo.Margin = new Thickness(0, Techo * Math.Min(1, luz * 1.2), 0, 0);
            cuerpo.Clip = new RectangleGeometry(new Rect(0, 0, a, b), Radio, Radio);
            cuerpo.IsHitTestVisible = Es >= Modo.Chica;
            adentro.Opacity = Math.Max(0, Math.Min(1, luz * 1.6 - 0.6));
            raya.Opacity = Es == Modo.Nada ? 0 : Math.Max(0, 1 - luz * 1.8);
            raya.Width = Math.Max(AnRaya, a * Math.Max(0, 1 - luz));
            vidrio.Opacity = Math.Min(1, luz * 1.3);
            if (fondo == null || luz < 0.02) return;
            var v = new Bloque { F = fondo, X = (float)(pw / 2.0 - a * k / 2), Y = (float)(cuerpo.Margin.Top * k), An = (float)(a * k), Al = (float)(b * k), Radio = (float)(Radio * k), K = (float)k, Panel = true };
            vidrio.Source = v.Imagen();
        }

        // ---------- lo que va adentro ----------

        void AlIcono() { if (Es >= Modo.Aviso) Hilo(delegate { if (faltaIcono) Rehacer(); }); }
        bool faltaIcono;

        internal void Rehacer()
        {
            if (Es < Modo.Chica) return;
            alTic = null; faltaIcono = false;
            Frenar();
            double w, h;
            var n = Es == Modo.Chica ? Chica(out w, out h) : Es == Modo.Aviso ? Cartel(out w, out h) : Grande(out w, out h);
            n.Width = w; n.Height = h; n.HorizontalAlignment = HorizontalAlignment.Center; n.VerticalAlignment = VerticalAlignment.Top;
            var viejo = contenido;
            contenido = n;
            adentro.Children.Clear();
            adentro.Children.Add(n);
            if (viejo != null) n.BeginAnimation(OpacityProperty, Ui.Suave(0.25, 1, 160));
            metaAn = w; metaAl = h;
            Animar();
        }

        static FrameworkElement Tapa(BitmapSource t, double l, double r)
        {
            return t == null ? new Border { Width = l, Height = l, CornerRadius = new CornerRadius(r), Background = Ui.Blanco(34), Child = Ui.Dibujo(Geometry.Parse("M6.5,13.5 V3.8 L14.5,2.2 V11.8 M6.5,13.5 A2.3,2.3 0 1 1 6.49,13.4 M14.5,11.8 A2.3,2.3 0 1 1 14.49,11.7"), l * 0.5, Ui.Blanco(190)) }
                : new Border { Width = l, Height = l, CornerRadius = new CornerRadius(r), Background = new ImageBrush(t) { Stretch = Stretch.UniformToFill } };
        }

        // Las barritas que bailan mientras suena.
        // Al sacarlas hay que frenarlas a mano: si no, WPF las sigue animando aunque ya no se vean.
        readonly List<ScaleTransform> bailan = new List<ScaleTransform>();
        void Frenar() { foreach (var x in bailan) x.BeginAnimation(ScaleTransform.ScaleYProperty, null); bailan.Clear(); }

        FrameworkElement Ondas(double alto, bool suena)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Height = alto };
            double[] de = { 0.45, 0.9, 0.6, 1, 0.5 };
            for (int i = 0; i < 5; i++)
            {
                var esc = new ScaleTransform(1, suena ? de[i] : 0.22);
                p.Children.Add(new Rectangle { Width = 3, Height = alto, RadiusX = 1.5, RadiusY = 1.5, Fill = new SolidColorBrush(Color.FromRgb(255, 150, 110)), Margin = new Thickness(1.4, 0, 1.4, 0), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = esc });
                if (suena) bailan.Add(esc);
                if (suena) esc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.25, de[i], TimeSpan.FromMilliseconds(330 + i * 70)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(i * 55), EasingFunction = new SineEase() });
            }
            return p;
        }

        static readonly Geometry DReloj = Geometry.Parse("M9,3.5 A6.5,6.5 0 1 1 8.99,3.5 M9,6.5 V10 L11.5,11.5 M7,1.2 H11"), DCarpeta = Geometry.Parse("M4,2 H11 L14,5 V16 H4 Z M6.5,8 H11.5 M6.5,11 H11.5"), DCruz = Geometry.Parse("M5,5 L13,13 M13,5 L5,13"),
            DMic = Geometry.Parse("M9,1.8 A2.6,2.6 0 0 1 11.6,4.4 V8.2 A2.6,2.6 0 0 1 6.4,8.2 V4.4 A2.6,2.6 0 0 1 9,1.8 Z M3.8,8.4 A5.2,5.2 0 0 0 14.2,8.4 M9,13.6 V16.2 M6.3,16.2 H11.7"),
            DSeguir = Geometry.Parse("M5.5,3 L15,9 5.5,15 Z"), DPausa = Geometry.Parse("M5.5,3.5 H6.5 V14.5 H5.5 Z M11.5,3.5 H12.5 V14.5 H11.5 Z"), DAtras = Geometry.Parse("M14.5,3.5 L6.5,9 14.5,14.5 Z M4,3.5 V14.5"), DAdelante = Geometry.Parse("M3.5,3.5 L11.5,9 3.5,14.5 Z M14,3.5 V14.5");
        static readonly Brush Naranja = new SolidColorBrush(Color.FromRgb(255, 176, 64)), Verde = new SolidColorBrush(Color.FromRgb(92, 214, 128));

        static T Al<T>(T x, double i, double a, double d, double b, Dock? lado = null) where T : FrameworkElement { x.Margin = new Thickness(i, a, d, b); if (lado != null) DockPanel.SetDock(x, lado.Value); return x; }

        static double Medir(string s, double t, bool negrita) { var x = Ui.Texto(s, t, negrita); x.TextTrimming = TextTrimming.None; x.FontFamily = Ui.Letra; x.Measure(new Size(2000, 100)); return x.DesiredSize.Width; }

        FrameworkElement Chica(out double w, out double h)
        {
            h = 44;
            var d = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand };
            // A la derecha, lo demás que esté corriendo.
            double extra = 0;
            bool principal = false;
            Func<bool> primero = delegate { bool p = !principal; principal = true; return p; };
            FrameworkElement cual = null;
            var lados = new List<FrameworkElement>();
            string texto = "";
            // Primero lo que está pasando ahora. Lo que está en pausa, al final y solo si no hay otra cosa.
            if (Suena && primero()) { texto = Ui.Corto(tema.Titulo, 60); cual = Tapa(tema.Tapa, 28, 8); lados.Add(Al(Ondas(18, tema.Sonando), 8, 0, 2, 0)); extra += 42; }
            if (Cuenta.Hay)
            {
                bool p = primero();
                var t = Ui.Texto(Cuenta.Texto, 14, true);
                if (Cuenta.Pausada) t.Opacity = 0.6;
                alTic += delegate { t.Text = Cuenta.Texto; };
                if (p) { texto = "Timer"; cual = Ui.Dibujo(DReloj, 20, Naranja); } else lados.Add(Al(Ui.Dibujo(DReloj, 15, Naranja), 10, 0, 0, 0));
                lados.Add(Al(t, p ? 8 : 4, 0, 2, 1)); extra += p ? 60 : 78;
            }
            if (HayMic) { if (primero()) { texto = Ui.Corto(mic, 40); cual = Ui.Dibujo(DMic, 20, Verde); } else { lados.Add(Al(new Ellipse { Width = 9, Height = 9, Fill = Verde, VerticalAlignment = VerticalAlignment.Center, ToolTip = mic + Tr.E(" está usando el micrófono", " is using the microphone") }, 10, 0, 3, 0)); extra += 22; } }
            if (archivos.Count > 0) { string c = archivos.Count == 1 ? Tr.E("1 archivo", "1 file") : archivos.Count + Tr.E(" archivos", " files"); if (primero()) { texto = c; cual = Ui.Dibujo(DCarpeta, 20); } else { lados.Add(Al(Ui.Dibujo(DCarpeta, 15, Ui.Blanco(210)), 10, 0, 0, 0)); lados.Add(Al(Ui.Texto(archivos.Count.ToString(), 13, true, 220), 3, 0, 2, 1)); extra += 38; } }
            if (HayMusica && !principal && primero()) { texto = Ui.Corto(tema.Titulo, 60); cual = Tapa(tema.Tapa, 28, 8); lados.Add(Al(Ondas(18, tema.Sonando), 8, 0, 2, 0)); extra += 42; }
            d.Children.Add(Al(cual ?? new Border(), 10, 0, 0, 0, Dock.Left));
            var der = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var x in lados) der.Children.Add(x);
            d.Children.Add(Al(der, 0, 0, 12, 0, Dock.Right));
            d.Children.Add(Al(Ui.Texto(texto, 13.5, true), 11, 0, 4, 1));
            w = Math.Max(170, Math.Min(Ancho - 60, 28 + 10 + 11 + Math.Min(190, Medir(texto, 13.5, true) + 4) + 4 + extra + 14));
            d.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; encima = true; Ir(Modo.Grande); };
            return d;
        }

        FrameworkElement Cartel(out double w, out double h)
        {
            h = 62;
            var d = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand };
            string t1, t2;
            FrameworkElement ic;
            var a = aviso;
            if (a == null) { t1 = fin ?? ""; t2 = Tr.E("Tocá para cerrarlo", "Click to dismiss"); ic = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(12), Background = Naranja, Child = Ui.Dibujo(DReloj, 21, Brushes.White) }; }
            else
            {
                t1 = a.Titulo != "" ? a.Titulo : a.De.Nombre; t2 = a.Texto != "" ? a.Texto : a.De.Nombre;
                var im = a.Foto ?? a.De.Icono;
                ic = im == null ? (FrameworkElement)new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(12), Background = Ui.Blanco(40), Child = Ui.Dibujo(Dibujos.Campana, 20) }
                    : a.Foto != null ? new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(12), Background = new ImageBrush(im) { Stretch = Stretch.UniformToFill } } : (FrameworkElement)Ui.Imagen(im, 34);
            }
            d.Children.Add(Al(ic, 13, 0, 0, 0, Dock.Left));
            var x = Ui.Boton(Ui.Dibujo(DCruz, 15, Ui.Blanco(200)), delegate { Cerrar(); }, null, 0, 13);
            x.Width = x.Height = 26; x.VerticalAlignment = VerticalAlignment.Center;
            d.Children.Add(Al(x, 0, 0, 14, 0, Dock.Right));
            if (mas > 0) d.Children.Add(Al(new Border { CornerRadius = new CornerRadius(9), Background = Ui.Blanco(44), Height = 18, Padding = new Thickness(7, 0, 7, 1), VerticalAlignment = VerticalAlignment.Center, Child = Ui.Texto("+" + mas, 11.5, true) }, 0, 0, 6, 0, Dock.Right));
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(Ui.Texto(Ui.Corto(t1, 80), 14, true)); s.Children.Add(Ui.Texto(Ui.Corto(t2, 120), 12.5, false, 190));
            d.Children.Add(Al(s, 13, 0, 8, 1));
            w = Math.Max(270, Math.Min(400, 13 + 38 + 13 + Math.Max(Medir(Ui.Corto(t1, 80), 14, true), Medir(Ui.Corto(t2, 120), 12.5, false)) + 8 + 40 + (mas > 0 ? 40 : 0) + 4));
            d.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs ev) { ev.Handled = true; Cerrar(); if (a != null) Ui.Probar(delegate { Avisos.Abrir(a); }); };
            return d;
        }

        void Cerrar() { Sacar_(); encima = false; hasta = DateTime.MinValue; Decidir(); }

        FrameworkElement Grande(out double w, out double h)
        {
            w = 420; h = 14;
            var s = new StackPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 14, 0, 0) };
            Action<FrameworkElement, double> sumar = delegate(FrameworkElement x, double alto) { if (s.Children.Count > 0) s.Children.Add(new Rectangle { Height = 1, Fill = Ui.Blanco(28), Margin = new Thickness(20, 0, 20, 0) }); x.Height = alto; s.Children.Add(x); };
            if (soltando && archivos.Count == 0)
            {
                sumar(Al(Hueco(), 16, 0, 16, 0), 108);
                h += 108 + 14;
                return s;
            }
            if (!soltando && Suena) { sumar(PiezaMusica(), 146); h += 146; }
            if (!soltando) foreach (var o in Musica.Otras.Where(z => z.Sonando || (DateTime.Now - z.Sono).TotalSeconds < 30).Take(3)) { sumar(PiezaOtra(o), 56); h += 57; }
            if (!soltando && mic != "") { sumar(PiezaMic(), 56); h += 57; }
            if (archivos.Count > 0) { sumar(PiezaArchivos(), 136); h += 137; }
            if (!soltando && HayMusica && !Suena) { sumar(PiezaMusica(), 146); h += 146; }
            if (!soltando) { sumar(PiezaTimer(), 54); h += 55; }
            h += 9;
            return s;
        }

        FrameworkElement Hueco()
        {
            var g = new Grid();
            g.Children.Add(new Rectangle { RadiusX = 18, RadiusY = 18, Stroke = Ui.Blanco(140), StrokeThickness = 1.6, StrokeDashArray = new DoubleCollection { 4, 4 }, Fill = Ui.Blanco(16) });
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var a = Ui.Texto(Tr.E("Soltalo acá", "Drop it here"), 15, true); a.HorizontalAlignment = HorizontalAlignment.Center;
            var b = Ui.Texto(Tr.E("Queda guardado para arrastrarlo después a otra ventana", "It stays here so you can drag it to another window later"), 12.5, false, 180); b.HorizontalAlignment = HorizontalAlignment.Center;
            t.Children.Add(a); t.Children.Add(b); g.Children.Add(t);
            return g;
        }

        static Border Mando(Geometry g, double t, bool sirve, string nombre, Action a)
        {
            var v = (Viewbox)Ui.Dibujo(g, t);
            ((System.Windows.Shapes.Path)((Canvas)v.Child).Children[0]).Fill = Brushes.White;
            var b = Ui.Boton(v, a, null, 0, 18);
            b.Width = 48; b.Height = 38; b.Margin = new Thickness(6, 0, 6, 0); b.ToolTip = nombre;
            if (!sirve) { b.Opacity = 0.3; b.IsHitTestVisible = false; }
            return b;
        }

        static string Reloj(double s) { var t = TimeSpan.FromSeconds(Math.Max(0, s)); return (t.TotalHours >= 1 ? (int)t.TotalHours + ":" + t.Minutes.ToString("00") : t.Minutes.ToString()) + ":" + t.Seconds.ToString("00"); }

        FrameworkElement PiezaMusica()
        {
            var t = tema;
            var s = new StackPanel { Margin = new Thickness(20, 4, 20, 0) };
            var arriba = new DockPanel { Height = 62 };
            arriba.Children.Add(Al(Tapa(t.Tapa, 62, 14), 0, 0, 0, 0, Dock.Left));
            arriba.Children.Add(Al(Ondas(24, t.Sonando), 8, 0, 0, 0, Dock.Right));
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var ti = Ui.Texto(t.Titulo, 16.5, true); if (t.Titulo.Length > 26) ti.ToolTip = Ui.Corto(t.Titulo, 200);
            tx.Children.Add(ti); tx.Children.Add(Al(Ui.Texto(t.Artista, 13.5, false, 180), 0, 2, 0, 0));
            arriba.Children.Add(Al(tx, 15, 0, 4, 0));
            s.Children.Add(arriba);
            var va_ = Ui.Texto("", 12, false, 180); var tot = Ui.Texto("", 12, false, 180);
            va_.Width = tot.Width = 44; tot.TextAlignment = TextAlignment.Right;
            var riel = new Grid { Height = 5, VerticalAlignment = VerticalAlignment.Center };
            var lleno = new Border { CornerRadius = new CornerRadius(2.5), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            riel.Children.Add(new Border { CornerRadius = new CornerRadius(2.5), Background = Ui.Blanco(56) }); riel.Children.Add(lleno);
            var linea = new DockPanel { Height = 18, Margin = new Thickness(0, 9, 0, 0) };
            linea.Children.Add(Al(va_, 0, 0, 0, 0, Dock.Left)); linea.Children.Add(Al(tot, 0, 0, 0, 0, Dock.Right)); linea.Children.Add(riel);
            Action poner = delegate
            {
                double donde, dura;
                bool sabe = Musica.Donde(out donde, out dura);
                linea.Visibility = sabe ? Visibility.Visible : Visibility.Hidden;
                if (!sabe) return;
                va_.Text = Reloj(donde); tot.Text = Reloj(dura);
                lleno.Width = Math.Max(0, Math.Min(1, donde / dura)) * (420 - 40 - 88);
            };
            poner(); alTic += poner;
            s.Children.Add(linea);
            var m = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
            m.Children.Add(Mando(DAtras, 19, t.Anterior, Tr.E("Anterior", "Previous"), Musica.Anterior)); m.Children.Add(Mando(t.Sonando ? DPausa : DSeguir, 24, t.Pausa, t.Sonando ? Tr.E("Pausar", "Pause") : Tr.E("Seguir", "Resume"), Musica.Pausa)); m.Children.Add(Mando(DAdelante, 19, t.Siguiente, Tr.E("Siguiente", "Next"), Musica.Siguiente));
            s.Children.Add(m);
            return s;
        }

        // Todos los íconos ocupan lo mismo, así los textos de cada fila empiezan en la misma línea.
        static FrameworkElement Icono_(FrameworkElement x) { x.HorizontalAlignment = HorizontalAlignment.Center; x.VerticalAlignment = VerticalAlignment.Center; return new Grid { Width = 30, Children = { x } }; }

        // Otra cosa que suena al mismo tiempo: qué es, y pausarla o seguirla.
        FrameworkElement PiezaOtra(Tema t)
        {
            var d = new DockPanel { Margin = new Thickness(20, 0, 16, 0) };
            d.Children.Add(Al(Icono_(Ondas(16, t.Sonando)), 0, 0, 0, 0, Dock.Left));
            var v = (Viewbox)Ui.Dibujo(t.Sonando ? DPausa : DSeguir, 16);
            ((System.Windows.Shapes.Path)((Canvas)v.Child).Children[0]).Fill = Brushes.White;
            var b = Ui.Boton(v, delegate { if (t.Tocar != null) t.Tocar(); }, null, 40, 17);
            b.Width = b.Height = 34; b.VerticalAlignment = VerticalAlignment.Center; b.ToolTip = t.Sonando ? Tr.E("Pausar", "Pause") : Tr.E("Seguir", "Resume");
            if (!t.Pausa) { b.Opacity = 0.3; b.IsHitTestVisible = false; }
            d.Children.Add(Al(b, 0, 0, 0, 0, Dock.Right));
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(Ui.Texto(Ui.Corto(t.Titulo, 60), 14, true));
            if (t.Artista != "") s.Children.Add(Ui.Texto(Ui.Corto(t.Artista, 60), 12.5, false, 185));
            d.Children.Add(Al(s, 12, 0, 10, 0));
            return d;
        }

        FrameworkElement PiezaMic()
        {
            var d = new DockPanel { Margin = new Thickness(20, 0, 16, 0) };
            d.Children.Add(Al(Icono_(new Ellipse { Width = 10, Height = 10, Fill = Verde }), 0, 0, 0, 0, Dock.Left));
            bool mudo = Sonido.MicMudo;
            Border b = null;
            b = Ui.Boton(Ui.Dibujo(DMic, 18, mudo ? new SolidColorBrush(Color.FromRgb(240, 90, 90)) : Brushes.White), delegate { Sonido.SilenciarMic(!Sonido.MicMudo); Task.Delay(250).ContinueWith(delegate { Hilo(Rehacer); }); }, null, 40, 17);
            b.Width = b.Height = 34; b.VerticalAlignment = VerticalAlignment.Center; b.ToolTip = mudo ? Tr.E("Volver a usar el micrófono", "Unmute the microphone") : Tr.E("Silenciar el micrófono", "Mute the microphone");
            d.Children.Add(Al(b, 0, 0, 0, 0, Dock.Right));
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var q = Ui.Texto("", 12.5, false, 185);
            Action poner = delegate { q.Text = (mudo ? Tr.E("Micrófono silenciado, ", "Microphone muted, ") : Tr.E("Usando el micrófono, ", "Using the microphone, ")) + Reloj((DateTime.Now - micDesde).TotalSeconds); };
            poner(); alTic += poner;
            s.Children.Add(Ui.Texto(Ui.Corto(mic, 40), 14, true)); s.Children.Add(q);
            d.Children.Add(Al(s, 12, 0, 8, 0));
            return d;
        }

        static Border Chapa(string t, Action a, string nombre = null)
        {
            var x = Ui.Texto(t, 12.5, true); x.HorizontalAlignment = HorizontalAlignment.Center;
            var b = Ui.Boton(x, a, null, 36, 15);
            b.Height = 30; b.MinWidth = 46; b.Padding = new Thickness(11, 0, 11, 1); b.Margin = new Thickness(6, 0, 0, 0); b.VerticalAlignment = VerticalAlignment.Center;
            if (nombre != null) b.ToolTip = nombre;
            return b;
        }

        FrameworkElement PiezaTimer()
        {
            var d = new DockPanel { Margin = new Thickness(20, 0, 16, 0) };
            d.Children.Add(Al(Icono_(Ui.Dibujo(DReloj, 20, Naranja)), 0, 0, 0, 0, Dock.Left));
            var bot = new StackPanel { Orientation = Orientation.Horizontal };
            Action cambio = delegate { Rehacer(); };
            if (Cuenta.Hay)
            {
                bot.Children.Add(Chapa("+1", delegate { Cuenta.Sumar(1); cambio(); }, Tr.E("Un minuto más", "One more minute"))); bot.Children.Add(Chapa(Cuenta.Pausada ? Tr.E("Seguir", "Resume") : Tr.E("Pausar", "Pause"), delegate { Cuenta.Pausar(); cambio(); })); bot.Children.Add(Chapa(Tr.E("Sacar", "Remove"), delegate { Cuenta.Sacar(); cambio(); }));
                var t = Ui.Texto(Cuenta.Texto, 18, true);
                alTic += delegate { if (Cuenta.Hay) t.Text = Cuenta.Texto; };
                d.Children.Add(Al(bot, 0, 0, 0, 0, Dock.Right)); d.Children.Add(Al(t, 12, 0, 0, 1));
                return d;
            }
            foreach (int m in new[] { 5, 10, 25, 60 }) { int n = m; bot.Children.Add(Chapa(m == 60 ? "1 h" : m + "", delegate { Cuenta.Poner(n); cambio(); }, Tr.E("Timer de ", "") + (m == 60 ? Tr.E("una hora", "1 hour timer") : m + Tr.E(" minutos", " minute timer")))); }
            d.Children.Add(Al(bot, 0, 0, 0, 0, Dock.Right)); d.Children.Add(Al(Ui.Texto("Timer", 14, true), 12, 0, 0, 1));
            return d;
        }

        // ---------- el estante ----------

        void Arrastran(object s, DragEventArgs ev)
        {
            ev.Handled = true;
            ev.Effects = !afuera && ev.Data.GetDataPresent(DataFormats.FileDrop) ? (ev.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : DragDropEffects.Copy : DragDropEffects.None;
        }

        void Soltaron(object s, DragEventArgs ev)
        {
            ev.Handled = true;
            if (afuera) return;
            Ui.Probar(delegate { Recibir(ev.Data.GetData(DataFormats.FileDrop) as string[]); });
        }

        // Solo se anota dónde están: los archivos no se mueven ni se copian.
        internal void Recibir(string[] l)
        {
            if (l == null) return;
            foreach (string f in l) if (!archivos.Contains(f, StringComparer.OrdinalIgnoreCase) && archivos.Count < 12) archivos.Add(f);
            soltando = false; hasta = DateTime.Now.AddMilliseconds(2200);
            Registro.Uso("isla: guardó " + l.Length + (l.Length == 1 ? " archivo" : " archivos"));
            Ir(Modo.Grande, true);
            Contar();
        }

        internal static Func<DependencyObject, string[], DragDropEffects> Llevar = delegate(DependencyObject de, string[] f) { return DragDrop.DoDragDrop(de, new DataObject(DataFormats.FileDrop, f), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); };

        void Sacar(DependencyObject de, string[] f)
        {
            afuera = true;
            var r = DragDropEffects.None;
            try { r = Llevar(de, f); } catch (Exception x) { Registro.Error(x); }
            afuera = false;
            if (r != DragDropEffects.None) archivos.RemoveAll(z => f.Contains(z));       // ya está donde lo querías
            archivos.RemoveAll(z => !File.Exists(z) && !Directory.Exists(z));
            hasta = DateTime.Now.AddMilliseconds(500);
            Contar();
        }

        static readonly string[] Fotos = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" };
        readonly Dictionary<string, ImageSource> chicas = new Dictionary<string, ImageSource>();

        FrameworkElement PiezaArchivos()
        {
            var s = new StackPanel { Margin = new Thickness(20, 10, 16, 0) };
            var cab = new DockPanel { Height = 26 };
            cab.Children.Add(Al(Chapa(Tr.E("Vaciar", "Clear"), delegate { archivos.Clear(); Contar(); }, Tr.E("Solo los saca de acá, no los borra", "Only removes them from here, it does not delete them")), 0, 0, 0, 0, Dock.Right));
            var todos = Ui.Texto(archivos.Count == 1 ? Tr.E("1 archivo", "1 file") : archivos.Count + Tr.E(" archivos", " files"), 14, true);
            var asa = new Border { Background = Brushes.Transparent, Child = todos, Cursor = Cursors.Hand, ToolTip = archivos.Count > 1 ? Tr.E("Arrastrá desde acá para llevártelos todos", "Drag from here to take them all") : null };
            Agarrar(asa, delegate { return archivos.ToArray(); });
            cab.Children.Add(asa);
            s.Children.Add(cab);
            var fila = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 9, 0, 0) };
            foreach (string f in archivos) fila.Children.Add(Ficha(f));
            var ro = new ScrollViewer { Content = fila, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            ro.PreviewMouseWheel += delegate(object o, MouseWheelEventArgs ev) { ev.Handled = true; ro.ScrollToHorizontalOffset(ro.HorizontalOffset - ev.Delta / 2.0); };
            s.Children.Add(ro);
            return s;
        }

        FrameworkElement Ficha(string f)
        {
            var c = new StackPanel { Width = 88, Margin = new Thickness(0, 0, 6, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = Ui.Corto(System.IO.Path.GetFileName(f), 200) };
            var caja = new Border { Width = 80, Height = 64, CornerRadius = new CornerRadius(12), Background = Ui.Blanco(26) };
            ImageSource im;
            if (chicas.TryGetValue(f, out im)) caja.Background = new ImageBrush(im) { Stretch = Stretch.UniformToFill };
            else
            {
                if (Fotos.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant()))
                    Task.Run(delegate { try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 200; b.UriSource = new Uri(f); b.EndInit(); b.Freeze(); Hilo(delegate { chicas[f] = b; if (Es == Modo.Grande) Rehacer(); }); } catch { } });
                bool carga;
                var ic = Apps.IconoYa(new Programa { Exe = f, Abrir = f, Nombre = f }, (int)Math.Round(40 * k), out carga);
                faltaIcono |= carga;
                if (ic != null) caja.Child = Ui.Imagen(ic, 40); else caja.Child = Ui.Dibujo(DCarpeta, 26, Ui.Blanco(190));
            }
            c.Children.Add(caja);
            var t = Ui.Texto(System.IO.Path.GetFileName(f), 11.5, false, 215); t.HorizontalAlignment = HorizontalAlignment.Center; t.MaxWidth = 84;
            c.Children.Add(Al(t, 0, 5, 0, 0));
            Agarrar(c, delegate { return new[] { f }; });
            return c;
        }

        void Agarrar(FrameworkElement x, Func<string[]> que)
        {
            Point? de = null;
            x.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { de = ev.GetPosition(this); };
            x.MouseLeftButtonUp += delegate { de = null; };
            x.MouseMove += delegate(object s, MouseEventArgs ev)
            {
                if (de == null || ev.LeftButton != MouseButtonState.Pressed) return;
                if ((ev.GetPosition(this) - de.Value).Length < 5) return;
                de = null;
                Sacar(x, que());
            };
        }

        // ---------- para las pruebas ----------

        internal Rectangulo Caja { get { return Pieza; } }
        internal bool Quieta { get { return !animando; } }
        internal double Luz { get { return luz; } }
        internal int Archivos { get { return archivos.Count; } }
        internal string Color_ { get { return ((SolidColorBrush)raya.Background).Color.ToString(); } }
        internal IntPtr Mango { get { return mango; } }
        internal BitmapSource Retrato() { UpdateLayout(); var b = new RenderTargetBitmap(pw, ph, 96 * e, 96 * e, PixelFormats.Pbgra32); b.Render((Visual)Content); return b; }
        internal int Px { get { return px; } }
        internal int Py { get { return py; } }
    }
}
