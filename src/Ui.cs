using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Shoreglass
{
    public static class Dibujos
    {
        static Geometry G(string s) { var g = Geometry.Parse(s); g.Freeze(); return g; }

        // Todos en un cuadro de 18 x 18.
        public static readonly Geometry
            Flecha = G("M3.5,11.5 L9,6 14.5,11.5"),
            Wifi = G("M1,7 A11.5,11.5 0 0 1 17,7 M4,10.4 A7.2,7.2 0 0 1 14,10.4 M7,13.7 A3,3 0 0 1 11,13.7"),
            Cable = G("M2,2.5 H16 V12 H2 Z M9,12 V15.5 M5.5,15.5 H12.5"),
            SinRed = G("M1,7 A11.5,11.5 0 0 1 17,7 M4,10.4 A7.2,7.2 0 0 1 14,10.4 M7,13.7 A3,3 0 0 1 11,13.7 M3,16 L15,2"),
            Lupa = G("M7.5,2 A5.5,5.5 0 1 1 7.49,2 M11.6,11.6 L16,16"),
            Apagar = G("M9,1.5 V8.5 M5,4 A6.5,6.5 0 1 0 13,4"),
            Tuerca = G("M2,5 H10 M14,5 H16 M2,13 H4 M8,13 H16 M12,3 A2,2 0 1 1 11.99,3 M6,11 A2,2 0 1 1 5.99,11"),
            Azul = G("M5,5.5 L13,12.5 9,16 V2 L13,5.5 5,12.5"),
            Tilde = G("M3.5,9.5 L7.5,13.5 14.5,5"),
            Izquierda = G("M11,4 L6,9 11,14"),
            Derecha = G("M7,4 L12,9 7,14"),
            Campana = G("M4,13 V8 A5,5 0 0 1 14,8 V13 M2.5,13 H15.5 M7.5,15.8 H10.5"),
            CampanaMuda = G("M4,13 V8 A5,5 0 0 1 14,8 V13 M2.5,13 H15.5 M7.5,15.8 H10.5 M2.5,2 L15.5,15.5"),
            Hoja = G("M4.4,13.4 C1.8,7.4 7,3 15.6,2.6 C16,10.6 11.2,15.8 4.4,13.4 Z M2.4,16.2 C4.4,12 7.4,8.8 11.4,6.8"),
            Pila = G("M1.5,5.5 H14 V12.5 H1.5 Z M16.3,8 V10 M4,8 V10 M6.5,8 V10 M9,8 V10"),
            Luna = G("M15,10.5 A6.5,6.5 0 1 1 7.5,3 A5.2,5.2 0 0 0 15,10.5 Z"),
            Monitor = G("M2,3 H16 V12.5 H2 Z M6,15.5 H12");
        static readonly Geometry
            Mudo = G("M2,7 V11 H5 L9,14.5 V3.5 L5,7 Z M12,7 L16,11 M16,7 L12,11"),
            Bajo = G("M2,7 V11 H5 L9,14.5 V3.5 L5,7 Z M11.5,6.7 A3.4,3.4 0 0 1 11.5,11.3"),
            Fuerte = G("M2,7 V11 H5 L9,14.5 V3.5 L5,7 Z M11.5,6.7 A3.4,3.4 0 0 1 11.5,11.3 M13.6,4.4 A6.8,6.8 0 0 1 13.6,13.6");

        public static Geometry Parlante(int v) { return v <= 0 ? Mudo : v < 50 ? Bajo : Fuerte; }
    }

    // Piezas de interfaz que comparten los paneles.
    public static class Ui
    {
        public static readonly FontFamily Letra = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static readonly Color Azul = Color.FromRgb(64, 156, 255);
        public static bool MenuAbierto;

        public static Brush Blanco(byte alfa) { return new SolidColorBrush(Color.FromArgb(alfa, 255, 255, 255)); }

        public static string UnaLinea(string s) { return s.Replace('\r', ' ').Replace('\n', ' '); }
        public static string Corto(string s, int n) { s = UnaLinea(s); return s.Length > n ? s.Substring(0, n - 1) + "…" : s; }

        public static System.Windows.Media.Animation.DoubleAnimation Suave(double de, double a, int ms)
        {
            return new System.Windows.Media.Animation.DoubleAnimation(de, a, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } };
        }

        // Para ventanas que no pueden ser transparentes: suben unos píxeles al abrirse.
        public static void Subir(Window w, double cuanto) { w.BeginAnimation(Window.TopProperty, new System.Windows.Media.Animation.DoubleAnimation(w.Top + cuanto, w.Top, TimeSpan.FromMilliseconds(170)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop, EasingFunction = new System.Windows.Media.Animation.CubicEase() }); }

        // Ventana que recibe clics sin robarle el foco a lo que estás usando.
        public static IntPtr SinFoco(Window w, Action alVolver = null, Func<int[]> debe = null)
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            Nativo.SetWindowLong(h, -20, Nativo.GetWindowLong(h, -20) | 0x8000000 | 0x80);
            HwndSource.FromHwnd(h).AddHook(delegate(IntPtr v, int m, IntPtr a, IntPtr b, ref bool ok)
            {
                if (m == 0x21) { ok = true; return (IntPtr)3; }
                return IntPtr.Zero;
            });
            Blindaje.Blindar(w, h, alVolver, debe);
            return h;
        }

        public static TextBlock Texto(string s, double t, bool negrita, byte alfa = 255)
        {
            return new TextBlock
            {
                Text = UnaLinea(s), FontSize = t, FontWeight = negrita ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Blanco(alfa),
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static FrameworkElement Dibujo(Geometry g, double t, Brush b = null)
        {
            var p = new Path { Data = g, Stroke = b ?? Brushes.White, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            var c = new Canvas { Width = 18, Height = 18, IsHitTestVisible = false };
            c.Children.Add(p);
            return new Viewbox { Child = c, Width = t, Height = t, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
        }

        public static Image Imagen(ImageSource s, double t)
        {
            var i = new Image { Source = s, Width = t, Height = t, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            return i;
        }

        // Un botón es una caja que se ilumina al señalarla.
        public static Border Boton(UIElement adentro, Action clic, Action derecho = null, byte fondo = 0, double radio = 9)
        {
            var b = new Border { Child = adentro, CornerRadius = new CornerRadius(radio), Background = Blanco(fondo), Cursor = Cursors.Hand };
            b.MouseEnter += delegate { b.Background = Blanco((byte)(fondo + 34)); };
            b.MouseLeave += delegate { b.Background = Blanco(fondo); };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Probar(clic); };
            if (derecho != null) b.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Probar(derecho); };
            return b;
        }

        public static void Probar(Action a) { try { a(); } catch (Exception e) { Registro.Error(e); } }

        static ContextMenu ultimo;

        public static ContextMenu NuevoMenu()
        {
            var m = new ContextMenu { Style = (Style)r["Menu"] };
            m.Opened += delegate { ultimo = m; MenuAbierto = true; };
            m.Closed += delegate { if (ultimo == m) { ultimo = null; MenuAbierto = false; } };
            return m;
        }

        public static void CerrarMenu()
        {
            var m = ultimo;
            ultimo = null; MenuAbierto = false;
            if (m != null) m.IsOpen = false;
        }

        public static void Opcion(ContextMenu m, string t, Action a)
        {
            var i = new MenuItem { Header = t.Replace("_", "__"), Style = (Style)r["Opcion"] };
            i.Click += delegate { Probar(a); };
            m.Items.Add(i);
        }

        public static void Titulo(ContextMenu m, string t)
        {
            m.Items.Add(new MenuItem { Header = new TextBlock { Text = UnaLinea(t), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Blanco(150) }, Style = (Style)r["Opcion"], IsEnabled = false });
        }

        public static void Raya(ContextMenu m) { m.Items.Add(new Separator { Style = (Style)r["Raya"] }); }

        // Así terminan todos los menús de clic derecho, siempre en el mismo orden: el Administrador de tareas y abajo de todo, si hay algo para cerrar, cerrarlo.
        public static void Final(ContextMenu m, string cerrar = null, Action a = null)
        {
            Raya(m);
            Opcion(m, Tr.E("Administrador de tareas", "Task Manager"), delegate { Apps.Abrir("taskmgr.exe"); });
            if (cerrar != null) Opcion(m, cerrar, a);
        }

        public static readonly ResourceDictionary r = (ResourceDictionary)XamlReader.Parse(@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
 <Style x:Key='Menu' TargetType='ContextMenu'>
  <Setter Property='HasDropShadow' Value='False'/><Setter Property='FontFamily' Value='Segoe UI Variable Text, Segoe UI'/><Setter Property='FontSize' Value='13.5'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'>
   <Border Background='#F2181D29' BorderBrush='#40FFFFFF' BorderThickness='1' CornerRadius='12' Padding='6'><ItemsPresenter/></Border>
  </ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style x:Key='Opcion' TargetType='MenuItem'>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
   <Border x:Name='f' Background='Transparent' CornerRadius='7' Padding='12,7,22,8'><ContentPresenter ContentSource='Header' RecognizesAccessKey='True' TextElement.Foreground='White'/></Border>
   <ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='f' Property='Background' Value='#30FFFFFF'/></Trigger></ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style TargetType='ToolTip'>
  <Setter Property='HasDropShadow' Value='False'/><Setter Property='FontFamily' Value='Segoe UI Variable Text, Segoe UI'/><Setter Property='FontSize' Value='12.5'/><Setter Property='Foreground' Value='White'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToolTip'>
   <Border Background='#EE161B26' BorderBrush='#32FFFFFF' BorderThickness='1' CornerRadius='8' Padding='10,5,10,6' MaxWidth='340'><ContentPresenter><ContentPresenter.Resources><Style TargetType='TextBlock'><Setter Property='TextWrapping' Value='Wrap'/></Style></ContentPresenter.Resources></ContentPresenter></Border>
  </ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style x:Key='Raya' TargetType='Separator'>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Separator'><Border Height='1.25' Background='#28FFFFFF' Margin='8,5' SnapsToDevicePixels='True'/></ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style TargetType='ScrollBar'>
  <Setter Property='Width' Value='8'/><Setter Property='MinWidth' Value='8'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
   <Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='3' Background='#50FFFFFF' Margin='2,0,0,0'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track>
  </ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style x:Key='Buscador' TargetType='TextBox'>
  <Setter Property='Foreground' Value='White'/><Setter Property='CaretBrush' Value='White'/><Setter Property='FontSize' Value='15'/><Setter Property='VerticalContentAlignment' Value='Center'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'><ScrollViewer x:Name='PART_ContentHost' VerticalScrollBarVisibility='Hidden' HorizontalScrollBarVisibility='Hidden' Focusable='False'/></ControlTemplate></Setter.Value></Setter>
 </Style>
</ResourceDictionary>");
    }

    // Lo que se abre desde la barra.
    public interface ICerrable
    {
        bool Contiene(Punto p);
        bool UsaEscape { get; }
        bool PerdioElFoco { get; }
    }

    // Panel de vidrio que se abre arriba de la barra.
    public class Panel_ : Window, ICerrable
    {
        const double Aire = 36, Radio = 22;
        const int Lejos = 30000;
        readonly Pantalla pantalla;
        readonly double an, al, k, medida;
        readonly bool conFoco;
        protected IntPtr Mango;
        Rectangulo caja;
        int px, py, w, h;                    // la ventana, en píxeles, con el aire de alrededor
        readonly Grid raiz = new Grid();
        readonly Image vidrio = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false };
        readonly TranslateTransform sube = new TranslateTransform();

        // Armar un panel tarda más que un cuadro, y se nota. Por eso los de la barra se arman una sola vez, con la PC tranquila, y quedan listos
        // fuera de la pantalla: abrirlos es moverlos a su lugar. AlAbrir y AlCerrar van con lo que ves, no con la ventana.
        public event Action AlAbrir, AlCerrar;
        internal bool EnSuLugar;             // reemplaza a otro que ya estaba a la vista: aparece sin subir
        internal bool Queda, Enganchado;     // Queda: al cerrarlo no se tira, se guarda
        internal bool Presente { get; private set; }
        bool preparando, yendose, definitivo;
        int turno;

        // centro y piso: en píxeles de pantalla. an y al: medidas del diseño.
        protected Panel_(Pantalla p, double centro, double abajo, double ancho, double alto, bool conFoco)
        {
            pantalla = p; medida = alto; this.conFoco = conFoco;
            k = Tamanio(abajo);
            an = Math.Round(ancho * k); al = Math.Round(alto * k);
            Title = "Shoreglass panel";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = conFoco; Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            FontFamily = Ui.Letra;
            Ubicar(centro, abajo);
            double e = Nativo.Escala;
            Width = w / e; Height = h / e; Left = px / e; Top = py / e;
            raiz.Children.Add(vidrio);
            Content = raiz;
            raiz.RenderTransform = sube;
            raiz.Opacity = Casi;
            Adelantar();
            Loaded += delegate { if (!preparando) Entrar(); };
            mira.Tick += delegate { Ui.Probar(Mirar); };
            Resources.MergedDictionaries.Add(Ui.r);
            SourceInitialized += delegate
            {
                if (!conFoco) { Mango = Ui.SinFoco(this, null, delegate { return new[] { w, h }; }); return; }
                Mango = new WindowInteropHelper(this).Handle;
                Nativo.SetWindowLong(Mango, -20, Nativo.GetWindowLong(Mango, -20) | 0x80);
                Blindaje.Blindar(this, Mango, null, delegate { return new[] { w, h }; });
            };
            Closed += delegate { mira.Stop(); if (Presente) { Presente = false; Avisar(AlCerrar); } };
        }

        const double Casi = 0.004;           // guardado se dibuja igual, pero no se ve: así el primer cuadro ya sale rápido

        static void Avisar(Action a) { if (a != null) foreach (Action x in a.GetInvocationList()) Ui.Probar(x); }

        double Tamanio(double abajo) { return Math.Min(pantalla.Factor, (abajo - pantalla.Total.Arr - 12) / medida); }           // en pantallas bajas se achica para entrar entero

        void Ubicar(double cx, double abajo)
        {
            var t = pantalla.Total;
            int x = (int)Math.Round(Math.Max(t.Izq + 10, Math.Min(t.Der - an - 10, cx - an / 2))), y = (int)(abajo - al), aire = (int)(Aire * k);
            caja = new Rectangulo { Izq = x, Arr = y, Der = x + (int)an, Aba = y + (int)al };
            px = x - aire; py = y - aire; w = (int)an + aire * 2; h = (int)al + aire * 2;
        }

        // ---------- el vidrio, siempre en otro hilo ----------

        Task pedido;
        long huella;
        int fotoX = int.MinValue, fotoY;
        DateTime pedida = DateTime.MinValue;

        // Saca la foto de lo que hay atrás y arma el vidrio. Se pide al señalar el ícono, antes del clic.
        internal static bool Callado, SinFoto;        // para medir en las pruebas

        internal void Adelantar()
        {
            if (SinFoto && vidrio.Source != null) return;
            if (pedido != null && !pedido.IsCompleted) { repetir = true; return; }
            repetir = false; pedida = DateTime.Now;
            int x = px, y = py, ww = w, hh = h, aire = (int)(Aire * k);
            long antes = fotoX == x && fotoY == y ? huella : 0;
            pedido = Task.Run(delegate
            {
                try
                {
                    var f = Fondo.Sacar(x, y, ww, hh, Math.Max(1, (int)(17 * k)), antes);
                    Bloque v = f == null ? null : new Bloque { F = f, X = aire, Y = aire, An = (float)an, Al = (float)al, Radio = (float)(Radio * k), K = (float)k, Panel = true };
                    int[] b = v == null ? null : v.Puntos();
                    if (v != null) v.Soltar();
                    lock (raiz) { if (b != null) { if (lista != null) Reuso.Soltar(lista); lista = b; huella = f.Huella; fotoX = x; fotoY = y; } }
                    Dispatcher.BeginInvoke((Action)Vidriar, DispatcherPriority.Render);
                }
                catch (Exception e) { Registro.Error(e); }
            });
        }

        int[] lista;
        WriteableBitmap lamina;              // siempre la misma
        bool repetir;

        void Vidriar()
        {
            int[] b;
            lock (raiz) { b = lista; lista = null; }
            if (b != null)
            {
                if (lamina == null) vidrio.Source = lamina = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
                lamina.WritePixels(new Int32Rect(0, 0, w, h), b, w * 4, 0);
                Reuso.Soltar(b);
            }
            if (repetir && !definitivo) Adelantar();
        }

        // El mouse está sobre su ícono: que la foto esté lista para el clic.
        internal void Apuntado(double cx, double abajo)
        {
            if (Presente || (DateTime.Now - pedida).TotalMilliseconds < 250) return;
            Ubicar(cx, abajo);
            Adelantar();
        }

        // ---------- abrir y cerrar ----------

        // Queda armado y dibujado, sin que se vea.
        internal void Preparar()
        {
            Queda = preparando = true;
            ShowActivated = false;
            Left = Top = Lejos;
            Congelar(true);                  // la imagen ya queda en la placa de video
            Show();
            Dormir(true);
        }

        // Guardado no puede recibir el teclado: si no, Windows se lo daría al cerrarse otra ventana.
        void Dormir(bool si)
        {
            int e = Nativo.GetWindowLong(Mango, -20);
            Nativo.SetWindowLong(Mango, -20, si || !conFoco ? e | 0x8000000 : e & ~0x8000000);
            Nativo.EnableWindow(Mango, !si);
        }

        // ¿Sirve todavía, o cambió de tamaño?
        internal bool Sirve(double abajo) { return !definitivo && Tamanio(abajo) == k && DelMismoTamanio; }
        protected virtual bool DelMismoTamanio { get { return true; } }

        // Si con el panel a la vista cambia algo que lo haría de otro tamaño (entra un ícono, arranca música, se conecta un auricular),
        // se cambia por uno a medida. Vale para todos: ningún panel tiene que acordarse de hacerlo.
        internal Action<Panel_> PideOtro;
        protected virtual bool PuedeCambiar { get { return true; } }
        protected virtual void CadaSegundo() { }
        readonly DispatcherTimer mira = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(110) };
        int distinto, vueltas;

        void Mirar()
        {
            if (!Presente || yendose) { mira.Stop(); return; }
            if (++vueltas % 9 == 0) CadaSegundo();
            if (DelMismoTamanio) { distinto = 0; return; }
            if (++distinto < 2 || PideOtro == null || !PuedeCambiar || Ui.MenuAbierto || Nativo.Apretada(1)) return;       // puede ser un instante, o lo estás usando
            PideOtro(this);                 // si por algo no se pudo, en un rato vuelve a intentar
        }

        internal void Mudar(double cx, double abajo)
        {
            if (yendose) Guardarse();        // lo volviste a tocar mientras se iba
            Ubicar(cx, abajo);
        }

        IntPtr anterior;

        internal void Aparecer()
        {
            anterior = Nativo.LeerFrente();
            if (!IsLoaded) { if (pedido != null) pedido.Wait(60); Vidriar(); Show(); return; }
            if (vidrio.Source == null && pedido != null) { pedido.Wait(60); Vidriar(); }
            Dormir(false);
            Nativo.SetWindowPos(Mango, (IntPtr)(-1), px, py, 0, 0, 0x11);
            Adelantar();                     // por si atrás cambió algo desde que lo señalaste. Si es lo mismo no hace nada
            Entrar();
        }

        void Entrar()
        {
            Presente = true; IsHitTestVisible = true; int este = ++turno;
            distinto = 0; if (Queda) mira.Start();
            Congelar(true);
            // Entra ya mismo, con un movimiento corto y suave.
            if (EnSuLugar) { sube.BeginAnimation(TranslateTransform.YProperty, null); sube.Y = 0; } else
            sube.BeginAnimation(TranslateTransform.YProperty, Ui.Suave(18 * k / Nativo.Escala, 0, 190));
            raiz.BeginAnimation(OpacityProperty, Ui.Suave(Casi, 1, 130));
            var fin = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(230) };
            fin.Tick += delegate { fin.Stop(); if (este == turno) Congelar(false); };
            fin.Start();
            if (!Callado) Avisar(AlAbrir);
        }

        internal static bool ConCache = true;        // para comparar en las pruebas

        // Mientras se mueve va como una sola imagen: la placa de video la corre y la aclara sin volver a dibujar letra por letra.
        void Congelar(bool si) { if (!si || !ConCache) raiz.CacheMode = null; else if (raiz.CacheMode == null) raiz.CacheMode = new BitmapCache { SnapsToDevicePixels = true }; }

        // Al cerrarse se desvanece. Mientras tanto ya no recibe clics.
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (definitivo || !IsLoaded || Application.Current == null || e.Cancel) return;
            e.Cancel = true;
            if (yendose || !Presente) return;
            yendose = true;
            IsHitTestVisible = false;
            int este = ++turno;
            Congelar(true);
            var a = Ui.Suave(raiz.Opacity, Casi, 110);
            a.Completed += delegate { if (este != turno || !yendose) return; if (Queda) Guardarse(); else Tirar(); };
            raiz.BeginAnimation(OpacityProperty, a);
            sube.BeginAnimation(TranslateTransform.YProperty, Ui.Suave(0, 10 * k / Nativo.Escala, 110));
        }

        void Guardarse()
        {
            yendose = false; Presente = false; turno++;
            raiz.BeginAnimation(OpacityProperty, null); raiz.Opacity = Casi;
            bool tenia = Nativo.LeerFrente() == Mango;
            Nativo.SetWindowPos(Mango, IntPtr.Zero, Lejos, Lejos, 0, 0, 0x15);
            Dormir(true);
            // Tenía el teclado: vuelve a la ventana que estabas usando.
            if (tenia) Nativo.PonerFrente(anterior != Mango && Nativo.IsWindow(anterior) && Nativo.IsWindowVisible(anterior) && !Nativo.IsIconic(anterior) ? anterior : Nativo.GetShellWindow());
            Avisar(AlCerrar);
        }

        // Se va para siempre.
        internal void Tirar() { definitivo = true; Close(); }

        protected void Poner(FrameworkElement contenido)
        {
            var c = new Grid();                     // aparte, para no pisar los márgenes del contenido
            c.Children.Add(contenido);
            double e = Nativo.Escala, aire = (int)(Aire * k) / e;
            c.LayoutTransform = new ScaleTransform(k / e, k / e);
            c.Width = an / k; c.Height = al / k;
            c.HorizontalAlignment = HorizontalAlignment.Left; c.VerticalAlignment = VerticalAlignment.Top;
            c.Margin = new Thickness(aire, aire, 0, 0);
            if (raiz.Children.Count > 1) raiz.Children.RemoveAt(1);
            raiz.Children.Add(c);
        }

        // Cuántos píxeles de pantalla ocupa una medida del diseño.
        internal int Pixeles(double v) { return Math.Max(1, (int)Math.Round(v * k)); }

        public bool Contiene(Punto p) { return p.X >= caja.Izq && p.X < caja.Der && p.Y >= caja.Arr && p.Y < caja.Aba; }
        public virtual bool UsaEscape { get { return false; } }
        public virtual bool PerdioElFoco { get { return false; } }

        internal BitmapSource Retrato()
        {
            UpdateLayout();
            var b = new RenderTargetBitmap((int)Math.Round(Width * Nativo.Escala), (int)Math.Round(Height * Nativo.Escala), 96 * Nativo.Escala, 96 * Nativo.Escala, PixelFormats.Pbgra32);
            b.Render(raiz);
            return b;
        }

        internal Rectangulo Caja { get { return caja; } }
    }
}
