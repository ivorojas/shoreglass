using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Shoreglass
{
    // Todos en un cuadro de 18 x 18, como los de Dibujos.
    static class Iconos
    {
        static Geometry G(string s) { var g = Geometry.Parse(s); g.Freeze(); return g; }

        public static readonly Geometry
            Tilde = G("M3.5,9.5 L7.5,13.5 14.5,5"),
            Cruz = G("M5,5 L13,13 M13,5 L5,13"),
            Copiar = G("M6.5,6.5 H15.5 V15.5 H6.5 Z M11.5,3.7 V2.5 H2.5 V11.5 H3.7"),
            Guardar = G("M9,2.5 V11 M5.5,7.8 L9,11.3 12.5,7.8 M3,12.5 V15.2 H15 V12.5"),
            Lapiz = G("M3,15 L3.9,11.3 L12,3.2 A1.8,1.8 0 0 1 14.8,6 L6.7,14.1 Z M10.5,4.8 L13.2,7.5"),
            Texto = G("M2.5,5.5 V2.5 H5.5 M12.5,2.5 H15.5 V5.5 M15.5,12.5 V15.5 H12.5 M5.5,15.5 H2.5 V12.5 M6,6.3 H12 M9,6.3 V12"),
            Flotar = G("M7,2.5 H15.5 V9.5 H7 Z M11.5,12.5 V15.5 H2.5 V7.5 H4"),
            Flecha = G("M3.5,14.5 L14,4 M7,4 H14 V11"),
            Cuadro = G("M2.5,4 H15.5 V14 H2.5 Z"),
            Letra = G("M4,6 V4 H14 V6 M9,4 V14.5 M7,14.5 H11"),
            Tapar = G("M3,3 H15 V15 H3 Z M3,7 H15 M3,11 H15 M7,3 V15 M11,3 V15"),
            Deshacer = G("M6.5,3.5 L3,7 6.5,10.5 M3,7 H10.5 A4,4 0 0 1 10.5,15 H7");
    }

    static class SinTope
    {
        // Windows no deja que una ventana sea más grande que todas las pantallas juntas, y la imagen agrandada quedaría aplastada.
        public static void Poner(IntPtr h)
        {
            HwndSource.FromHwnd(h).AddHook(delegate(IntPtr v, int m, IntPtr a, IntPtr l, ref bool ok)
            {
                if (m != 0x24) return IntPtr.Zero;
                foreach (int en in new[] { 8, 12, 32, 36 }) Marshal.WriteInt32(l, en, 30000);
                Marshal.WriteInt32(l, 24, 1); Marshal.WriteInt32(l, 28, 1);       // sin darlo por hecho: WPF también tiene que leerlo
                return IntPtr.Zero;
            });
        }
    }

    // El velo oscuro con el hueco de la zona, su borde y sus medidas.
    class Velo : FrameworkElement
    {
        public const double Fuerza = 0.42;
        readonly Congelada en;
        public Velo(Congelada c) { en = c; IsHitTestVisible = false; }

        protected override void OnRender(DrawingContext d)
        {
            double e = Barra.Escala, k = en.Pant.Factor / e, osc = Capturas.Osc, w = ActualWidth, h = ActualHeight;
            var t = en.Pant.Total; var v = Capturas.Vista;
            double x0 = Math.Round(v.Left - t.Izq) / e, y0 = Math.Round(v.Top - t.Arr) / e, x1 = Math.Round(v.Right - t.Izq) / e, y1 = Math.Round(v.Bottom - t.Arr) / e;
            double a = Tope(x0, w), b = Tope(y0, h), c = Tope(x1, w), f = Tope(y1, h);
            var tapa = new SolidColorBrush(Color.FromArgb((byte)(255 * Fuerza * osc), 4, 7, 14));
            if (c <= a || f <= b) d.DrawRectangle(tapa, null, new Rect(0, 0, w, h));
            else
            {
                d.DrawRectangle(tapa, null, new Rect(0, 0, w, b));
                d.DrawRectangle(tapa, null, new Rect(0, f, w, h - f));
                d.DrawRectangle(tapa, null, new Rect(0, b, a, f - b));
                d.DrawRectangle(tapa, null, new Rect(c, b, w - c, f - b));
            }
            // El borde va por afuera, así no tapa nada de lo que elegís. En el filo de la pantalla se corre adentro para que se vea.
            double g = Math.Max(1, Math.Round(1.6 * en.Pant.Factor)) / e, p = 1 / e;
            var r = new Rect(new Point(Math.Max(x0 - g, x0 >= -p ? 0 : x0 - g), Math.Max(y0 - g, y0 >= -p ? 0 : y0 - g)), new Point(Math.Min(x1 + g, x1 <= w + p ? w : x1 + g), Math.Min(y1 + g, y1 <= h + p ? h : y1 + g)));
            if (r.Width > g * 2 && r.Height > g * 2)
            {
                d.PushOpacity(osc);
                d.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), p), Rect.Inflate(r, p / 2, p / 2));
                d.DrawRectangle(null, new Pen(Brushes.White, g) { LineJoin = PenLineJoin.Miter }, Rect.Inflate(r, -g / 2, -g / 2));
                d.Pop();
            }
        }

        static double Tope(double v, double max) { return Math.Max(0, Math.Min(max, v)); }
    }

    // Una pantalla congelada: la foto, el velo y lo que haga falta encima. Maciza, que es mucho más rápida que una ventana transparente.
    public class Congelada : Window
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);

        public readonly Pantalla Pant;
        readonly Image imagen = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false };
        readonly Velo velo;
        readonly Grid todo = new Grid();
        readonly Canvas arriba = new Canvas { IsHitTestVisible = false };
        readonly TextBlock numeros = Ui.Texto("", 12.5, true);
        readonly Border medidas, pista;
        Pizarra pizarra;
        IntPtr mango;
        readonly double k, e = Barra.Escala;

        public Congelada(Pantalla p)
        {
            Pant = p; k = p.Factor / e;
            Title = "Shoreglass captura";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Background = Brushes.Black;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; WindowStartupLocation = WindowStartupLocation.Manual;
            FontFamily = Ui.Letra; Cursor = Cursors.Cross;
            var t = p.Total;
            Left = t.Izq / e; Top = t.Arr / e; Width = t.Ancho / e; Height = t.Alto / e;
            Resources.MergedDictionaries.Add(Ui.r);
            RenderOptions.SetBitmapScalingMode(imagen, BitmapScalingMode.NearestNeighbor);
            velo = new Velo(this);
            RenderOptions.SetEdgeMode(velo, EdgeMode.Aliased);
            medidas = Chapa(numeros, 10, 5);
            pista = Chapa(Pista(), 16, 10);
            pista.Opacity = medidas.Opacity = 0;
            arriba.Children.Add(medidas); arriba.Children.Add(pista);
            todo.Children.Add(imagen); todo.Children.Add(velo); todo.Children.Add(arriba);
            Content = todo;
            SourceInitialized += delegate
            {
                mango = new WindowInteropHelper(this).Handle;
                Nativo.SetWindowLong(mango, -20, Nativo.GetWindowLong(mango, -20) | 0x80);
                SinTope.Poner(mango);
                int si = 1;
                DwmSetWindowAttribute(mango, 13, ref si, 4);        // dibujada pero sin verse, hasta que esté lista
                DwmSetWindowAttribute(mango, 3, ref si, 4);         // sin las animaciones de Windows
                Nativo.SetWindowPos(mango, (IntPtr)(-1), t.Izq, t.Arr, t.Ancho, t.Alto, 0x10);
                HwndSource.FromHwnd(mango).AddHook(delegate(IntPtr h, int m, IntPtr w, IntPtr l, ref bool ok)
                {
                    if (m == 0x21) { ok = true; return (IntPtr)3; }          // tocarla no la pone arriba de la barrita
                    if (m == 0x7E && IsVisible) Dispatcher.BeginInvoke((Action)Capturas.Terminar);       // cambiaron las pantallas
                    return IntPtr.Zero;
                });
            };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs a) { a.Handled = true; Ui.Probar(delegate { Apretar(a.ClickCount); }); };
            MouseMove += delegate { Ui.Probar(Mover); };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs a) { a.Handled = true; Ui.Probar(Soltar); };
            MouseRightButtonUp += delegate { Ui.Probar(Capturas.Escapar); };
            PreviewKeyDown += Tecla;
            Closed += delegate { Capturas.Borrar(mango); };
        }

        internal IntPtr Mango { get { return mango; } }

        FrameworkElement Pista()
        {
            var f = new StackPanel { Orientation = Orientation.Horizontal };
            f.Children.Add(Ui.Texto(Tr.E("Arrastrá una zona o tocá una ventana", "Drag over an area or click a window"), 13.5, true));
            foreach (var x in new[] { "Enter", Tr.E("pantalla entera", "full screen"), "Esc", Tr.E("salir", "exit") })
            {
                bool tecla = x == "Enter" || x == "Esc";
                var t = Ui.Texto(x, tecla ? 11.5 : 13, tecla, (byte)(tecla ? 235 : 190));
                f.Children.Add(tecla ? new Border { Child = t, Background = Ui.Blanco(36), CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(16, 0, 7, 0) } : (FrameworkElement)t);
            }
            return f;
        }

        // El mismo cartelito de la barra.
        Border Chapa(FrameworkElement x, double lado, double arr) { return new Border { Child = x, Background = new SolidColorBrush(Color.FromArgb(238, 22, 27, 38)), BorderBrush = Ui.Blanco(50), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(arr + 4), Padding = new Thickness(lado, arr, lado, arr + 1), LayoutTransform = new ScaleTransform(k, k) }; }

        public void Poner(Foto f) { imagen.Source = f.Imagen(); }
        internal void Poner(Pizarra p) { pizarra = p; todo.Children.Insert(2, p); }

        internal void Mostrarse()
        {
            yendose = conPista = false; IsHitTestVisible = true; Cursor = Cursors.Cross;
            pista.BeginAnimation(OpacityProperty, null); pista.Opacity = medidas.Opacity = 0;
            velo.InvalidateVisual();
            Capturas.Anotar(mango);
            Show();
            var t = Pant.Total;
            Nativo.SetWindowPos(mango, (IntPtr)(-1), t.Izq, t.Arr, t.Ancho, t.Alto, 0x10);
        }

        // Terminó: vuelve a quedar armada y escondida, sin la foto.
        internal void Guardarse()
        {
            int si = 1;
            DwmSetWindowAttribute(mango, 13, ref si, 4);
            imagen.Source = null;
            if (pizarra != null) { todo.Children.Remove(pizarra); pizarra = null; }
            UpdateLayout();             // antes de esconderla, así suelta la foto ahora y no la próxima vez
            Hide();
            Capturas.Borrar(mango);
        }

        public void Aparecer()
        {
            int no = 0;
            DwmSetWindowAttribute(mango, 13, ref no, 4);
        }

        public void TomarTeclado()
        {
            Capturas.Enfocar(mango);
            Activate(); Focusable = true; FocusVisualStyle = null; Focus();
        }

        // Se está yendo: ya no recibe nada.
        public void Irse() { IsHitTestVisible = false; yendose = true; if (IsMouseCaptured) ReleaseMouseCapture(); if (pizarra != null) pizarra.Opacity = 1; Cursor = Cursors.Arrow; }
        bool yendose;

        public void Refrescar()
        {
            velo.InvalidateVisual();
            bool elige = Capturas.Es == Capturas.Paso.Elegir;
            var v = Capturas.Vista; var t = Pant.Total; var z = Capturas.Zona;
            if (pizarra != null && (yendose || pizarra.Corrida)) pizarra.Opacity = Capturas.Osc;
            // Las medidas van en la pantalla donde empieza la zona, arriba a la izquierda, o adentro si no hay lugar.
            bool aca = z.Izq >= t.Izq && z.Izq < t.Der && z.Arr >= t.Arr && z.Arr < t.Aba;
            medidas.Visibility = aca && (elige || yendose) && pizarra == null ? Visibility.Visible : Visibility.Hidden;
            if (medidas.Visibility == Visibility.Visible)
            {
                numeros.Text = z.Ancho + " × " + z.Alto;
                medidas.Opacity = Capturas.Osc;
                medidas.Measure(new Size(2000, 2000));
                double aire = 8 * k, an = medidas.DesiredSize.Width, al = medidas.DesiredSize.Height;
                double x = (v.Left - t.Izq) / e, y = (v.Top - t.Arr) / e - al - aire;
                if (y < aire) { y = Math.Max(0, (v.Top - t.Arr) / e) + aire; x += aire; }
                Canvas.SetLeft(medidas, Math.Round(Math.Max(aire, Math.Min(ActualWidth - an - aire, x)) * e) / e); Canvas.SetTop(medidas, Math.Round(y * e) / e);
            }
            // La ayuda, en la pantalla donde está el mouse. Se va apenas empezás a arrastrar.
            bool ayuda = elige && !Capturas.Arrastrando && Capturas.Dentro(t, Nativo.LeerMouse());
            if (ayuda != conPista)
            {
                conPista = ayuda;
                pista.Measure(new Size(2000, 2000));
                Canvas.SetLeft(pista, Math.Round((ActualWidth - pista.DesiredSize.Width) / 2 * e) / e); Canvas.SetTop(pista, Math.Round((ActualHeight - pista.DesiredSize.Height - 96 * k) * e) / e);
                pista.BeginAnimation(OpacityProperty, Ui.Suave(pista.Opacity, ayuda ? 1 : 0, ayuda ? 180 : 90));
            }
        }
        bool conPista;

        // ---------- mouse y teclado ----------

        internal void Apretar(int veces)
        {
            var p = Nativo.LeerMouse();
            if (Capturas.Es == Capturas.Paso.Marcar)
            {
                if (pizarra == null || !pizarra.Contiene(p)) { Capturas.Listo(); return; }        // tocar afuera termina, sin perder lo marcado
                CaptureMouse();
                pizarra.Apretar(p);
                return;
            }
            CaptureMouse();
            Capturas.Apretar(p);
        }

        internal void Mover()
        {
            var p = Nativo.LeerMouse();
            if (Capturas.Es == Capturas.Paso.Marcar) { Cursor = pizarra != null && pizarra.Contiene(p) ? pizarra.Puntero : Cursors.Arrow; if (pizarra != null) pizarra.Mover(p); }
            else Capturas.Mover(p);
        }

        internal void Soltar()
        {
            if (IsMouseCaptured) ReleaseMouseCapture();
            var p = Nativo.LeerMouse();
            if (Capturas.Es == Capturas.Paso.Marcar) { if (pizarra != null) pizarra.Soltar(p); }
            else Capturas.Soltar(p);
        }

        void Tecla(object s, KeyEventArgs a)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, escribe = pizarra != null && pizarra.Escribiendo;
            if (a.IsRepeat && a.Key != Key.Z) return;
            if (a.Key == Key.Escape) Capturas.Escapar();
            else if (escribe) return;
            else if (Capturas.Es == Capturas.Paso.Elegir && a.Key == Key.Enter) Capturas.Entera();
            else if (Capturas.Es != Capturas.Paso.Marcar) return;
            else if (a.Key == Key.Enter || ctrl && a.Key == Key.C) Capturas.Listo();
            else if (ctrl && a.Key == Key.Z) Capturas.pizarra.Deshacer();
            else if (ctrl && a.Key == Key.S) Capturas.Guardar();
            else return;
            a.Handled = true;
        }
    }

    enum Pincel { Lapiz, Flecha, Cuadro, Texto, Tapar }

    class Marca
    {
        public Pincel Es;
        public Color Color;
        public double G;                                 // grosor (o alto de la letra), en píxeles de la imagen
        public List<Point> P = new List<Point>();
        public string Texto = "";

        public static readonly Color[] Colores = { Color.FromRgb(255, 69, 58), Color.FromRgb(255, 204, 0), Color.FromRgb(64, 156, 255), Color.FromRgb(255, 255, 255) };
        public Rect Caja { get { return new Rect(P[0], P[P.Count - 1]); } }

        public static Brush Tinta(Color c) { return 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 165 ? new SolidColorBrush(Color.FromRgb(22, 27, 38)) : Brushes.White; }

        public FormattedText Letras { get { return new FormattedText(Texto, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Ui.Letra, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), G, Tinta(Color), 1); } }

        // Igual en la pantalla y en la imagen que se copia.
        public void Dibujar(DrawingContext d, ImageSource pixelada, Rect todo)
        {
            if (P.Count == 0) return;
            var b = new SolidColorBrush(Color);
            var sombra = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0));
            if (Es == Pincel.Tapar)
            {
                d.PushClip(new RectangleGeometry(Caja));
                d.DrawImage(pixelada, todo);
                d.Pop();
            }
            else if (Es == Pincel.Cuadro)
            {
                var r = Caja;
                if (r.Width < 1 || r.Height < 1) return;
                d.DrawRoundedRectangle(null, new Pen(sombra, G * 1.5), r, G * 1.5, G * 1.5);
                d.DrawRoundedRectangle(null, new Pen(b, G), r, G * 1.5, G * 1.5);
            }
            else if (Es == Pincel.Lapiz)
            {
                var g = Trazo();
                foreach (var x in new[] { new Pen(sombra, G * 1.5), new Pen(b, G) }) { x.StartLineCap = x.EndLineCap = PenLineCap.Round; x.LineJoin = PenLineJoin.Round; d.DrawGeometry(null, x, g); }
            }
            else if (Es == Pincel.Flecha)
            {
                var g = Punta();
                if (g == null) return;
                d.DrawGeometry(sombra, new Pen(sombra, G * 0.95) { LineJoin = PenLineJoin.Round }, g);
                d.DrawGeometry(b, new Pen(b, G * 0.45) { LineJoin = PenLineJoin.Round }, g);
            }
            else if (Texto != "")
            {
                var t = Letras;
                d.DrawRoundedRectangle(b, null, new Rect(P[0].X, P[0].Y, t.Width + G * 0.9, t.Height + G * 0.4), G * 0.4, G * 0.4);
                d.DrawText(t, new Point(P[0].X + G * 0.45, P[0].Y + G * 0.18));
            }
        }

        // Curva que pasa por el medio de cada tramo: el pulso no se nota.
        Geometry Trazo()
        {
            var s = new StreamGeometry();
            using (var c = s.Open())
            {
                c.BeginFigure(P[0], false, false);
                for (int i = 1; i < P.Count - 1; i++) c.QuadraticBezierTo(P[i], new Point((P[i].X + P[i + 1].X) / 2, (P[i].Y + P[i + 1].Y) / 2), true, true);
                c.LineTo(P.Count == 1 ? new Point(P[0].X + 0.01, P[0].Y) : P[P.Count - 1], true, true);
            }
            return s;
        }

        // Una sola pieza: nace finita y termina en la punta.
        Geometry Punta()
        {
            Point a = P[0], z = P[P.Count - 1];
            Vector v = z - a;
            double l = v.Length;
            if (l < 2) return null;
            v /= l;
            var n = new Vector(-v.Y, v.X);
            double cabeza = Math.Min(l * 0.6, G * 6), ala = cabeza * 0.48, cuello = Math.Min(G * 0.62, ala * 0.5), cola = cuello * 0.35;
            Point c = z - v * cabeza * 0.86, atras = z - v * cabeza;
            var s = new StreamGeometry();
            using (var x = s.Open())
            {
                x.BeginFigure(a + n * cola, true, true);
                x.PolyLineTo(new[] { c + n * cuello, atras + n * ala, z, atras - n * ala, c - n * cuello, a - n * cola }, true, true);
            }
            return s;
        }
    }

    // La captura mientras la marcás.
    class Pizarra : Grid
    {
        class Lamina : FrameworkElement
        {
            readonly Pizarra p;
            public Lamina(Pizarra x) { p = x; IsHitTestVisible = false; }
            protected override void OnRender(DrawingContext d)
            {
                var r = new Rect(0, 0, p.foto.W, p.foto.H);
                d.PushTransform(new ScaleTransform(p.z / p.e, p.z / p.e));
                d.PushClip(new RectangleGeometry(r));
                foreach (var m in p.Marcas) m.Dibujar(d, p.Pixelada, r);
                if (p.nueva != null) p.nueva.Dibujar(d, p.Pixelada, r);
                d.Pop(); d.Pop();
            }
        }

        public readonly Pantalla Pant;
        public readonly bool Corrida;                    // no está donde se sacó: no entraba
        readonly Foto foto;
        readonly BitmapSource imagen;
        readonly Rectangulo donde;
        readonly double z, e = Barra.Escala;
        readonly Lamina lamina;
        public readonly List<Marca> Marcas = new List<Marca>();
        Marca nueva;
        public static Pincel Pincel = Pincel.Flecha;     // queda el último que usaste
        public static Color Color = Marca.Colores[0];
        public Action Cambio = delegate { };

        public Pizarra(Foto f, Pantalla p, Rectangulo r, double achica)
        {
            foto = f; Pant = p; donde = r; z = achica; Corrida = f.X != r.Izq || f.Y != r.Arr;
            imagen = f.Imagen();
            HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Top;
            Margin = new Thickness((r.Izq - p.Total.Izq) / e, (r.Arr - p.Total.Arr) / e, 0, 0);
            Width = r.Ancho / e; Height = r.Alto / e;
            var i = new Image { Source = imagen, Stretch = Stretch.Fill, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(i, z == 1 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            lamina = new Lamina(this);
            RenderOptions.SetBitmapScalingMode(lamina, BitmapScalingMode.NearestNeighbor);
            Children.Add(i); Children.Add(lamina);
            Opacity = Corrida ? 0 : 1;
        }

        public Cursor Puntero { get { return Pincel == Pincel.Texto ? Cursors.IBeam : Pincel == Pincel.Lapiz ? Cursors.Pen : Cursors.Cross; } }
        public bool Contiene(Punto p) { return Capturas.Dentro(donde, p); }
        Point Aca(Punto p) { return new Point(Math.Max(0, Math.Min(foto.W, (p.X + 0.5 - donde.Izq) / z)), Math.Max(0, Math.Min(foto.H, (p.Y + 0.5 - donde.Arr) / z))); }
        double Unidad { get { return Pant.Factor / z; } }

        internal void Apretar(Punto m)
        {
            bool escribia = Escribiendo;
            DejarTexto(true);
            if (Pincel == Pincel.Texto) { if (!escribia) Escribir(Aca(m)); return; }
            nueva = new Marca { Es = Pincel, Color = Color, G = 4 * Unidad };
            nueva.P.Add(Aca(m));
            if (Pincel != Pincel.Lapiz) nueva.P.Add(Aca(m));
            lamina.InvalidateVisual();
            if (Capturas.Barra_ != null) Capturas.Barra_.Apartar(true);
        }

        internal void Mover(Punto m)
        {
            if (nueva == null) return;
            var p = Aca(m);
            if (nueva.Es != Pincel.Lapiz) nueva.P[1] = p;
            else if ((p - nueva.P[nueva.P.Count - 1]).Length > 1.5 * Unidad) nueva.P.Add(p);
            lamina.InvalidateVisual();
        }

        internal void Soltar(Punto m)
        {
            if (nueva == null) return;
            Mover(m);
            var c = nueva.Caja;
            if (nueva.Es == Pincel.Lapiz || Math.Max(c.Width, c.Height) > 4 * Unidad) Marcas.Add(nueva);       // un toque sin querer no deja nada
            nueva = null;
            lamina.InvalidateVisual();
            if (Capturas.Barra_ != null) Capturas.Barra_.Apartar(false);
            Cambio();
        }

        internal void Deshacer()
        {
            if (Escribiendo) { DejarTexto(false); return; }
            if (Marcas.Count == 0) return;
            Marcas.RemoveAt(Marcas.Count - 1);
            lamina.InvalidateVisual();
            Cambio();
        }

        // ---------- escribir ----------

        TextBox caja;
        Border fondo;
        Point lugar;
        internal TextBox Caja { get { return caja; } }
        public bool Escribiendo { get { return caja != null; } }

        void Escribir(Point p)
        {
            double g = 22 * Unidad, u = z / e;
            lugar = new Point(p.X, Math.Max(0, p.Y - g * 0.85));
            caja = new TextBox
            {
                FontFamily = Ui.Letra, FontWeight = FontWeights.SemiBold, FontSize = g * u, Foreground = Marca.Tinta(Color), CaretBrush = Marca.Tinta(Color), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                MinWidth = g * u * 0.6, Padding = new Thickness(0), Margin = new Thickness(-2, 0, -2, 0), Style = null, MaxLength = 300, SelectionBrush = Ui.Blanco(120)
            };
            fondo = new Border { Child = caja, Background = new SolidColorBrush(Color), CornerRadius = new CornerRadius(g * 0.4 * u), Padding = new Thickness(g * 0.45 * u, g * 0.18 * u, g * 0.45 * u, g * 0.22 * u), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(lugar.X * u, lugar.Y * u, -4000, -4000), Cursor = Cursors.IBeam };
            fondo.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs a) { a.Handled = true; };
            caja.PreviewKeyDown += delegate(object s, KeyEventArgs a) { if (a.Key == Key.Enter) { a.Handled = true; DejarTexto(true); } };
            Children.Add(fondo);
            fondo.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 120));
            caja.Loaded += delegate(object s, RoutedEventArgs a) { Keyboard.Focus((TextBox)s); };
        }

        internal void DejarTexto(bool vale)
        {
            if (caja == null) return;
            string t = caja.Text.Trim();
            var c = ((SolidColorBrush)fondo.Background).Color;
            Children.Remove(fondo);
            caja = null; fondo = null;
            if (vale && t != "") { Marcas.Add(new Marca { Es = Pincel.Texto, Color = c, G = 22 * Unidad, Texto = t, P = { lugar } }); lamina.InvalidateVisual(); Cambio(); }
            var w = Window.GetWindow(this);
            if (w != null) w.Focus();
        }

        internal void Pintar(Color c)
        {
            Color = c;
            if (caja == null) return;
            fondo.Background = new SolidColorBrush(c); caja.Foreground = caja.CaretBrush = Marca.Tinta(c);
        }

        // ---------- pixelar ----------

        BitmapSource pixelada;
        BitmapSource Pixelada { get { return pixelada ?? (pixelada = new Foto { W = foto.W, H = foto.H, Px = Pixelar(foto, Math.Max(10, (int)Math.Round(16 * Unidad))) }.Imagen()); } }

        // Cuadrados más grandes que una letra y con un color apenas cambiado al azar: no hay forma de volver a leer lo de abajo.
        internal static int[] Pixelar(Foto f, int lado)
        {
            var r = new int[f.Px.Length];
            var azar = new Random();
            for (int y = 0; y < f.H; y += lado)
                for (int x = 0; x < f.W; x += lado)
                {
                    int x1 = Math.Min(f.W, x + lado), y1 = Math.Min(f.H, y + lado), n = (x1 - x) * (y1 - y); long R = 0, G = 0, B = 0;
                    for (int j = y; j < y1; j++) for (int i = x; i < x1; i++) { int p = f.Px[j * f.W + i]; R += p >> 16 & 255; G += p >> 8 & 255; B += p & 255; }
                    int v = azar.Next(-9, 10), c = Tope(R / n + v) << 16 | Tope(G / n + v) << 8 | Tope(B / n + v);
                    for (int j = y; j < y1; j++) for (int i = x; i < x1; i++) r[j * f.W + i] = c;
                }
            return r;
        }

        static int Tope(long v) { return (int)Math.Max(0, Math.Min(255, v)); }

        // La imagen final, en su tamaño real.
        internal Foto Resultado()
        {
            var v = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.NearestNeighbor);
            var r = new Rect(0, 0, foto.W, foto.H);
            using (var d = v.RenderOpen())
            {
                d.DrawImage(imagen, r);
                d.PushClip(new RectangleGeometry(r));
                foreach (var m in Marcas) m.Dibujar(d, Pixelada, r);
                d.Pop();
            }
            var b = new RenderTargetBitmap(foto.W, foto.H, 96, 96, PixelFormats.Pbgra32);
            b.Render(v);
            var px = new int[foto.W * foto.H];
            b.CopyPixels(px, foto.W * 4, 0);
            return new Foto { X = foto.X, Y = foto.Y, W = foto.W, H = foto.H, Px = px };
        }
    }

    // La barrita de vidrio al lado de la zona. No le saca el teclado a lo que estás usando.
    class Barrita : Window
    {
        const double Alto = 48, Aire = 36, AnMax = 640, Radio = 19;
        public readonly Pantalla Pant;
        readonly double k, e = Barra.Escala, centro;
        readonly int px, py, pw, ph;
        IntPtr mango;
        readonly Image vidrio = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false };
        readonly Grid adentro = new Grid(), todo = new Grid();
        readonly Border cuerpo;
        Fondo fondo;
        double an, van, meta, cx, vcx, metaCx;           // ancho y medio, en medidas del diseño
        bool animando, yendose;
        TimeSpan antes;
        DateTime vence = DateTime.MaxValue;


        public Barrita(Pantalla p, Rectangulo zona)
        {
            Pant = p; var t = p.Total;
            k = Math.Min(p.Factor, (t.Ancho - 20.0) / AnMax);
            pw = (int)Math.Round((AnMax + Aire * 2) * k); ph = (int)Math.Round((Alto + Aire * 2) * k);
            centro = Math.Max(t.Izq, Math.Min(t.Der, (zona.Izq + zona.Der) / 2.0));
            px = (int)Math.Round(Math.Max(t.Izq - Aire * k + 10 * k, Math.Min(t.Der + Aire * k - 10 * k - pw, centro - pw / 2.0)));
            // Debajo de la zona; si no hay lugar, arriba; y si ocupa todo, adentro. Siempre lejos del borde de abajo, que es de la barra.
            double y = zona.Aba + 12 * k, tope = t.Aba - 84 * p.Factor - Alto * k;
            if (y > tope) y = zona.Arr - (12 + Alto) * k;
            if (y < t.Arr + 8 * k) y = Math.Max(t.Arr + 8 * k, Math.Min(zona.Aba - (20 + Alto) * k, tope));
            py = (int)Math.Round(y - Aire * k);
            Title = "Shoreglass captura barrita";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; WindowStartupLocation = WindowStartupLocation.Manual;
            FontFamily = Ui.Letra;
            Width = pw / e; Height = ph / e; Left = px / e; Top = py / e;
            Resources.MergedDictionaries.Add(Ui.r);
            cuerpo = new Border { Child = adentro, Height = Alto, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) };
            var escena = new Grid { LayoutTransform = new ScaleTransform(k / e, k / e), Width = AnMax + Aire * 2, Height = Alto + Aire * 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            escena.Children.Add(cuerpo);
            todo.Children.Add(vidrio); todo.Children.Add(escena);
            Content = todo;
            var sube = new TranslateTransform();
            todo.RenderTransform = sube; todo.Opacity = 0;
            Loaded += delegate
            {
                sube.BeginAnimation(TranslateTransform.YProperty, Ui.Suave(14 * k / e, 0, 190));
                todo.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 130));
            };
            SourceInitialized += delegate
            {
                mango = Ui.SinFoco(this);
                Capturas.Anotar(mango);
            };
            Closed += delegate { CompositionTarget.Rendering -= Cuadro; Capturas.Borrar(mango); };
        }

        internal void Arriba() { if (mango != IntPtr.Zero) Nativo.SetWindowPos(mango, (IntPtr)(-1), 0, 0, 0, 0, 0x13); }

        // Mientras dibujás se corre a un lado de la vista: puede estar encima de la imagen.
        internal void Apartar(bool si) { IsHitTestVisible = !si; cuerpo.BeginAnimation(OpacityProperty, Ui.Suave(cuerpo.Opacity, si ? 0.3 : 1, 120)); vidrio.BeginAnimation(OpacityProperty, Ui.Suave(vidrio.Opacity, si ? 0.3 : 1, 120)); }

        // Toma lo que tiene atrás de la pantalla congelada.
        internal void Mirar(double luz) { fondo = Capturas.Detras(new Rectangulo { Izq = px, Arr = py, Der = px + pw, Aba = py + ph }, Math.Max(1, (int)(17 * k)), luz); if (an > 0) Pintar(); }

        internal Rectangulo Pieza { get { double m = px + cx * k; return new Rectangulo { Izq = (int)(m - an * k / 2), Der = (int)(m + an * k / 2), Arr = py + (int)(Aire * k), Aba = py + (int)((Aire + Alto) * k) }; } }
        public bool Contiene(Punto p) { return Capturas.Dentro(Pieza, p); }

        // Si nadie la usa se va sola. La pregunta otro hilo.
        internal bool Vencida(Punto p)
        {

            if (Contiene(p)) { if (vence != DateTime.MaxValue) vence = Max(vence, DateTime.UtcNow.AddSeconds(2)); return false; }
            return DateTime.UtcNow > vence;
        }
        static DateTime Max(DateTime a, DateTime b) { return a > b ? a : b; }

        // ---------- lo que va adentro ----------

        TextBlock copia; Border tilde;

        internal void Principal_()
        {
            copia = Ui.Texto(Tr.E("Copiar", "Copy"), 13, true);
            tilde = new Border { Child = Ui.Dibujo(Iconos.Copiar, 17), Width = 17, Margin = new Thickness(0, 0, 8, 0) };
            var f = Fila();
            var c = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(11, 0, 12, 0) };
            c.Children.Add(tilde); c.Children.Add(copia);
            f.Children.Add(Caja(c, Capturas.CopiarOtraVez, Tr.E("Copiar la imagen otra vez", "Copy the image again")));
            f.Children.Add(Raya());
            f.Children.Add(Con(Iconos.Guardar, Tr.E("Guardar", "Save"), Capturas.Guardar, Tr.E("En Imágenes, Capturas de pantalla", "In Pictures, Screenshots")));
            f.Children.Add(Con(Iconos.Lapiz, Tr.E("Marcar", "Mark up"), Capturas.Marcar, Tr.E("Dibujar, escribir o tapar algo", "Draw, write or cover something")));
            f.Children.Add(Con(Iconos.Texto, Tr.E("Texto", "Text"), Capturas.Texto, Tr.E("Copiar lo que está escrito en la imagen", "Copy the text in the image")));
            f.Children.Add(Con(Iconos.Flotar, Tr.E("Flotar", "Float"), Capturas.Flotar, Tr.E("Queda encima de todo. Ruedita: tamaño. Ctrl y ruedita: transparencia. Doble clic: se cierra", "Stays on top of everything. Wheel: size. Ctrl and wheel: transparency. Double-click: close")));
            f.Children.Add(Raya());
            f.Children.Add(Solo(Iconos.Cruz, Capturas.Cerrar, Tr.E("Cerrar", "Close")));
            Pasar(f);
            vence = DateTime.UtcNow.AddSeconds(7);
        }

        internal void Copiada(bool ok)
        {
            if (copia == null) return;
            copia.Text = ok ? Tr.E("Copiada", "Copied") : Tr.E("No se copió", "Not copied");
            tilde.Child = Ui.Dibujo(ok ? Iconos.Tilde : Iconos.Cruz, 17, ok ? new SolidColorBrush(Color.FromRgb(110, 226, 144)) : null);
            tilde.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 160));
            Medir();
            vence = DateTime.UtcNow.AddSeconds(7);
        }

        readonly List<Action> alPintar = new List<Action>();

        internal void Herramientas(Pizarra p)
        {
            copia = null; vence = DateTime.MaxValue;
            alPintar.Clear();
            var f = Fila();
            Action pintar = delegate { foreach (var a in alPintar) a(); };
            Action<Geometry, Pincel, string> tool = delegate(Geometry g, Pincel q, string t)
            {
                var marca = new Border { CornerRadius = new CornerRadius(10), Background = Ui.Blanco(64), IsHitTestVisible = false };
                var b = Solo(g, delegate { p.DejarTexto(true); Pizarra.Pincel = q; pintar(); }, t);
                var c = new Grid(); c.Children.Add(marca); c.Children.Add(b);
                alPintar.Add(delegate { marca.BeginAnimation(OpacityProperty, Ui.Suave(marca.Opacity, Pizarra.Pincel == q ? 1 : 0, 110)); });
                marca.Opacity = Pizarra.Pincel == q ? 1 : 0;
                f.Children.Add(c);
            };
            tool(Iconos.Lapiz, Pincel.Lapiz, Tr.E("Lápiz", "Pencil")); tool(Iconos.Flecha, Pincel.Flecha, Tr.E("Flecha", "Arrow")); tool(Iconos.Cuadro, Pincel.Cuadro, Tr.E("Rectángulo", "Rectangle")); tool(Iconos.Letra, Pincel.Texto, Tr.E("Texto", "Text")); tool(Iconos.Tapar, Pincel.Tapar, Tr.E("Tapar algo que no querés mostrar", "Cover something you do not want to show"));
            f.Children.Add(Raya());
            foreach (var x in Marca.Colores)
            {
                var c = x;
                var punto = new Ellipse { Width = 15, Height = 15, Fill = new SolidColorBrush(c), IsHitTestVisible = false };
                var aro = new Ellipse { Width = 23, Height = 23, Stroke = Brushes.White, StrokeThickness = 1.8, IsHitTestVisible = false, Opacity = Pizarra.Color == c ? 1 : 0 };
                var g = new Grid { Width = 28, Height = 34 }; g.Children.Add(aro); g.Children.Add(punto);
                var b = Ui.Boton(g, delegate { p.Pintar(c); pintar(); }, null, 0, 10); b.VerticalAlignment = VerticalAlignment.Center;
                b.Background = Brushes.Transparent;
                alPintar.Add(delegate { aro.BeginAnimation(OpacityProperty, Ui.Suave(aro.Opacity, Pizarra.Color == c ? 1 : 0, 110)); });
                f.Children.Add(b);
            }
            f.Children.Add(Raya());
            var volver = Solo(Iconos.Deshacer, delegate { p.Deshacer(); }, Tr.E("Deshacer (Ctrl + Z)", "Undo (Ctrl + Z)"));
            volver.Opacity = 0.4;
            p.Cambio = delegate { volver.BeginAnimation(OpacityProperty, Ui.Suave(volver.Opacity, p.Marcas.Count > 0 ? 1 : 0.4, 110)); };
            f.Children.Add(volver);
            f.Children.Add(Solo(Iconos.Guardar, Capturas.Guardar, Tr.E("Guardar (Ctrl + S)", "Save (Ctrl + S)")));
            f.Children.Add(Solo(Iconos.Flotar, Capturas.Flotar, Tr.E("Dejarla flotando encima de todo", "Keep it floating on top of everything")));
            // Lo que se hace casi siempre: el único azul.
            var azul = new Border { CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromRgb(38, 128, 235)), IsHitTestVisible = false };
            var fila = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 14, 0) };
            var ic = Ui.Dibujo(Iconos.Copiar, 16); ic.Margin = new Thickness(0, 0, 8, 0);
            fila.Children.Add(ic); fila.Children.Add(Ui.Texto(Tr.E("Copiar", "Copy"), 13, true));
            var gr = new Grid { Margin = new Thickness(7, 0, 0, 0) }; gr.Children.Add(azul); gr.Children.Add(Caja(fila, Capturas.Listo, Tr.E("Copiar y salir (Enter)", "Copy and exit (Enter)")));
            f.Children.Add(gr);
            Pasar(f);
        }

        internal void Mensaje(Geometry g, string t, int ms, Action clic)
        {
            copia = null;
            var c = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 14, 0) };
            var i = Ui.Dibujo(g, 17, g == Iconos.Tilde ? new SolidColorBrush(Color.FromRgb(110, 226, 144)) : null); i.Margin = new Thickness(0, 0, 9, 0);
            c.Children.Add(i); c.Children.Add(Ui.Texto(t, 13, true));
            var f = Fila();
            f.Children.Add(clic == null ? new Border { Child = c, Height = 34, VerticalAlignment = VerticalAlignment.Center } : Caja(c, clic, null));
            Pasar(f);
            vence = DateTime.UtcNow.AddMilliseconds(ms);
        }

        static StackPanel Fila() { return new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 7, 0) }; }
        static FrameworkElement Raya() { return new Border { Width = 1.25, Height = 20, Background = Ui.Blanco(44), Margin = new Thickness(7, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center }; }

        static Border Caja(FrameworkElement x, Action a, string ayuda)
        {
            x.VerticalAlignment = VerticalAlignment.Center;
            var b = Ui.Boton(x, a, null, 0, 10);
            b.Height = 34; b.VerticalAlignment = VerticalAlignment.Center;
            if (ayuda != null) { b.ToolTip = ayuda; ToolTipService.SetInitialShowDelay(b, 550); }
            return b;
        }

        static Border Con(Geometry g, string t, Action a, string ayuda)
        {
            var f = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 12, 0) };
            var i = Ui.Dibujo(g, 17); i.Margin = new Thickness(0, 0, 7, 0);
            f.Children.Add(i); f.Children.Add(Ui.Texto(t, 13, false, 240));
            return Caja(f, a, ayuda);
        }

        static Border Solo(Geometry g, Action a, string ayuda) { var b = Caja(Ui.Dibujo(g, 17), a, ayuda); b.Width = 34; return b; }

        // Cambia lo de adentro: lo viejo se va, lo nuevo entra y el vidrio se estira hasta su medida.
        void Pasar(FrameworkElement n)
        {
            foreach (FrameworkElement v in adentro.Children.Cast<FrameworkElement>().ToList())
            {
                var viejo = v; viejo.IsHitTestVisible = false;
                var a = Ui.Suave(viejo.Opacity, 0, 90); a.Completed += delegate { adentro.Children.Remove(viejo); };
                viejo.BeginAnimation(OpacityProperty, a);
            }
            if (adentro.Children.Count > 0) n.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 190));
            actual = n;
            adentro.Children.Add(n);
            Medir();
        }
        FrameworkElement actual;

        void Medir()
        {
            TextElement_(actual);
            actual.Measure(new Size(5000, 5000));
            meta = Math.Min(AnMax, Math.Ceiling(actual.DesiredSize.Width));
            double lado = meta / 2 + 10;
            metaCx = Math.Max((Pant.Total.Izq - px) / k + lado, Math.Min((Pant.Total.Der - px) / k - lado, (centro - px) / k));
            if (an == 0) { an = meta; cx = metaCx; Pintar(); return; }
            if (!animando) { animando = true; antes = TimeSpan.Zero; CompositionTarget.Rendering += Cuadro; }
        }

        // Todavía sin mostrar no hereda la letra de la ventana, y mediría de más o de menos.
        static void TextElement_(FrameworkElement x) { System.Windows.Documents.TextElement.SetFontFamily(x, Ui.Letra); }

        void Cuadro(object s, EventArgs ev)
        {
            TimeSpan t = ((RenderingEventArgs)ev).RenderingTime;
            if (t == antes) return;
            double dt = antes == TimeSpan.Zero ? 0.016 : Math.Min(0.03, (t - antes).TotalSeconds);
            antes = t;
            Capturas.Resorte(ref an, ref van, meta, 1500, 74, dt); Capturas.Resorte(ref cx, ref vcx, metaCx, 1500, 74, dt);
            bool quieto = Math.Abs(an - meta) + Math.Abs(cx - metaCx) < 0.4 && Math.Abs(van) + Math.Abs(vcx) < 8;
            if (quieto) { an = meta; cx = metaCx; van = vcx = 0; CompositionTarget.Rendering -= Cuadro; animando = false; }
            Pintar();
        }

        void Pintar()
        {
            cuerpo.Width = an; cuerpo.Margin = new Thickness(cx - an / 2, Aire, 0, 0);
            cuerpo.Clip = new RectangleGeometry(new Rect(0, 0, an, Alto), Radio, Radio);
            if (fondo == null) return;
            vidrio.Source = new Bloque { F = fondo, X = (float)((cx - an / 2) * k), Y = (float)(Aire * k), An = (float)(an * k), Al = (float)(Alto * k), Radio = (float)(Radio * k), K = (float)k, Panel = true }.Imagen();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs a)
        {
            base.OnClosing(a);
            if (yendose || !IsLoaded || Application.Current == null) return;
            a.Cancel = yendose = true;
            IsHitTestVisible = false;
            var o = Ui.Suave(todo.Opacity, 0, 110);
            o.Completed += delegate { Close(); };
            todo.BeginAnimation(OpacityProperty, o);
            ((TranslateTransform)todo.RenderTransform).BeginAnimation(TranslateTransform.YProperty, Ui.Suave(0, 8 * k / e, 110));
        }

        internal BitmapSource Retrato()
        {
            UpdateLayout();
            var b = new RenderTargetBitmap(pw, ph, 96 * e, 96 * e, PixelFormats.Pbgra32);
            b.Render(todo);
            return b;
        }
        internal Punto Esquina { get { return new Punto { X = px, Y = py }; } }
    }

    // Una captura que queda encima de todo. Se arrastra, la ruedita la agranda, con Ctrl se hace transparente y con doble clic se cierra.
    class Flotante : Window
    {
        public static readonly List<Flotante> Todas = new List<Flotante>();
        public static volatile bool MenuDe;
        const double Aire = 22, Radio = 7;

        class Sombra : FrameworkElement
        {
            public double K = 1;
            protected override void OnRender(DrawingContext d)
            {
                // Capas que se suman hacia adentro, corridas hacia abajo: como la sombra de los paneles, sin gastar en un desenfoque.
                double a = Aire * K;
                for (int i = 0; i < 9; i++)
                {
                    double q = a * (0.92 - i * 0.1);
                    d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)(5 + i * 1.6), 0, 0, 0)), null, new Rect(a - q, a - q + 4 * K, Math.Max(0, ActualWidth - 2 * a + 2 * q), Math.Max(0, ActualHeight - 2 * a + 2 * q)), q + Radio * K, q + Radio * K);
                }
            }
        }

        readonly Foto foto; readonly Pantalla pant;
        readonly double k, e = Barra.Escala;
        readonly Grid todo = new Grid();
        readonly Image imagen;
        readonly Border marco, chapa;
        readonly TextBlock numero = Ui.Texto("", 12.5, true);
        readonly RectangleGeometry corte = new RectangleGeometry();
        IntPtr mango;
        double x, y, z = 1, meta = 1, claro = 1;         // esquina y tamaño de la imagen, en píxeles
        double fx, fy; Punto fijo;                       // el punto que queda quieto al agrandar
        bool animando, yendose, llevando;
        Punto agarre; double ax, ay;
        TimeSpan antes;
        int vezChapa;

        public Flotante(Foto f, Pantalla p, Rectangulo donde)
        {
            foto = f; pant = p; k = p.Factor;
            x = donde.Izq; y = donde.Arr; z = meta = (double)donde.Ancho / f.W;
            Title = "Shoreglass captura flotando";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; WindowStartupLocation = WindowStartupLocation.Manual;
            FontFamily = Ui.Letra; Cursor = Cursors.SizeAll;
            Resources.MergedDictionaries.Add(Ui.r);
            var r = Lugar_;
            Left = r.Izq / e; Top = r.Arr / e; Width = r.Ancho / e; Height = r.Alto / e;
            imagen = new Image { Source = f.Imagen(), Stretch = Stretch.Fill, Clip = corte };
            marco = new Border { BorderBrush = Ui.Blanco(80), BorderThickness = new Thickness(Math.Max(1, Math.Round(k)) / e), CornerRadius = new CornerRadius(Radio * k / e), IsHitTestVisible = false };
            chapa = new Border { Child = numero, Background = new SolidColorBrush(Color.FromArgb(238, 22, 27, 38)), BorderBrush = Ui.Blanco(50), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(10, 5, 10, 6), LayoutTransform = new ScaleTransform(k / e, k / e), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0, IsHitTestVisible = false };
            var c = new Grid { Margin = new Thickness(Math.Round(Aire * k) / e) };
            c.Children.Add(imagen); c.Children.Add(marco);
            imagen.SizeChanged += delegate { corte.Rect = new Rect(0, 0, imagen.ActualWidth, imagen.ActualHeight); corte.RadiusX = corte.RadiusY = Radio * k / e; };
            RenderOptions.SetBitmapScalingMode(imagen, z == 1 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            todo.Children.Add(new Sombra { K = k / e, IsHitTestVisible = false }); todo.Children.Add(c); todo.Children.Add(chapa);
            var pop = new ScaleTransform(1, 1);
            todo.RenderTransform = pop; todo.RenderTransformOrigin = new Point(0.5, 0.5);
            todo.Opacity = 0;
            Content = todo;
            Loaded += delegate
            {
                todo.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 130));
                var a = new DoubleAnimation(0.965, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut } };
                pop.BeginAnimation(ScaleTransform.ScaleXProperty, a); pop.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            };
            SourceInitialized += delegate { mango = Ui.SinFoco(this); SinTope.Poner(mango); Capturas.Anotar(mango); Poner(); };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs a) { a.Handled = true; if (a.ClickCount == 2) { Close(); return; } CaptureMouse(); Agarrar(); };
            MouseMove += delegate { Llevar(); };
            MouseLeftButtonUp += delegate { llevando = false; ReleaseMouseCapture(); };
            LostMouseCapture += delegate { llevando = false; };
            MouseWheel += delegate(object s, MouseWheelEventArgs a) { a.Handled = true; if (Nativo.Apretada(0x11)) Aclarar(a.Delta / 120.0); else Agrandar(a.Delta / 120.0); };
            MouseRightButtonUp += delegate(object s, MouseButtonEventArgs a) { a.Handled = true; Ui.Probar(Menu_); };
            Closed += delegate { CompositionTarget.Rendering -= Cuadro; Todas.Remove(this); Capturas.Borrar(mango); };
            Todas.Add(this);
        }

        int A { get { return (int)Math.Round(Aire * k); } }
        Rectangulo Lugar_ { get { int w = (int)Math.Round(foto.W * z), h = (int)Math.Round(foto.H * z), i = (int)Math.Round(x) - A, j = (int)Math.Round(y) - A; return new Rectangulo { Izq = i, Arr = j, Der = i + w + A * 2, Aba = j + h + A * 2 }; } }
        internal Rectangulo Pieza { get { var r = Lugar_; return new Rectangulo { Izq = r.Izq + A, Arr = r.Arr + A, Der = r.Der - A, Aba = r.Aba - A }; } }
        internal double Claro { get { return claro; } }

        void Poner() { var r = Lugar_; if (mango != IntPtr.Zero) Nativo.SetWindowPos(mango, IntPtr.Zero, r.Izq, r.Arr, r.Ancho, r.Alto, 0x14); }

        internal void Agarrar() { agarre = Nativo.LeerMouse(); ax = x; ay = y; llevando = true; meta = z; }
        internal void Llevar() { if (!llevando) return; var p = Nativo.LeerMouse(); x = ax + p.X - agarre.X; y = ay + p.Y - agarre.Y; Poner(); }

        internal void Agrandar(double pasos)
        {
            double min = Math.Min(1, 48 * k / Math.Max(foto.W, foto.H)), max = Math.Max(1, Math.Min(2.0 * pant.Total.Ancho / foto.W, 2.0 * pant.Total.Alto / foto.H));
            double n = Math.Max(min, Math.Min(max, meta * Math.Pow(1.12, pasos)));
            if (meta < 1 && n > 1 || meta > 1 && n < 1) n = 1;                     // en el tamaño real se detiene: ahí se ve perfecta
            meta = n;
            fijo = Nativo.LeerMouse(); fx = (fijo.X - x) / (foto.W * z); fy = (fijo.Y - y) / (foto.H * z);
            RenderOptions.SetBitmapScalingMode(imagen, BitmapScalingMode.LowQuality);
            Avisar(Math.Round(meta * 100) + " %");
            if (!animando) { animando = true; antes = TimeSpan.Zero; CompositionTarget.Rendering += Cuadro; }
        }

        void Cuadro(object s, EventArgs ev)
        {
            TimeSpan t = ((RenderingEventArgs)ev).RenderingTime;
            if (t == antes) return;
            double dt = antes == TimeSpan.Zero ? 0.016 : Math.Min(0.03, (t - antes).TotalSeconds);
            antes = t;
            z += (meta - z) * Math.Min(1, dt * 26);
            bool quieto = Math.Abs(z - meta) * Math.Max(foto.W, foto.H) < 0.6;
            if (quieto) z = meta;
            x = fijo.X - fx * foto.W * z; y = fijo.Y - fy * foto.H * z;
            Poner();
            if (!quieto) return;
            x = Math.Round(x); y = Math.Round(y);
            RenderOptions.SetBitmapScalingMode(imagen, z == 1 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            CompositionTarget.Rendering -= Cuadro; animando = false;
        }

        internal void Aclarar(double pasos)
        {
            claro = Math.Max(0.2, Math.Min(1, Math.Round((claro + pasos * 0.1) * 10) / 10));
            ((UIElement)todo.Children[0]).Opacity = claro;
            todo.Children[1].BeginAnimation(OpacityProperty, Ui.Suave(todo.Children[1].Opacity, claro, 110));
            Avisar(claro == 1 ? Tr.E("Sin transparencia", "No transparency") : Tr.E("Se ve al ", "Opacity ") + Math.Round(claro * 100) + " %");
        }

        void Avisar(string t)
        {
            numero.Text = t;
            chapa.BeginAnimation(OpacityProperty, Ui.Suave(chapa.Opacity, 1, 90));
            int esta = ++vezChapa;
            Task.Delay(700).ContinueWith(delegate { Dispatcher.BeginInvoke((Action)delegate { if (esta == vezChapa) chapa.BeginAnimation(OpacityProperty, Ui.Suave(chapa.Opacity, 0, 180)); }); });
        }

        void Menu_()
        {
            var m = Ui.NuevoMenu();
            m.LayoutTransform = new ScaleTransform(k / e, k / e);
            Ui.Opcion(m, Tr.E("Copiar", "Copy"), delegate { Task.Run(delegate { Ui.Probar(delegate { Capturas.CopiarImagen(foto); }); }); });
            Ui.Opcion(m, Tr.E("Guardar", "Save"), delegate { Task.Run(delegate { string r = null; Ui.Probar(delegate { r = Capturas.Escribir(foto); }); Dispatcher.BeginInvoke((Action)delegate { Avisar(r == null ? Tr.E("No se pudo guardar", "Could not save") : Tr.E("Guardada", "Saved")); }); }); });
            Ui.Raya(m);
            Ui.Opcion(m, Tr.E("Tamaño original", "Original size"), delegate { double n = Math.Log(1 / meta) / Math.Log(1.12); if (Math.Abs(n) > 0.001) Agrandar(n); });
            Ui.Opcion(m, claro < 1 ? Tr.E("Sacar la transparencia", "Remove transparency") : Tr.E("Medio transparente", "Half transparent"), delegate { Aclarar(claro < 1 ? 8 : -5); });
            Ui.Raya(m);
            Ui.Opcion(m, Tr.E("Cerrar", "Close"), Close);
            m.Closed += delegate { MenuDe = false; };
            MenuDe = true;
            m.PlacementTarget = this; m.IsOpen = true;
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs a)
        {
            base.OnClosing(a);
            if (yendose || !IsLoaded || Application.Current == null) return;
            a.Cancel = yendose = true;
            IsHitTestVisible = false;
            var o = Ui.Suave(todo.Opacity, 0, 110);
            o.Completed += delegate { Close(); };
            todo.BeginAnimation(OpacityProperty, o);
            foreach (var q in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) todo.RenderTransform.BeginAnimation(q, Ui.Suave(1, 0.965, 110));
        }

        internal BitmapSource Retrato()
        {
            UpdateLayout();
            var r = Lugar_;
            var b = new RenderTargetBitmap(r.Ancho, r.Alto, 96 * e, 96 * e, PixelFormats.Pbgra32);
            b.Render(todo);
            return b;
        }
        internal Punto Esquina { get { var r = Lugar_; return new Punto { X = r.Izq, Y = r.Arr }; } }
    }
}
