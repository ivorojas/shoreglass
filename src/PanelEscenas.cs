using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Shoreglass
{
    // Los monitores en chiquito, con cada ventana en su lugar. Con Paso de 0 a 1 las ventanas viajan de donde estaban a donde van.
    public class Mapa : FrameworkElement
    {
        class Cosa { public Programa A; public Rect De, Va; public double AlfaDe = 1, AlfaVa = 1; public int Z; public Pantallita AbajoDe, AbajoVa; }     // Abajo: minimizada, en qué monitor

        public static readonly Geometry Dibujo = Hacer();
        static Geometry Hacer() { var g = Geometry.Parse("M2,3 H12 V10.5 H2 Z M6.5,10.5 V15 H16 V7 H12 M2,5.6 H12"); g.Freeze(); return g; }

        static readonly DependencyProperty PasoP = DependencyProperty.Register("Paso", typeof(double), typeof(Mapa), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

        readonly Func<double, int> pixeles;
        readonly Action listo;
        List<Pantallita> mons = new List<Pantallita>();
        List<Cosa> cosas = new List<Cosa>();

        public Mapa(Func<double, int> px)
        {
            pixeles = px; IsHitTestVisible = false;
            listo = delegate { Dispatcher.BeginInvoke((Action)InvalidateVisual, DispatcherPriority.Background); };
            Loaded += delegate { Apps.IconoListo -= listo; Apps.IconoListo += listo; InvalidateVisual(); };
            Unloaded += delegate { Apps.IconoListo -= listo; };
        }

        static Rect De(Rectangulo r) { return new Rect(r.Izq, r.Arr, Math.Max(1, r.Ancho), Math.Max(1, r.Alto)); }
        static Pantallita Abajo(Puesto p) { return p.Abajo ? p.Mon : null; }
        static Rect De(Puesto p) { return De(p.Como == Modo.Maximizada ? p.Mon.Util : p.Como == Modo.Entera ? p.Mon.Total : p.R); }

        public void Quieto(Escena e)
        {
            mons = e.Mons;
            cosas = e.Apps.SelectMany(a => a.Ventanas.Select(v => new Cosa { A = a.A, De = De(v.P), Va = De(v.P), Z = v.Z, AbajoDe = Abajo(v.P), AbajoVa = Abajo(v.P) })).OrderByDescending(c => c.Z).ToList();
            BeginAnimation(PasoP, null); InvalidateVisual();
        }

        // De como estaba a como queda. Lo que se está abriendo aparece en su lugar.
        internal void Viajar(Escenas.Marcha m, List<Pantallita> ms)
        {
            mons = ms;
            cosas = m.Pares.Select(p => new Cosa { A = App(m.E, p.Item1), De = De(p.Item3 ?? p.Item4), Va = De(p.Item4), Z = p.Item1.Z, AbajoDe = Abajo(p.Item3 ?? p.Item4), AbajoVa = Abajo(p.Item4) }).ToList();
            var puestas = new HashSet<VentanaDeEscena>(m.Pares.Select(p => p.Item1));
            bool falta;
            if (ms.Count > 0) foreach (var a in m.E.Apps) foreach (var v in a.Ventanas) if (!puestas.Contains(v)) { var va = Escenas.Destino(v.P, ms, out falta); cosas.Add(new Cosa { A = a.A, De = De(va), Va = De(va), AlfaDe = 0, AlfaVa = 0.55, Z = v.Z, AbajoDe = Abajo(va), AbajoVa = Abajo(va) }); }
            cosas = cosas.OrderByDescending(c => c.Z).ToList();
            Mover(0, 1, 620, 190);
        }

        static Programa App(Escena e, VentanaDeEscena v) { return e.Apps.First(a => a.Ventanas.Contains(v)).A; }

        // De una escena a su versión nueva.
        public void Cambiar(Escena antes, Escena ahora)
        {
            var viejas = antes.Apps.ToDictionary(a => a, a => a.Ventanas.ToList());
            mons = ahora.Mons; cosas = new List<Cosa>();
            foreach (var a in ahora.Apps) foreach (var v in a.Ventanas)
            {
                var g = viejas.FirstOrDefault(x => x.Value.Count > 0 && x.Key.A.EsEl(a.A));
                Puesto de = g.Key == null ? null : g.Value[0].P;
                if (de != null) g.Value.RemoveAt(0);
                cosas.Add(new Cosa { A = a.A, De = De(de ?? v.P), Va = De(v.P), AlfaDe = de == null ? 0 : 1, Z = v.Z, AbajoDe = Abajo(de ?? v.P), AbajoVa = Abajo(v.P) });
            }
            cosas = cosas.OrderByDescending(c => c.Z).ToList();
            Mover(0, 1, 520, 0);
        }

        public void Regresar() { Mover(1, 0, 480, 0); }

        void Mover(double de, double a, int ms, int espera)
        {
            SetValue(PasoP, de);
            BeginAnimation(PasoP, new DoubleAnimation(de, a, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(espera), EasingFunction = new BackEase { Amplitude = 0.22, EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.HoldEnd });
        }

        static Brush Tinta(byte a, byte r, byte g, byte b) { return new SolidColorBrush(Color.FromArgb(a, r, g, b)); }

        protected override void OnRender(DrawingContext d)
        {
            if (mons.Count == 0 || ActualWidth < 4) return;
            double x0 = mons.Min(m => m.Total.Izq), y0 = mons.Min(m => m.Total.Arr), x1 = mons.Max(m => m.Total.Der), y1 = mons.Max(m => m.Total.Aba);
            double k = Math.Min(ActualWidth / (x1 - x0), ActualHeight / (y1 - y0)), ox = (ActualWidth - (x1 - x0) * k) / 2 - x0 * k, oy = (ActualHeight - (y1 - y0) * k) / 2 - y0 * k;
            Func<Rect, double, Rect> chico = (r, aire) => new Rect(new Point(ox + r.Left * k + aire, oy + r.Top * k + aire), new Size(Math.Max(3, r.Width * k - aire * 2), Math.Max(3, r.Height * k - aire * 2)));
            double t = (double)GetValue(PasoP), f = Math.Max(0, Math.Min(1, t));
            var todos = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var m in mons)
            {
                var r = chico(De(m.Total), 1.5);
                d.DrawRoundedRectangle(Tinta(88, 0, 0, 0), new Pen(Ui.Blanco(70), 1), r, 5, 5);
                r.Inflate(-1, -1);
                todos.Children.Add(new RectangleGeometry(r, 4, 4));
            }
            d.PushClip(todos);
            foreach (var c in cosas)
            {
                double alfa = (c.AbajoDe != null ? 0 : c.AlfaDe) * (1 - f) + (c.AbajoVa != null ? 0 : c.AlfaVa) * f;
                if (alfa < 0.01) continue;
                var r = chico(new Rect(c.De.X + (c.Va.X - c.De.X) * t, c.De.Y + (c.Va.Y - c.De.Y) * t, Math.Max(1, c.De.Width + (c.Va.Width - c.De.Width) * t), Math.Max(1, c.De.Height + (c.Va.Height - c.De.Height) * t)), 3);
                d.PushOpacity(alfa);
                d.DrawRoundedRectangle(Tinta(242, 72, 84, 110), new Pen(Ui.Blanco(120), 0.8), r, 3, 3);
                var v = chico(c.Va, 3);
                double z = Math.Min(22, Math.Min(v.Width, v.Height) * 0.62);
                if (z >= 6) Icono(d, c.A, r.X + r.Width / 2, r.Y + r.Height / 2, z);
                d.Pop();
            }
            // Las minimizadas, en fila abajo de su monitor.
            foreach (var m in mons)
            {
                Func<Cosa, double> aca = c => (c.AbajoDe != null && c.AbajoDe.Id == m.Id ? c.AlfaDe * (1 - f) : 0) + (c.AbajoVa != null && c.AbajoVa.Id == m.Id ? c.AlfaVa * f : 0);
                var l = cosas.Where(c => aca(c) > 0.01).GroupBy(c => c.A.Clave).Select(g => g.First()).Reverse().Take(6).ToList();
                if (l.Count == 0) continue;
                var r = chico(De(m.Total), 1.5);
                const double z = 9, paso = 12;
                double an = l.Count * paso + 5, x = r.X + (r.Width - an) / 2, y = r.Bottom - z - 7;
                if (an > r.Width - 4) continue;
                d.PushOpacity(Math.Min(1, l.Max(aca)));
                d.DrawRoundedRectangle(Tinta(215, 22, 27, 38), new Pen(Ui.Blanco(60), 0.7), new Rect(x, y, an, z + 5), 4, 4);
                for (int i = 0; i < l.Count; i++) Icono(d, l[i].A, x + 2.5 + paso * (i + 0.5), y + (z + 5) / 2, z);
                d.Pop();
            }
            d.Pop();
        }

        void Icono(DrawingContext d, Programa a, double cx, double cy, double z)
        {
            bool carga;
            var s = Apps.IconoYa(a, pixeles(z), out carga);
            if (s != null) d.DrawImage(s, new Rect(cx - z / 2, cy - z / 2, z, z));
        }
    }

    // ---------- las escenas ----------
    public class PanelEscenas : Panel_
    {
        const double Borde = 20, Cabeza = 40, Hueco = 16, AnT = 244, AlT = 176, Junta = 10, An = Borde * 2 + AnT * 2 + Junta, Alto = Borde + Cabeza + Hueco + AlT * 2 + Junta + Borde;

        readonly Jefe jefe;
        readonly IntPtr frente;                 // lo que estabas usando
        readonly WrapPanel grilla = new WrapPanel { Width = (AnT + Junta) * 2, HorizontalAlignment = HorizontalAlignment.Left };
        readonly ScrollViewer rollo;
        readonly Border otra;
        readonly List<Tuple<Border, Escena>> tarjetas = new List<Tuple<Border, Escena>>();
        readonly Escena ahora;
        TextBox campo;                          // el nombre que se está cambiando
        Action<bool> cerrarCampo;
        DateTime escape = DateTime.MinValue;
        int elegida = -1;
        bool tuvoFoco;

        public PanelEscenas(Pantalla p, double cx, double piso, Jefe j) : base(p, cx, piso, An, Alto, true)
        {
            jefe = j;
            frente = CartelDeEscena.Frente(j);
            ahora = Escenas.Capturar(j);

            var cab = new DockPanel { Height = Cabeza, Margin = new Thickness(Borde, Borde, Borde, Hueco) };
            var ic = new Border { Width = Cabeza, Height = Cabeza, CornerRadius = new CornerRadius(12), Background = Ui.Blanco(26), Margin = new Thickness(0, 0, 12, 0), Child = Ui.Dibujo(Mapa.Dibujo, 21) };
            DockPanel.SetDock(ic, Dock.Left);
            var bt = Ui.Texto(Tr.E("Guardar cómo está ahora", "Save how it is now"), 12.5, false, 235);
            bt.Margin = new Thickness(13, 0, 13, 1);
            otra = Ui.Boton(bt, Nueva, null, 26, 10);
            otra.Height = 32;
            DockPanel.SetDock(otra, Dock.Right);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(Ui.Texto(Tr.E("Escenas", "Scenes"), 17, true));
            t.Children.Add(Ui.Texto(Tr.E("Un clic y la PC queda como la guardaste", "One click and the PC is back as you saved it"), 12.5, false, 185));
            cab.Children.Add(ic); cab.Children.Add(otra); cab.Children.Add(t);
            DockPanel.SetDock(cab, Dock.Top);

            rollo = new ScrollViewer { Content = grilla, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(Borde, 0, 6, 0) };
            var techo = new GradientStop(Colors.White, 0);
            var suelo = new GradientStop(Colors.White, 1);
            rollo.OpacityMask = new LinearGradientBrush(new GradientStopCollection { techo, new GradientStop(Colors.White, 0.05), new GradientStop(Colors.White, 0.9), suelo }, 90);
            rollo.ScrollChanged += delegate { techo.Color = rollo.VerticalOffset > 1 ? Colors.Transparent : Colors.White; suelo.Color = rollo.VerticalOffset < rollo.ScrollableHeight - 1 ? Colors.Transparent : Colors.White; };
            grilla.Margin = new Thickness(0, 0, 0, Borde - Junta - 2);
            var d = new DockPanel();
            d.Children.Add(cab); d.Children.Add(rollo);
            Poner(d);
            Llenar(null);

            Focusable = true; FocusVisualStyle = null;
            PreviewKeyDown += Tecla;
            Loaded += delegate { Nativo.SetForegroundWindow(Mango); Activate(); Focus(); };
            Activated += delegate { tuvoFoco = true; };
            Closing += delegate { if (cerrarCampo != null) cerrarCampo(true); };
        }

        public override bool PerdioElFoco { get { return tuvoFoco && Nativo.DeOtroPrograma(Nativo.GetForegroundWindow()); } }
        // Cambiando un nombre, Escape cancela eso y no cierra el panel.
        public override bool UsaEscape { get { return campo != null || (DateTime.Now - escape).TotalMilliseconds < 400; } }

        void Llenar(Escena recien)
        {
            grilla.Children.Clear(); tarjetas.Clear();
            var l = Escenas.Lista;
            for (int i = 0; i < l.Count; i++)
            {
                var c = Tarjeta(l[i], i);
                grilla.Children.Add(c); tarjetas.Add(Tuple.Create(c, l[i]));
                if (l[i] == recien) Nacer(c);
            }
            if (l.Count < Escenas.ConTecla) grilla.Children.Add(Guardar(l.Count));
            for (int i = l.Count + 1; i < Escenas.ConTecla; i++) grilla.Children.Add(Vacia(i));
            otra.Visibility = l.Count < Escenas.ConTecla ? Visibility.Collapsed : Visibility.Visible;
            elegida = Math.Min(elegida, l.Count - 1);
        }

        static void Nacer(FrameworkElement c)
        {
            var e = new ScaleTransform(1, 1);
            c.RenderTransformOrigin = new Point(0.5, 0.5); c.RenderTransform = e;
            var a = new DoubleAnimation(0.9, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut } };
            e.BeginAnimation(ScaleTransform.ScaleXProperty, a); e.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            c.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 170));
        }

        static Border Chapita(string s)
        {
            var t = Ui.Texto(s, 11, false, 190);
            t.Margin = new Thickness(7, 1, 7, 2);
            return new Border { Child = t, CornerRadius = new CornerRadius(6), Background = Ui.Blanco(26), VerticalAlignment = VerticalAlignment.Center, Visibility = s == "" ? Visibility.Collapsed : Visibility.Visible };
        }

        static Border Medida(Border b) { b.Width = AnT; b.Height = AlT; b.Margin = new Thickness(0, 0, Junta, Junta); return b; }

        // La raya punteada del lugar libre.
        static UIElement Punteada(byte alfa) { return new System.Windows.Shapes.Rectangle { RadiusX = 14, RadiusY = 14, Stroke = Ui.Blanco(alfa), StrokeThickness = 1.2, StrokeDashArray = new DoubleCollection { 4, 4 }, IsHitTestVisible = false }; }

        // Cómo está la PC en este momento, para guardarla.
        Border Guardar(int i)
        {
            var g = new Grid();
            g.Children.Add(Punteada(100));
            var s = new StackPanel { Margin = new Thickness(12, 12, 12, 10) };
            var m = new Mapa(Pixeles) { Height = 88, Opacity = 0.62 };
            m.Quieto(ahora);
            s.Children.Add(m);
            var f = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
            var mas = Ui.Dibujo(Geometry.Parse("M9,3.5 V14.5 M3.5,9 H14.5"), 14); mas.Margin = new Thickness(0, 0, 7, 0);
            f.Children.Add(mas); f.Children.Add(Ui.Texto(Tr.E("Guardar cómo está ahora", "Save how it is now"), 13.5, true));
            s.Children.Add(f);
            var q = Ui.Texto(i == 0 ? Tr.E("Por ejemplo, para trabajar", "For example, for work") : i == 1 ? Tr.E("Por ejemplo, para jugar", "For example, for gaming") : Tr.E("Otra más", "One more"), 12, false, 160);
            q.HorizontalAlignment = HorizontalAlignment.Center; q.Margin = new Thickness(0, 2, 0, 0);
            s.Children.Add(q);
            g.Children.Add(s);
            var b = Medida(Ui.Boton(g, Nueva, null, 8, 14));
            b.MouseEnter += delegate { m.BeginAnimation(OpacityProperty, Ui.Suave(m.Opacity, 1, 140)); };
            b.MouseLeave += delegate { m.BeginAnimation(OpacityProperty, Ui.Suave(m.Opacity, 0.62, 140)); };
            return b;
        }

        static Border Vacia(int i)
        {
            var g = new Grid();
            g.Children.Add(Punteada(38));
            var t = Ui.Texto(Escenas.Tecla(i), 12, false, 85);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            g.Children.Add(t);
            return Medida(new Border { Child = g });
        }

        Border Tarjeta(Escena e, int i)
        {
            var todo = new Grid();
            var s = new DockPanel { Margin = new Thickness(12, 12, 12, 11), LastChildFill = false };
            var m = new Mapa(Pixeles) { Height = 84 };
            m.Quieto(e);
            DockPanel.SetDock(m, Dock.Top); s.Children.Add(m);

            var fila = new DockPanel { Height = 24, Margin = new Thickness(2, 6, 0, 0) };
            var tecla = Chapita(Escenas.Tecla(i));
            DockPanel.SetDock(tecla, Dock.Right); DockPanel.SetDock(fila, Dock.Top);
            fila.Children.Add(tecla); fila.Children.Add(Ui.Texto(e.Nombre, 14.5, true));
            s.Children.Add(fila);

            var que = Ui.Texto("", 12, false, 180);
            for (int n = 3; n > 0; n--)              // los que entren, y cuántos más hay
            {
                que.Text = Escenas.Programas(e, n);
                que.Measure(new Size(9999, 100));
                if (que.DesiredSize.Width <= AnT - 28) break;
            }
            que.Margin = new Thickness(2, 0, 0, 0); que.ToolTip = Escenas.Juntar(e.Apps.Select(a => a.A.Nombre).ToList(), 99);
            DockPanel.SetDock(que, Dock.Top); s.Children.Add(que);

            var son = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 3, 0, 0), Height = 16 };
            if (e.Salida != "")
            {
                var par = Ui.Dibujo(Dibujos.Parlante(e.Mudo ? 0 : Math.Max(1, e.Nivel)), 13, Ui.Blanco(165)); par.Margin = new Thickness(0, 0, 5, 0);
                var st = Ui.Texto(Ui.Corto(e.SalidaNombre, 22) + (e.Mudo ? "" : e.Nivel > 0 ? "  " + e.Nivel + " %" : ""), 11.5, false, 150);
                son.Children.Add(par); son.Children.Add(st);
            }
            if (e.Callado == true)
            {
                var lu = Ui.Dibujo(Dibujos.CampanaMuda, 13, new SolidColorBrush(Color.FromRgb(122, 186, 255))); lu.Margin = new Thickness(son.Children.Count > 0 ? 10 : 0, 0, 0, 0);
                son.Children.Add(lu);
                if (son.Children.Count == 1) { var nm = Ui.Texto(Tr.E("No molestar", "Do not disturb"), 11.5, false, 150); nm.Margin = new Thickness(5, 0, 0, 0); son.Children.Add(nm); }
            }
            DockPanel.SetDock(son, Dock.Top); s.Children.Add(son);
            todo.Children.Add(s);

            var marca = new Border { BorderBrush = Ui.Blanco(210), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(14), IsHitTestVisible = false, Visibility = Visibility.Hidden, Tag = "marca" };
            todo.Children.Add(marca);

            Border b = null;
            var tres = new Border { Background = new SolidColorBrush(Color.FromArgb(170, 22, 27, 38)), CornerRadius = new CornerRadius(8), Child = Ui.Dibujo(Geometry.Parse("M4,9 H4.01 M9,9 H9.01 M14,9 H14.01"), 15) };
            var puntos = Ui.Boton(tres, delegate { Menu(b, e, m); }, null, 0, 8);
            puntos.Width = 28; puntos.Height = 24; puntos.HorizontalAlignment = HorizontalAlignment.Right; puntos.VerticalAlignment = VerticalAlignment.Top; puntos.Margin = new Thickness(0, 7, 7, 0);
            puntos.Opacity = 0; puntos.ToolTip = Tr.E("Cambiar nombre, actualizar o borrar", "Rename, update or delete");
            todo.Children.Add(puntos);

            b = Medida(Ui.Boton(todo, delegate { Usar(e); }, delegate { Menu(b, e, m); }, 22, 14));
            b.MouseEnter += delegate { puntos.BeginAnimation(OpacityProperty, Ui.Suave(puntos.Opacity, 1, 120)); };
            b.MouseLeave += delegate { puntos.BeginAnimation(OpacityProperty, Ui.Suave(puntos.Opacity, 0, 120)); };
            return b;
        }

        void Usar(Escena e)
        {
            if (campo != null) { cerrarCampo(true); return; }
            Close();
            CartelDeEscena.Usar(jefe, e, frente);
        }

        void Menu(Border donde, Escena e, Mapa m)
        {
            if (cerrarCampo != null) cerrarCampo(true);
            var n = Ui.NuevoMenu();
            Ui.Opcion(n, Tr.E("Cambiar nombre", "Rename"), delegate { Renombrar(e); });
            Ui.Opcion(n, Tr.E("Actualizar con lo de ahora", "Update with how it is now"), delegate { Actualizar(e); });
            Ui.Raya(n);
            Ui.Opcion(n, Tr.E("Borrar", "Delete"), delegate { Borrar(e); });
            n.PlacementTarget = donde;
            n.IsOpen = true;
        }

        internal void Nueva()
        {
            if (cerrarCampo != null) cerrarCampo(true);
            var e = Escenas.Capturar(jefe);
            e.Nombre = Escenas.NombreNuevo();
            Escenas.Lista.Add(e); Escenas.Guardar();
            Registro.Uso("escena guardada");
            Llenar(e);
            rollo.ScrollToEnd();
            Dispatcher.BeginInvoke((Action)delegate { Renombrar(e); }, DispatcherPriority.Loaded);
        }

        // Escribís arriba del nombre. Enter o tocar en otro lado lo deja; Escape no.
        internal void Renombrar(Escena e)
        {
            var c = tarjetas.FirstOrDefault(x => x.Item2 == e);
            if (c == null) return;
            var fila = (DockPanel)((DockPanel)((Grid)c.Item1.Child).Children[0]).Children[1];
            var nombre = (TextBlock)fila.Children[1];
            var caja = new TextBox { Style = (Style)Ui.r["Buscador"], Text = e.Nombre, FontSize = 14.5, FontWeight = FontWeights.SemiBold, MaxLength = 28, Background = Brushes.Transparent, SelectionBrush = new SolidColorBrush(Ui.Azul), VerticalContentAlignment = VerticalAlignment.Center };
            var marco = new Border { Child = caja, CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), BorderBrush = new SolidColorBrush(Ui.Azul), BorderThickness = new Thickness(1.2), Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(-8, 0, 8, 0) };
            marco.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs a) { a.Handled = true; };
            fila.Children.RemoveAt(1); fila.Children.Add(marco);
            marco.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 120));
            campo = caja;
            cerrarCampo = delegate(bool vale)
            {
                cerrarCampo = null; campo = null;
                string n = Ui.UnaLinea(caja.Text).Replace('\t', ' ').Trim();
                if (vale && n != "" && n != e.Nombre) { e.Nombre = n; Escenas.Guardar(); }
                nombre.Text = e.Nombre;
                fila.Children.Remove(marco); if (!fila.Children.Contains(nombre)) fila.Children.Add(nombre);
                Focus();
            };
            caja.LostKeyboardFocus += delegate { if (campo == caja && cerrarCampo != null) cerrarCampo(true); };
            caja.Focus(); caja.SelectAll();
        }

        // Lo que se cambia o se borra se puede devolver ahí mismo, en su tarjeta.
        void Aviso(Escena e, string texto, bool taparla, Action volver)
        {
            var c = tarjetas.FirstOrDefault(x => x.Item2 == e);
            if (c == null) return;
            var todo = (Grid)c.Item1.Child;
            foreach (var v in todo.Children.OfType<FrameworkElement>().Where(z => z.Tag as string == "aviso").ToList()) todo.Children.Remove(v);
            var t = Ui.Texto(texto, 13, true); t.Margin = new Thickness(0, 0, 10, 0);
            var dt = Ui.Texto(Tr.E("Deshacer", "Undo"), 12.5, true); dt.Margin = new Thickness(11, 0, 11, 1);
            var s = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var caja = new Border { Tag = "aviso", Child = s, Cursor = Cursors.Arrow, Background = Brushes.Transparent, VerticalAlignment = taparla ? VerticalAlignment.Stretch : VerticalAlignment.Bottom, Height = taparla ? double.NaN : 72 };
            var abajo = ((DockPanel)todo.Children[0]).Children.OfType<FrameworkElement>().Skip(taparla ? 0 : 1).ToList();       // lo que se corre para dejarle el lugar
            Action<double> correr = delegate(double o) { foreach (var x in abajo) x.BeginAnimation(OpacityProperty, Ui.Suave(x.Opacity, x is Mapa ? Math.Max(o, 0.14) : o, 170)); };
            correr(0);
            if (taparla) todo.Children[2].Visibility = Visibility.Hidden;       // los puntitos
            caja.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs a) { a.Handled = true; };
            caja.MouseRightButtonUp += delegate(object o, MouseButtonEventArgs a) { a.Handled = true; };
            var reloj = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            Action irse = delegate
            {
                reloj.Stop();
                if (!todo.Children.Contains(caja)) return;
                if (taparla) { Escurrir(c.Item1); return; }
                var a = Ui.Suave(1, 0, 180); a.Completed += delegate { todo.Children.Remove(caja); };
                caja.BeginAnimation(OpacityProperty, a);
                correr(1);
            };
            reloj.Tick += delegate { if (!caja.IsMouseOver) irse(); };
            var bd = Ui.Boton(dt, delegate { reloj.Stop(); todo.Children.Remove(caja); volver(); }, null, 40, 9);
            bd.Height = 30;
            s.Children.Add(t); s.Children.Add(bd);
            todo.Children.Add(caja);
            caja.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 160));
            reloj.Start();
            Closed += delegate { reloj.Stop(); };
        }

        void Escurrir(Border c)
        {
            var a = Ui.Suave(1, 0, 170);
            // Si hay otra recién borrada esperando su Deshacer, se rehace todo junto cuando termine esa.
            a.Completed += delegate { c.Visibility = Visibility.Hidden; if (IsLoaded && campo == null && !tarjetas.Any(x => x.Item1 != c && x.Item1.IsVisible && !Escenas.Lista.Contains(x.Item2))) Llenar(null); };
            c.BeginAnimation(OpacityProperty, a);
        }

        internal void Actualizar(Escena e)
        {
            var antes = Copia(e);
            var n = Escenas.Capturar(jefe); n.Nombre = e.Nombre;
            Pasar(n, e); Escenas.Guardar();
            Registro.Uso("escena actualizada");
            Rehacer(e, antes);
            Aviso(e, Tr.E("Actualizada", "Updated"), false, delegate { var hoy = Copia(e); Pasar(antes, e); Escenas.Guardar(); Rehacer(e, hoy); });
        }

        // La tarjeta de nuevo, con las ventanas viajando a su lugar nuevo.
        void Rehacer(Escena e, Escena antes)
        {
            int i = tarjetas.FindIndex(x => x.Item2 == e);
            if (i < 0) return;
            var c = Tarjeta(e, i);
            int en = grilla.Children.IndexOf(tarjetas[i].Item1);
            grilla.Children.RemoveAt(en); grilla.Children.Insert(en, c);
            tarjetas[i] = Tuple.Create(c, e);
            ((Mapa)((DockPanel)((Grid)c.Child).Children[0]).Children[0]).Cambiar(antes, e);
        }

        static Escena Copia(Escena e) { var c = new Escena(); Pasar(e, c); return c; }
        static void Pasar(Escena de, Escena a) { a.Nombre = de.Nombre; a.Mons = de.Mons; a.Apps = de.Apps; a.Salida = de.Salida; a.SalidaNombre = de.SalidaNombre; a.Nivel = de.Nivel; a.Mudo = de.Mudo; a.Callado = de.Callado; }

        internal void Borrar(Escena e)
        {
            int en = Escenas.Lista.IndexOf(e);
            if (en < 0) return;
            Escenas.Lista.Remove(e); Escenas.Guardar();
            Registro.Uso("escena borrada");
            Aviso(e, Tr.E("Borrada", "Deleted"), true, delegate { Escenas.Lista.Insert(Math.Min(en, Escenas.Lista.Count), e); Escenas.Guardar(); Llenar(e); });
        }

        // Flechas para elegir, Enter para usarla, F2 para el nombre y Suprimir para borrarla.
        void Tecla(object s, KeyEventArgs k)
        {
            if (campo != null)
            {
                if (k.Key == Key.Enter) { cerrarCampo(true); k.Handled = true; }
                else if (k.Key == Key.Escape) { escape = DateTime.Now; cerrarCampo(false); k.Handled = true; }
                return;
            }
            int n = tarjetas.Count;
            if (n == 0) { if (k.Key == Key.Enter && !k.IsRepeat) { Nueva(); k.Handled = true; } return; }
            int va = k.Key == Key.Right || k.Key == Key.Tab ? elegida + 1 : k.Key == Key.Left ? elegida - 1 : k.Key == Key.Down ? (elegida < 0 ? 0 : elegida + 2) : k.Key == Key.Up ? elegida - 2 : -99;
            if (va != -99) { elegida = Math.Max(0, k.Key == Key.Tab ? va % n : Math.Min(n - 1, va)); Marcar(); }
            else if (elegida < 0 || !Escenas.Lista.Contains(tarjetas[elegida].Item2)) return;
            else if (k.Key == Key.Enter && !k.IsRepeat) Usar(tarjetas[elegida].Item2);
            else if (k.Key == Key.F2) Renombrar(tarjetas[elegida].Item2);
            else if (k.Key == Key.Delete) Borrar(tarjetas[elegida].Item2);
            else return;
            k.Handled = true;
        }

        void Marcar()
        {
            for (int i = 0; i < tarjetas.Count; i++)
                foreach (var m in ((Grid)tarjetas[i].Item1.Child).Children.OfType<Border>().Where(z => z.Tag as string == "marca")) m.Visibility = i == elegida ? Visibility.Visible : Visibility.Hidden;
            tarjetas[elegida].Item1.BringIntoView();
        }

        internal TextBox Campo { get { return campo; } }
        internal List<Tuple<Border, Escena>> Tarjetas { get { return tarjetas; } }
    }

    // La confirmación: qué escena quedó, con las ventanas yendo a su lugar en chiquito, y Deshacer.
    public class CartelDeEscena : Panel_
    {
        const double An = 484, Al = 88;
        internal static readonly List<CartelDeEscena> Vivos = new List<CartelDeEscena>();          // uno por monitor
        internal static CartelDeEscena Vivo { get { return Vivos.FirstOrDefault(); } }
        readonly Jefe jefe;
        readonly Escenas.Marcha m;
        readonly Mapa mapa;
        readonly TextBlock titulo, detalle;
        readonly Border deshacer, tilde;
        readonly DispatcherTimer reloj = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(250) };
        DateTime hasta = DateTime.Now.AddSeconds(20);
        readonly DateTime tope = DateTime.Now.AddSeconds(20);
        readonly DateTime nacio = DateTime.Now;
        bool cerrado, deshecho, listo;

        internal CartelDeEscena(Jefe j, Pantalla p, double piso, Escenas.Marcha marcha) : base(p, p.Total.Izq + p.Total.Ancho / 2.0, piso, An, Al, false)
        {
            jefe = j; m = marcha;
            var d = new DockPanel { Margin = new Thickness(14, 0, 16, 0) };
            mapa = new Mapa(Pixeles) { Width = 112, Height = 62 };
            tilde = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Ui.Azul), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -6, -5), Child = Ui.Dibujo(Dibujos.Tilde, 12), Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1), IsHitTestVisible = false };
            var izq = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            izq.Children.Add(mapa); izq.Children.Add(tilde);
            DockPanel.SetDock(izq, Dock.Left); d.Children.Add(izq);

            var bt = Ui.Texto(Tr.E("Deshacer", "Undo"), 13, true); bt.Margin = new Thickness(13, 0, 13, 1);
            deshacer = Ui.Boton(bt, Volver, null, 34, 10);
            deshacer.Height = 34; deshacer.VerticalAlignment = VerticalAlignment.Center; deshacer.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(deshacer, Dock.Right); d.Children.Add(deshacer);

            titulo = Ui.Texto(m.E.Nombre, 15, true);
            detalle = Ui.Texto("", 12.5, false, 190);
            detalle.TextWrapping = TextWrapping.Wrap; detalle.LineHeight = 16; detalle.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; detalle.MaxHeight = 48; detalle.Margin = new Thickness(0, 2, 0, 0);
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(titulo); s.Children.Add(detalle);
            d.Children.Add(s);
            Poner(d);

            mapa.Viajar(m, Escenas.LeerMonitores());
            m.Cambio += Contar;
            Contar();
            reloj.Tick += delegate { if (IsMouseOver && DateTime.Now < tope.AddSeconds(20)) return; if (DateTime.Now > hasta) Close(); };
            Loaded += delegate { reloj.Start(); };
            Closing += delegate { cerrado = true; reloj.Stop(); m.Cambio -= Contar; Vivos.Remove(this); };
        }

        void Contar()
        {
            if (cerrado || deshecho) return;
            string t = Escenas.Contar(m);
            if (t != detalle.Text)
            {
                detalle.Text = t;
                if (IsLoaded) detalle.BeginAnimation(OpacityProperty, Ui.Suave(0.15, 1, 180));
            }
            detalle.ToolTip = t.Length > 60 ? t : null;
            if (!m.Terminada || listo) return;
            listo = true;
            // La tilde llega con las ventanas del dibujo, no antes.
            int espera = (int)Math.Max(0, 820 - (DateTime.Now - nacio).TotalMilliseconds);
            var a = new DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(300)) { BeginTime = TimeSpan.FromMilliseconds(espera), EasingFunction = new BackEase { Amplitude = 0.7, EasingMode = EasingMode.EaseOut } };
            tilde.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, a); tilde.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            var o = Ui.Suave(0, 1, 140); o.BeginTime = TimeSpan.FromMilliseconds(espera);
            tilde.BeginAnimation(OpacityProperty, o);
            hasta = Min(tope, DateTime.Now.AddMilliseconds(t.Length > 60 ? 7500 : 5000));
        }

        static DateTime Min(DateTime a, DateTime b) { return a < b ? a : b; }

        internal void Volver()
        {
            if (deshecho) return;
            bool abrio = m.Antes.Nuevas.Count > 0 || m.Abriendo.Count > 0;
            deshecho = true;
            foreach (var c in Vivos) if (c.m == m) c.deshecho = true;
            Escenas.Deshacer(jefe, m);
            YaVolvio(abrio);
            foreach (var c in Vivos.ToList()) if (c != this && c.m == m) c.YaVolvio(abrio);
        }

        void YaVolvio(bool abrio)
        {
            titulo.Text = Tr.E("Como estaba antes", "Back as it was");
            detalle.Text = abrio ? Tr.E("Lo que se abrió quedó minimizado", "What was opened is now minimized") : Tr.E("Cada cosa volvió a su lugar", "Everything went back to its place");
            foreach (var t in new[] { titulo, detalle }) t.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 200));
            tilde.BeginAnimation(OpacityProperty, Ui.Suave(tilde.Opacity, 0, 120));
            mapa.Regresar();
            deshacer.IsHitTestVisible = false;
            deshacer.BeginAnimation(OpacityProperty, Ui.Suave(1, 0, 140));
            hasta = DateTime.Now.AddMilliseconds(2000);
        }

        internal string Texto { get { return titulo.Text + " | " + detalle.Text; } }

        // La ventana que estabas usando: la de adelante, o la última si adelante hay algo de Shoreglass.
        internal static IntPtr Frente(Jefe j) { IntPtr v = Nativo.LeerFrente(); return Nativo.DeOtroPrograma(v) ? Apps.Duenia(v) : j.Activa; }

        internal static void Usar(Jefe j, Escena e, IntPtr frente)
        {
            foreach (var v in Vivos.ToList()) v.Close();
            Vivos.Clear();
            var m = Escenas.Aplicar(j, e, frente);
            foreach (var en in j.Barras.ToList())
            {
                var c = new CartelDeEscena(j, en.Monitor, en.PisoDeCartel, m);
                Vivos.Add(c);
                c.Show();
            }
        }

        // Win+F5 a Win+F8. Si en ese lugar todavía no hay ninguna, abre el panel para guardarla.
        internal static void PorTecla(Jefe j, int i)
        {
            if (i >= Escenas.Lista.Count) { j.Abrir(Barra.Tipo.Escenas); return; }
            IntPtr f = Frente(j);
            j.CerrarPaneles();
            Usar(j, Escenas.Lista[i], f);
        }
    }
}
