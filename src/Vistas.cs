using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Shoreglass
{
    // Lo que se despliega al tocar un programa con varias ventanas: una miniatura en vivo por cada una.
    public class Vistas : Window, ICerrable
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

        const double AnCard = 232, AlCard = 168, AnMini = 212, AlMini = 122, Relleno = 10, Aire = 24, AireAba = 9;      // Aire: lugar alrededor para la sombra

        readonly Rectangulo mon;
        readonly double escala, k, centro, piso;
        readonly List<IntPtr> miniaturas = new List<IntPtr>();
        readonly Dictionary<IntPtr, FrameworkElement> huecos = new Dictionary<IntPtr, FrameworkElement>();
        List<IntPtr> ventanas = new List<IntPtr>();
        IntPtr mango;
        bool cerrada;

        public Programa App { get; private set; }

        // Al irse se desvanece, con las miniaturas incluidas: Windows las dibuja aparte.
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint color, byte alfa, uint que);
        bool yendose;

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (yendose || !IsLoaded || mango == IntPtr.Zero || Application.Current == null) return;
            e.Cancel = yendose = true;
            IsHitTestVisible = false;
            Nativo.SetWindowLong(mango, -20, Nativo.GetWindowLong(mango, -20) | 0x20);      // los clics pasan de largo
            Fundir(alfa, 0, 110, Close);
        }

        double alfa;
        System.Windows.Threading.DispatcherTimer fundido;

        // Windows dibuja las miniaturas aparte: hay que desvanecerlas junto con la ventana.
        void Fundir(double de, double a, double ms, Action fin)
        {
            if (fundido != null) fundido.Stop();
            var r = System.Diagnostics.Stopwatch.StartNew();
            fundido = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(8) };
            fundido.Tick += delegate
            {
                double q = Math.Min(1, r.Elapsed.TotalMilliseconds / ms);
                Alfa(de + (a - de) * q);
                if (q < 1) return;
                fundido.Stop();
                if (fin != null) fin();
            };
            fundido.Start();
        }

        void Alfa(double v)
        {
            alfa = v;
            SetLayeredWindowAttributes(mango, 0, (byte)(255 * v), 2);
            foreach (IntPtr id in miniaturas) { var p = new Propiedades { que = 4, opacidad = (byte)(255 * v) }; DwmUpdateThumbnailProperties(id, ref p); }
        }

        // cx y abajo en píxeles de pantalla: el medio del ícono y hasta dónde puede bajar.
        public Vistas(Programa a, Pantalla p, double cx, double abajo)
        {
            // Todo se mide en unidades del diseño; escala las lleva a píxeles.
            App = a; mon = p.Total; escala = p.Factor; k = escala / Barra.Escala; centro = cx / escala; piso = abajo / escala;
            Title = "Shoreglass " + a.Nombre;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Background = new SolidColorBrush(Color.FromRgb(24, 29, 41));
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FontSize = 13;
            SourceInitialized += delegate
            {
                mango = Ui.SinFoco(this);
                int recta = 1;                      // las puntas redondas las dibuja el vidrio
                DwmSetWindowAttribute(mango, 33, ref recta, 4);
                // WPF le saca lo translúcido cada vez que toca el estilo de la ventana: acá se lo vuelvo a poner.
                HwndSource.FromHwnd(mango).AddHook(delegate(IntPtr h, int m, IntPtr w, IntPtr l, ref bool ok)
                {
                    if (m != 0x7C) return IntPtr.Zero;
                    if (w.ToInt32() == -20) Marshal.WriteInt32(l, 4, Marshal.ReadInt32(l, 4) | 0x80000);
                    ok = true;
                    return IntPtr.Zero;
                });
                Nativo.SetWindowLong(mango, -20, Nativo.GetWindowLong(mango, -20) | 0x80000);
                SetLayeredWindowAttributes(mango, 0, 0, 2);
            };
            Closed += delegate { cerrada = true; Soltar(); };
            Loaded += delegate { Fundir(0, 1, 130, null); };
            Loaded += delegate { Dispatcher.BeginInvoke((Action)Miniaturas, System.Windows.Threading.DispatcherPriority.Loaded); };
            Armar(a);
        }

        public bool UsaEscape { get { return false; } }
        public bool PerdioElFoco { get { return false; } }

        public bool Contiene(Punto p)
        {
            double e = Barra.Escala;
            return p.X >= (Left + Aire * k) * e && p.X < (Left + Width - Aire * k) * e && p.Y >= (Top + Aire * k) * e && p.Y < (Top + Height - AireAba * k) * e;
        }

        // Si se abrió o cerró una ventana con esto desplegado, se rehace.
        public void Refrescar(Programa a)
        {
            if (cerrada || yendose) return;
            var v = a == null ? new List<IntPtr>() : a.Ventanas.Where(Nativo.IsWindow).ToList();
            if (v.Count == 0) { Close(); return; }
            if (v.SequenceEqual(ventanas)) { foreach (var f in alDia) f(); return; }           // las mismas: puede haber cambiado dónde están o si se ven
            Soltar();
            Armar(a);
            if (IsLoaded) Dispatcher.BeginInvoke((Action)Miniaturas, System.Windows.Threading.DispatcherPriority.Loaded);
        }

        void Armar(Programa a)
        {
            App = a;
            ventanas = a.Ventanas.Where(Nativo.IsWindow).ToList();
            huecos.Clear(); alDia.Clear();
            double maxAn = mon.Ancho / escala - 40, maxAl = piso - mon.Arr / escala - 20;
            int porFila = Math.Max(1, (int)((maxAn - Relleno * 2) / AnCard));
            int filas = (ventanas.Count + porFila - 1) / porFila;
            bool lista = filas * AlCard + Relleno * 2 > Math.Min(maxAl, AlCard * 2 + Relleno * 2 + 1);

            double an, al;
            FrameworkElement adentro;
            if (lista)      // demasiadas para mostrarlas en chiquito: van como lista
            {
                var s = new StackPanel { Margin = new Thickness(Relleno) };
                foreach (IntPtr h in ventanas) s.Children.Add(Tarjeta(h, false));
                adentro = s;
                an = Math.Min(400, maxAn);
                al = Math.Min(maxAl, Math.Min(620, ventanas.Count * 38 + Relleno * 2 + 2));
            }
            else
            {
                // Filas armadas a mano y centradas: un WrapPanel, por un redondeo, puede bajar la última a un renglón que no se ve.
                porFila = Math.Min(porFila, (ventanas.Count + filas - 1) / filas);
                var todas = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                for (int i = 0; i < ventanas.Count; i += porFila)
                {
                    var fila = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                    foreach (IntPtr h in ventanas.Skip(i).Take(porFila)) fila.Children.Add(Tarjeta(h, true));
                    todas.Children.Add(fila);
                }
                adentro = todas;
                an = porFila * AnCard + Relleno * 2;
                al = filas * AlCard + Relleno * 2;
            }
            adentro.LayoutTransform = new ScaleTransform(k, k);
            Resources.MergedDictionaries.Clear();
            Resources.MergedDictionaries.Add(Ui.r);
            var marco = new Grid { Margin = new Thickness(Aire * k, Aire * k, Aire * k, AireAba * k) };
            marco.Children.Add(lista ? new ScrollViewer { Content = adentro, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } : (UIElement)adentro);
            Content = marco;
            double izq = mon.Izq / escala + 10, der = mon.Der / escala - an - 10;
            Width = Math.Ceiling((an + Aire * 2) * k); Height = Math.Ceiling((al + Aire + AireAba) * k);
            Left = Math.Round((Math.Max(izq, Math.Min(der, centro - an / 2)) - Aire) * k);
            Top = Math.Floor((piso - al - Aire) * k);
            Vidrio();
        }

        // Las miniaturas en vivo no andan en ventanas transparentes. Esta es maciza: lleva dibujado lo que tiene atrás
        // y encima el mismo bloque de vidrio que los otros paneles, con su canto y su sombra.
        void Vidrio()
        {
            Ui.Probar(delegate
            {
                double e = Barra.Escala;
                Fondo f = Fondo.Sacar((int)(Left * e), (int)(Top * e), (int)(Width * e), (int)(Height * e), Math.Max(1, (int)(17 * escala)), 0);
                float aire = (float)(Aire * escala);
                var v = new Bloque { F = f, X = aire, Y = aire, An = f.W - aire * 2, Al = f.H - aire - (float)(AireAba * escala), Radio = (float)(18 * escala), K = (float)escala, Panel = true };
                v.Dibujar(0, f.W);
                var px = new int[f.W * f.H];
                for (int i = 0; i < px.Length; i++)
                {
                    int p = v.Px[i], q = f.Px[i], a = 255 - (p >> 24 & 255);
                    if (a == 0) { px[i] = p; continue; }
                    px[i] = (p >> 16 & 255) + (q >> 16 & 255) * a / 255 << 16 | (p >> 8 & 255) + (q >> 8 & 255) * a / 255 << 8 | (p & 255) + (q & 255) * a / 255;
                }
                var b = System.Windows.Media.Imaging.BitmapSource.Create(f.W, f.H, 96, 96, PixelFormats.Bgr32, null, px, f.W * 4);
                b.Freeze();
                Background = new ImageBrush(b) { Stretch = Stretch.Fill };
            });
        }

        // Para las pruebas: cuántas ventanas se ven enteras.
        internal int Enteras()
        {
            return huecos.Values.Count(h => { var r = h.TransformToAncestor(this).TransformBounds(new Rect(0, 0, h.ActualWidth, h.ActualHeight)); return r.Left >= 0 && r.Top >= 0 && r.Right <= ActualWidth + 0.5 && r.Bottom <= ActualHeight + 0.5; });
        }

        readonly List<Action> alDia = new List<Action>();

        FrameworkElement Tarjeta(IntPtr h, bool mini)
        {
            // Arriba, el número del monitor donde está: azul si se ve, gris si la tapa otra ventana.
            var numero = new TextBlock { Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var chapa = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center, Child = numero };
            // Abajo, la misma marca que en la barra.
            var marca = new Border { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
            Action pintar = delegate
            {
                bool usa = h == Apps.Duenia(Nativo.GetForegroundWindow()), ve = usa || Apps.ALaVista.Contains(h);
                int m = Apps.MonitorDe(h);
                chapa.Visibility = m == 0 ? Visibility.Collapsed : Visibility.Visible;
                numero.Text = m.ToString();
                chapa.Background = ve ? new SolidColorBrush(Color.FromRgb(38, 128, 235)) : Ui.Blanco(64);
                chapa.ToolTip = Tr.E("Está en el monitor ", "On monitor ") + m + (ve ? "" : Tr.E(", tapada por otra ventana", ", behind another window"));
                marca.Width = usa ? 22 : ve ? 12 : 5;
                marca.Background = ve ? new SolidColorBrush(Color.FromRgb(64, 156, 255)) : Ui.Blanco(235);
            };
            pintar();
            alDia.Add(pintar);

            var cruz = new Border { Width = 26, Height = 24, CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, Opacity = 0, Cursor = Cursors.Hand };
            cruz.Child = new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 L9,9 M9,0 L0,9"), Stroke = Brushes.White, StrokeThickness = 1.4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            cruz.MouseEnter += delegate { cruz.Background = new SolidColorBrush(Color.FromRgb(196, 43, 43)); };
            cruz.MouseLeave += delegate { cruz.Background = Brushes.Transparent; };
            cruz.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Cerrar(h); };

            var img = new Image { Width = 18, Height = 18, Margin = new Thickness(4, 0, 8, 0) };
            Apps.Ponerle(img, App, (int)Math.Round(18 * escala));
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            string nombre = Ui.UnaLinea(Nativo.Titulo(h));
            var t = new TextBlock { Text = nombre == "" ? App.Nombre : nombre, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var cab = new DockPanel { Height = 28 };
            DockPanel.SetDock(img, Dock.Left); DockPanel.SetDock(chapa, Dock.Left); DockPanel.SetDock(cruz, Dock.Right);
            cab.Children.Add(img); cab.Children.Add(chapa); cab.Children.Add(cruz); cab.Children.Add(t);

            var caja = new Border { CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            if (mini)
            {
                var hueco = new Grid { Width = AnMini, Height = AlMini, Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)) };
                var grande = new Image { Width = 44, Height = 44 };
                Apps.Ponerle(grande, App, (int)Math.Round(44 * escala));
                hueco.Children.Add(grande);      // por si Windows no tiene miniatura
                huecos[h] = hueco;
                var s = new StackPanel();
                s.Children.Add(cab); s.Children.Add(hueco);
                s.Children.Add(marca);
                caja.Child = s; caja.Width = AnCard; caja.Height = AlCard; caja.Padding = new Thickness((AnCard - AnMini) / 2, 6, (AnCard - AnMini) / 2, 0);
            }
            else { caja.Child = cab; caja.Height = 38; caja.Padding = new Thickness(6, 5, 6, 5); }

            // Con un archivo a cuestas: quedarse sobre una la trae.
            DateTime llego = DateTime.MaxValue;
            caja.AllowDrop = true;
            caja.DragEnter += delegate { llego = DateTime.Now; caja.Background = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)); };
            caja.DragLeave += delegate { llego = DateTime.MaxValue; caja.Background = Brushes.Transparent; };
            caja.DragOver += delegate(object s, DragEventArgs e)
            {
                e.Effects = DragDropEffects.None; e.Handled = true;
                if (yendose || DateTime.Now < llego || (DateTime.Now - llego).TotalMilliseconds < 450) return;
                Apps.Traer(h); Close();
            };
            caja.MouseEnter += delegate { caja.Background = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)); cruz.Opacity = 1; };
            caja.MouseLeave += delegate { caja.Background = Brushes.Transparent; cruz.Opacity = 0; };
            caja.MouseLeftButtonUp += delegate { Apps.Traer(h); Close(); };
            caja.MouseDown += delegate(object s, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Middle) Cerrar(h); };
            return caja;
        }

        void Cerrar(IntPtr h) { Nativo.Cerrar(h); }

        void Miniaturas()
        {
            if (cerrada) return;
            foreach (var par in huecos)
            {
                IntPtr id;
                Tam t;
                if (DwmRegisterThumbnail(mango, par.Key, out id) != 0) continue;
                miniaturas.Add(id);
                // Una ventana minimizada desde siempre no tiene imagen: queda el ícono.
                if (DwmQueryThumbnailSourceSize(id, out t) != 0 || t.w < 200 || t.h < 80) continue;
                Point o = par.Value.TranslatePoint(new Point(0, 0), this);
                double c = Math.Min(AnMini * escala / t.w, AlMini * escala / t.h), w = t.w * c, al = t.h * c;
                double x = o.X * Barra.Escala + (AnMini * escala - w) / 2, y = o.Y * Barra.Escala + (AlMini * escala - al) / 2;
                var p = new Propiedades { que = 1 | 4 | 8, opacidad = (byte)(255 * alfa), visible = 1 };
                p.destino = new Rectangulo { Izq = (int)x, Arr = (int)y, Der = (int)(x + w), Aba = (int)(y + al) };
                DwmUpdateThumbnailProperties(id, ref p);           // se dibuja por encima del ícono
            }
        }

        void Soltar()
        {
            foreach (IntPtr id in miniaturas) DwmUnregisterThumbnail(id);
            miniaturas.Clear();
        }
    }
}

