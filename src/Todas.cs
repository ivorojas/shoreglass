using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shoreglass
{
    // Win+Tab: todas las ventanas abiertas a la vista, en miniatura y en vivo, cada una en su monitor.
    // Una hoja de vidrio por monitor; esto las maneja a todas juntas.
    public static class Todas
    {
        static List<Hoja> hojas = new List<Hoja>();
        static readonly DispatcherTimer vigia = Vigia();
        static IntPtr antes;                // la ventana que estabas usando
        static bool tuvoFoco;
        static DateTime desde;
        static Stopwatch reloj;

        internal static Carta Elegida { get; private set; }
        internal static List<Hoja> Hojas { get { return hojas; } }
        internal static bool Yendose { get; private set; }
        internal static double Tardo;       // para las pruebas: de la tecla al primer cuadro

        // Se puede reemplazar para probar.
        internal static Action<IntPtr> Traer = Apps.Traer;

        public static bool Abierta { get { return hojas.Count > 0 && !Yendose; } }

        // La misma tecla la abre y la cierra.
        public static void Alternar(Jefe j)
        {
            if (Abierta) { Cerrar(); return; }
            Ui.CerrarMenu();
            j.CerrarPaneles();
            try { Abrir(j.LeerAbiertas()); } catch { Terminar(); throw; }          // que un error no la deje abierta a medias
        }

        internal static void Abrir(List<Programa> abiertas)
        {
            var r = reloj = Stopwatch.StartNew();
            Terminar();                                         // si la anterior todavía se estaba yendo
            var pantallas = Nativo.LeerPantallas();
            if (pantallas.Count == 0) return;
            antes = Nativo.LeerFrente();
            Punto m = Nativo.LeerMouse();
            var aca = pantallas.FirstOrDefault(p => m.X >= p.Total.Izq && m.X < p.Total.Der && m.Y >= p.Total.Arr && m.Y < p.Total.Aba) ?? pantallas[0];
            // Un monitor tapado por una pantalla negra queda negro: sus ventanas aparecen en el del mouse.
            pantallas = pantallas.Where(p => p == aca || Nativo.TapaTodo(p.Total) == IntPtr.Zero).OrderBy(p => p == aca ? 0 : 1).ToList();
            var telones = pantallas.Select(p => Task.Run(delegate { return new Telon(p, p == aca); })).ToList();       // las fotos se sacan mientras armo lo demás

            var altura = new Dictionary<IntPtr, int>();         // de adelante hacia atrás
            Nativo.EnumWindows(delegate(IntPtr h, IntPtr x) { altura[h] = altura.Count; return true; }, IntPtr.Zero);
            var cartas = abiertas.SelectMany(a => a.Ventanas.Select(h => new Carta(h, a, altura.ContainsKey(h) ? altura[h] : int.MaxValue))).ToList();
            IntPtr usada = Apps.Duenia(antes);
            Yendose = tuvoFoco = false;
            hojas = pantallas.Select((p, i) => new Hoja(p, i == 0)).ToList();
            foreach (var c in cartas) hojas[Donde(c.Real, pantallas)].Cartas.Add(c);
            Elegida = cartas.FirstOrDefault(c => c.H == usada) ?? hojas[0].Cartas.OrderBy(c => c.Altura).FirstOrDefault();
            for (int i = 0; i < hojas.Count; i++) hojas[i].Preparar(telones[i].Result);
            foreach (var h in hojas) h.Show();
            desde = DateTime.Now;
            Tomar(0);
            vigia.Start();
            Registro.Uso("abrió todas las ventanas (" + cartas.Count + ")", r.Elapsed.TotalMilliseconds);
        }

        internal static void PrimerCuadro() { if (reloj == null) return; Tardo = reloj.Elapsed.TotalMilliseconds; reloj = null; }

        // El monitor donde tiene más superficie. Si no toca ninguno, el primero, que es el del mouse.
        internal static int Donde(Rectangulo r, List<Pantalla> pantallas)
        {
            int mejor = 0;
            long mas = 0;
            for (int i = 0; i < pantallas.Count; i++)
            {
                var t = pantallas[i].Total;
                long a = Math.Max(0, Math.Min(r.Der, t.Der) - Math.Max(r.Izq, t.Izq)), b = Math.Max(0, Math.Min(r.Aba, t.Aba) - Math.Max(r.Arr, t.Arr));
                if (a * b > mas) { mas = a * b; mejor = i; }
            }
            return mejor;
        }

        // ---------- cerrar ----------

        public static void Cerrar() { Salir(null, true); }

        // Trae una ventana: vuelve volando a su lugar, ya por encima de las demás.
        internal static void Elegir(Carta c)
        {
            if (c == null || !Abierta) return;
            Registro.Uso("eligió una ventana de todas");
            Traer(c.H);
            Salir(c, false);
        }

        static void Salir(Carta con, bool volver)
        {
            if (!Abierta) return;
            Yendose = true;
            vigia.Stop();
            if (volver && Nativo.DeOtroPrograma(antes) && Nativo.IsWindowVisible(antes) && !Nativo.IsIconic(antes)) Nativo.SetForegroundWindow(antes);
            foreach (var h in hojas) h.Irse(con);
        }

        // Se cierran juntas, cuando terminaron todas: cerrar una ventana frena un instante a las demás.
        internal static void Listo()
        {
            if (hojas.Any(h => !h.Lista)) return;
            var l = hojas;
            hojas = new List<Hoja>();
            Yendose = false; Elegida = null;
            foreach (var h in l) h.Terminar();
        }

        static void Terminar()
        {
            vigia.Stop();
            if (hojas.Count == 0) return;
            foreach (var h in hojas) h.Lista = true;
            Listo();
            Nativo.DwmFlush();                  // que no salga en la foto de la próxima
        }

        // ---------- mientras está abierta ----------

        // A veces Windows no suelta el teclado a la primera: se insiste, como en el Inicio.
        static void Tomar(int vez)
        {
            if (!Abierta || tuvoFoco && vez > 0) return;
            var h = hojas[0];
            if (vez < 2) Nativo.SetForegroundWindow(h.Mango); else Nativo.SwitchToThisWindow(h.Mango, true);
            h.Activate();
            Keyboard.Focus(h.Buscar);
            if (Nativo.LeerFrente() == h.Mango) tuvoFoco = true;
            if (vez == 3) return;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            t.Tick += delegate { t.Stop(); if (hojas.Contains(h)) Tomar(vez + 1); };
            t.Start();
        }

        static DispatcherTimer Vigia()
        {
            var t = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(60) };
            t.Tick += delegate { Ui.Probar(Mirar); };
            return t;
        }

        // Solo corre con esto abierto: si pasaste a otra ventana se va, y si una se cerró las demás se acomodan.
        static void Mirar()
        {
            if (!Abierta) { vigia.Stop(); return; }
            IntPtr v = Nativo.LeerFrente();
            if (v == hojas[0].Mango) tuvoFoco = true;
            else if (v != IntPtr.Zero && (tuvoFoco || v != antes && (DateTime.Now - desde).TotalMilliseconds > 500) && hojas.All(h => h.Mango != v)) { Salir(null, false); return; }
            if (!tuvoFoco && Nativo.Apretada(0x1B)) { Cerrar(); return; }          // no me dieron el teclado: Escape cierra igual
            foreach (var h in hojas)
            {
                var c = h.Cartas.FirstOrDefault(z => z.Cerrando != DateTime.MinValue && !z.Muerta && Nativo.GetLastActivePopup(z.H) != z.H && Nativo.IsWindowVisible(Nativo.GetLastActivePopup(z.H)));
                if (c != null) { Elegir(c); return; }                               // pregunta si guardás los cambios: te la traigo
                var idas = h.Cartas.Where(z => !z.Muerta && !z.Viva()).ToList();
                if (idas.Count == 0) continue;
                int i = EnOrden().ToList().IndexOf(Elegida);
                foreach (var z in idas) z.Muerta = z.Afuera = true;
                h.Acomodar();
                if (idas.Contains(Elegida)) { var l = EnOrden().ToList(); Marcar(l.Count == 0 ? null : l[Math.Max(0, Math.Min(i, l.Count - 1))]); }      // sigue la que ocupa su lugar
            }
        }

        internal static void CerrarVentana(Carta c)
        {
            if (c.Cerrando != DateTime.MinValue && (DateTime.Now - c.Cerrando).TotalMilliseconds < 400) return;
            c.Cerrando = DateTime.Now;
            Registro.Uso("cerró una ventana desde todas");
            Nativo.Cerrar(c.H);
            foreach (var h in hojas) h.Animar();
        }

        internal static void Marcar(Carta c)
        {
            if (c == Elegida) return;
            Elegida = c;
            foreach (var h in hojas) h.Animar();
        }

        // Las que pasan el filtro, como se leen: primero la pantalla del mouse, de arriba a abajo, y al final las minimizadas.
        static IEnumerable<Carta> EnOrden() { return hojas.SelectMany(h => h.Vistas); }

        internal static void Filtrar(string q)
        {
            string p = Catalogo.Plano(q);
            string[] partes = p.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var h in hojas)
            {
                foreach (var c in h.Cartas) c.Afuera = c.Muerta || !partes.All(z => c.Busca.Contains(z));
                h.Acomodar();
            }
            if (p != "") { Elegida = null; Marcar(EnOrden().OrderBy(c => Catalogo.Puntaje(c.Titulo, Catalogo.Plano(c.App.Nombre), p)).ThenBy(c => c.Altura).FirstOrDefault()); }
            else if (Elegida == null) Marcar(EnOrden().OrderBy(c => c.Altura).FirstOrDefault());
        }

        // True si la tecla era para esto. Las demás van al buscador.
        internal static bool Tecla(Key k, ModifierKeys m)
        {
            if (!Abierta) return true;
            m &= ~ModifierKeys.Windows;                 // puede seguir apretada de cuando la abriste
            if (k == Key.Escape) { Cerrar(); return true; }
            if (k == Key.Tab && (m & ~ModifierKeys.Shift) == 0) { Seguir(m == ModifierKeys.Shift ? -1 : 1); return true; }
            if (m != ModifierKeys.None) return false;
            if (k == Key.Enter) { Elegir(Elegida); return true; }
            if (k == Key.Left || k == Key.Right || k == Key.Up || k == Key.Down) { Mover(k); return true; }
            return false;
        }

        static void Seguir(int paso)
        {
            var l = EnOrden().ToList();
            if (l.Count == 0) return;
            int i = l.IndexOf(Elegida);
            Marcar(l[i < 0 ? 0 : (i + paso + l.Count) % l.Count]);
        }

        // La más cercana para ese lado, aunque esté en otro monitor.
        static void Mover(Key k)
        {
            var de = Elegida;
            if (de == null) { Seguir(1); return; }
            var l = new List<Tuple<Carta, Rect>>();
            foreach (var h in hojas) foreach (var c in h.Vistas) { var z = c.Meta; z.Offset(h.Mon.Izq, h.Mon.Arr); l.Add(Tuple.Create(c, z)); }
            if (l.All(z => z.Item1 != de)) { Seguir(1); return; }
            Rect r = l.First(z => z.Item1 == de).Item2;
            l.RemoveAll(z => z.Item1 == de);
            bool costado = k == Key.Left || k == Key.Right;
            double signo = k == Key.Left || k == Key.Up ? -1 : 1;
            Func<Rect, double> cx = z => z.X + z.Width / 2, cy = z => z.Y + z.Height / 2;
            Func<double, double, double, double, double> aire = (a, b, c, d) => Math.Max(0, Math.Max(c - b, a - d));        // separación entre dos tramos
            var van = costado
                ? l.Where(z => (cx(z.Item2) - cx(r)) * signo > 1 && aire(z.Item2.Top, z.Item2.Bottom, r.Top, r.Bottom) == 0).OrderBy(z => (cx(z.Item2) - cx(r)) * signo + Math.Abs(cy(z.Item2) - cy(r)) * 0.5)
                : l.Where(z => (cy(z.Item2) - cy(r)) * signo > Math.Min(z.Item2.Height, r.Height) / 2).OrderBy(z => aire(z.Item2.Top, z.Item2.Bottom, r.Top, r.Bottom) * 3 + aire(z.Item2.Left, z.Item2.Right, r.Left, r.Right) + Math.Abs(cx(z.Item2) - cx(r)) * 0.1);
            var va = van.FirstOrDefault();
            if (va != null) Marcar(va.Item1);
            else if (costado) Seguir((int)signo);               // al final de la fila, sigue en la otra
        }
    }

    // Una ventana en la hoja.
    internal class Carta
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Lugar_ { public int cb, flags, como; public Punto min, max; public Rectangulo normal; }
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref Lugar_ l);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out Rectangulo v, int n);

        public readonly IntPtr H;
        public readonly Programa App;
        public readonly int Altura;             // 0: la de más adelante
        public readonly string Titulo, Busca;
        public readonly bool Minimizada;
        public Rectangulo Real;                 // dónde está de verdad, en píxeles de pantalla
        public IntPtr Mini;                     // la miniatura en vivo
        public double An, Al;                   // su tamaño real. Cero: no hay imagen y va el ícono
        public bool Afuera, Muerta;             // el filtro la dejó afuera; la ventana ya no existe
        public DateTime Cerrando = DateTime.MinValue;

        // Dónde está ahora, a qué velocidad va y adónde. En píxeles del monitor: izquierda, arriba, ancho, alto y opacidad.
        public readonly double[] Va = new double[5], Vel = new double[5], Fin = new double[5];
        public double Celda, Luz, Brillo = 1;   // ancho del título, cuánto está iluminada, y cuánto se ve (se apaga un poco mientras se cierra)
        public Rectangulo Puesta; public int Opaca = -1;        // lo último que se le dijo a Windows
        public DrawingVisual Marco, Rotulo;
        public MatrixTransform VaMarco, VaRotulo;
        public Rect Pintada; public double LuzPintada = -1; public bool FichaPintada;
        public FormattedText Letras; public double LetrasAn;

        public Rect Ahora { get { return new Rect(Va[0], Va[1], Math.Max(1, Va[2]), Math.Max(1, Va[3])); } }
        public Rect Meta { get { return new Rect(Fin[0], Fin[1], Math.Max(1, Fin[2]), Math.Max(1, Fin[3])); } }

        public Carta(IntPtr h, Programa a, int altura)
        {
            H = h; App = a; Altura = altura;
            string t = Ui.UnaLinea(Nativo.Titulo(h));
            Titulo = t == "" ? a.Nombre : t;
            Busca = Catalogo.Plano(Titulo + " " + a.Nombre);
            Minimizada = Nativo.IsIconic(h);
            Medir();
        }

        // Lo que se ve de la ventana, sin el borde invisible. Minimizada: donde va a volver.
        public void Medir()
        {
            var l = new Lugar_();
            l.cb = Marshal.SizeOf(l);
            if (Nativo.IsIconic(H)) { if (GetWindowPlacement(H, ref l)) Real = l.normal; return; }
            Rectangulo r;
            if (DwmGetWindowAttribute(H, 9, out r, 16) == 0 && r.Ancho > 0 || Nativo.GetWindowRect(H, out r)) Real = r;
        }

        public bool Viva() { return Nativo.IsWindow(H) && Nativo.IsWindowVisible(H) && !Nativo.Fantasma(H); }
    }

    // Lo que hay detrás: la pantalla esmerilada y oscurecida con la misma cuenta que los paneles.
    // Se trabaja a un cuarto del tamaño, que esmerilado se ve igual y tarda la décima parte.
    internal class Telon
    {
        const int Paso = 4;
        readonly int w, h;
        readonly int[] px;

        public readonly Bloque Caja;             // el vidrio del buscador

        public Telon(Pantalla p, bool conCaja)
        {
            int W = p.Total.Ancho, H = p.Total.Alto;
            var f = Fondo.Sacar(p.Total.Izq, p.Total.Arr, W, H, 0, 0);
            w = W / Paso; h = H / Paso;
            int[] a = new int[w * h], b = new int[w * h];
            Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    int R = 0, G = 0, B = 0;
                    for (int j = 0; j < Paso; j++) for (int i = 0; i < Paso; i++) { int q = f.Px[(y * Paso + j) * W + x * Paso + i]; R += q >> 16 & 255; G += q >> 8 & 255; B += q & 255; }
                    a[y * w + x] = R / 16 << 16 | G / 16 << 8 | B / 16;
                }
            });
            int r = Math.Max(2, (int)(9 * p.Factor));
            for (int v = 0; v < 3; v++) { Fondo.Pasada(a, b, w, h, r); Fondo.Pasada(b, a, h, w, r); }
            float os = 0.56f - 0.30f * f.Luz / 255;
            Parallel.For(0, h, y =>
            {
                float t = Math.Max(0, 1 - y / (h * 0.30f)), luz = 6 + 12 * t * t;                // un poco de luz de arriba, como en los paneles
                for (int x = 0; x < w; x++) { int q = a[y * w + x]; a[y * w + x] = (int)((q >> 16 & 255) * os + luz) << 16 | (int)((q >> 8 & 255) * os + luz) << 8 | (int)((q & 255) * os + luz); }
            });
            px = a;
            if (!conCaja) return;
            var z = Hoja.LugarCaja(p);
            Caja = Vidrio(z, z.Height / 2, p.Factor);
        }

        // Un bloque de vidrio apoyado acá, con lugar alrededor para la sombra. Se puede llamar desde cualquier hilo:
        // por eso no arma la imagen, que en un hilo prestado le dejaría a Windows una ventana oculta por cada uno.
        public Bloque Vidrio(Rect r, double radio, double f)
        {
            int aire = (int)(Hoja.AireVidrio * f);
            var b = new Bloque { F = Pedazo((int)r.X - aire, (int)r.Y - aire, (int)r.Width + aire * 2, (int)r.Height + aire * 2), X = aire, Y = aire, An = (float)r.Width, Al = (float)r.Height, Radio = (float)radio, K = (float)f, Panel = true };
            b.Dibujar(0, b.F.W);
            return b;
        }

        public BitmapSource Imagen()
        {
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
            b.Freeze();
            return b;
        }

        // Un pedazo en su tamaño, para apoyarle vidrio encima.
        public Fondo Pedazo(int x0, int y0, int an, int al)
        {
            var chico = new Fondo { W = w, H = h };
            var f = new Fondo { W = an, H = al, Px = new int[an * al], Luz = 90 };
            Parallel.For(0, al, y =>
            {
                for (int x = 0; x < an; x++)
                {
                    float u = (x0 + x + 0.5f) / Paso, v = (y0 + y + 0.5f) / Paso;
                    f.Px[y * an + x] = (int)chico.Canal(px, u, v, 16) << 16 | (int)chico.Canal(px, u, v, 8) << 8 | (int)chico.Canal(px, u, v, 0);
                }
            });
            f.Suave = f.Px;
            return f;
        }
    }

    // La hoja de un monitor. Es maciza (las miniaturas en vivo no andan en ventanas transparentes) y entra desvaneciéndose
    // sobre lo que había, con cada miniatura saliendo de donde está su ventana.
    internal class Hoja : Window
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct Propiedades { public int que; public Rectangulo destino, origen; public byte opacidad; public int visible, soloCliente; }
        [StructLayout(LayoutKind.Sequential)]
        struct Tam { public int w, h; }
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr destino, IntPtr origen, out IntPtr id);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr id);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr id, out Tam t);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr id, ref Propiedades p);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint color, byte alfa, uint que);

        // Cada tarjeta es un dibujo aparte: al señalar otra se vuelven a pintar solo esas dos, no la pantalla entera.
        class Lienzo : FrameworkElement
        {
            public readonly VisualCollection Hijos;
            public Lienzo() { Hijos = new VisualCollection(this); }
            protected override int VisualChildrenCount { get { return Hijos.Count; } }
            protected override Visual GetVisualChild(int i) { return Hijos[i]; }
            protected override void OnRender(DrawingContext d) { d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); }       // para recibir los clics
        }

        const double Cabeza = 34, Costado = 48, AltoCaja = 48, AnchoCaja = 440, ArribaCaja = 30, AnFicha = 178, AlFicha = 100, Relleno = 14;
        internal const double AireVidrio = 34;

        public readonly Rectangulo Mon;
        public readonly List<Carta> Cartas = new List<Carta>();
        public readonly TextBox Buscar;
        public IntPtr Mango { get; private set; }
        public bool Lista;                      // ya se fue: falta cerrarla

        readonly Pantalla pantalla;
        readonly bool principal;
        readonly double f, e = Barra.Escala;
        readonly Lienzo lienzo = new Lienzo();
        readonly Grid vidrios = new Grid { IsHitTestVisible = false };
        readonly FrameworkElement caja;
        readonly TranslateTransform bajaCaja = new TranslateTransform();
        Telon telon;
        double alfa, metaAlfa = 1;
        bool animando, terminada, yendose;
        // Con un reloj propio y no con los cuadros de WPF: las miniaturas las mueve Windows y no tienen que esperar a que se redibuje la hoja.
        readonly DispatcherTimer reloj = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(7) };
        readonly Stopwatch pulso = new Stopwatch();
        readonly DrawingVisual aviso = new DrawingVisual();
        string avisado = "";
        DateTime seFue;

        public Hoja(Pantalla p, bool principal)
        {
            pantalla = p; Mon = p.Total; f = p.Factor; this.principal = principal;
            Title = "Shoreglass ventanas";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = principal; Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Background = Brushes.Black;
            FontFamily = Ui.Letra;
            Left = Mon.Izq / e; Top = Mon.Arr / e; Width = Mon.Ancho / e; Height = Mon.Alto / e;
            Resources.MergedDictionaries.Add(Ui.r);
            lienzo.Hijos.Add(aviso);
            reloj.Tick += delegate { Cuadro(); };
            if (principal)
            {
                Buscar = new TextBox { Style = (Style)Ui.r["Buscador"], Background = Brushes.Transparent };
                caja = Caja();
                Buscar.TextChanged += delegate { Todas.Filtrar(Buscar.Text); };
                PreviewKeyDown += delegate(object s, KeyEventArgs a)
                {
                    if (!Buscar.IsKeyboardFocused) Keyboard.Focus(Buscar);          // lo que escribas va siempre al buscador
                    a.Handled = Todas.Tecla(a.Key == Key.System ? a.SystemKey : a.Key, Keyboard.Modifiers);
                };
                Activated += delegate { Keyboard.Focus(Buscar); };
            }
            SourceInitialized += delegate
            {
                Mango = principal ? new WindowInteropHelper(this).Handle : Ui.SinFoco(this);
                int recta = 1, sin = 1;
                DwmSetWindowAttribute(Mango, 33, ref recta, 4);
                DwmSetWindowAttribute(Mango, 3, ref sin, 4);                 // sin la animación de Windows: la entrada es la mía
                HwndSource.FromHwnd(Mango).AddHook(Oreja);
                Nativo.SetWindowLong(Mango, -20, Nativo.GetWindowLong(Mango, -20) | 0x80080);
                SetLayeredWindowAttributes(Mango, 0, 0, 2);
                Nativo.SetWindowPos(Mango, new IntPtr(-1), Mon.Izq, Mon.Arr, Mon.Ancho, Mon.Alto, 0x10);
            };
            Loaded += delegate { Miniaturas(); Acomodar(); };
            Closed += delegate { Soltar(); };
            Apps.IconoListo += AlIcono;
        }

        IntPtr Oreja(IntPtr h, int m, IntPtr w, IntPtr l, ref bool ok)
        {
            // WPF le saca lo translúcido cada vez que toca el estilo de la ventana: acá se lo vuelvo a poner.
            if (m == 0x7C) { if (w.ToInt32() == -20) Marshal.WriteInt32(l, 4, Marshal.ReadInt32(l, 4) | 0x80000); ok = true; }
            if (m == 0x7E) Dispatcher.BeginInvoke((Action)Todas.Cerrar);     // cambiaron las pantallas
            return IntPtr.Zero;
        }

        FrameworkElement Caja()
        {
            var pista = Ui.Texto(Tr.E("Buscar una ventana", "Search for a window"), 15, false, 140);
            pista.IsHitTestVisible = false; pista.Margin = new Thickness(3, 0, 0, 0);
            Buscar.TextChanged += delegate { pista.Visibility = Buscar.Text == "" ? Visibility.Visible : Visibility.Collapsed; };
            var g = new Grid { Margin = new Thickness(0, 0, 18, 0) };
            g.Children.Add(pista); g.Children.Add(Buscar);
            var lupa = Ui.Dibujo(Dibujos.Lupa, 18); lupa.Margin = new Thickness(19, 0, 12, 0);
            var d = new DockPanel { Width = AnchoCaja, Height = AltoCaja, LayoutTransform = new ScaleTransform(f / e, f / e), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, Math.Round(ArribaCaja * f) / e, 0, 0), RenderTransform = bajaCaja, Background = Brushes.Transparent };
            DockPanel.SetDock(lupa, Dock.Left);
            d.Children.Add(lupa); d.Children.Add(g);
            return d;
        }

        public void Preparar(Telon t)
        {
            telon = t;
            var g = new Grid();
            var atras = new Image { Source = t.Imagen(), Stretch = Stretch.Fill, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(atras, BitmapScalingMode.Linear);
            g.Children.Add(atras); g.Children.Add(vidrios);
            if (principal)
            {
                var i = Apoyar(t.Caja, LugarCaja(pantalla));
                i.RenderTransform = bajaCaja;
                g.Children.Add(i);
            }
            g.Children.Add(lienzo);
            if (caja != null) g.Children.Add(caja);
            Content = g;
        }

        internal static Rect LugarCaja(Pantalla p) { double f = p.Factor, an = Math.Round(AnchoCaja * f); return new Rect((p.Total.Ancho - (int)an) / 2, Math.Round(ArribaCaja * f), an, Math.Round(AltoCaja * f)); }

        // Pone un vidrio ya hecho en su lugar, contando el aire que trae alrededor.
        Image Apoyar(Bloque b, Rect r)
        {
            var s = b.Imagen();
            int aire = (int)(AireVidrio * f);
            return new Image { Source = s, Stretch = Stretch.Fill, Width = s.PixelWidth / e, Height = s.PixelHeight / e, Margin = new Thickness(((int)r.X - aire) / e, ((int)r.Y - aire) / e, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
        }

        void AlIcono() { Dispatcher.BeginInvoke((Action)delegate { if (!terminada) foreach (var c in Cartas) Pintar(c, true); }); }

        // ---------- miniaturas ----------

        void Miniaturas()
        {
            // De atrás hacia adelante: Windows dibuja arriba la última que se registra, y al salir volando se tapan como en la pantalla.
            foreach (var c in Cartas.OrderByDescending(z => z.Altura))
            {
                Registrar(c);
                Tam t;
                if (c.Mini != IntPtr.Zero && DwmQueryThumbnailSourceSize(c.Mini, out t) == 0 && t.w > 0 && t.h > 0 && !(c.Minimizada && t.w <= 200)) { c.An = t.w; c.Al = t.h; }
                else { c.An = 0; c.Al = 0; }                    // minimizada desde siempre, por ejemplo
                if (c.Minimizada) continue;
                c.Va[0] = c.Real.Izq - Mon.Izq; c.Va[1] = c.Real.Arr - Mon.Arr; c.Va[2] = c.Real.Ancho; c.Va[3] = c.Real.Alto;
                c.Va[4] = c.An > 0 ? 1 : 0;
                Mandar(c);
            }
        }

        void Registrar(Carta c)
        {
            if (c.Mini != IntPtr.Zero) DwmUnregisterThumbnail(c.Mini);
            IntPtr id;
            c.Mini = DwmRegisterThumbnail(Mango, c.H, out id) == 0 ? id : IntPtr.Zero;
            c.Opaca = -1;
        }

        // Le dice a Windows dónde dibujarla, solo si cambió.
        void Mandar(Carta c)
        {
            if (c.Mini == IntPtr.Zero || c.An == 0) return;
            var r = Inflada(c);
            var z = new Rectangulo { Izq = (int)Math.Round(r.Left), Arr = (int)Math.Round(r.Top), Der = (int)Math.Round(r.Right), Aba = (int)Math.Round(r.Bottom) };
            int o = (int)(255 * Math.Max(0, Math.Min(1, (fichas && c.Minimizada ? 0 : c.Va[4]) * c.Brillo)));
            if (o == c.Opaca && z.Equals(c.Puesta)) return;
            c.Opaca = o; c.Puesta = z;
            var p = new Propiedades { que = 1 | 4 | 8, destino = z, opacidad = (byte)o, visible = o > 0 ? 1 : 0 };
            DwmUpdateThumbnailProperties(c.Mini, ref p);
        }

        // La señalada crece apenas.
        Rect Inflada(Carta c)
        {
            var r = c.Ahora;
            double k = c.Luz * 2 * f * alfa;
            if (c.Al > 0 && r.Height > 40) r.Inflate(k * r.Width / r.Height, k);
            return r;
        }

        // ---------- dónde va cada una ----------

        // Las que pasan el filtro, en el orden en que se leen.
        public IEnumerable<Carta> Vistas { get { return Cartas.Where(c => !c.Afuera && !c.Minimizada).Concat(Cartas.Where(c => !c.Afuera && c.Minimizada)); } }

        bool fichas;                                    // demasiadas minimizadas para mostrarles la imagen
        Rect balda;                                     // el estante de las minimizadas
        Rect vista;                                     // el que tiene hecho el vidrio
        int vez;

        internal Rect ZonaGrande
        {
            get
            {
                double x = Costado * f, y = (principal ? ArribaCaja + AltoCaja + 22 : 34) * f, abajo = balda.Height == 0 ? Mon.Alto - 40 * f : balda.Top - 24 * f;
                return new Rect(x, y, Mon.Ancho - 2 * x, Math.Max(80 * f, abajo - y));
            }
        }
        internal Rect Balda { get { return balda; } }

        public void Acomodar()
        {
            if (yendose) return;
            Estante(Cartas.Where(c => !c.Afuera && c.Minimizada).ToList());
            VidrioBalda();
            var l = Cartas.Where(c => !c.Afuera && !c.Minimizada).ToList();
            double[] celdas;
            var r = Repartir(l.Select(c => c.An > 0 ? new Size(c.An, c.Al) : new Size(Math.Max(200, c.Real.Ancho), Math.Max(140, c.Real.Alto))).ToList(), ZonaGrande, f, out celdas);
            for (int i = 0; i < l.Count; i++) Poner(l[i], r[i], celdas[i]);
            // Las que no van se achican en su lugar mientras se apagan.
            foreach (var c in Cartas.Where(z => z.Afuera && z.Fin[4] > 0)) { var m = c.Meta; m.Inflate(-m.Width * 0.08, -m.Height * 0.08); Poner(c, m, c.Celda); c.Fin[4] = 0; }
            Animar();
        }

        void Poner(Carta c, Rect r, double celda)
        {
            // Entra desde su lugar: si estaba apagada, aparece creciendo ahí mismo y no cruzando la pantalla.
            if (c.Va[4] < 0.02 && (c.Va[2] == 0 || c.Fin[4] == 0)) { var z = r; z.Inflate(-r.Width * 0.08, -r.Height * 0.08); c.Va[0] = z.X; c.Va[1] = z.Y; c.Va[2] = z.Width; c.Va[3] = z.Height; Array.Clear(c.Vel, 0, 5); }
            c.Fin[0] = r.X; c.Fin[1] = r.Y; c.Fin[2] = r.Width; c.Fin[3] = r.Height; c.Fin[4] = 1; c.Celda = celda;
        }

        // Abajo, sobre un vidrio aparte. Si son muchas van sin imagen y en varias filas.
        void Estante(List<Carta> l)
        {
            if (l.Count == 0) { balda = new Rect(); return; }
            double an = AnFicha * f, junta = 10 * f, re = Relleno * f, lugar = Mon.Ancho - 2 * Costado * f - 2 * re;
            int caben = Math.Max(1, (int)((lugar + junta) / (an + junta)));
            fichas = l.Count > caben;
            int filas = 1;
            if (fichas)
            {
                filas = Math.Min(3, (l.Count + caben - 1) / caben);
                caben = (l.Count + filas - 1) / filas;
                an = Math.Min(an, (lugar + junta) / caben - junta);
            }
            else caben = l.Count;
            double alFila = (fichas ? Cabeza + 4 : Cabeza + AlFicha) * f, w = caben * (an + junta) - junta + 2 * re, h = filas * alFila + (filas - 1) * 4 * f + 2 * re - (fichas ? 0 : 4 * f);
            balda = new Rect(Math.Round((Mon.Ancho - w) / 2), Math.Round(Mon.Alto - 26 * f - h), Math.Round(w), Math.Round(h));
            for (int i = 0; i < l.Count; i++)
            {
                int fila = i / caben, enFila = Math.Min(caben, l.Count - fila * caben);
                double x = (Mon.Ancho - (enFila * (an + junta) - junta)) / 2 + i % caben * (an + junta), y = balda.Top + re + fila * (alFila + 4 * f);
                var c = l[i];
                if (fichas) { Poner(c, new Rect(x, y + alFila, an, 1), an); continue; }
                double k = c.An > 0 ? Math.Min(an / c.An, AlFicha * f / c.Al) : 0, tw = c.An > 0 ? c.An * k : an, th = c.An > 0 ? c.Al * k : AlFicha * f;
                Poner(c, new Rect(x + (an - tw) / 2, y + (Cabeza - 4) * f + (AlFicha * f - th) / 2, tw, th), Math.Min(an, Math.Max(150 * f, tw)));
            }
        }

        // La cuenta de la grilla: prueba con una fila, con dos, con tres... y se queda con la que deja las miniaturas más grandes.
        // Nadie se deforma ni pasa de su tamaño real, y todas las de la hoja tienen el mismo alto si su ventana da para eso.
        internal static Rect[] Repartir(List<Size> t, Rect z, double f, out double[] celdas)
        {
            int n = t.Count;
            var mejor = new Rect[n];
            celdas = new double[n];
            if (n == 0) return mejor;
            double aire = f * (n > 24 ? 20 : n > 8 ? 22 : 30), cab = Cabeza * f, puntos = -1;
            var peso = t.Select(s => Math.Max(0.5, Math.Min(2.4, s.Width / s.Height))).ToList();
            double total = peso.Sum();
            Func<Size, double, double> escala = (s, h) => Math.Min(0.86, Math.Min(h / s.Height, 2.4 * h / s.Width));
            foreach (double piso in new[] { 150, 104, 64, 34 })            // ancho mínimo, para que entre el título
            {
                double min = piso * f;
                for (int filas = 1; filas <= n; filas++)
                {
                    var de = new List<int>[filas];
                    for (int i = 0; i < filas; i++) de[i] = new List<int>();
                    double va = 0;
                    for (int i = 0; i < n; i++) { de[Math.Min(filas - 1, (int)((va + peso[i] / 2) / total * filas))].Add(i); va += peso[i]; }
                    double tope = (z.Height - filas * cab - (filas - 1) * aire) / filas;
                    if (tope < (piso > 34 ? 24 : 6) * f) break;
                    if (de.Any(q => q.Count == 0) || de.Any(q => q.Count * (min + aire) - aire > z.Width)) continue;
                    Func<List<int>, double, double> ancho = (q, h) => q.Sum(i => Math.Max(min, t[i].Width * escala(t[i], h))) + (q.Count - 1) * aire;
                    double bajo = 0, alto = tope;
                    if (de.All(q => ancho(q, tope) <= z.Width)) bajo = tope;
                    else for (int v = 0; v < 24; v++) { double m = (bajo + alto) / 2; if (de.All(q => ancho(q, m) <= z.Width)) bajo = m; else alto = m; }
                    double p = t.Sum(s => { double k = escala(s, bajo); return s.Width * s.Height * k * k; });
                    if (p <= puntos) continue;
                    puntos = p;
                    var altos = de.Select(q => q.Max(i => t[i].Height * escala(t[i], bajo))).ToList();
                    // Lo que sobra de alto se reparte entre las filas, sin pasarse.
                    double junta = Math.Min(aire * 2, filas < 2 ? 0 : aire + (z.Height - altos.Sum() - filas * cab - (filas - 1) * aire) / (filas + 1));
                    double y = z.Y + (z.Height - altos.Sum() - filas * cab - (filas - 1) * junta) / 2;
                    for (int q = 0; q < filas; q++)
                    {
                        double x = z.X + (z.Width - ancho(de[q], bajo)) / 2;
                        foreach (int i in de[q])
                        {
                            double k = escala(t[i], bajo), w = t[i].Width * k, h = t[i].Height * k, c = Math.Max(min, w);
                            mejor[i] = new Rect(x + (c - w) / 2, y + cab + (altos[q] - h) / 2, w, h);
                            celdas[i] = c;
                            x += c + aire;
                        }
                        y += altos[q] + cab + junta;
                    }
                }
                if (puntos >= 0) break;
            }
            return mejor;
        }

        // ---------- movimiento ----------

        public void Animar()
        {
            if (animando || terminada) return;
            animando = true;
            pulso.Reset();
            reloj.Start();
        }

        void Frenar() { animando = false; reloj.Stop(); }

        void Cuadro()
        {
            double dt = pulso.IsRunning ? Math.Min(0.04, pulso.Elapsed.TotalSeconds) : 0.008;
            pulso.Restart();
            Registro.Medir("animar todas", delegate { Ui.Probar(delegate { Avanzar(dt); }); });
        }

        static bool Resorte(ref double x, ref double v, double meta, double fuerza, double freno, double dt, double cerca)
        {
            if (x == meta && v == 0) return true;
            for (int i = 0; i < 6; i++) { v += ((meta - x) * fuerza - v * freno) * dt / 6; x += v * dt / 6; }
            if (Math.Abs(x - meta) > cerca || Math.Abs(v) > cerca * 30) return false;
            x = meta; v = 0;
            return true;
        }

        internal void Avanzar(double dt)
        {
            if (terminada) return;
            if (!yendose) Todas.PrimerCuadro();
            double fuerza = yendose ? 1900 : 1500, freno = yendose ? 86 : 74;
            bool quieto = true;
            bool cambia = alfa != metaAlfa;
            if (cambia)
            {
                alfa = Math.Max(0, Math.Min(1, alfa + (metaAlfa > alfa ? dt / 0.14 : -dt / 0.16)));
                SetLayeredWindowAttributes(Mango, 0, (byte)(255 * alfa * (2 - alfa)), 2);
                quieto = alfa == metaAlfa;
            }
            bajaCaja.Y = (alfa * (2 - alfa) - 1) * 14 * f / e;
            foreach (var c in Cartas)
            {
                bool q = true;
                double brilloAntes = c.Brillo, luzAntes = c.Luz;
                double[] va = (double[])c.Va.Clone();
                for (int i = 0; i < 5; i++) q &= Resorte(ref c.Va[i], ref c.Vel[i], c.Fin[i], fuerza, freno, dt, i == 4 ? 0.004 : 0.3);
                double luz = c == Todas.Elegida && !yendose ? 1 : 0;
                c.Luz += (luz - c.Luz) * (1 - Math.Exp(-dt * 24));
                if (Math.Abs(luz - c.Luz) < 0.01) c.Luz = luz; else q = false;
                if (c.Cerrando != DateTime.MinValue)
                {
                    if ((DateTime.Now - c.Cerrando).TotalMilliseconds > 2500) c.Cerrando = DateTime.MinValue;       // no se cerró: vuelve a verse normal
                    q = false;
                }
                double brillo = c.Cerrando != DateTime.MinValue ? 0.45 : 1;
                c.Brillo += (brillo - c.Brillo) * (1 - Math.Exp(-dt * 20));
                if (Math.Abs(brillo - c.Brillo) < 0.01) c.Brillo = brillo; else q = false;
                Mandar(c);
                if (cambia || c.Marco == null || c.Brillo != brilloAntes || c.Luz != luzAntes || !va.SequenceEqual(c.Va)) Pintar(c);
                quieto &= q;
            }
            foreach (var c in Cartas.Where(z => z.Muerta && z.Va[4] < 0.01).ToList()) { if (c.Mini != IntPtr.Zero) DwmUnregisterThumbnail(c.Mini); if (c.Marco != null) { lienzo.Hijos.Remove(c.Marco); lienzo.Hijos.Remove(c.Rotulo); } Cartas.Remove(c); }
            Avisar();
            if (yendose && (quieto || alfa == 0 && (DateTime.Now - seFue).TotalMilliseconds > 420)) { Frenar(); Lista = true; Todas.Listo(); return; }
            if (quieto) Frenar();
        }

        // Cuando el estante cambia de tamaño, el vidrio nuevo se hace en otro hilo y reemplaza al anterior fundiéndose.
        void VidrioBalda()
        {
            Rect r = balda.Height > 0 ? balda : Rect.Empty;
            if (r == vista) return;
            vista = r;
            int esta = ++vez;
            if (r.IsEmpty) { CambiarVidrio(null); return; }
            Task.Run(delegate { return telon.Vidrio(r, 22 * f, f); }).ContinueWith(delegate(Task<Bloque> t)
            {
                if (t.IsFaulted) { Registro.Error(t.Exception); return; }
                Dispatcher.BeginInvoke((Action)delegate { if (esta == vez && !terminada) CambiarVidrio(Apoyar(t.Result, r)); });
            });
        }

        void CambiarVidrio(Image nuevo)
        {
            foreach (Image i in vidrios.Children.OfType<Image>().ToList())
            {
                var viejo = i;
                var a = Ui.Suave(viejo.Opacity, 0, 170);
                a.Completed += delegate { vidrios.Children.Remove(viejo); };
                viejo.BeginAnimation(OpacityProperty, a);
            }
            if (nuevo == null) return;
            vidrios.Children.Add(nuevo);
            nuevo.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 150));
        }

        // Cada una vuelve a su lugar y la hoja se desvanece. La elegida va por encima.
        public void Irse(Carta con)
        {
            yendose = true; metaAlfa = 0; seFue = DateTime.Now;
            IsHitTestVisible = false;
            Nativo.SetWindowLong(Mango, -20, Nativo.GetWindowLong(Mango, -20) | 0x20);          // los clics pasan de largo
            foreach (var c in Cartas)
            {
                c.Cerrando = DateTime.MinValue;
                if (c.Minimizada) { c.Fin[4] = 0; continue; }
                if (c == con) { Registrar(c); Mandar(c); }
                if (c.Afuera) continue;
                c.Medir();
                c.Fin[0] = c.Real.Izq - Mon.Izq; c.Fin[1] = c.Real.Arr - Mon.Arr; c.Fin[2] = c.Real.Ancho; c.Fin[3] = c.Real.Alto;
            }
            Animar();
        }

        void Soltar()
        {
            foreach (var c in Cartas) if (c.Mini != IntPtr.Zero) { DwmUnregisterThumbnail(c.Mini); c.Mini = IntPtr.Zero; }
            Apps.IconoListo -= AlIcono;
        }

        public void Terminar() { terminada = true; Frenar(); Soltar(); Close(); }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs a)
        {
            base.OnClosing(a);
            if (terminada || Application.Current == null) return;
            a.Cancel = true;                            // Alt+F4
            Todas.Cerrar();
        }

        // ---------- mouse ----------

        Point visto = new Point(-1, -1);
        Carta apretada;
        bool enCruz, apretoCruz;

        static Point Pixeles(MouseEventArgs a, Lienzo l, double e) { var p = a.GetPosition(l); return new Point(p.X * e, p.Y * e); }

        // La tarjeta entera: el título y la imagen.
        Rect Tarjeta(Carta c, Rect r)
        {
            double an = Math.Max(c.Celda, r.Width), sube = (fichas && c.Minimizada ? Cabeza + 4 : c.Minimizada ? Cabeza - 4 : Cabeza) * f;
            if (c.Minimizada && !fichas) return new Rect(r.X + r.Width / 2 - an / 2, balda.Top + Relleno * f, an, sube + AlFicha * f);
            return new Rect(r.X + r.Width / 2 - an / 2, r.Y - sube, an, sube + (fichas && c.Minimizada ? 0 : r.Height));
        }

        // Vacía si la tarjeta es tan angosta que solo entra el ícono.
        Rect Cruz(Carta c, Rect t)
        {
            bool ficha = fichas && c.Minimizada;
            return t.Width < 60 * f ? Rect.Empty : new Rect(t.Right - (ficha ? 30 : 26) * f, t.Top + (ficha ? 6 : 2) * f, 26 * f, 26 * f);
        }

        internal Carta En(Point p)
        {
            foreach (var c in Vistas) { var r = Tarjeta(c, c.Meta); r.Inflate(6 * f, 6 * f); if (r.Contains(p)) return c; }
            return null;
        }

        internal void Paso(Point p)
        {
            if (p == visto) return;                     // no se movió el mouse, se movieron las ventanas abajo de él
            bool primera = visto.X < 0;
            visto = p;
            if (primera) return;
            var c = En(p);
            bool z = c != null && Cruz(c, Tarjeta(c, c.Meta)).Contains(p);
            Cursor = c != null ? Cursors.Hand : Cursors.Arrow;
            if (z != enCruz && c == null) enCruz = z;
            if (c != null) Todas.Marcar(c);
            if (z != enCruz) { enCruz = z; if (Todas.Elegida != null && Cartas.Contains(Todas.Elegida)) Pintar(Todas.Elegida, true); }
        }

        internal void Aprieta(Point p, MouseButton b)
        {
            apretada = En(p);
            apretoCruz = apretada != null && Cruz(apretada, Tarjeta(apretada, apretada.Meta)).Contains(p);
        }

        internal void Suelta(Point p, MouseButton b)
        {
            var c = En(p);
            if (c != apretada || !Todas.Abierta || b != MouseButton.Left && b != MouseButton.Middle) return;
            if (c == null) { if (b == MouseButton.Left && !(balda.Height > 0 && balda.Contains(p))) Todas.Cerrar(); }
            else if (b == MouseButton.Middle || apretoCruz && Cruz(c, Tarjeta(c, c.Meta)).Contains(p)) Todas.CerrarVentana(c);
            else if (!apretoCruz) Todas.Elegir(c);
            apretada = null;
        }

        bool EnCaja(MouseEventArgs a) { return caja != null && caja.IsMouseOver; }
        protected override void OnMouseMove(MouseEventArgs a) { base.OnMouseMove(a); Ui.Probar(delegate { Paso(Pixeles(a, lienzo, e)); }); }
        protected override void OnMouseDown(MouseButtonEventArgs a) { base.OnMouseDown(a); if (!EnCaja(a)) Aprieta(Pixeles(a, lienzo, e), a.ChangedButton); }
        protected override void OnMouseUp(MouseButtonEventArgs a) { base.OnMouseUp(a); if (!EnCaja(a)) Ui.Probar(delegate { Suelta(Pixeles(a, lienzo, e), a.ChangedButton); }); }

        // ---------- dibujo ----------

        static Brush B(double alfa, byte r, byte g, byte b) { var s = new SolidColorBrush(Color.FromArgb((byte)(255 * Math.Max(0, Math.Min(1, alfa))), r, g, b)); s.Freeze(); return s; }
        static Pen P(Brush b, double g) { var p = new Pen(b, g) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }

        static readonly Typeface fina = new Typeface(Ui.Letra, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), gorda = new Typeface(Ui.Letra, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        // El marco y el título se dibujan una vez, para el lugar donde la ventana va a quedar. Mientras viaja solo se corren y se estiran.
        void Pintar(Carta c, bool denuevo = false)
        {
            if (c.Marco == null)
            {
                lienzo.Hijos.Add(c.Marco = new DrawingVisual { Transform = c.VaMarco = new MatrixTransform() });
                lienzo.Hijos.Add(c.Rotulo = new DrawingVisual { Transform = c.VaRotulo = new MatrixTransform() });
            }
            Rect m = c.Meta, r = Inflada(c);
            bool ficha = fichas && c.Minimizada;
            if (denuevo || m != c.Pintada || c.Luz != c.LuzPintada || ficha != c.FichaPintada)
            {
                c.Pintada = m; c.LuzPintada = c.Luz; c.FichaPintada = ficha;
                using (var d = c.Marco.RenderOpen()) Marco(d, c, m, ficha);
                using (var d = c.Rotulo.RenderOpen()) Rotulo(d, c, Tarjeta(c, m), ficha);
            }
            Rect t = Tarjeta(c, r), t0 = Tarjeta(c, m);
            double x = r.Width / m.Width, y = r.Height / m.Height, o = Math.Max(0, Math.Min(1, c.Va[4])) * (yendose ? alfa : 1) * c.Brillo;
            c.VaMarco.Matrix = ficha ? new Matrix(1 / e, 0, 0, 1 / e, (t.X - t0.X) / e, (t.Y - t0.Y) / e) : new Matrix(x / e, 0, 0, y / e, (r.X - m.X * x) / e, (r.Y - m.Y * y) / e);
            c.VaRotulo.Matrix = new Matrix(1 / e, 0, 0, 1 / e, Math.Round(t.X - t0.X) / e, Math.Round(t.Y - t0.Y) / e);
            c.Marco.Opacity = o;
            c.Rotulo.Opacity = o * Math.Max(0, alfa * 1.6 - 0.6);           // el título aparece cuando la miniatura ya está llegando
        }

        void Avisar()
        {
            string nada = Vistas.Any() || yendose ? null : Cartas.Count > 0 && principal ? Tr.E("Ninguna ventana coincide", "No window matches") : Cartas.Count > 0 ? null : principal && Todas.Hojas.All(h => h.Cartas.Count == 0) ? Tr.E("No hay ventanas abiertas", "No open windows") : Tr.E("No hay ventanas en esta pantalla", "No windows on this screen");
            if (nada == Tr.E("No hay ventanas en esta pantalla", "No windows on this screen") && Todas.Hojas[0].Buscar.Text != "") nada = principal && !Todas.Hojas.Any(h => h.Vistas.Any()) ? Tr.E("Ninguna ventana coincide", "No window matches") : null;
            if (nada == avisado) return;
            avisado = nada;
            aviso.Transform = new ScaleTransform(1 / e, 1 / e);
            using (var d = aviso.RenderOpen()) if (nada != null) { var t = new FormattedText(nada, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, fina, 16 * f, B(0.55, 255, 255, 255), 1); d.DrawText(t, new Point(Math.Round((Mon.Ancho - t.Width) / 2), Math.Round(Mon.Alto * 0.46))); }
        }

        void Marco(DrawingContext d, Carta c, Rect r, bool ficha)
        {
            if (c.Luz > 0)
            {
                var m = Tarjeta(c, r); m.Inflate((ficha ? 4 : 7) * f, (ficha ? 0 : 7) * f);
                double ra = (ficha ? 11 : 13) * f;
                d.DrawRoundedRectangle(B(0.13 * c.Luz, 255, 255, 255), P(B(0.95 * c.Luz, 64, 156, 255), 2 * f), m, ra, ra);
            }
            if (ficha) return;
            if (c.An > 0)
            {
                // Sombra corta alrededor de la imagen y un filo de luz, para que se despegue del vidrio.
                for (int i = 4; i >= 1; i--) { var s = r; s.Offset(0, 1.5 * f); s.Inflate(i * 1.8 * f, i * 1.8 * f); d.DrawRoundedRectangle(B(0.075, 0, 0, 0), null, s, (i * 1.8 + 1) * f, (i * 1.8 + 1) * f); }
                d.DrawRectangle(B(0.35, 0, 0, 0), P(B(0.22, 255, 255, 255), Math.Max(1, f)), Rect.Inflate(r, 0.5, 0.5));
                return;
            }
            d.DrawRoundedRectangle(B(0.10, 255, 255, 255), P(B(0.14, 255, 255, 255), Math.Max(1, f)), r, 8 * f, 8 * f);
            Icono(d, c, r.X + r.Width / 2, r.Y + r.Height / 2, Math.Round(Math.Min(48 * f, r.Height * 0.55)));
        }

        void Rotulo(DrawingContext d, Carta c, Rect t, bool ficha)
        {
            double medio = Math.Round(t.Top + (ficha ? (Cabeza + 4) / 2 : c.Minimizada ? 14 : 15) * f), lado = Math.Round(20 * f), borde = (ficha ? 8 : 0) * f;
            if (t.Width < 60 * f) { Icono(d, c, t.X + t.Width / 2, medio, lado); return; }         // solo entra el ícono
            Icono(d, c, Math.Round(t.X + borde + lado / 2), medio, lado);
            double x = Math.Round(t.X + borde + lado + 8 * f), an = Math.Floor(t.Right - x - (c.Luz > 0 ? 30 * f : borde));       // la cruz ocupa lugar solo cuando se ve
            if (an > 8)
            {
                if (c.Letras == null || c.LetrasAn != an)
                {
                    c.Letras = new FormattedText(c.Titulo, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, gorda, 13.5 * f, Brushes.White, 1) { MaxTextWidth = an, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
                    c.LetrasAn = an;
                }
                d.DrawText(c.Letras, new Point(x, Math.Round(medio - c.Letras.Height / 2 - 0.5 * f)));
            }
            if (c.Luz == 0) return;
            var z = Cruz(c, t);
            bool roja = enCruz && c == Todas.Elegida;
            if (roja) d.DrawRoundedRectangle(B(c.Luz, 196, 43, 43), null, z, 7 * f, 7 * f);
            var l = P(B(c.Luz * (roja ? 1 : 0.8), 255, 255, 255), 1.5 * f);
            double q = 4.5 * f, a = z.X + z.Width / 2, b = z.Y + z.Height / 2;
            d.DrawLine(l, new Point(a - q, b - q), new Point(a + q, b + q)); d.DrawLine(l, new Point(a + q, b - q), new Point(a - q, b + q));
        }

        void Icono(DrawingContext d, Carta c, double cx, double cy, double lado)
        {
            bool carga;
            var s = Apps.IconoYa(c.App, (int)lado, out carga);
            if (s != null) d.DrawImage(s, new Rect(Math.Round(cx - lado / 2), Math.Round(cy - lado / 2), lado, lado));
        }

        // Para las pruebas: la hoja tal como está, sin las miniaturas, que las dibuja Windows.
        internal BitmapSource Retrato()
        {
            UpdateLayout();
            var b = new RenderTargetBitmap(Mon.Ancho, Mon.Alto, 96 * e, 96 * e, PixelFormats.Pbgra32);
            b.Render((Visual)Content);
            return b;
        }

        internal bool Quieta { get { return !animando; } }
        internal double Alfa { get { return alfa; } }
    }
}
