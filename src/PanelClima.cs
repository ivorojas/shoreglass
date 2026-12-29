using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Shoreglass
{
    // El clima adentro del panel del reloj: al lado de la hora, los próximos días abajo del calendario, y al tocarlo el detalle en el lugar del mes.
    public partial class PanelReloj
    {
        const int CuantosDias = 5;
        readonly Grid medio_ = new Grid { Height = 340 };
        readonly StackPanel mesCaja = new StackPanel();
        readonly Grid detalle = new Grid { Visibility = Visibility.Collapsed };
        readonly Grid ahora = new Grid { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 13, 0) };
        readonly Grid tira = new Grid { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(14, 0, 14, 7), Height = 46 };
        int diaVisto = -1;                           // -1: se ve el calendario
        ScrollViewer horas;
        TextBox buscaCiudad;
        int busqueda;
        Clima.Datos puesto;                          // lo que está dibujado

        DateTime escape;
        bool tuvoFoco;

        public override bool UsaEscape { get { return buscaCiudad != null || (DateTime.Now - escape).TotalMilliseconds < 400; } }       // vuelve un paso, no cierra todo
        public override bool PerdioElFoco { get { return buscaCiudad != null && tuvoFoco && Nativo.DeOtroPrograma(Nativo.GetForegroundWindow()); } }

        void EmpezarClima()
        {
            Action cambio = delegate { Dispatcher.BeginInvoke((Action)delegate { Ui.Probar(delegate { PonerClima(true); }); }); };
            PonerClima(false);
            Loaded += delegate { Clima.Cambio += cambio; };
            Closed += delegate { Clima.Cambio -= cambio; busqueda++; };
            AlAbrir += delegate { if (Clima.Actual != puesto) PonerClima(false); Clima.Pedir(); };
            AlCerrar += delegate { tuvoFoco = false; };
            PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape && buscaCiudad != null) { e.Handled = true; escape = DateTime.Now; Detallar(Math.Max(0, diaVisto), -1); } };
            Activated += delegate { tuvoFoco = true; };
        }

        static DateTime Alla(Clima.Datos d) { return DateTime.UtcNow.AddSeconds(d.Corrido); }        // la hora de esa ciudad
        static List<DiaDeClima> Proximos(Clima.Datos d) { var hoy = Alla(d).Date; return d.Dias.Where(z => z.Fecha >= hoy).Take(CuantosDias).ToList(); }

        void PonerClima(bool deA, bool hoja = true)
        {
            var d = puesto = Clima.Actual;
            bool nuevo = ahora.Children.Count == 0;
            ahora.Children.Clear(); tira.Children.Clear();
            var dias_ = d == null ? new List<DiaDeClima>() : Proximos(d);
            if (dias_.Count == 0) { if (diaVisto >= 0 && buscaCiudad == null) AlMes(); return; }          // eligiendo la ciudad, que termines

            var linea = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var ic = Cielo.Dibujar(Clima.Dibujo(d.Codigo, d.Dia), 28); ic.Margin = new Thickness(0, 1, 8, 0);
            linea.Children.Add(ic); linea.Children.Add(Ui.Texto(Clima.Grados(d.Grados), 30, true));
            var abajo = Ui.Texto(Clima.Nombre(d.Codigo) + "  " + Clima.Grados(dias_[0].Max) + " / " + Clima.Grados(dias_[0].Min), 12.5, false, 200);
            abajo.HorizontalAlignment = HorizontalAlignment.Right; abajo.Margin = new Thickness(0, 3, 0, 0);
            var s = new StackPanel { Margin = new Thickness(10, 4, 9, 6) };
            s.Children.Add(linea); s.Children.Add(abajo);
            var b = Ui.Boton(s, delegate { if (diaVisto == 0) AlMes(); else Detallar(0, 1); }, null, 0, 12);
            b.ToolTip = Tr.E("Ver el detalle del clima", "See weather details");
            ahora.Children.Add(b);

            tira.Children.Add(new System.Windows.Shapes.Rectangle { Height = 1, Fill = Ui.Blanco(28), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10, 0, 8, 0) });
            var g = new UniformGrid { Rows = 1, Columns = CuantosDias, Margin = new Thickness(0, 5, 0, 0) };
            for (int i = 0; i < dias_.Count; i++)
            {
                int n = i;
                var x = dias_[i];
                var c = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                var q = Cielo.Dibujar(Clima.Dibujo(x.Codigo, true), 21); q.Margin = new Thickness(0, 0, 5, 0);
                var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                t.Children.Add(Ui.Texto(i == 0 ? Tr.E("Hoy", "Today") : Corta(x.Fecha), 10.5, false, 165)); t.Children.Add(Ui.Texto(Clima.Grados(x.Max), 12.5, true));
                c.Children.Add(q); c.Children.Add(t);
                var z = Ui.Boton(c, delegate { if (diaVisto == n) AlMes(); else Detallar(n, diaVisto < 0 ? 1 : n > diaVisto ? 1 : -1); }, null, (byte)(diaVisto == n ? 34 : 0), 10);
                z.ToolTip = Larga(x.Fecha) + ": " + Clima.Nombre(x.Codigo).ToLower(es) + Tr.E(", de ", ", ") + Clima.Grados(x.Min) + Tr.E(" a ", " to ") + Clima.Grados(x.Max) + (x.Lluvia >= 10 ? ", " + x.Lluvia + Tr.E(" % de lluvia", " % rain") : "");
                g.Children.Add(z);
            }
            tira.Children.Add(g);
            if (nuevo && deA && Presente) foreach (var e in new UIElement[] { ahora, tira }) e.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 220));
            if (hoja && diaVisto >= 0 && buscaCiudad == null) Detallar(Math.Min(diaVisto, dias_.Count - 1), 0, true);
        }

        static string Hora(DateTime t) { return Tr.E(t.Hour + " h", t.Hour + ":00"); }
        static string Corta(DateTime f) { string t = f.ToString("ddd", es).Replace(".", ""); return char.ToUpper(t[0]) + t.Substring(1); }
        static string Larga(DateTime f) { string t = f.ToString("dddd d", es); return char.ToUpper(t[0]) + t.Substring(1); }

        // ---------- ir y volver ----------

        void Cruzar(FrameworkElement sale, FrameworkElement entra, int lado)
        {
            sale.Visibility = Visibility.Collapsed; entra.Visibility = Visibility.Visible;
            var t = new TranslateTransform();
            entra.RenderTransform = t;
            if (lado != 0) t.BeginAnimation(TranslateTransform.XProperty, Ui.Suave(lado * 22, 0, 170));
            entra.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 150));
        }

        internal void AlMes()
        {
            if (diaVisto < 0 && detalle.Visibility != Visibility.Visible) return;
            diaVisto = -1; buscaCiudad = null; busqueda++;
            Cruzar(detalle, mesCaja, -1);
            horas = null;
            PonerClima(false);
        }

        internal void Detallar(int n, int lado, bool callado = false)
        {
            var d = Clima.Actual;
            var l = d == null ? new List<DiaDeClima>() : Proximos(d);
            if (n >= l.Count) { AlMes(); return; }            // se quedó sin datos: al calendario
            bool estaba = diaVisto >= 0, otro = diaVisto != n;
            double donde = horas != null && !otro ? horas.HorizontalOffset : -1;
            diaVisto = n; buscaCiudad = null; busqueda++;
            detalle.Children.Clear();
            detalle.Children.Add(Hoja(d, l[n], n == 0, donde));
            if (!callado) { Cruzar(estaba ? new Border() : (FrameworkElement)mesCaja, detalle, lado); PonerClima(false, false); }
        }

        // ---------- el detalle de un día ----------

        DockPanel Cabeza(string titulo_, Action atras, FrameworkElement derecha)
        {
            var c = new DockPanel { Height = 34 };
            var v = Ui.Boton(Ui.Dibujo(Dibujos.Izquierda, 16), atras); v.Width = 34; v.ToolTip = Tr.E("Volver", "Back");
            DockPanel.SetDock(v, Dock.Left);
            c.Children.Add(v);
            if (derecha != null) { DockPanel.SetDock(derecha, Dock.Right); c.Children.Add(derecha); }
            var t = Ui.Texto(titulo_, 14.5, true); t.Margin = new Thickness(4, 0, 4, 1);
            c.Children.Add(t);
            return c;
        }

        FrameworkElement Hoja(Clima.Datos d, DiaDeClima x, bool hoy_, double donde)
        {
            var s = new StackPanel();
            var ci = Ui.Texto(d.Donde.Nombre, 12.5, false, 205); ci.Margin = new Thickness(9, 0, 9, 1); ci.MaxWidth = 120;
            var ciudad = Ui.Boton(ci, Ciudades, null, 0, 9); ciudad.Height = 26; ciudad.ToolTip = Tr.E("Cambiar de ciudad", "Change city");
            s.Children.Add(Cabeza(hoy_ ? Tr.E("Hoy", "Today") : Larga(x.Fecha), AlMes, ciudad));

            var r = new DockPanel { Height = 46, Margin = new Thickness(8, 4, 0, 6) };
            var ic = Cielo.Dibujar(Clima.Dibujo(x.Codigo, true), 38); ic.Margin = new Thickness(0, 0, 13, 0); DockPanel.SetDock(ic, Dock.Left); r.Children.Add(ic);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            tx.Children.Add(Ui.Texto(Clima.Nombre(x.Codigo), 15.5, true)); tx.Children.Add(Ui.Texto(Tr.E("Máxima ", "High ") + Clima.Grados(x.Max) + Tr.E(", mínima ", ", low ") + Clima.Grados(x.Min), 12.5, false, 195));
            r.Children.Add(tx); s.Children.Add(r);

            // Hora por hora. Hoy, desde ahora y hasta mañana a la misma hora.
            DateTime ya = Alla(d), de = hoy_ ? new DateTime(ya.Year, ya.Month, ya.Day, ya.Hour, 0, 0) : x.Fecha;
            var fila = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var h in d.Horas.Where(z => z.Cuando >= de).Take(24))
            {
                bool es_ahora = hoy_ && h.Cuando == de;
                var c = new StackPanel { Width = 47, Margin = new Thickness(0, 7, 0, 5) };
                Func<TextBlock, TextBlock> al = t => { t.HorizontalAlignment = HorizontalAlignment.Center; return t; };
                c.Children.Add(al(Ui.Texto(es_ahora ? Tr.E("Ahora", "Now") : Hora(h.Cuando), 11, es_ahora, (byte)(es_ahora ? 255 : 160))));
                var q = Cielo.Dibujar(Clima.Dibujo(es_ahora ? d.Codigo : h.Codigo, es_ahora ? d.Dia : h.Dia), 23); q.Margin = new Thickness(0, 4, 0, 3); q.HorizontalAlignment = HorizontalAlignment.Center;
                c.Children.Add(q);
                c.Children.Add(al(Ui.Texto(Clima.Grados(es_ahora ? d.Grados : h.Grados), 13.5, true)));
                var ll = al(Ui.Texto(h.Lluvia >= 5 ? h.Lluvia + " %" : "", 10.5, false)); ll.Foreground = Cielo.Agua; ll.Height = 14; ll.Margin = new Thickness(0, 1, 0, 0);
                c.Children.Add(ll);
                fila.Children.Add(c);
            }
            var ro = horas = new ScrollViewer { Content = fila, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            var orilla = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            var iz = new GradientStop(Colors.White, 0); var dr = new GradientStop(Colors.Transparent, 1);
            orilla.GradientStops.Add(iz); orilla.GradientStops.Add(new GradientStop(Colors.White, 0.07)); orilla.GradientStops.Add(new GradientStop(Colors.White, 0.93)); orilla.GradientStops.Add(dr);
            ro.OpacityMask = orilla;
            ro.ScrollChanged += delegate { iz.Color = ro.HorizontalOffset > 1 ? Colors.Transparent : Colors.White; dr.Color = ro.HorizontalOffset < ro.ScrollableWidth - 1 ? Colors.Transparent : Colors.White; };
            ro.Loaded += delegate { ro.ScrollToHorizontalOffset(donde >= 0 ? donde : hoy_ ? 0 : 7 * 47); };         // de otro día interesa desde la mañana
            Point? agarre = null; double desde = 0;
            ro.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { agarre = e.GetPosition(ro); desde = ro.HorizontalOffset; ro.CaptureMouse(); };
            ro.PreviewMouseMove += delegate(object o, MouseEventArgs e) { if (agarre != null && e.LeftButton == MouseButtonState.Pressed) ro.ScrollToHorizontalOffset(desde - (e.GetPosition(ro).X - agarre.Value.X)); };
            ro.PreviewMouseLeftButtonUp += delegate { agarre = null; ro.ReleaseMouseCapture(); };
            s.Children.Add(new Border { Height = 96, CornerRadius = new CornerRadius(12), Background = Ui.Blanco(16), Margin = new Thickness(2, 0, 0, 7), Child = ro });

            var g = new UniformGrid { Columns = 3, Rows = 2, Height = 112, Margin = new Thickness(-1, 0, -3, 0) };
            var calor = d.Horas.Where(z => z.Cuando.Date == x.Fecha).OrderByDescending(z => z.Grados).FirstOrDefault();
            if (hoy_) { g.Children.Add(Dato(Tr.E("Sensación", "Feels like"), Clima.Grados(d.Sensacion))); g.Children.Add(Dato(Tr.E("Humedad", "Humidity"), d.Humedad + " %")); } else { g.Children.Add(Dato(Tr.E("Más calor", "Warmest at"), calor == null ? "" : Hora(calor.Cuando))); g.Children.Add(Dato(Tr.E("Lluvia", "Rain"), x.Lluvia + " %")); }
            g.Children.Add(Dato(Tr.E("Viento", "Wind"), Math.Round(hoy_ ? d.Viento : x.Viento) + (Tr.Metrico ? " km/h" : " mph")));
            if (hoy_) g.Children.Add(Dato(Tr.E("Lluvia", "Rain"), x.Lluvia + " %"));
            g.Children.Add(Dato("UV " + Clima.Uv(x.Uv), Math.Round(x.Uv) + ""));
            if (!hoy_) g.Children.Add(Dato(Tr.E("Amanece", "Sunrise"), x.Sale.ToString("H:mm")));
            g.Children.Add(hoy_ && ya < x.Sale ? Dato(Tr.E("Amanece", "Sunrise"), x.Sale.ToString("H:mm")) : Dato(Tr.E("Anochece", "Sunset"), x.SePone.ToString("H:mm")));
            s.Children.Add(g);

            var pie = Ui.Texto(Tr.E("Datos de Open-Meteo.com", "Weather data by Open-Meteo.com"), 10.5, false, 120); pie.Margin = new Thickness(7, 0, 7, 1);
            var link = Ui.Boton(pie, delegate { Close(); Avisos.Abridor("https://open-meteo.com/"); }, null, 0, 7); link.Height = 18; link.HorizontalAlignment = HorizontalAlignment.Right; link.Margin = new Thickness(0, 5, 0, 0);
            s.Children.Add(link);
            return s;
        }

        static FrameworkElement Dato(string que, string cuanto)
        {
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 4, 1) };
            s.Children.Add(Ui.Texto(que, 11, false, 160)); s.Children.Add(Ui.Texto(cuanto, 14, true));
            return new Border { CornerRadius = new CornerRadius(11), Background = Ui.Blanco(16), Margin = new Thickness(3, 0, 3, 6), Child = s };
        }

        // ---------- cambiar de ciudad ----------

        internal void Ciudades()
        {
            var s = new StackPanel();
            s.Children.Add(Cabeza(Tr.E("Elegí tu ciudad", "Choose your city"), delegate { Detallar(Math.Max(0, diaVisto), -1); }, null));
            var campo = new TextBox { Style = (Style)Ui.r["Buscador"], Background = Brushes.Transparent, FontSize = 14, MaxLength = 60, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 8, 1) };
            s.Children.Add(new Border { Height = 38, CornerRadius = new CornerRadius(11), Background = Ui.Blanco(22), Margin = new Thickness(2, 6, 0, 8), Child = campo });
            var lista_ = new StackPanel();
            s.Children.Add(lista_);
            detalle.Children.Clear(); detalle.Children.Add(s);
            horas = null; buscaCiudad = campo;
            int esta = ++busqueda;
            Cruzar(mesCaja, detalle, 1);
            if (diaVisto < 0) diaVisto = 0;
            Action<string> decir = t => { lista_.Children.Clear(); var x = Ui.Texto(t, 13, false, 160); x.Margin = new Thickness(10, 8, 0, 0); lista_.Children.Add(x); };
            decir(Tr.E("Escribí el nombre y tocala en la lista", "Type the name and pick it from the list"));
            var pausa = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            List<Lugar_> hay = null;
            pausa.Tick += delegate
            {
                pausa.Stop();
                string q = campo.Text.Trim();
                int mia = ++busqueda; esta = mia;
                if (q.Length < 2) { hay = null; decir(Tr.E("Escribí el nombre y tocala en la lista", "Type the name and pick it from the list")); return; }
                Task.Run(delegate
                {
                    List<Lugar_> l = null;
                    try { l = Clima.Buscar(q); } catch (Exception) { }
                    Dispatcher.BeginInvoke((Action)delegate
                    {
                        if (mia != busqueda || buscaCiudad != campo) return;
                        hay = l;
                        if (l == null) { decir(Tr.E("No hay internet", "No internet")); return; }
                        if (l.Count == 0) { decir(Tr.E("No encontré ninguna", "None found")); return; }
                        lista_.Children.Clear();
                        foreach (var x in l)
                        {
                            var z = x;
                            var t = new StackPanel { Margin = new Thickness(10, 0, 8, 1), VerticalAlignment = VerticalAlignment.Center };
                            t.Children.Add(Ui.Texto(z.Nombre, 13.5, true)); if (z.Zona != "") t.Children.Add(Ui.Texto(z.Zona, 11.5, false, 160));
                            var b = Ui.Boton(t, delegate { Usar(z); }, null, 0, 10); b.Height = 42;
                            lista_.Children.Add(b);
                        }
                        lista_.BeginAnimation(OpacityProperty, Ui.Suave(0.3, 1, 130));
                    });
                });
            };
            campo.TextChanged += delegate { pausa.Stop(); pausa.Start(); };
            campo.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter && hay != null && hay.Count > 0) { e.Handled = true; Usar(hay[0]); } };
            // Este panel no toma el teclado para no sacarte de lo que estabas haciendo. Para escribir la ciudad, sí.
            tuvoFoco = false;
            Nativo.SetWindowLong(Mango, -20, Nativo.GetWindowLong(Mango, -20) & ~0x8000000);
            int vez = 0;
            var foco = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            Action tomar = delegate { Nativo.SetForegroundWindow(Mango); Activate(); campo.Focus(); Keyboard.Focus(campo); };
            foco.Tick += delegate { if (++vez > 5 || buscaCiudad != campo || campo.IsKeyboardFocused && IsActive) foco.Stop(); else tomar(); };
            Dispatcher.BeginInvoke((Action)delegate { tomar(); foco.Start(); }, DispatcherPriority.Input);
        }

        void Usar(Lugar_ l)
        {
            Clima.Elegir(l);
            AlMes();
        }

        internal int DiaVisto { get { return diaVisto; } }
        internal Grid Ahora_ { get { return ahora; } }
        internal Grid Tira_ { get { return tira; } }
        internal Grid Detalle_ { get { return detalle; } }
        internal ScrollViewer Horas_ { get { return horas; } }
        internal TextBox Ciudad_ { get { return buscaCiudad; } }
    }

    // Los dibujos del cielo, en una grilla de 24.
    static class Cielo
    {
        static Brush De(Color a, Color b, double angulo) { var l = new LinearGradientBrush(a, b, angulo); l.Freeze(); return l; }
        static readonly Brush Sol = De(Color.FromRgb(255, 214, 92), Color.FromRgb(255, 158, 44), 60), Luna = De(Color.FromRgb(255, 240, 200), Color.FromRgb(214, 200, 255), 60), Nube = De(Color.FromRgb(245, 248, 255), Color.FromRgb(176, 192, 214), 80), Rayo = De(Color.FromRgb(255, 222, 110), Color.FromRgb(255, 190, 50), 80), Gris = De(Color.FromRgb(214, 222, 234), Color.FromRgb(168, 182, 202), 0);
        public static readonly Brush Agua = De(Color.FromRgb(120, 192, 255), Color.FromRgb(98, 178, 255), 80);

        static UIElement T(string g, Brush relleno, Brush linea, double grosor)
        {
            var d = Geometry.Parse(g); d.Freeze();
            return new System.Windows.Shapes.Path { Data = d, Fill = relleno, Stroke = linea, StrokeThickness = grosor, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        }

        const string Alta = "M7,15.5 A4,4 0 0 1 7,7.5 A5.4,5.4 0 0 1 17.4,6.6 A4.5,4.5 0 0 1 17.4,15.5 Z", Baja = "M6.4,20.5 A4,4 0 0 1 6.4,12.5 A5.2,5.2 0 0 1 16.2,11.8 A4.4,4.4 0 0 1 16.4,20.5 Z";

        public static FrameworkElement Dibujar(string que, double t)
        {
            var c = new Canvas { Width = 24, Height = 24 };
            Action<UIElement> p = x => c.Children.Add(x);
            if (que == "sol") { p(T("M12,2 V4 M12,20 V22 M2,12 H4 M20,12 H22 M4.9,4.9 L6.3,6.3 M17.7,17.7 L19.1,19.1 M4.9,19.1 L6.3,17.7 M17.7,6.3 L19.1,4.9", null, Sol, 1.9)); p(T("M12,7 A5,5 0 1 1 11.99,7 Z", Sol, null, 0)); }
            else if (que == "luna") p(T("M14.5,3.2 A9,9 0 1 0 20.8,14.6 A7.4,7.4 0 0 1 14.5,3.2 Z", Luna, null, 0));
            else if (que == "parcial") { p(T("M16,3 A4.6,4.6 0 1 1 15.99,3 Z M16,0.4 V1 M23,7.6 H22.6 M21.2,2.4 L20.8,2.8 M10.8,2.4 L11.2,2.8", Sol, Sol, 1.4)); p(T(Baja, Nube, null, 0)); }
            else if (que == "nochenube") { p(T("M17,1.8 A6,6 0 1 0 22.6,9.6 A4.9,4.9 0 0 1 17,1.8 Z", Luna, null, 0)); p(T(Baja, Nube, null, 0)); }
            else if (que == "nube") p(T("M7,19 A4.2,4.2 0 0 1 7,10.6 A5.6,5.6 0 0 1 17.6,9.8 A4.7,4.7 0 0 1 17.6,19 Z", Nube, null, 0));
            else if (que == "niebla") p(T("M5,6 H19 M3,10 H16 M8,14 H21 M5,18 H17", null, Gris, 2));
            else
            {
                if (que == "lluvia") p(T("M8,18 L7,21 M12.4,18 L11.4,21 M16.8,18 L15.8,21", null, Agua, 1.8));
                if (que == "nieve") p(T("M7.6,18.6 V18.7 M12,21 V21.1 M16.4,18.6 V18.7", null, Brushes.White, 2.6));
                if (que == "tormenta") p(T("M8.2,18 L7.4,20.4 M17,18 L16.2,20.4", null, Agua, 1.6));
                p(T(Alta, Nube, null, 0));
                if (que == "tormenta") p(T("M13.4,12.6 L9.8,18 H12.6 L11.2,22.8 L15.8,16.6 H13 L15,12.6 Z", Rayo, null, 0));
            }
            return new Viewbox { Width = t, Height = t, Child = c };
        }
    }
}
