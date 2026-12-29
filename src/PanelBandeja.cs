using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Shoreglass
{
    // ---------- íconos ocultos ----------
    public class PanelBandeja : Panel_
    {
        const double Celda = 46, Borde = 10, Cabeza = 47;
        readonly StackPanel caja = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

        // Columnas para que las filas queden llenas (12 son 4 x 3, 10 son 5 x 2) y no sobre lugar de un lado.
        internal static int Columnas(int n)
        {
            if (n <= 5) return Math.Max(1, n);
            int mejor = 5, huecos = int.MaxValue;
            foreach (int c in n > 24 ? new[] { 7, 6, 8 } : new[] { 5, 4, 6 })
            {
                int h = (c - n % c) % c;
                if (h < huecos) { huecos = h; mejor = c; }
            }
            return mejor;
        }

        // Hay íconos que van y vienen: Windows agrega un micrófono mientras alguien graba. Por uno más o uno menos no se reacomoda todo:
        // quedan las mismas columnas y los demás no se mueven de su lugar. Si la cantidad nueva se queda, ahí sí se acomoda.
        static int paraN = -1, conN = -1;
        static DateTime desdeN;
        internal static Func<DateTime> Ahora = delegate { return DateTime.Now; };

        internal static int Estables(int n)
        {
            if (n != conN) { conN = n; desdeN = Ahora(); }
            if (paraN < 1 || n < 1 || Math.Abs(n - paraN) > 1 || n != paraN && (Ahora() - desdeN).TotalMinutes > 60) paraN = n;
            return n <= 5 && paraN <= 5 ? Columnas(n) : Columnas(paraN);
        }

        static double Ancho(int n, int col) { return n == 0 ? 290 : Math.Max(180, col * Celda + Borde * 2); }
        static double Alto(int n, int col) { return Math.Min(560, Cabeza + Math.Max(1, (n + col - 1) / col) * Celda + Borde + 5); }

        public PanelBandeja(Pantalla p, double cx, double piso) : this(p, cx, piso, Bandeja.Ocultos().Count + (Traslado.DeLaBarra && !Bandeja.Ocultos().Any(Traslado.Lleva) ? 1 : 0)) { }

        readonly int lugares, columnas;      // para cuántos se hizo
        readonly ScrollViewer rollo;
        readonly Dictionary<IconoOculto, Point> donde = new Dictionary<IconoOculto, Point>();

        PanelBandeja(Pantalla p, double cx, double piso, int n) : this(p, cx, piso, n, Estables(n)) { }

        PanelBandeja(Pantalla p, double cx, double piso, int n, int col) : base(p, cx, piso, Ancho(n, col), Alto(n, col), false)
        {
            lugares = n; columnas = col;
            var d = new DockPanel();
            var t = Ui.Texto(Tr.E("Íconos ocultos", "Hidden icons"), 14.5, true);
            t.Height = Cabeza; t.Padding = new Thickness(0, 18, 0, 0); t.HorizontalAlignment = HorizontalAlignment.Center;
            DockPanel.SetDock(t, Dock.Top);
            d.Children.Add(t);
            d.Children.Add(rollo = new ScrollViewer { Content = caja, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Poner(d);
            Llenar();
            // Hay programas que cambian su ícono sin parar: guardado no gasta en eso, se pone al día al abrir.
            bool viejo = false;
            Action cambio = delegate { Dispatcher.BeginInvoke((Action)delegate { if (!Presente) viejo = true; else if (Justo || Traslado.Activo) Llenar();      /* si no, enseguida viene otro a medida */ }, DispatcherPriority.Input); };
            Loaded += delegate { Bandeja.Cambio += cambio; };
            Closed += delegate { Bandeja.Cambio -= cambio; };
            AlAbrir += delegate { espero = doble = false; if (viejo) { viejo = false; Llenar(); } };
            AlCerrar += delegate { espero = false; viejo = true; };
        }

        const int Lado = 20;      // parejos: los grandes se achican a casi lo mismo que miden los chicos

        Image Justa(IconoOculto i)
        {
            int tope = Pixeles(Lado);
            var s = i.Dibujo(tope);
            return Ui.Imagen(s, (double)Lado * Math.Min(tope, ((System.Windows.Media.Imaging.BitmapSource)s).PixelWidth) / tope);
        }

        static Point Celda_(int i, int n, int col) { int f = i / col, en = Math.Min(col, n - f * col); return new Point((i % col - en / 2.0) * Celda, f * Celda); }

        internal void Llenar()
        {
            caja.Children.Clear();
            var lista = Bandeja.Ocultos();
            // Mientras llevás uno el cuadro no cambia de forma: su lugar queda vacío.
            int n = Traslado.Activo ? Math.Max(lista.Count, lugares) : lista.Count, col = columnas;
            StackPanel fila = null;
            for (int j = 0; j < n; j++)
            {
                // Cada fila va centrada, así la última incompleta no queda corrida.
                if (fila == null || fila.Children.Count == col) caja.Children.Add(fila = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center });
                if (j >= lista.Count || Traslado.Lleva(lista[j]))
                {
                    var hueco = new Border { Width = Celda, Height = Celda };
                    if (j < lista.Count) { hueco.Child = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = Ui.Blanco(26) }; donde.Remove(lista[j]); }
                    fila.Children.Add(hueco);
                    continue;
                }
                var i = lista[j];
                Border b = null;
                b = Ui.Boton(Justa(i), delegate { if (!doble && !Traslado.Movio) Tocar(b, i, false, false); }, delegate { if (!Traslado.Activo) Tocar(b, i, true, false); });
                b.Width = b.Height = Celda;
                b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { doble = e.ClickCount == 2; if (doble) Tocar(b, i, false, true); else Traslado.Apretar(i, this, true); };
                if (i.Texto != "") b.ToolTip = i.Texto;
                b.Margin = new Thickness(0);
                fila.Children.Add(b);
                // Al ordenarlos, cada uno se desliza a su lugar nuevo.
                Point va = Celda_(j, n, col), estaba;
                if (Traslado.Recien && donde.TryGetValue(i, out estaba) && estaba != va)
                {
                    var t = new TranslateTransform(); b.RenderTransform = t;
                    t.BeginAnimation(TranslateTransform.XProperty, Ui.Suave(estaba.X - va.X, 0, 150)); t.BeginAnimation(TranslateTransform.YProperty, Ui.Suave(estaba.Y - va.Y, 0, 150));
                }
                donde[i] = va;
            }
            if (caja.Children.Count == 0) caja.Children.Add(new TextBlock { Text = Bandeja.ALaVista().Count > 0 ? Tr.E("Los tenés todos en la barra.", "They are all on the bar.") : Tr.E("No hay programas en segundo plano.", "No programs in the background."), Foreground = Ui.Blanco(170), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center });
        }

        protected override bool PuedeCambiar { get { return !Traslado.Activo; } }
        protected override bool DelMismoTamanio { get { return !Traslado.Activo && Justo; } }
        internal bool Justo { get { int n = Bandeja.Ocultos().Count; return n == lugares && Estables(n) == columnas; } }

        // Qué lugar del cuadro está debajo de ese punto.
        internal int LugarEn(Punto m)
        {
            int n = Math.Max(1, lugares), col = columnas, filas = (n + col - 1) / col;
            double k = Pixeles(1000) / 1000.0, x = (m.X - (Caja.Izq + Caja.Der) / 2.0) / k, alto = Math.Max(rollo.ViewportHeight, filas * Celda), y = (m.Y - Caja.Arr) / k - Cabeza - (alto - filas * Celda) / 2 + rollo.VerticalOffset;
            int f = Math.Max(0, Math.Min(filas - 1, (int)Math.Floor(y / Celda))), en = Math.Min(col, n - f * col);
            return f * col + Math.Max(0, Math.Min(en - 1, (int)Math.Floor(x / Celda + en / 2.0)));
        }

        public override bool UsaEscape { get { return Traslado.Recien; } }          // Escape suelta lo que llevás, no cierra el cuadro

        bool doble, espero;              // espero: se tocó un ícono, y si aparece su ventana el panel ya cumplió
        IntPtr antes;
        public override bool PerdioElFoco { get { IntPtr v = Nativo.GetForegroundWindow(); return espero && v != antes && Nativo.DeOtroPrograma(v); } }

        void Tocar(FrameworkElement b, IconoOculto i, bool derecho, bool doble)
        {
            espero = !derecho && i.Tocado == null; antes = Nativo.GetForegroundWindow();
            Point p = b.PointToScreen(new Point(0, 0)), q = b.PointToScreen(new Point(b.ActualWidth, b.ActualHeight));
            Bandeja.Clic(i, derecho, doble, new Rect(p, q));
        }
    }
}
