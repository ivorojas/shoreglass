using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Shoreglass
{
    // El mismo resorte de la barra, para usar en las animaciones de WPF.
    public class Resorte_ : EasingFunctionBase
    {
        public const int Dura = 230;
        readonly double fuerza, freno;
        public Resorte_(double f, double r) { fuerza = f; freno = r; EasingMode = EasingMode.EaseIn; }
        protected override Freezable CreateInstanceCore() { return new Resorte_(fuerza, freno); }

        protected override double EaseInCore(double t)
        {
            t *= Dura / 1000.0;
            double a = freno / 2, w = Math.Sqrt(Math.Max(1, fuerza - a * a));
            return 1 - Math.Exp(-a * t) * (Math.Cos(w * t) + a / w * Math.Sin(w * t));
        }

        static readonly Resorte_ entra = new Resorte_(1500, 74), sale = new Resorte_(1900, 86);
        public static DoubleAnimation De(double de, double a, bool entrando = true) { return new DoubleAnimation(de, a, TimeSpan.FromMilliseconds(Dura)) { EasingFunction = entrando ? entra : sale }; }
    }

    // ---------- lo que copiaste ----------
    public class PanelPorta : Panel_
    {
        const double An = 400, Margen = 16, Cabeza = 28, Buscador = 42, Arriba = 16 + Cabeza + 12 + Buscador + 10, Tope = 560, Minimo = 250;
        const double Rotulo = 28, Junta = 6, Uno = 58, Dos = 77, ConFoto = 106, AnFoto = 150, AlFoto = 86, AnTexto = An - Margen * 2 - 14 - 34 - 12 - 14;

        static readonly CultureInfo es = Tr.Fechas;
        static readonly Geometry cruz = Geometry.Parse("M4.5,4.5 L13.5,13.5 M13.5,4.5 L4.5,13.5"), chinche = Geometry.Parse("M10.8,1.8 L16.2,7.2 13.9,8 11,10.9 10.6,14 4,7.4 7.1,7 10,4.1 Z M7.3,10.7 L2.3,15.7"),
            letras = Geometry.Parse("M3,4 H15 M3,9 H15 M3,14 H10"), cadena = Geometry.Parse("M7.6,10.4 A3.1,3.1 0 0 0 12,10.6 L15,7.6 A3.1,3.1 0 0 0 10.6,3.2 L9.3,4.5 M10.4,7.6 A3.1,3.1 0 0 0 6,7.4 L3,10.4 A3.1,3.1 0 0 0 7.4,14.8 L8.7,13.5"),
            hoja = Geometry.Parse("M4,2 H10.5 L14.5,6 V16 H4 Z M10.5,2 V6 H14.5"), porta = Geometry.Parse("M6,3.5 H3.8 V16 H14.2 V3.5 H12 M6,2 H12 V5.2 H6 Z");
        static readonly Brush celeste = new SolidColorBrush(Color.FromRgb(122, 186, 255));

        readonly TextBox buscar;
        readonly TextBlock pista, titulo = Ui.Texto(Tr.E("Portapapeles", "Clipboard"), 14.5, true), nada = Ui.Texto("", 13.5, false, 170);
        readonly FrameworkElement vacio;
        readonly Border todo;
        readonly Canvas lista = new Canvas { Width = An - Margen * 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        readonly ScrollViewer rollo;
        readonly double desdeArriba;            // de qué lado del cursor sale
        List<Copiado> cosas = new List<Copiado>();
        Copiado elegido;
        bool tuvoFoco, armado;

        // Un renglón de la lista o un rótulo. La caja se arma recién cuando está por verse.
        class Renglon
        {
            public object Clave;
            public double Y, Al;
            public FrameworkElement Vista;
            public readonly TranslateTransform T = new TranslateTransform();
            public Border Fondo, Fijar;
            public UIElement Botones;
            public bool Encima;
        }
        List<Renglon> renglones = new List<Renglon>();

        class Medidas { public double Centro, Piso, Alto; public bool Abajo; }

        // Al lado de lo que estás escribiendo o del mouse, sin taparlo y sin salirse de la pantalla.
        static Medidas Medir(Pantalla p, Rectangulo donde, int reserva)
        {
            var t = p.Total;
            double abajo = t.Aba - reserva - 12, alto = Math.Min(Tope, Math.Max(Minimo, Arriba + Largo(Renglones(Historial.Todo())) + 12)), k = Math.Min(p.Factor, (abajo - t.Arr - 12) / alto), al = alto * k, an = An * k, aire = 10 * k;
            double x = donde.Izq - 30 * k, y = donde.Aba + aire;
            bool entra = y + al <= abajo;
            if (!entra && donde.Arr - aire - al >= t.Arr + 12) y = donde.Arr - aire - al;
            else if (!entra)
            {
                y = Math.Max(t.Arr + 12, abajo - al);           // ni arriba ni abajo: al costado
                x = donde.Der + 24 * k;
                if (x + an > t.Der - 10) x = donde.Izq - 24 * k - an;
            }
            y = Math.Max(t.Arr + 12, y);
            return new Medidas { Centro = Math.Round(x) + Math.Round(an) / 2, Piso = Math.Round(y) + Math.Round(al), Alto = alto, Abajo = entra };
        }

        public PanelPorta(Pantalla p, Rectangulo donde, int reserva) : this(p, Medir(p, donde, reserva)) { }

        PanelPorta(Pantalla p, Medidas m) : base(p, m.Centro, m.Piso, An, m.Alto, true)
        {
            Title = "Shoreglass portapapeles";
            desdeArriba = m.Abajo ? -1 : 1;

            var bt = Ui.Texto(Tr.E("Borrar todo", "Clear all"), 12.5, false, 220);
            bt.Margin = new Thickness(11, 0, 11, 1);
            todo = Ui.Boton(bt, delegate { Historial.BorrarTodo(); }, null, 22);
            todo.Height = Cabeza; todo.ToolTip = Tr.E("Los fijados quedan", "Pinned items stay");
            AutomationProperties.SetName(todo, Tr.E("Borrar todo", "Clear all"));
            DockPanel.SetDock(todo, Dock.Right);
            titulo.Margin = new Thickness(4, 0, 0, 0);
            var cab = new DockPanel { Height = Cabeza, Margin = new Thickness(Margen, 16, Margen, 12) };
            cab.Children.Add(todo); cab.Children.Add(titulo);

            buscar = new TextBox { Style = (Style)Ui.r["Buscador"], Background = Brushes.Transparent, FontSize = 14, MaxLength = 200 };
            AutomationProperties.SetName(buscar, Tr.E("Buscar en lo copiado", "Search what you copied"));
            pista = Ui.Texto(Tr.E("Buscar en lo copiado", "Search what you copied"), 14, false, 130);
            pista.IsHitTestVisible = false; pista.Margin = new Thickness(3, 0, 0, 0);
            var g = new Grid { Margin = new Thickness(0, 0, 10, 0) };
            g.Children.Add(pista); g.Children.Add(buscar);
            var lupa = Ui.Dibujo(Dibujos.Lupa, 16, Ui.Blanco(210)); lupa.Margin = new Thickness(14, 0, 10, 0);
            DockPanel.SetDock(lupa, Dock.Left);
            var d = new DockPanel();
            d.Children.Add(lupa); d.Children.Add(g);
            var caja = new Border { Height = Buscador, CornerRadius = new CornerRadius(13), Background = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), BorderBrush = Ui.Blanco(44), BorderThickness = new Thickness(1), Margin = new Thickness(Margen, 0, Margen, 10), Child = d };

            rollo = new ScrollViewer { Content = lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(Margen, 0, 4, 6) };
            // Se desvanece en las puntas, solo donde sigue habiendo algo.
            var techo = new GradientStop(Colors.White, 0); var suelo = new GradientStop(Colors.White, 1);
            rollo.OpacityMask = new LinearGradientBrush(new GradientStopCollection { techo, new GradientStop(Colors.White, 0.05), new GradientStop(Colors.White, 0.95), suelo }, 90);
            rollo.ScrollChanged += delegate
            {
                techo.Color = rollo.VerticalOffset > 1 ? Colors.Transparent : Colors.White;
                suelo.Color = rollo.VerticalOffset < rollo.ScrollableHeight - 1 ? Colors.Transparent : Colors.White;
                Ui.Probar(Mostrar);
            };

            var v = new StackPanel { VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Margin = new Thickness(24, 0, 24, 26), Opacity = 0 };
            var dib = Ui.Dibujo(porta, 26, Ui.Blanco(110)); dib.Margin = new Thickness(0, 0, 0, 10);
            nada.HorizontalAlignment = HorizontalAlignment.Center;
            v.Children.Add(dib); v.Children.Add(nada);
            vacio = v;

            var medio = new Grid();
            medio.Children.Add(rollo); medio.Children.Add(vacio);
            var pila = new DockPanel { Background = Brushes.Transparent };
            DockPanel.SetDock(cab, Dock.Top); DockPanel.SetDock(caja, Dock.Top);
            pila.Children.Add(cab); pila.Children.Add(caja); pila.Children.Add(medio);
            Poner(pila);

            buscar.TextChanged += delegate { pista.Visibility = buscar.Text == "" ? Visibility.Visible : Visibility.Collapsed; elegido = null; rollo.ScrollToTop(); Llenar(); };
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (!buscar.IsKeyboardFocused) Keyboard.Focus(buscar);          // lo que escribas va siempre al buscador
                e.Handled = Tecla(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, e.IsRepeat);
            };
            Action cambio = delegate { Dispatcher.BeginInvoke((Action)delegate { if (IsLoaded && IsHitTestVisible) Ui.Probar(Llenar); }); };
            Loaded += delegate
            {
                Historial.Cambio += cambio;
                var t = (TranslateTransform)((Grid)Content).RenderTransform;
                t.BeginAnimation(TranslateTransform.YProperty, Resorte_.De(desdeArriba * Pixeles(22) / Barra.Escala, 0));
                TomarTeclado(0);
            };
            Activated += delegate { tuvoFoco = true; Keyboard.Focus(buscar); };
            Closed += delegate { Historial.Cambio -= cambio; };
            Llenar();
            armado = true;
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            bool primera = IsHitTestVisible;
            base.OnClosing(e);
            if (e.Cancel && primera) ((TranslateTransform)((Grid)Content).RenderTransform).BeginAnimation(TranslateTransform.YProperty, Resorte_.De(0, desdeArriba * Pixeles(14) / Barra.Escala, false));
        }

        // Igual que el Inicio: a veces Windows no suelta el teclado a la primera.
        void TomarTeclado(int vez)
        {
            if (!IsLoaded || !IsHitTestVisible) return;
            if (vez > 0 && (Nativo.LeerFrente() == Mango || tuvoFoco)) return;
            if (vez < 2) Nativo.SetForegroundWindow(Mango); else Nativo.SwitchToThisWindow(Mango, true);
            Activate();
            Keyboard.Focus(buscar);
            if (vez == 3) return;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            t.Tick += delegate { t.Stop(); TomarTeclado(vez + 1); };
            t.Start();
        }

        public override bool UsaEscape { get { return true; } }
        public override bool PerdioElFoco { get { return tuvoFoco && Nativo.DeOtroPrograma(Nativo.LeerFrente()); } }

        // ---------- la lista ----------

        static double AltoDe(Copiado c)
        {
            if (c.Que == Copiado.Clase.Imagen) return ConFoto;
            if (c.Que != Copiado.Clase.Texto) return Uno;
            if (c.Alto > 0) return c.Alto;
            string s = Vistazo(c);
            if (s.Length < 26) return c.Alto = Uno;
            var t = Ui.Texto(s, 13.5, false); t.FontFamily = Ui.Letra; t.TextTrimming = TextTrimming.None;
            t.Measure(new Size(5000, 100));
            return c.Alto = t.DesiredSize.Width > AnTexto ? Dos : Uno;
        }

        static List<Renglon> Renglones(List<Copiado> l)
        {
            var r = new List<Renglon>();
            double y = 0;
            bool hay = l.Any(c => c.Fijado), puesto = false;
            foreach (var c in l)
            {
                if (hay && (r.Count == 0 || !c.Fijado && !puesto))
                {
                    puesto = !c.Fijado;
                    if (r.Count > 0) y += 4;
                    r.Add(new Renglon { Clave = c.Fijado ? Tr.E("Fijados", "Pinned") : Tr.E("Recientes", "Recent"), Y = y, Al = Rotulo });
                    y += Rotulo;
                }
                var n = new Renglon { Clave = c, Y = y, Al = AltoDe(c) };
                r.Add(n);
                y += n.Al + Junta;
            }
            return r;
        }

        static double Largo(List<Renglon> r) { return r.Count == 0 ? 0 : r[r.Count - 1].Y + r[r.Count - 1].Al + 6; }

        // Lo que sigue estando se desliza a su lugar nuevo, lo que se va se apaga y lo que entra aparece de a poco.
        void Llenar()
        {
            string[] q = Catalogo.Plano(buscar.Text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var antes = cosas;
            var hay = Historial.Todo();
            cosas = q.Length == 0 ? hay : hay.Where(c => c.Coincide(q)).ToList();
            var viejos = renglones.Where(r => r.Vista != null).ToDictionary(r => r.Clave);
            renglones = Renglones(cosas);
            for (int i = 0; i < renglones.Count; i++)
            {
                Renglon v, n = renglones[i];
                if (!viejos.TryGetValue(n.Clave, out v)) continue;
                viejos.Remove(n.Clave);
                double desde = v.Y + v.T.Y;
                v.Y = n.Y; v.Al = n.Al;
                Canvas.SetTop(v.Vista, v.Y);
                if (Math.Abs(desde - v.Y) > 0.5) v.T.BeginAnimation(TranslateTransform.YProperty, Resorte_.De(desde - v.Y, 0));
                renglones[i] = v;
                Pintar(v);
            }
            foreach (var v in viejos.Values)
            {
                var x = v.Vista;
                x.IsHitTestVisible = false; Panel.SetZIndex(x, -1);
                var a = Ui.Suave(x.Opacity, 0, 110);
                a.Completed += delegate { lista.Children.Remove(x); };
                x.BeginAnimation(OpacityProperty, a);
            }
            lista.Height = Largo(renglones);
            // Si borraste el elegido, pasa al que quedó en su lugar.
            if (elegido == null || !cosas.Contains(elegido))
            {
                int era = elegido == null ? 0 : antes.IndexOf(elegido);
                var va = cosas.Count == 0 ? null : elegido == null ? cosas[0] : antes.Skip(era).FirstOrDefault(cosas.Contains) ?? cosas[Math.Min(Math.Max(0, era), cosas.Count - 1)];
                Elegir(va, false);
            }
            nada.Text = hay.Count == 0 ? Tr.E("Lo que copies va a aparecer acá", "What you copy will show up here") : Tr.E("No encontré nada con “", "Nothing found for “") + Ui.Corto(buscar.Text.Trim(), 24) + "”";
            bool ver = cosas.Count == 0;
            if (vacio.Opacity != (ver ? 1 : 0)) vacio.BeginAnimation(OpacityProperty, Ui.Suave(vacio.Opacity, ver ? 1 : 0, armado ? 140 : 1));
            bool borrable = hay.Any(c => !c.Fijado);
            todo.IsHitTestVisible = borrable;
            if (!armado) todo.Opacity = borrable ? 1 : 0; else if (todo.Opacity != (borrable ? 1 : 0)) todo.BeginAnimation(OpacityProperty, Ui.Suave(todo.Opacity, borrable ? 1 : 0, 140));
            Mostrar();
        }

        void Mostrar()
        {
            double a = rollo.VerticalOffset - 160, b = rollo.VerticalOffset + (rollo.ViewportHeight > 0 ? rollo.ViewportHeight : Tope - Arriba) + 160;
            foreach (var r in renglones)
            {
                if (r.Vista != null || r.Y + r.Al < a || r.Y > b) continue;
                r.Vista = r.Clave is string ? Letrero((string)r.Clave) : Tarjeta(r, (Copiado)r.Clave);
                r.Vista.Width = lista.Width; r.Vista.Height = r.Al; r.Vista.RenderTransform = r.T;
                Canvas.SetTop(r.Vista, r.Y);
                lista.Children.Add(r.Vista);
                Pintar(r);
                if (armado) r.Vista.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 130));
            }
        }

        static FrameworkElement Letrero(string s)
        {
            var t = Ui.Texto(s, 12.5, true, 165);
            t.VerticalAlignment = VerticalAlignment.Top; t.Margin = new Thickness(4, 4, 0, 0);
            return new Border { Child = t, IsHitTestVisible = false };
        }

        static string Vistazo(Copiado c)
        {
            string s = c.Texto.Length > 600 ? c.Texto.Substring(0, 600) : c.Texto;
            return string.Join(" ", s.Split(new[] { ' ', '\t', '\r', '\n', '\u00A0' }, StringSplitOptions.RemoveEmptyEntries));
        }

        static string Nombre(string ruta) { string n = ruta.TrimEnd('\\'); n = n.Substring(n.LastIndexOf('\\') + 1); return n == "" ? ruta : n; }

        FrameworkElement Tarjeta(Renglon r, Copiado c)
        {
            string arriba, abajo = Hace(c.Cuando.ToLocalTime(), DateTime.Now);
            FrameworkElement izq;
            if (c.Que == Copiado.Clase.Imagen)
            {
                arriba = Tr.E("Imagen", "Image"); abajo = c.W + " × " + c.H + "\n" + abajo;
                BitmapSource m = null;
                try { m = Lector.Decodificar(c.Mini); } catch (Exception e) { Historial.Falla("ver una miniatura", e); }
                double k = m == null ? 1 : Math.Min(1, Math.Min(AnFoto / m.PixelWidth, AlFoto / m.PixelHeight));
                var b = m == null ? null : new ImageBrush(m) { Stretch = Stretch.UniformToFill };
                if (b != null) RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality);
                var f = new Border { Width = m == null ? 60 : Math.Max(26, m.PixelWidth * k), Height = m == null ? 60 : Math.Max(20, m.PixelHeight * k), CornerRadius = new CornerRadius(8), Background = b ?? Ui.Blanco(26), VerticalAlignment = VerticalAlignment.Center };
                f.Child = new Border { CornerRadius = new CornerRadius(8), BorderBrush = Ui.Blanco(46), BorderThickness = new Thickness(1) };
                izq = new Border { Child = f, Margin = new Thickness(10, 0, 14, 0) };
            }
            else
            {
                arriba = c.Que == Copiado.Clase.Archivos ? (c.Rutas.Length == 1 ? Nombre(c.Rutas[0]) : c.Rutas.Length + Tr.E(" archivos: ", " files: ") + string.Join(", ", c.Rutas.Take(6).Select(Nombre))) : Vistazo(c);
                if (c.Que == Copiado.Clase.Link) arriba = arriba.Substring(arriba.IndexOf("//", StringComparison.Ordinal) + 2).TrimEnd('/');
                if (c.Que == Copiado.Clase.Link) abajo = "Link · " + abajo;
                if (c.Que == Copiado.Clase.Archivos) abajo = (c.Rutas.Length == 1 ? Tr.E("Archivo · ", "File · ") : Tr.E("Archivos · ", "Files · ")) + abajo;
                izq = new Border
                {
                    Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = Ui.Blanco(24), Margin = new Thickness(14, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center,
                    Child = Ui.Dibujo(c.Que == Copiado.Clase.Link ? cadena : c.Que == Copiado.Clase.Archivos ? hoja : letras, 17, c.Que == Copiado.Clase.Link ? celeste : Ui.Blanco(215))
                };
            }
            var t = Ui.Texto(arriba, 13.5, c.Que == Copiado.Clase.Imagen, 245);
            if (r.Al == Dos) { t.TextWrapping = TextWrapping.Wrap; t.LineHeight = 19; t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; t.MaxHeight = 38; }
            var h = Ui.Texto("", 12, false, 160);
            h.Text = abajo; h.LineHeight = 17; h.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; h.Margin = new Thickness(0, 2, 62, 0);      // a la derecha van los botones
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 1) };
            s.Children.Add(t); s.Children.Add(h);
            var d = new DockPanel();
            DockPanel.SetDock(izq, Dock.Left);
            d.Children.Add(izq); d.Children.Add(s);

            var fijar = Boton(chinche, Tr.E("Fijar (Ctrl+P)", "Pin (Ctrl+P)"), delegate { Fijar(c); });
            var borrar = Boton(cruz, Tr.E("Borrar (Supr)", "Delete (Del)"), delegate { Historial.Borrar(c); });
            borrar.Margin = new Thickness(0, 0, 2, 0);
            var bs = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 7, 6) };
            borrar.Opacity = 0; fijar.Opacity = 0;
            bs.Children.Add(borrar); bs.Children.Add(fijar);          // la chinche en la punta: es la que queda a la vista

            var fondo = new Border { CornerRadius = new CornerRadius(13), Background = Ui.Blanco(20), BorderThickness = new Thickness(1.25), BorderBrush = Ui.Blanco(0) };
            var g = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand };
            g.Children.Add(fondo); g.Children.Add(d); g.Children.Add(bs);
            AutomationProperties.SetName(g, Ui.Corto(arriba, 120));
            r.Fondo = fondo; r.Fijar = fijar; r.Botones = borrar;
            g.MouseEnter += delegate { r.Encima = true; Pintar(r); };
            g.MouseLeave += delegate { r.Encima = false; Pintar(r); };
            g.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; Pegar(c); };
            return g;
        }

        static Border Boton(Geometry dibujo, string dice, Action a)
        {
            var b = Ui.Boton(Ui.Dibujo(dibujo, 14, Ui.Blanco(220)), a, null, 0, 8);
            b.Width = b.Height = 26; b.ToolTip = dice;
            AutomationProperties.SetName(b, dice);
            return b;
        }

        // Los botones se ven en el renglón elegido o señalado. La chinche de los fijados queda siempre, en celeste.
        void Pintar(Renglon r)
        {
            if (r.Fondo == null) return;
            var c = (Copiado)r.Clave;
            bool es = c == elegido, activo = es || r.Encima;
            ((SolidColorBrush)r.Fondo.Background).BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb((byte)(r.Encima ? 46 : es ? 34 : 20), 255, 255, 255), TimeSpan.FromMilliseconds(armado ? 110 : 0)));
            ((SolidColorBrush)r.Fondo.BorderBrush).BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb((byte)(es ? 130 : 0), 255, 255, 255), TimeSpan.FromMilliseconds(armado ? 110 : 0)));
            Aparecer(r.Botones, activo ? 1 : 0); Aparecer(r.Fijar, activo || c.Fijado ? 1 : 0);
            string dice = c.Fijado ? Tr.E("Dejar de fijar (Ctrl+P)", "Unpin (Ctrl+P)") : Tr.E("Fijar (Ctrl+P)", "Pin (Ctrl+P)");
            if ((string)r.Fijar.ToolTip == dice && r.Fijar.Tag != null) return;
            r.Fijar.ToolTip = dice; r.Fijar.Tag = dice;
            r.Fijar.Child = Ui.Dibujo(chinche, 14, c.Fijado ? celeste : Ui.Blanco(220));
        }

        void Aparecer(UIElement x, double a)
        {
            x.IsHitTestVisible = a > 0;
            if (!armado) x.Opacity = a; else x.BeginAnimation(OpacityProperty, Ui.Suave(x.Opacity, a, 110));
        }

        internal static string Hace(DateTime t, DateTime ya)
        {
            double m = (ya - t).TotalMinutes;
            if (m < 1) return Tr.E("recién", "just now");
            if (m < 60) return Tr.E("hace ", "") + (int)m + Tr.E(" min", " min ago");
            if (t.Date == ya.Date) return Tr.E("hace ", "") + (int)(m / 60) + Tr.E(" h", " h ago");
            if (t.Date == ya.Date.AddDays(-1)) return Tr.E("ayer ", "yesterday ") + t.ToString("H:mm", es);
            return t.ToString(Tr.E("d 'de' MMMM", "MMMM d"), es);
        }

        // ---------- qué se puede hacer ----------

        void Elegir(Copiado c, bool mirar = true)
        {
            var antes = elegido;
            elegido = c;
            foreach (var r in renglones) if (r.Clave == (object)antes || r.Clave == (object)c) Pintar(r);
            if (!mirar || c == null) return;
            int i = renglones.FindIndex(r => r.Clave == (object)c);
            if (i < 0) return;
            double y = i <= 1 ? 0 : renglones[i].Y - 22, fin = renglones[i].Y + renglones[i].Al + 22;
            if (y < rollo.VerticalOffset) rollo.ScrollToVerticalOffset(y); else if (fin > rollo.VerticalOffset + rollo.ViewportHeight) rollo.ScrollToVerticalOffset(fin - rollo.ViewportHeight);
        }

        void Pegar(Copiado c) { if (IsHitTestVisible) Portapapeles.Pegar(c); }

        DispatcherTimer cartel;

        void Fijar(Copiado c)
        {
            if (Historial.Fijar(c)) return;
            titulo.Text = Tr.E("Ya hay muchos fijados", "Too many pinned items");
            if (cartel == null) { cartel = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; cartel.Tick += delegate { cartel.Stop(); titulo.Text = Tr.E("Portapapeles", "Clipboard"); titulo.BeginAnimation(OpacityProperty, Ui.Suave(0.2, 1, 160)); }; }
            titulo.BeginAnimation(OpacityProperty, Ui.Suave(0.2, 1, 160));
            cartel.Stop(); cartel.Start();
        }

        // True si la tecla era para la lista. Las demás siguen hacia el buscador.
        internal bool Tecla(Key k, ModifierKeys m, bool repite = false)
        {
            if (!IsHitTestVisible) return true;
            if (k == Key.Escape) { if (buscar.Text != "") buscar.Text = ""; else Close(); return true; }
            if (k == Key.P && m == ModifierKeys.Control) { if (elegido != null && !repite) Fijar(elegido); return true; }
            int i = elegido == null ? -1 : cosas.IndexOf(elegido), n = cosas.Count;
            if (k == Key.Tab && (m & ~ModifierKeys.Shift) == 0) { if (n > 0) Elegir(cosas[(i + (m == ModifierKeys.Shift ? n - 1 : 1)) % n]); return true; }
            if (m != ModifierKeys.None) return false;
            if (k == Key.Enter) { if (elegido != null && !repite) Pegar(elegido); return true; }
            if (k == Key.Delete && buscar.SelectionLength == 0 && buscar.CaretIndex == buscar.Text.Length) { if (elegido != null) Historial.Borrar(elegido); return true; }
            int va = k == Key.Down ? i + 1 : k == Key.Up ? i - 1 : k == Key.PageDown ? i + 5 : k == Key.PageUp ? i - 5 : buscar.Text != "" ? -9 : k == Key.Home ? 0 : k == Key.End ? n - 1 : -9;
            if (va == -9 && k != Key.PageUp) return false;
            if (n > 0) Elegir(cosas[Math.Max(0, Math.Min(n - 1, va))]);
            return true;
        }

        // ---------- para las pruebas ----------

        internal TextBox Campo { get { return buscar; } }
        internal List<Copiado> Cosas { get { return cosas; } }
        internal Copiado Elegido { get { return elegido; } }
        internal int Armados { get { return renglones.Count(r => r.Vista != null); } }
        internal double Rodado { get { return rollo.VerticalOffset; } }
        internal IEnumerable<string> Rotulos { get { return renglones.Select(r => r.Clave as string).Where(s => s != null); } }
        internal FrameworkElement VistaDe(Copiado c) { return renglones.First(r => r.Clave == (object)c).Vista; }
        internal Border BotonFijar(Copiado c) { return renglones.First(r => r.Clave == (object)c).Fijar; }
        internal UIElement BotonBorrar(Copiado c) { return renglones.First(r => r.Clave == (object)c).Botones; }
        internal Border BorrarTodo { get { return todo; } }
        internal double AltoDeLaRaiz { get { return ((TranslateTransform)((Grid)Content).RenderTransform).Y; } }
    }
}
