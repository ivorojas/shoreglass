using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Shoreglass
{
    public class PanelInicio : Panel_
    {
        const double An = 660;
        readonly Jefe jefe;
        readonly TextBox buscar;
        readonly TextBlock pista;
        readonly StackPanel cuerpo = new StackPanel { Width = An - 40, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(20, 0, 0, 10) };
        readonly ScrollViewer rollo;
        readonly List<Tuple<Border, Action>> filas = new List<Tuple<Border, Action>>();
        int elegida;
        bool tuvoFoco;

        public PanelInicio(Jefe j, Pantalla p, double cx, double piso) : base(p, cx, piso, An, 640, true)
        {
            jefe = j;
            buscar = new TextBox { Style = (Style)Ui.r["Buscador"], Background = Brushes.Transparent };
            pista = Ui.Texto(Tr.E("Buscar apps y ajustes", "Search apps and settings"), 15, false, 130);
            pista.IsHitTestVisible = false; pista.Margin = new Thickness(3, 0, 0, 0);
            var g = new Grid();
            g.Children.Add(pista); g.Children.Add(buscar);
            var lupa = Ui.Dibujo(Dibujos.Lupa, 18); lupa.Margin = new Thickness(16, 0, 12, 0);
            var d = new DockPanel();
            DockPanel.SetDock(lupa, Dock.Left);
            d.Children.Add(lupa); d.Children.Add(g);
            var caja = new Border { Height = 46, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), BorderBrush = Ui.Blanco(44), BorderThickness = new Thickness(1), Margin = new Thickness(20, 20, 20, 12), Child = d };

            rollo = new ScrollViewer { Content = cuerpo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 0, 6, 0) };
            // Lo que se desplaza se desvanece contra el buscador, en vez de cortarse.
            var techo = new GradientStop(Colors.White, 0);
            rollo.OpacityMask = new LinearGradientBrush(new GradientStopCollection { techo, new GradientStop(Colors.White, 0.045), new GradientStop(Colors.White, 0.965), new GradientStop(Colors.Transparent, 1) }, 90);
            rollo.ScrollChanged += delegate { techo.Color = rollo.VerticalOffset > 1 ? Colors.Transparent : Colors.White; };
            var pie = Pie();
            var todo = new DockPanel();
            DockPanel.SetDock(caja, Dock.Top); DockPanel.SetDock(pie, Dock.Bottom);
            todo.Children.Add(caja); todo.Children.Add(pie); todo.Children.Add(rollo);
            Poner(todo);

            buscar.TextChanged += delegate { pista.Visibility = buscar.Text == "" ? Visibility.Visible : Visibility.Collapsed; Llenar(); };
            PreviewKeyDown += Tecla;
            Loaded += delegate { actuales.Add(this); };
            AlAbrir += delegate
            {
                tuvoFoco = false;
                if (llenoCon != Con()) Llenar();
                TomarTeclado(0);
                Catalogo.Buscar(Dispatcher, delegate { if (IsLoaded && llenoCon != Con()) Rehacer(); });
            };
            AlCerrar += delegate { tuvoFoco = false; if (buscar.Text != "") buscar.Text = ""; else { Marcar(-1); rollo.ScrollToTop(); } };
            Activated += delegate { tuvoFoco = true; Keyboard.Focus(buscar); };
            Llenar();
            rollo.ScrollChanged += delegate { AlDesplazar(); };
            cuerpo.SizeChanged += delegate { AlDesplazar(); };          // cambió lo de arriba: la lista se corrió y quedan otras filas a la vista
            Closed += delegate { actuales.Remove(this); };
        }

        // Para poder escribir sin tocar el campo. A veces Windows no suelta el teclado a la primera (pasa con la tecla Windows): se insiste.
        void TomarTeclado(int vez)
        {
            if (!Presente || !IsHitTestVisible || Ui.MenuAbierto) return;       // ya se cerró, o se está yendo
            if (vez > 0 && (Nativo.LeerFrente() == Mango || tuvoFoco)) return;
            if (vez < 2) Nativo.PonerFrente(Mango); else Nativo.SwitchToThisWindow(Mango, true);
            Activate();
            Keyboard.Focus(buscar);
            if (vez == 3) return;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            t.Tick += delegate { t.Stop(); TomarTeclado(vez + 1); };
            t.Start();
        }

        // La lista completa puede tener cientos de apps: cada fila se arma recién cuando está por verse.
        class ListaPerezosa : Canvas
        {
            const double Alto = 42, AltoLetra = 34;
            readonly PanelInicio panel;
            readonly List<Programa> apps = new List<Programa>();
            readonly List<double> arriba = new List<double>();          // dónde va cada app...
            readonly List<int> fila = new List<int>(), columna = new List<int>();
            readonly List<Tuple<string, double>> letras = new List<Tuple<string, double>>();
            readonly HashSet<int> letrasHechas = new HashSet<int>();
            readonly Dictionary<int, Image> hechas = new Dictionary<int, Image>();
            readonly Dictionary<int, Border> filas = new Dictionary<int, Border>();
            readonly double an, ancho;

            public ListaPerezosa(PanelInicio p, List<Programa> l, double ancho)
            {
                panel = p; this.ancho = ancho; an = Math.Floor(ancho / 2);
                double y = 0;
                int f = 0;
                // Las que empiezan con número o signo van juntas en "#", primeras.
                foreach (var g in l.GroupBy(Letra).OrderBy(z => z.Key == "#" ? 0 : 1))
                {
                    letras.Add(Tuple.Create(g.Key, y));
                    y += AltoLetra;
                    int c = 0;
                    foreach (var a in g)
                    {
                        if (c == 2) { c = 0; f++; y += Alto; }
                        apps.Add(a); arriba.Add(y); fila.Add(f); columna.Add(c++);
                    }
                    f++; y += Alto;
                }
                Height = y;
                Mostrar(0, 420);
            }

            static string Letra(Programa a)
            {
                string n = Catalogo.Plano(a.Nombre);
                return n != "" && (n[0] >= 'a' && n[0] <= 'z' || n[0] >= 0x370 && char.IsLetter(n[0])) ? n.Substring(0, 1).ToUpperInvariant() : "#";
            }

            public int Cuantas { get { return apps.Count; } }
            public int FilaDe(int i) { return fila[i]; }
            public int ColumnaDe(int i) { return columna[i]; }
            public Programa App(int i) { return apps[i]; }
            public string Letras { get { return string.Join(" ", letras.Select(z => z.Item1)); } }
            internal int Hechas { get { return hechas.Count; } }

            public void Mostrar(double desde, double hasta)
            {
                desde -= 2 * Alto; hasta += 2 * Alto;
                for (int i = 0; i < letras.Count; i++)
                    if (letras[i].Item2 + AltoLetra > desde && letras[i].Item2 < hasta && letrasHechas.Add(i)) Separador(letras[i]);
                int a = arriba.BinarySearch(desde - Alto);
                if (a < 0) a = ~a;
                while (a > 0 && a < arriba.Count && arriba[a - 1] == arriba[a]) a--;
                for (; a < apps.Count && arriba[a] < hasta; a++) Fila(a);
            }

            void Separador(Tuple<string, double> l)
            {
                var d = new DockPanel { Width = ancho - 8, Height = AltoLetra, IsHitTestVisible = false };
                var t = Ui.Texto(l.Item1, 12.5, true, 165);
                t.Margin = new Thickness(0, 0, 12, 0);
                d.Children.Add(t);
                d.Children.Add(new Border { Height = 1, Background = Ui.Blanco(26), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) });
                SetLeft(d, 8); SetTop(d, l.Item2);
                Children.Add(d);
            }

            public Border Fila(int i)
            {
                Border f;
                if (filas.TryGetValue(i, out f)) return f;
                var x = apps[i];
                var d = Ui.Imagen(Nitido.AMedida(x.Chico, panel.Pixeles(24)), 24);
                f = PanelInicio.Fila(d, x.Nombre, null, delegate { panel.Abrir(x); }, delegate { panel.Derecho(x); });
                f.Width = an;
                SetLeft(f, columna[i] * an); SetTop(f, arriba[i]);
                Children.Add(f);
                hechas[i] = d;
                return filas[i] = f;
            }

            public void PonerIconos() { foreach (var h in hechas) if (h.Value.Source == null || apps[h.Key].Chico != null) h.Value.Source = Nitido.AMedida(apps[h.Key].Chico, panel.Pixeles(24)); }
        }

        ListaPerezosa lista;
        static readonly List<PanelInicio> actuales = new List<PanelInicio>();

        public static void PonerIconos() { foreach (var a in actuales) if (a.lista != null) a.lista.PonerIconos(); }

        void AlDesplazar()
        {
            if (lista == null || !lista.IsLoaded) return;
            double arriba = lista.TranslatePoint(new Point(0, 0), cuerpo).Y, y = rollo.VerticalOffset - arriba;
            lista.Mostrar(y, y + rollo.ViewportHeight);
        }

        public override bool UsaEscape { get { return true; } }
        public override bool PerdioElFoco { get { return tuvoFoco && Nativo.DeOtroPrograma(Nativo.LeerFrente()); } }

        // ---------- teclado ----------

        void Tecla(object s, KeyEventArgs e)
        {
            if (Ui.MenuAbierto) return;
            if (!buscar.IsKeyboardFocused) Keyboard.Focus(buscar);          // lo que escribas va siempre al buscador
            e.Handled = Tecla(e.Key, Keyboard.Modifiers);
        }

        // True si la tecla era para el panel. Las demás siguen hacia el buscador.
        internal bool Tecla(Key k, ModifierKeys m)
        {
            bool inicio = filas.Count == 0;
            if (k == Key.Escape)
            {
                if (llevo != null) Soltar(false);
                else if (buscar.Text != "") buscar.Text = "";
                else Close();
                return true;
            }
            if (k == Key.Tab && (m & ~ModifierKeys.Shift) == 0) { Saltar(m == ModifierKeys.Shift); return true; }
            if (m != ModifierKeys.None) return false;
            if (k == Key.Enter)
            {
                if (!inicio) filas[elegida].Item2();
                else if (elegida >= 0) Abrir(elegida < pines.Count ? (Programa)pines[elegida].Tag : lista.App(elegida - pines.Count));
                return true;
            }
            if (k == Key.Down || k == Key.Up)
            {
                if (inicio) Marcar(elegida < 0 ? (k == Key.Down ? 0 : -1) : Vecino(elegida, k == Key.Down ? 1 : -1));
                else Marcar(Math.Max(0, Math.Min(filas.Count - 1, elegida + (k == Key.Down ? 1 : -1))));
                return true;
            }
            if (!inicio) return false;                                      // con algo escrito, izquierda y derecha mueven el cursor del texto
            if (k == Key.PageDown || k == Key.PageUp) { if (k == Key.PageDown) rollo.PageDown(); else rollo.PageUp(); return true; }
            if (buscar.Text == "" && elegida >= 0 && (k == Key.Left || k == Key.Right)) { Marcar(Math.Max(0, Math.Min(Total - 1, elegida + (k == Key.Right ? 1 : -1)))); return true; }
            return false;
        }

        // Tab: en los resultados pasa al siguiente y da la vuelta; en el inicio salta entre los anclados y la lista.
        void Saltar(bool atras)
        {
            if (filas.Count > 0) { Marcar((elegida + (atras ? filas.Count - 1 : 1)) % filas.Count); return; }
            var paradas = new List<int>();
            if (pines.Count > 0) paradas.Add(0);
            if (lista != null && lista.Cuantas > 0) paradas.Add(pines.Count);
            if (paradas.Count == 0) return;
            int estoy = elegida < 0 ? -1 : paradas.FindLastIndex(z => z <= elegida);
            Marcar(paradas[estoy < 0 ? (atras ? paradas.Count - 1 : 0) : (estoy + (atras ? paradas.Count - 1 : 1)) % paradas.Count]);
        }

        int Total { get { return pines.Count + (lista == null ? 0 : lista.Cuantas); } }
        int FilaDe(int i) { return i < pines.Count ? i / Columnas : (pines.Count + Columnas - 1) / Columnas + lista.FilaDe(i - pines.Count); }
        int ColumnaDe(int i) { return i < pines.Count ? i % Columnas : lista.ColumnaDe(i - pines.Count) * Columnas / 2; }

        // El de arriba o el de abajo, aunque pase de los anclados a la lista de dos columnas.
        int Vecino(int i, int paso)
        {
            int f = FilaDe(i) + paso, c = ColumnaDe(i), r = i;
            for (int j = i + paso; j >= 0 && j < Total; j += paso)
            {
                int g = FilaDe(j);
                if (g == f && (r == i || Math.Abs(Dista(j, c)) < Math.Abs(Dista(r, c)))) r = j;
                else if (g != f && g != FilaDe(i)) break;
            }
            return r;
        }

        // De la lista a los anclados: cada columna de la lista vale por tres.
        double Dista(int i, int c) { return ColumnaDe(i) + (i >= pines.Count && c % (Columnas / 2) != 0 ? 1 : 0) - c; }

        Border CajaDe(int i) { return filas.Count > 0 ? filas[i].Item1 : i < pines.Count ? pines[i] : lista.Fila(i - pines.Count); }

        void Marcar(int i)
        {
            if (marcada != null) marcada.BorderBrush = Brushes.Transparent;
            marcada = null;
            elegida = i;
            if (i < 0) return;
            marcada = CajaDe(i);
            marcada.BorderBrush = Ui.Blanco(120);
            if (i == 0 || filas.Count == 0 && i < Math.Min(Columnas, pines.Count)) rollo.ScrollToTop(); else marcada.BringIntoView();
        }

        Border marcada;

        void Abrir(Programa a) { Close(); Apps.Lanzar(a); jefe.Pronto(); }

        void Titulo(string t)
        {
            var x = Ui.Texto(t, 13.5, true, 210);
            x.Margin = new Thickness(8, 8, 0, 8);
            cuerpo.Children.Add(x);
        }

        // El dibujo se carga después de mostrar el panel, así abre al toque.
        Image Dibujo(Programa a, double t)
        {
            var i = Ui.Imagen(null, t);
            Apps.Ponerle(i, a, Pixeles(t));
            return i;
        }

        void Derecho(Programa a)
        {
            var m = Ui.NuevoMenu();
            Ui.Opcion(m, Tr.E("Abrir", "Open"), delegate { Abrir(a); });
            bool en = jefe.Ajustes.Anclados.Any(z => z.EsEl(a));
            Ui.Opcion(m, en ? Tr.E("Quitar de anclados", "Unpin") : Tr.E("Anclar arriba", "Pin to top"), delegate { jefe.Ajustes.Anclar(a); Llenar(); });
            bool barra = jefe.Ajustes.Fijados.Any(z => z.EsEl(a));
            Ui.Opcion(m, barra ? Tr.E("Desfijar de la barra", "Unpin from the bar") : Tr.E("Fijar en la barra", "Pin to the bar"), delegate { jefe.Fijar(new Programa { Id = a.Id, Exe = a.Exe, Abrir = a.Abrir, Nombre = a.Nombre, Fijado = barra }); });
            Ui.Final(m);
            m.PlacementTarget = this; m.Placement = PlacementMode.MousePoint;
            m.IsOpen = true;
        }

        const int Columnas = 6;
        readonly List<Border> pines = new List<Border>();       // los anclados, en orden. El programa va en Tag.
        UniformGrid grilla;
        bool rehacerDespues;

        // Terminó de buscar apps: se actualiza sin perder por dónde ibas.
        void Rehacer()
        {
            if (llevo != null) { rehacerDespues = true; return; }
            int e = elegida;
            double y = rollo.VerticalOffset;
            Llenar();
            if (e > 0 && e < (filas.Count > 0 ? filas.Count : Total)) Marcar(e);
            else if (e == 0) Marcar(filas.Count + Total > 0 ? 0 : -1);
            rollo.ScrollToVerticalOffset(y);
        }

        // Con qué se armó: si los anclados y las apps son los mismos, no hay nada que rehacer.
        string llenoCon = "";
        string Con()
        {
            var t = Catalogo.Todas;
            int c = 17;
            if (t != null) foreach (var a in t) c = c * 31 + (a.Nombre + a.Id + a.Exe + a.Abrir).GetHashCode();
            return (t == null ? "" : t.Count + "," + c) + "|" + string.Join("|", jefe.Ajustes.Anclados.Select(a => a.Clave + a.Nombre));
        }

        void Llenar()
        {
            llenoCon = Con();
            if (llevo != null) Soltar(false);
            cuerpo.Children.Clear(); filas.Clear(); pines.Clear(); elegida = -1; marcada = null; lista = null; grilla = null;
            string q = Catalogo.Plano(buscar.Text);
            rollo.ScrollToTop();
            if (q != "") { Resultados(q); return; }

            if (jefe.Ajustes.Anclados.Count > 0) Titulo(Tr.E("Anclado", "Pinned"));
            grilla = new UniformGrid { Columns = Columnas };
            foreach (var x in jefe.Ajustes.Anclados)
            {
                var a = x;
                var s = new StackPanel { Margin = new Thickness(3, 9, 3, 7) };
                s.Children.Add(Dibujo(a, 38));
                var t = Ui.Texto(a.Nombre, 12.5, false);
                t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 7, 0, 0);
                t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.LineHeight = 16; t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; t.MaxHeight = 32;       // dos renglones: "Explorador de archivos" entero
                s.Children.Add(t);
                var b = Ui.Boton(s, delegate { Abrir(a); }, delegate { if (llevo == null) Derecho(a); });
                b.BorderThickness = new Thickness(1); b.BorderBrush = Brushes.Transparent;
                b.ToolTip = a.Nombre; b.Tag = a;
                Arrastrable(b);
                pines.Add(b);
                grilla.Children.Add(b);
            }
            cuerpo.Children.Add(grilla);

            Titulo(Tr.E("Todas las apps", "All apps"));
            if (Catalogo.Todas == null) { cuerpo.Children.Add(new TextBlock { Text = Tr.E("Buscando…", "Searching…"), Foreground = Ui.Blanco(150), Margin = new Thickness(8, 2, 0, 10), FontSize = 13 }); return; }
            cuerpo.Children.Add(lista = new ListaPerezosa(this, Catalogo.Todas, An - 40));
        }

        // ---------- reordenar los anclados arrastrando ----------

        const double Umbral = 6;                // menos que esto es un clic con el pulso movido
        internal static Func<IInputElement, Point> Raton = Mouse.GetPosition;        // se puede reemplazar para probar
        Border apretado, llevo;
        Point desde, agarre;                    // dónde apretaste, y qué parte del ícono quedó bajo el cursor
        int lugar;                              // dónde caería si soltás ahora
        DispatcherTimer rodar;

        class Corrida { public readonly TranslateTransform T = new TranslateTransform(); public readonly ScaleTransform S = new ScaleTransform(); public double X, Y; }

        static readonly DependencyProperty corrida = DependencyProperty.RegisterAttached("Corrida", typeof(Corrida), typeof(PanelInicio));

        static Corrida De(Border b)
        {
            var c = (Corrida)b.GetValue(corrida);
            if (c != null) return c;
            c = new Corrida();
            var g = new TransformGroup();
            g.Children.Add(c.S); g.Children.Add(c.T);
            b.RenderTransformOrigin = new Point(0.5, 0.5);
            b.RenderTransform = g;
            b.SetValue(corrida, c);
            return c;
        }

        void Arrastrable(Border b)
        {
            b.PreviewMouseLeftButtonDown += delegate { apretado = b; desde = Raton(grilla); b.CaptureMouse(); };
            b.PreviewMouseMove += delegate
            {
                if (apretado != b) return;
                Point p = Raton(grilla);
                if (llevo == null && (p - desde).Length < Umbral) return;
                Ui.Probar(delegate { if (llevo == null) Levantar(b); Llevar(p); });
            };
            b.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                bool movia = llevo == b;
                apretado = null;
                if (movia) { e.Handled = true; Ui.Probar(delegate { Soltar(true); }); }       // no cuenta como clic
                b.ReleaseMouseCapture();
            };
            // Otra ventana se quedó con el mouse: todo vuelve a su lugar.
            b.LostMouseCapture += delegate { if (apretado == b) { apretado = null; if (llevo == b) Soltar(false); } };
        }

        double AnchoPin { get { return grilla.ActualWidth / Columnas; } }
        double AltoPin { get { return grilla.ActualHeight / ((pines.Count + Columnas - 1) / Columnas); } }
        Point Lugar(int i) { return new Point(i % Columnas * AnchoPin, i / Columnas * AltoPin); }

        void Levantar(Border b)
        {
            Marcar(-1);
            llevo = b;
            lugar = pines.IndexOf(b);
            Point o = Lugar(lugar);
            agarre = new Point(desde.X - o.X, desde.Y - o.Y);
            Panel.SetZIndex(b, 2); Panel.SetZIndex(grilla, 1);            // por arriba de los demás y de la lista
            ToolTipService.SetIsEnabled(b, false);
            Crecer(b, 1.09);
            if (rodar == null)
            {
                rodar = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
                rodar.Tick += delegate { Ui.Probar(Rodar); };
            }
        }

        static void Crecer(Border b, double a)
        {
            var c = De(b);
            c.S.BeginAnimation(ScaleTransform.ScaleXProperty, Ui.Suave(c.S.ScaleX, a, 130));
            c.S.BeginAnimation(ScaleTransform.ScaleYProperty, Ui.Suave(c.S.ScaleY, a, 130));
        }

        // El que llevás sigue al cursor; los demás se corren para hacerle lugar.
        void Llevar(Point p)
        {
            if (llevo == null || grilla == null || AnchoPin <= 0) return;
            int de = pines.IndexOf(llevo);
            Point o = Lugar(de);
            var c = De(llevo);
            c.T.BeginAnimation(TranslateTransform.XProperty, null); c.T.BeginAnimation(TranslateTransform.YProperty, null);
            c.T.X = p.X - agarre.X - o.X; c.T.Y = p.Y - agarre.Y - o.Y;
            double cx = p.X - agarre.X + AnchoPin / 2, cy = p.Y - agarre.Y + AltoPin / 2;
            int col = Math.Max(0, Math.Min(Columnas - 1, (int)Math.Floor(cx / AnchoPin))), fil = Math.Max(0, Math.Min((pines.Count - 1) / Columnas, (int)Math.Floor(cy / AltoPin)));
            int a = Math.Min(pines.Count - 1, fil * Columnas + col);
            if (a != lugar)
            {
                lugar = a;
                for (int i = 0; i < pines.Count; i++)
                {
                    if (i == de) continue;
                    int va = i > de && i <= a ? i - 1 : i < de && i >= a ? i + 1 : i;
                    Point x = Lugar(i), y = Lugar(va);
                    Correr(pines[i], y.X - x.X, y.Y - x.Y);
                }
            }
            double alto = Raton(rollo).Y;
            rodar.IsEnabled = alto < 34 || alto > rollo.ViewportHeight - 34;
        }

        static void Correr(Border b, double x, double y)
        {
            var c = De(b);
            if (c.X == x && c.Y == y) return;               // ya va para ahí
            c.X = x; c.Y = y;
            c.T.BeginAnimation(TranslateTransform.XProperty, Ui.Suave(c.T.X, x, 190));
            c.T.BeginAnimation(TranslateTransform.YProperty, Ui.Suave(c.T.Y, y, 190));
        }

        // Con muchos anclados, acercarse al borde hace correr la lista.
        void Rodar()
        {
            if (llevo == null) { rodar.Stop(); return; }
            double y = Raton(rollo).Y, abajo = grilla.TranslatePoint(new Point(0, grilla.ActualHeight), rollo).Y;
            double d = y < 34 ? y - 34 : y > rollo.ViewportHeight - 34 && abajo > rollo.ViewportHeight ? y - rollo.ViewportHeight + 34 : 0;
            d = Math.Max(-34, Math.Min(34, d)) / 4;
            if (d == 0 || d < 0 && rollo.VerticalOffset <= 0) return;
            rollo.ScrollToVerticalOffset(rollo.VerticalOffset + d);
            rollo.UpdateLayout();
            Llevar(Raton(grilla));
        }

        void Soltar(bool queda)
        {
            var b = llevo;
            if (b == null) return;
            llevo = null; apretado = null;
            rodar.Stop();
            int de = pines.IndexOf(b), a = queda ? lugar : de;
            // Cada uno pasa a su lugar nuevo de verdad, y desde donde se lo ve ahora termina de deslizarse.
            var visto = pines.ToDictionary(z => z, z => { var c = De(z); Point o = Lugar(pines.IndexOf(z)); return new Point(o.X + c.T.X, o.Y + c.T.Y); });
            if (a != de)
            {
                pines.RemoveAt(de); pines.Insert(a, b);
                grilla.Children.RemoveAt(de); grilla.Children.Insert(a, b);
            }
            for (int i = 0; i < pines.Count; i++)
            {
                var c = De(pines[i]);
                Point o = Lugar(i), v = visto[pines[i]];
                c.X = c.Y = 0;
                c.T.BeginAnimation(TranslateTransform.XProperty, Ui.Suave(v.X - o.X, 0, 170));
                c.T.BeginAnimation(TranslateTransform.YProperty, Ui.Suave(v.Y - o.Y, 0, 170));
            }
            Crecer(b, 1);
            ToolTipService.SetIsEnabled(b, true);
            var g = grilla;
            var fin = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            fin.Tick += delegate { fin.Stop(); if (llevo != b) Panel.SetZIndex(b, 0); if (llevo == null) Panel.SetZIndex(g, 0); };
            fin.Start();
            if (a != de)
            {
                var l = jefe.Ajustes.Anclados;
                var p = (Programa)b.Tag;
                if (l.Remove(p)) { l.Insert(Math.Min(a, l.Count), p); jefe.Ajustes.Guardar(); }
            }
            if (rehacerDespues) { rehacerDespues = false; Dispatcher.BeginInvoke((Action)Rehacer, DispatcherPriority.Background); }
        }

        static Border Fila(UIElement dibujo, string t, string sub, Action a, Action derecho)
        {
            var d = new DockPanel { Height = 40, Margin = new Thickness(9, 0, 9, 0) };
            var c = new Border { Width = 26, Child = dibujo, Margin = new Thickness(0, 0, 12, 0) };
            DockPanel.SetDock(c, Dock.Left);
            d.Children.Add(c);
            if (sub != null)
            {
                var s = Ui.Texto(sub, 12, false, 140);
                DockPanel.SetDock(s, Dock.Right);
                d.Children.Add(s);
            }
            d.Children.Add(Ui.Texto(t, 13.5, false));
            var b = Ui.Boton(d, a, derecho);
            b.BorderThickness = new Thickness(1); b.BorderBrush = Brushes.Transparent; b.ToolTip = null;
            return b;
        }

        void Resultados(string q)
        {
            var l = new List<Tuple<int, int, Func<Border>, Action>>();
            foreach (var x in Catalogo.Todas ?? new List<Programa>())
            {
                var a = x;
                int n = Catalogo.Puntaje(a.Nombre, "", q);
                if (n < 99) l.Add(Tuple.Create<int, int, Func<Border>, Action>(n * 2, a.Nombre.Length, delegate { return Fila(a.Chico != null ? Ui.Imagen(Nitido.AMedida(a.Chico, Pixeles(26)), 26) : Dibujo(a, 26), a.Nombre, "App", delegate { Abrir(a); }, delegate { Derecho(a); }); }, delegate { Abrir(a); }));
            }
            var yaEsta = new HashSet<string>((Catalogo.Todas ?? new List<Programa>()).Select(a => Catalogo.Plano(a.Nombre)));
            foreach (var x in Catalogo.DeWindows(q).Where(z => !yaEsta.Contains(Catalogo.Plano(z.Item2))))
            {
                var t = x;
                Action ir = delegate { Close(); Apps.Abrir(t.Item3); };
                l.Add(Tuple.Create<int, int, Func<Border>, Action>(t.Item1 * 2 + 1, t.Item2.Length, delegate { return Fila(Ui.Dibujo(Dibujos.Tuerca, 20), t.Item2, "Windows", ir, null); }, ir));
            }
            Titulo(l.Count == 0 ? Tr.E("No encontré nada con “", "Nothing found for “") + buscar.Text.Trim() + "”" : Tr.E("Resultados", "Results"));
            foreach (var r in l.OrderBy(z => z.Item1).ThenBy(z => z.Item2).Take(9)) Agregar(r.Item3(), r.Item4);
            string texto = buscar.Text.Trim();
            Action archivos = delegate { Close(); Apps.Abrir("search-ms:query=" + Uri.EscapeDataString(texto)); };
            Agregar(Fila(Ui.Dibujo(Dibujos.Lupa, 18), Tr.E("Buscar “", "Search “") + Ui.Corto(texto, 40) + Tr.E("” en tus archivos", "” in your files"), null, archivos, null), archivos);
            Marcar(0);
        }

        void Agregar(Border b, Action a) { cuerpo.Children.Add(b); filas.Add(Tuple.Create(b, a)); }

        // ---------- pie: tu usuario y apagado ----------

        [DllImport("user32.dll")] static extern bool LockWorkStation();
        [DllImport("powrprof.dll")] static extern bool SetSuspendState(bool hibernar, bool forzar, bool sinEventos);

        [DllImport("secur32.dll", CharSet = CharSet.Unicode)] static extern bool GetUserNameExW(int forma, StringBuilder s, ref int n);

        static string usuario;
        static string Nombre() { return usuario ?? (usuario = LeerNombre()); }

        static string LeerNombre()
        {
            var s = new StringBuilder(200);
            int n = 200;
            string r = GetUserNameExW(3, s, ref n) ? s.ToString().Trim(' ', '.') : "";
            return r == "" ? Environment.UserName : r;
        }

        // La foto de tu cuenta. Windows la guarda en varios tamaños: se usa el primero que alcance.
        static BitmapSource foto;
        static string fotoDe = "";

        static string BuscarFoto(int lado)
        {
            using (var yo = System.Security.Principal.WindowsIdentity.GetCurrent())
            using (var m = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var k = m.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\" + yo.User.Value))
            {
                if (k == null) return null;
                int n;
                var l = k.GetValueNames().Where(z => z.StartsWith("Image") && int.TryParse(z.Substring(5), out n)).Select(z => Tuple.Create(int.Parse(z.Substring(5)), k.GetValue(z) as string)).Where(z => !string.IsNullOrEmpty(z.Item2)).OrderBy(z => z.Item1).ToList();
                return l.Where(z => z.Item1 >= lado).Concat(l.OrderByDescending(z => z.Item1)).Select(z => z.Item2).FirstOrDefault(File.Exists);
            }
        }

        internal static Func<int, string> LeerFoto = BuscarFoto;

        void PonerFoto(Border circulo, int lado)
        {
            Action poner = delegate
            {
                if (foto == null) return;
                var b = new ImageBrush(Nitido.AMedida(foto, lado)) { Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality);
                circulo.Background = b;
                circulo.Child.Visibility = Visibility.Collapsed;
            };
            poner();                            // la que ya se conocía; por si la cambiaste, se mira de nuevo aparte
            Task.Run(delegate
            {
                try
                {
                    string f = LeerFoto(lado) ?? "";
                    if (f == fotoDe || f == "") return;
                    var i = new BitmapImage();
                    using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.StreamSource = s; i.EndInit();
                    }
                    // Todas a 96 ppp y en el mismo formato, venga como venga el archivo.
                    var c = new FormatConvertedBitmap(i, PixelFormats.Pbgra32, null, 0);
                    c.Freeze();
                    foto = c; fotoDe = f;
                    Dispatcher.BeginInvoke(poner);
                }
                catch (Exception e) { Registro.Error(e); }          // queda la inicial
            });
        }

        FrameworkElement Pie()
        {
            var d = new DockPanel { Margin = new Thickness(20, 8, 20, 12), Height = 44 };
            Border ap = null;
            ap = Ui.Boton(Ui.Dibujo(Dibujos.Apagar, 19), delegate { Apagado(ap); });
            var aj = Ui.Boton(Ui.Dibujo(Dibujos.Tuerca, 19), delegate { Close(); Apps.Abrir("ms-settings:"); });
            var es = Ui.Boton(Ui.Dibujo(Mapa.Dibujo, 19), delegate { jefe.Abrir(Barra.Tipo.Escenas); });
            ap.Width = aj.Width = es.Width = 44; ap.ToolTip = Tr.E("Apagar", "Shut down"); aj.ToolTip = Tr.E("Configuración de Windows", "Windows settings"); es.ToolTip = Tr.E("Escenas", "Scenes");
            DockPanel.SetDock(ap, Dock.Right); DockPanel.SetDock(aj, Dock.Right); DockPanel.SetDock(es, Dock.Right);
            string n = Nombre();
            var circulo = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = new SolidColorBrush(Ui.Azul), Child = new TextBlock { Text = n.Substring(0, 1).ToUpper(), Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            PonerFoto(circulo, Pixeles(30));
            var u = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(7, 0, 14, 0) };
            var nombre = Ui.Texto(n, 13.5, true); nombre.Margin = new Thickness(10, 0, 0, 0);
            u.Children.Add(circulo); u.Children.Add(nombre);
            var us = Ui.Boton(u, delegate { Close(); Apps.Abrir("ms-settings:yourinfo"); });
            us.HorizontalAlignment = HorizontalAlignment.Left;
            d.Children.Add(ap); d.Children.Add(aj); d.Children.Add(es); d.Children.Add(us);
            return d;
        }

        void Apagado(UIElement donde)
        {
            var m = Ui.NuevoMenu();
            Action<string> cerrar = delegate(string a) { Process.Start(new ProcessStartInfo("shutdown.exe", a) { UseShellExecute = false, CreateNoWindow = true }); };
            Ui.Opcion(m, Tr.E("Bloquear", "Lock"), delegate { Close(); LockWorkStation(); });
            Ui.Opcion(m, Tr.E("Suspender", "Sleep"), delegate { Close(); ThreadPool.QueueUserWorkItem(delegate { SetSuspendState(false, false, false); }); });
            Ui.Opcion(m, Tr.E("Cerrar sesión", "Sign out"), delegate { cerrar("/l"); });
            Ui.Raya(m);
            Ui.Opcion(m, Tr.E("Reiniciar", "Restart"), delegate { cerrar("/r /t 0"); });
            Ui.Opcion(m, Tr.E("Apagar", "Shut down"), delegate { cerrar("/s /hybrid /t 0"); });
            m.PlacementTarget = donde; m.Placement = PlacementMode.Top;
            m.IsOpen = true;
        }

        internal int FilasArmadas { get { return lista == null ? 0 : lista.Hechas; } }
        internal string Letras { get { return lista == null ? "" : lista.Letras; } }
        internal List<Border> Pines { get { return pines; } }
        internal int Elegida { get { return elegida; } }
        internal string NombreElegida { get { return elegida < 0 ? "" : filas.Count > 0 ? Textos()[elegida] : elegida < pines.Count ? ((Programa)pines[elegida].Tag).Nombre : lista.App(elegida - pines.Count).Nombre; } }
        internal bool Llevando { get { return llevo != null; } }
        internal TextBox Campo { get { return buscar; } }
        internal Point Centro(int i) { Point o = Lugar(i); return new Point(o.X + AnchoPin / 2, o.Y + AltoPin / 2); }
        internal Point EnRollo(Point p) { return grilla.TranslatePoint(p, rollo); }
        internal IInputElement Grilla { get { return grilla; } }
        internal double Rodado { get { return rollo.VerticalOffset; } }
        internal void Bajar() { rollo.ScrollToEnd(); }
        internal void Escribir(string s) { buscar.Text = s; }
        internal List<string> Textos() { return filas.Select(f => ((DockPanel)f.Item1.Child).Children.OfType<TextBlock>().Last().Text).ToList(); }
    }
}
