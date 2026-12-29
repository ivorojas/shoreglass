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
    // ---------- notificaciones y calendario ----------
    public partial class PanelReloj : Panel_
    {
        const double AnchoAvisos = 400, AnchoMes = 322, Alto = 486;
        const int PorApp = 3, DeAUna = 25;           // cuántos avisos de cada app se ven al abrir, y cuántos suma "Ver más"

        static readonly CultureInfo es = Tr.Fechas;
        static readonly Geometry cruz = Geometry.Parse("M4.5,4.5 L13.5,13.5 M13.5,4.5 L4.5,13.5");
        readonly TextBlock hora = Ui.Texto("", 34, true), fecha = Ui.Texto("", 13.5, false, 200), titulo = Ui.Texto("", 14.5, true);
        readonly UniformGrid dias = new UniformGrid { Columns = 7, Rows = 7 };
        readonly DispatcherTimer reloj = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        DateTime mes = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), hoy = DateTime.Today;

        readonly StackPanel lista = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        readonly ScrollViewer rollo;
        readonly FrameworkElement vacio;
        readonly Border todo;
        readonly List<Tuple<TextBlock, DateTime>> tiempos = new List<Tuple<TextBlock, DateTime>>();
        readonly Dictionary<string, int> cuantos = new Dictionary<string, int>();       // apps que se desplegaron con "Ver más"
        List<Aviso> avisos = new List<Aviso>();
        static bool estrenado;
        bool armadas;
        int version = -1, vuelta, minuto = -1;

        public PanelReloj(Pantalla p, double cx, double piso) : base(p, cx, piso, AnchoAvisos + AnchoMes, Alto, false)
        {
            Avisos.Empezar();

            var tit = Ui.Texto(Tr.E("Notificaciones", "Notifications"), 14.5, true);
            tit.Margin = new Thickness(6, 0, 0, 0);
            var bt = Ui.Texto(Tr.E("Borrar todo", "Clear all"), 12.5, false, 220);
            bt.Margin = new Thickness(11, 0, 11, 1);
            todo = Ui.Boton(bt, delegate { Avisos.BorrarTodo(avisos); Actualizar(); }, null, 22);
            todo.Height = 28;
            DockPanel.SetDock(todo, Dock.Right);
            campana = Ui.Boton(null, TocarCampana, delegate { Close(); Avisos.Abridor("ms-settings:notifications"); }, 22);
            campana.Width = 34; campana.Height = 28; campana.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(campana, Dock.Right);
            var arriba = new DockPanel { Height = 30, Margin = new Thickness(18, 17, 16, 9) };
            arriba.Children.Add(todo); arriba.Children.Add(campana); arriba.Children.Add(tit);
            DockPanel.SetDock(arriba, Dock.Top);

            rollo = new ScrollViewer { Content = lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(18, 0, 6, 8) };
            // En las puntas se desvanece en vez de cortarse de golpe. Arriba, solo si hay algo más arriba.
            var borde = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            var techo = new GradientStop(Colors.White, 0);
            borde.GradientStops.Add(techo); borde.GradientStops.Add(new GradientStop(Colors.White, 0.04)); borde.GradientStops.Add(new GradientStop(Colors.White, 0.955)); borde.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            rollo.OpacityMask = borde;
            rollo.ScrollChanged += delegate { techo.Color = rollo.VerticalOffset > 1 ? Colors.Transparent : Colors.White; };

            var v = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 40), IsHitTestVisible = false };
            var camp = Ui.Dibujo(Dibujos.Campana, 26, Ui.Blanco(110)); camp.Margin = new Thickness(0, 0, 0, 10);
            v.Children.Add(camp); v.Children.Add(Ui.Texto(Tr.E("No tenés notificaciones", "No notifications"), 13.5, false, 160));
            vacio = v;

            var medio = new Grid();
            medio.Children.Add(rollo); medio.Children.Add(vacio);
            var izq = new DockPanel { Background = Brushes.Transparent };
            izq.Children.Add(arriba); izq.Children.Add(medio);

            var der = Calendario();
            var raya = new Border { Width = 1, Background = Ui.Blanco(30), Margin = new Thickness(0, 20, 0, 20), HorizontalAlignment = HorizontalAlignment.Left };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(AnchoAvisos) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(der, 1); Grid.SetColumn(raya, 1);
            g.Children.Add(izq); g.Children.Add(der); g.Children.Add(raya);
            Poner(g);

            Mes();
            EmpezarClima();
            // La ventana sale primero y las tarjetas entran enseguida, mientras aparece. La primera vez (la que se arma sin mostrar) va todo junto.
            armadas = !estrenado;
            estrenado = true;
            Actualizar();
            armadas = true;
            Campana();
            Tic();
            reloj.Tick += delegate { Tic(); };
            // Guardado también se pone al día, así al abrirlo no hay nada que armar.
            Action cambio = delegate { Dispatcher.BeginInvoke((Action)delegate { if (IsLoaded) { Actualizar(); if (Presente) Avisos.Visto(); } }, DispatcherPriority.Background); };
            Loaded += delegate
            {
                Avisos.Cambio += cambio;
                Dispatcher.BeginInvoke((Action)delegate { version = -1; Actualizar(); }, DispatcherPriority.Input);
            };
            Closed += delegate { reloj.Stop(); Avisos.Cambio -= cambio; vuelta++; };
            AlAbrir += delegate { minuto = -1; Tic(); reloj.Start(); Actualizar(); Avisos.Visto(); Avisos.Repasar(); };
            // Al irse vuelve a como se abre siempre: este mes, el calendario y los avisos desde arriba.
            AlCerrar += delegate
            {
                reloj.Stop(); tocada = DateTime.MinValue;
                AlMes();
                if (mes.Year != hoy.Year || mes.Month != hoy.Month) { mes = new DateTime(hoy.Year, hoy.Month, 1); Mes(); }
                if (cuantos.Count > 0) { cuantos.Clear(); Llenar(); }
                rollo.ScrollToTop();
            };
        }

        readonly Border campana;
        bool? callado;
        bool dibujada;
        DateTime tocada;

        // Tachada y en azul cuando está en No molestar.
        void Campana()
        {
            if ((DateTime.Now - tocada).TotalMilliseconds < 1800) return;           // recién la tocaste: espero a que Windows confirme
            Campana(Silencio.Prendido);
        }

        void Campana(bool? s)
        {
            if (dibujada && s == callado) return;
            dibujada = true; callado = s;
            campana.Visibility = s == null ? Visibility.Collapsed : Visibility.Visible;
            var d = Ui.Dibujo(s == true ? Dibujos.CampanaMuda : Dibujos.Campana, 17, s == true ? new SolidColorBrush(Color.FromRgb(122, 186, 255)) : Ui.Blanco(230));
            campana.Child = d;
            if (Presente) d.BeginAnimation(OpacityProperty, Ui.Suave(0.2, 1, 160));
            campana.ToolTip = s == true ? Tr.E("No molestar está prendido: los avisos llegan acá sin saltar en la pantalla. Tocá para volver a recibirlos", "Do not disturb is on: notifications arrive here without popping up. Click to receive them again") : Tr.E("Silenciar las notificaciones (No molestar)", "Mute notifications (Do not disturb)");
        }

        void TocarCampana()
        {
            if (callado == null) return;
            bool va = callado == false;
            tocada = DateTime.Now;
            Campana(va);                   // cambia en el acto, y si Windows no lo tomó vuelve a mostrar lo que hay
            Silencio.Poner(va, delegate(bool? quedo) { Dispatcher.BeginInvoke((Action)delegate { tocada = DateTime.MinValue; Campana(quedo); }); });
        }

        FrameworkElement Calendario()
        {
            var s = new StackPanel { Margin = new Thickness(18, 14, 16, 14), Background = Brushes.Transparent };
            hora.Margin = new Thickness(6, 0, 0, 0);
            s.Children.Add(hora);
            fecha.Margin = new Thickness(7, 0, 0, 12);
            s.Children.Add(fecha);

            var cab = new DockPanel { Height = 34 };
            var ant = Ui.Boton(Ui.Dibujo(Dibujos.Izquierda, 16), delegate { Pasar(-1); });
            var sig = Ui.Boton(Ui.Dibujo(Dibujos.Derecha, 16), delegate { Pasar(1); });
            ant.Width = sig.Width = 34;
            DockPanel.SetDock(sig, Dock.Right); DockPanel.SetDock(ant, Dock.Right);
            titulo.Margin = new Thickness(7, 0, 7, 0);
            var tit = Ui.Boton(titulo, Hoy);            // tocar el mes vuelve a hoy
            tit.HorizontalAlignment = HorizontalAlignment.Left; tit.ToolTip = Tr.E("Volver a hoy", "Back to today");
            cab.Children.Add(sig); cab.Children.Add(ant); cab.Children.Add(tit);
            mesCaja.Children.Add(cab);
            dias.Height = 300; dias.Margin = new Thickness(0, 6, 0, 0);
            mesCaja.Children.Add(dias);
            medio_.Children.Add(mesCaja); medio_.Children.Add(detalle);
            s.Children.Add(medio_);
            s.MouseWheel += delegate(object o, MouseWheelEventArgs e) { e.Handled = true; if (diaVisto < 0) Pasar(e.Delta > 0 ? -1 : 1); else if (horas != null) horas.ScrollToHorizontalOffset(horas.HorizontalOffset - e.Delta / 1.3); };
            var todo_ = new Grid();
            todo_.Children.Add(s); todo_.Children.Add(ahora); todo_.Children.Add(tira);
            return todo_;
        }

        void Pasar(int n)
        {
            if (mes.Year + n / 12.0 < 1900 || mes.Year > 2200 && n > 0) return;
            mes = mes.AddMonths(n);
            Mes();
            Deslizar(n);
        }

        void Hoy()
        {
            var m = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            int n = m.CompareTo(mes);
            if (n == 0) return;
            mes = m; Mes(); Deslizar(n);
        }

        // El mes nuevo entra desde el lado hacia donde vas.
        void Deslizar(int n)
        {
            var t = new TranslateTransform();
            dias.RenderTransform = t;
            t.BeginAnimation(TranslateTransform.XProperty, Ui.Suave(n > 0 ? 22 : -22, 0, 170));
            dias.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 150));
        }

        void Tic()
        {
            DateTime a = DateTime.Now;
            hora.Text = a.ToString("HH:mm:ss", es);
            Campana();                     // también se cambia desde Windows o solo, por horario
            if (a.Minute == minuto) return;
            minuto = a.Minute;
            string f = a.ToString(Tr.E("dddd d 'de' MMMM", "dddd, MMMM d"), es);
            fecha.Text = char.ToUpper(f[0]) + f.Substring(1);
            if (hoy != a.Date) { if (mes.Year == hoy.Year && mes.Month == hoy.Month) mes = new DateTime(a.Year, a.Month, 1); hoy = a.Date; Mes(); PonerClima(false); }            // pasó la medianoche con el panel abierto
            foreach (var t in tiempos) t.Item1.Text = Hace(t.Item2, a);
        }

        void Mes()
        {
            string t = mes.ToString("MMMM yyyy", es);
            titulo.Text = char.ToUpper(t[0]) + t.Substring(1);
            dias.Children.Clear();
            foreach (string d in Tr.Es ? new[] { "L", "M", "M", "J", "V", "S", "D" } : new[] { "M", "T", "W", "T", "F", "S", "S" })
                dias.Children.Add(new TextBlock { Text = d, Foreground = Ui.Blanco(140), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            DateTime x = mes.AddDays(-(((int)mes.DayOfWeek + 6) % 7));
            for (int i = 0; i < 42; i++, x = x.AddDays(1))
            {
                bool es_hoy = x == hoy;
                var c = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = es_hoy ? new SolidColorBrush(Ui.Azul) : Brushes.Transparent };
                c.Child = new TextBlock { Text = x.Day.ToString(), FontSize = 13.5, FontWeight = es_hoy ? FontWeights.Bold : FontWeights.Normal, Foreground = Ui.Blanco((byte)(es_hoy || x.Month == mes.Month ? 255 : 90)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                dias.Children.Add(c);
            }
        }

        // ---------- lista de avisos ----------

        internal static string Hace(DateTime t, DateTime ahora)
        {
            double m = (ahora - t).TotalMinutes;
            if (m < 1) return Tr.E("ahora", "now");
            if (m < 60) return Tr.E("hace ", "") + (int)m + Tr.E(" min", " min ago");
            if (t.Date == ahora.Date) return Tr.E("hace ", "") + (int)(m / 60) + Tr.E(" h", " h ago");
            if (t.Date == ahora.Date.AddDays(-1)) return Tr.E("ayer ", "yesterday ") + t.ToString("HH:mm", es);
            return t.ToString((ahora.Date - t.Date).TotalDays < 7 ? "ddd HH:mm" : Tr.E("d MMM", "MMM d"), es).Replace(".", "");
        }

        void Actualizar()
        {
            int v = Avisos.Version;
            if (v == version) return;
            version = v;
            avisos = Avisos.Lista();
            Llenar();
        }

        void Llenar()
        {
            int esta = ++vuelta;
            lista.Children.Clear(); tiempos.Clear();
            bool hay = avisos.Count > 0;
            vacio.Visibility = hay ? Visibility.Collapsed : Visibility.Visible;
            rollo.Visibility = todo.Visibility = hay ? Visibility.Visible : Visibility.Hidden;
            if (!armadas) return;

            // GroupBy respeta el orden: primero la app del aviso más nuevo.
            var grupos = avisos.GroupBy(a => a.De).Select(g => g.ToList()).ToList();
            int i = 0;
            // Lo que entra en la pantalla va ya; el resto, de a una app por vez cuando la interfaz está libre.
            for (int filas = 0; i < grupos.Count && (filas < 5 || rollo.VerticalOffset > 0); i++) { Grupo(grupos[i]); filas += Math.Min(PorApp, grupos[i].Count) + 1; }
            Action sigue = null;
            sigue = delegate
            {
                if (esta != vuelta || i >= grupos.Count) return;
                Ui.Probar(delegate { Grupo(grupos[i]); });
                i++;
                Dispatcher.BeginInvoke(sigue, DispatcherPriority.Background);
            };
            if (i < grupos.Count) Dispatcher.BeginInvoke(sigue, DispatcherPriority.Background);
        }

        void Grupo(List<Aviso> l)
        {
            var de = l[0].De;
            UIElement ic = de.Icono == null ? Ui.Dibujo(Dibujos.Campana, 15, Ui.Blanco(190)) : (UIElement)Ui.Imagen(Nitido.AMedida(de.Icono, Pixeles(18)), 18);
            var caja = new Border { Width = 18, Height = 18, Child = ic, Margin = new Thickness(0, 0, 8, 0) };
            DockPanel.SetDock(caja, Dock.Left);
            var cab = new DockPanel { Margin = new Thickness(7, lista.Children.Count == 0 ? 0 : 12, 12, 6) };
            cab.Children.Add(caja); cab.Children.Add(Ui.Texto(de.Nombre, 13, true, 215));
            var todos = new StackPanel();
            todos.Children.Add(cab);

            int n;
            if (!cuantos.TryGetValue(de.Id, out n)) n = PorApp;
            if (l.Count == n + 1) n++;                              // no esconder uno solo
            foreach (var a in l.Take(n)) todos.Children.Add(Tarjeta(a));
            if (l.Count > n)
            {
                var t = Ui.Texto(Tr.E("Ver ", "Show ") + (l.Count - n) + Tr.E(" más", " more"), 12.5, false, 200);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                var b = Ui.Boton(t, delegate { cuantos[de.Id] = n + DeAUna; Llenar(); });
                b.Height = 28; b.Margin = new Thickness(0, 0, 4, 0);
                todos.Children.Add(b);
            }
            lista.Children.Add(todos);
        }

        static TextBlock Parrafo(string s, byte alfa, double alto)
        {
            var t = Ui.Texto(s, 13, false, alfa);
            t.TextWrapping = TextWrapping.Wrap; t.VerticalAlignment = VerticalAlignment.Top;
            t.LineHeight = 18; t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; t.MaxHeight = alto;
            return t;
        }

        FrameworkElement Tarjeta(Aviso a)
        {
            var g = new Grid { Margin = new Thickness(12, 9, 10, 10) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            for (int i = 0; i < 3; i++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            if (a.Foto != null)
            {
                var f = new Ellipse { Width = 32, Height = 32, Fill = new ImageBrush(Nitido.AMedida(a.Foto, Pixeles(32))) { Stretch = Stretch.UniformToFill }, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 11, 0), IsHitTestVisible = false };
                Grid.SetRowSpan(f, 3);
                g.Children.Add(f);
            }

            var cuando = Ui.Texto(Hace(a.Cuando, DateTime.Now), 11.5, false, 150);
            cuando.HorizontalAlignment = HorizontalAlignment.Right; cuando.VerticalAlignment = VerticalAlignment.Top; cuando.Margin = new Thickness(10, 2, 2, 0);
            tiempos.Add(Tuple.Create(cuando, a.Cuando));
            Grid.SetColumn(cuando, 2);
            g.Children.Add(cuando);

            var texto = Parrafo(a.Texto, (byte)(a.Titulo == "" ? 240 : 205), 54);
            Grid.SetColumn(texto, 1);
            if (a.Titulo != "")
            {
                var t = Ui.Texto(a.Titulo, 13.5, true);
                Grid.SetColumn(t, 1);
                g.Children.Add(t);
                texto.Margin = new Thickness(0, 2, 2, 0);
                Grid.SetRow(texto, 1); Grid.SetColumnSpan(texto, 2);
            }
            g.Children.Add(texto);
            if (a.Extra != "")
            {
                var x = Ui.Texto(a.Extra, 11.5, false, 140);
                x.Margin = new Thickness(0, 3, 2, 0);
                Grid.SetRow(x, 2); Grid.SetColumn(x, 1); Grid.SetColumnSpan(x, 2);
                g.Children.Add(x);
            }

            // La cruz ocupa el lugar de la hora al señalar el aviso.
            var c = Ui.Boton(Ui.Dibujo(cruz, 13), delegate { Avisos.Borrar(a); Actualizar(); }, null, 26, 12);
            c.Width = c.Height = 24; c.HorizontalAlignment = HorizontalAlignment.Right; c.VerticalAlignment = VerticalAlignment.Top; c.Margin = new Thickness(0, 6, 7, 0); c.Visibility = Visibility.Hidden;
            var todo = new Grid();
            todo.Children.Add(g); todo.Children.Add(c);
            var b = Ui.Boton(todo, delegate { Tocar(a); }, null, 20, 12);
            b.Margin = new Thickness(0, 0, 4, 6);
            b.MouseEnter += delegate { c.Visibility = Visibility.Visible; cuando.Visibility = Visibility.Hidden; };
            b.MouseLeave += delegate { c.Visibility = Visibility.Hidden; cuando.Visibility = Visibility.Visible; };
            return b;
        }

        // Como en Windows: al abrirlo, el aviso ya cumplió y se va de la lista.
        void Tocar(Aviso a)
        {
            if (!Avisos.Abrir(a)) return;
            Avisos.Borrar(a);
            Close();
        }

        internal StackPanel ListaDePrueba { get { return lista; } }
        internal ScrollViewer Rollo { get { return rollo; } }
    }
}
