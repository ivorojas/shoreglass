using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Shoreglass
{
    // Barrita para arrastrar, de 0 a 100. La rueda la mueve de a 2.
    class Deslizador : Grid
    {
        readonly Rectangle lleno = new Rectangle { Height = 6, RadiusX = 3, RadiusY = 3, HorizontalAlignment = HorizontalAlignment.Left, Fill = new SolidColorBrush(Ui.Azul) };
        readonly Ellipse perilla = new Ellipse { Width = 18, Height = 18, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left };
        int valor;
        public int Desde = 0, Hasta = 100;         // no todos los monitores van de 0 a 100
        int marca = -1;                            // una rayita en un valor especial. -1: sin marca
        readonly Rectangle raya = new Rectangle { Width = 3, Height = 28, RadiusX = 1.5, RadiusY = 1.5, Fill = Ui.Blanco(220), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        public int Marca { get { return marca; } set { marca = value; Dibujar(); } }
        public Action<int> Mueve;
        public Action Suelta;            // terminaste de moverlo con el mouse

        public Deslizador()
        {
            Height = 28; Background = Brushes.Transparent; Cursor = Cursors.Hand; Margin = new Thickness(10, 0, 4, 0);
            Children.Add(new Rectangle { Height = 6, RadiusX = 3, RadiusY = 3, Fill = Ui.Blanco(60) });
            Children.Add(lleno); Children.Add(raya); Children.Add(perilla);
            MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { CaptureMouse(); Arrastrar(e.GetPosition(this).X); };
            MouseMove += delegate(object o, MouseEventArgs e) { if (IsMouseCaptured) Arrastrar(e.GetPosition(this).X); };
            MouseLeftButtonUp += delegate { bool era = IsMouseCaptured; ReleaseMouseCapture(); if (era && Suelta != null) Ui.Probar(Suelta); };
            SizeChanged += delegate { Dibujar(); };
        }

        public int Valor { get { return valor; } set { valor = Math.Max(Desde, Math.Min(Hasta, value)); Dibujar(); } }

        internal void Arrastrar(double x)
        {
            double ancho = Math.Max(1, ActualWidth - 18);
            int v = (int)Math.Round(Desde + Math.Max(0, Math.Min(1, (x - 9) / ancho)) * (Hasta - Desde));
            if (marca >= 0 && Math.Abs(x - 9 - Lugar_(marca)) < 5) v = marca;          // cerca de la rayita, se queda en ella
            if (v == valor) return;
            Valor = v;
            Ui.Probar(delegate { Mueve(v); });
        }

        double Lugar_(int v) { return Math.Max(0, (v - Desde) / (double)Math.Max(1, Hasta - Desde)) * Math.Max(0, ActualWidth - 18); }

        void Dibujar()
        {
            double x = Lugar_(valor);
            raya.Visibility = marca >= Desde && marca <= Hasta ? Visibility.Visible : Visibility.Collapsed;
            raya.Margin = new Thickness(Lugar_(marca) + 7.5, 0, 0, 0);
            perilla.Margin = new Thickness(x, 0, 0, 0);
            lleno.Width = x + 9;
        }
    }

    // Interruptor de prendido y apagado.
    class Interruptor : Border
    {
        readonly Ellipse bola = new Ellipse { Width = 16, Height = 16, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 0, 0, 0) };
        readonly TranslateTransform corre = new TranslateTransform();
        bool prendido;

        public Interruptor(Action<bool> toca)
        {
            Width = 44; Height = 24; CornerRadius = new CornerRadius(12); Cursor = Cursors.Hand; VerticalAlignment = VerticalAlignment.Center;
            bola.RenderTransform = corre;
            Child = bola;
            Background = Ui.Blanco(60);
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Ui.Probar(delegate { toca(!prendido); }); };
        }

        public bool Prendido
        {
            get { return prendido; }
            set
            {
                if (value == prendido) return;
                prendido = value;
                Background = value ? new SolidColorBrush(Ui.Azul) : Ui.Blanco(60);
                corre.BeginAnimation(TranslateTransform.XProperty, Ui.Suave(value ? 0 : 20, value ? 20 : 0, IsVisible ? 140 : 0));
            }
        }
    }

    // Se desplaza solo si hace falta: si entra todo, la rueda queda libre para el volumen.
    class Rollo : ScrollViewer
    {
        public Rollo(UIElement adentro) { Content = adentro; VerticalScrollBarVisibility = ScrollBarVisibility.Auto; Focusable = false; }
        protected override void OnMouseWheel(MouseWheelEventArgs e) { if (ScrollableHeight > 2) base.OnMouseWheel(e); }
    }

    // ---------- música, sonido, brillo, red y Bluetooth ----------
    public class PanelSonido : Panel_
    {
        static Geometry G(string s) { var g = Geometry.Parse(s); g.Freeze(); return g; }

        // En un cuadro de 18 x 18, como los demás.
        static readonly Geometry
            Microfono = G("M9,1.8 A2.6,2.6 0 0 1 11.6,4.4 V8.2 A2.6,2.6 0 0 1 6.4,8.2 V4.4 A2.6,2.6 0 0 1 9,1.8 Z M3.8,8.4 A5.2,5.2 0 0 0 14.2,8.4 M9,13.6 V16.2 M6.3,16.2 H11.7"),
            MicMudo = G("M9,1.8 A2.6,2.6 0 0 1 11.6,4.4 V8.2 A2.6,2.6 0 0 1 6.4,8.2 V4.4 A2.6,2.6 0 0 1 9,1.8 Z M3.8,8.4 A5.2,5.2 0 0 0 14.2,8.4 M9,13.6 V16.2 M6.3,16.2 H11.7 M2.5,2 L15.5,15.5"),
            Sol = G("M9,5.6 A3.4,3.4 0 1 1 8.99,5.6 M9,1.2 V2.6 M9,15.4 V16.8 M1.2,9 H2.6 M15.4,9 H16.8 M3.5,3.5 L4.5,4.5 M13.5,13.5 L14.5,14.5 M14.5,3.5 L13.5,4.5 M4.5,13.5 L3.5,14.5"),
            Candado = G("M4,8.2 H14 V15.5 H4 Z M6,8.2 V5.6 A3,3 0 0 1 12,5.6 V8.2"),
            Teclado = G("M1.5,4.5 H16.5 V13.5 H1.5 Z M4.4,7.4 H4.5 M7.4,7.4 H7.5 M10.5,7.4 H10.6 M13.5,7.4 H13.6 M5.5,10.7 H12.5"),
            Raton = G("M9,1.8 A4.4,4.4 0 0 1 13.4,6.2 V11.8 A4.4,4.4 0 0 1 4.6,11.8 V6.2 A4.4,4.4 0 0 1 9,1.8 Z M9,4.8 V7.4"),
            Auricular = G("M2.5,12 V9 A6.5,6.5 0 0 1 15.5,9 V12 M2.5,10.4 H5 V15 H2.5 Z M13,10.4 H15.5 V15 H13 Z"),
            Celular = G("M5,1.8 H13 V16.2 H5 Z M8.2,13.6 H9.8"),
            Joystick = G("M5.5,5 H12.5 A4,4 0 0 1 16.5,9.5 C16.5,13.5 14,14.5 12,11.5 H6 C4,14.5 1.5,13.5 1.5,9.5 A4,4 0 0 1 5.5,5 Z M5.8,7 V9.6 M4.5,8.3 H7.1 M11.8,8.3 H11.9"),
            Escudo = G("M9,1.8 L15,4 V8.5 C15,12.5 12.5,15 9,16.4 C5.5,15 3,12.5 3,8.5 V4 Z"),
            Nota = G("M6.5,13.5 V3.8 L14.5,2.2 V11.8 M6.5,13.5 A2.3,2.3 0 1 1 6.49,13.4 M14.5,11.8 A2.3,2.3 0 1 1 14.49,11.7"),
            Triangulo = G("M5.5,3 L15,9 5.5,15 Z"), Barras = G("M5.5,3.5 H6.5 V14.5 H5.5 Z M11.5,3.5 H12.5 V14.5 H11.5 Z"),
            Atras = G("M14.5,3.5 L6.5,9 14.5,14.5 Z M4,3.5 V14.5"), Adelante = G("M3.5,3.5 L11.5,9 3.5,14.5 Z M14,3.5 V14.5"),
            Mezcla = G("M4,2 V6 M4,9.6 V16 M9,2 V9.4 M9,13 V16 M14,2 V4.4 M14,8 V16 M5.8,7.8 A1.8,1.8 0 1 1 5.79,7.7 M10.8,11.2 A1.8,1.8 0 1 1 10.79,11.1 M15.8,6.2 A1.8,1.8 0 1 1 15.79,6.1"),
            Onda1 = G("M7,13.7 A3,3 0 0 1 11,13.7"), Onda2 = G("M4,10.4 A7.2,7.2 0 0 1 14,10.4"), Onda3 = G("M1,7 A11.5,11.5 0 0 1 17,7");

        const double AltoPila = 50, AltoAhorro = 42, AltoBrillo = 50, Renglon = 40, Tarjeta = 98, Resto = 16 + 40 + 42 + 26 + 21 + 120 + 16;

        readonly Pantalla pantalla;
        readonly double alto;
        readonly Grid escena = new Grid { ClipToBounds = true };
        readonly Rollo principal;
        FrameworkElement pagina;
        Action alDia;                       // pone al día la página abierta

        readonly Border musica = new Border { Height = Tarjeta - 10, Margin = new Thickness(0, 0, 0, 10), CornerRadius = new CornerRadius(14), Background = Ui.Blanco(20), Padding = new Thickness(10) };
        readonly TextBlock numero = Ui.Texto("", 14, true), numeroBrillo = Ui.Texto("", 14, true), nombreMic = Ui.Texto("", 13.5, false);
        readonly TextBlock estadoRed = Ui.Texto("", 11.5, false, 175), estadoAzul = Ui.Texto("", 11.5, false, 175), estadoLuna = Ui.Texto("", 11.5, false, 175);
        readonly Border parlante, mic, circuloRed = Circulo(), circuloAzul = Circulo(), circuloLuna = Circulo();
        readonly Deslizador volumen = new Deslizador(), brillo = new Deslizador();
        readonly DockPanel filaMic = new DockPanel { Height = 38, Margin = new Thickness(0, 4, 0, 0) }, filaBrillo = new DockPanel { Height = AltoBrillo };
        readonly TextBlock cualBrillo = Ui.Texto("", 12.5, false, 200);
        readonly StackPanel salidas = new StackPanel();
        readonly Rollo rolloSalidas;
        readonly StackPanel muestra = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 8, 0) };
        string muestraDe;
        readonly DispatcherTimer mirarApps = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };        // solo con la página de las apps abierta
        readonly TextBlock modo = Ui.Texto("", 12.5, false, 200);        // el modo de energía puesto
        FrameworkElement deEnergia;
        Interruptor llaveAhorro;            // null: no hay batería, o Windows no dice si está prendido
        DateTime tocado = DateTime.MinValue;
        readonly string pilaDicha;          // lo que dice de la batería. Si cambió, se arma de nuevo
        static string Pila(Energia.Estado e) { return e == null ? "" : e.Porciento + e.Detalle; }
        int dibujado = -2;
        string listaSalidas;
        Tema tema;
        bool cerrado, conWifi;

        // El toque va solo con clics tuyos en este panel, nunca con el teclado ni la rueda.
        static void Oir() { if (Sonido.Volumen > 0) Timbre.Sonar(); }

        static bool HayMic { get { var l = Sonido.Microfonos; return l != null && l.Count > 0; } }

        static double AltoSalidas(int n) { return n > 4 ? 4.5 * Renglon : Math.Max(1, n) * Renglon; }

        static double Alto(Pantalla p)
        {
            var l = Sonido.Parlantes;           // null: recién arranca
            return Resto + AltoSalidas(l == null ? 1 : l.Count) + (Musica.Actual != null ? Tarjeta : 0) + (HayMic ? 42 : 0) + (Energia.Leer() != null ? AltoPila : 0) + (HayAhorro ? AltoAhorro : 0) + (Brillo.Valor(p) >= 0 ? AltoBrillo : 0);
        }

        // Se llama una vez al arrancar la barra. Todo pasa en otro hilo.
        public static void Empezar()
        {
            System.Threading.Tasks.Task.Delay(1500).ContinueWith(delegate { Ui.Probar(delegate { Sonido.Empezar(); Redes.Empezar(); Musica.Empezar(); Bluetooth.Empezar(); Energia.EscucharAhorro(); }); });
        }

        public PanelSonido(Pantalla p, double cx, double piso) : this(p, cx, piso, Alto(p)) { }

        PanelSonido(Pantalla p, double cx, double piso, double al) : base(p, cx, piso, 360, al, false)
        {
            pantalla = p; alto = al;
            var s = new StackPanel { Margin = new Thickness(18, 16, 18, 13) };
            s.Children.Add(musica);

            parlante = Ui.Boton(null, delegate { Sonido.Silencio(); Sonido.Despues(Oir); });
            volumen.Suelta = delegate { Sonido.Despues(Oir); };
            volumen.Mueve = delegate(int v) { Sonido.Poner(v); Sonido.Volumen = v; LeerVolumen(); };
            s.Children.Add(FilaDe(parlante, volumen, numero));

            var cadaApp = new DockPanel { Margin = new Thickness(6, 0, 9, 0) };
            var perillas = Ui.Dibujo(Mezcla, 20);
            perillas.Margin = new Thickness(1, 0, 17, 0);
            var seguir = Ui.Dibujo(Dibujos.Derecha, 14, Ui.Blanco(170));
            DockPanel.SetDock(perillas, Dock.Left); DockPanel.SetDock(seguir, Dock.Right); DockPanel.SetDock(muestra, Dock.Right);
            cadaApp.Children.Add(perillas); cadaApp.Children.Add(seguir); cadaApp.Children.Add(muestra);
            cadaApp.Children.Add(Ui.Texto(Tr.E("Volumen de cada app", "Volume per app"), 13.5, false));
            var irApps = Ui.Boton(cadaApp, delegate { Ir(PaginaApps()); });
            irApps.Height = 38; irApps.Margin = new Thickness(0, 0, 0, 4);
            s.Children.Add(irApps);

            // En las notebooks, cuánto queda.
            var pila = Energia.Leer(); pilaDicha = Pila(pila);
            if (pila != null)
            {
                var fb = new DockPanel { Margin = new Thickness(7, 0, 9, 0) };
                var ib = Ui.Dibujo(Dibujos.Pila, 21); ib.Margin = new Thickness(0, 0, 17, 0);
                modo.Margin = new Thickness(8, 0, 0, 1);
                var sb = Ui.Dibujo(Dibujos.Derecha, 14, Ui.Blanco(170)); sb.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(ib, Dock.Left); DockPanel.SetDock(sb, Dock.Right); DockPanel.SetDock(modo, Dock.Right);
                fb.Children.Add(ib); fb.Children.Add(sb); fb.Children.Add(modo); fb.Children.Add(DosLineas(Ui.Texto(Tr.E("Batería ", "Battery ") + pila.Porciento + " %", 13.5, false), Ui.Texto(pila.Detalle, 12, false, 175), 0));
                // Donde Windows no deja cambiar el modo, queda el acceso a su Configuración.
                var irPila = Ui.Boton(fb, delegate { if (Modo() == Energia.NoSePuede) Afuera("ms-settings:batterysaver"); else Ir(deEnergia = PaginaEnergia()); });
                irPila.Height = AltoPila - 4; irPila.Margin = new Thickness(0, 0, 0, 4);
                s.Children.Add(irPila);
                if (HayAhorro)
                {
                    var fa = new DockPanel { Margin = new Thickness(7, 0, 6, 0) };
                    var ia = Ui.Dibujo(Dibujos.Hoja, 20); ia.Margin = new Thickness(1, 0, 17, 0);
                    llaveAhorro = new Interruptor(delegate { }) { IsHitTestVisible = false };           // toca toda la fila
                    DockPanel.SetDock(ia, Dock.Left); DockPanel.SetDock(llaveAhorro, Dock.Right);
                    fa.Children.Add(ia); fa.Children.Add(llaveAhorro); fa.Children.Add(Ui.Texto(Tr.E("Ahorro de energía", "Energy saver"), 13.5, false));
                    var tocaAhorro = Ui.Boton(fa, delegate { Ahorrar(!llaveAhorro.Prendido); });
                    tocaAhorro.Height = AltoAhorro - 4; tocaAhorro.Margin = new Thickness(0, 0, 0, 4);
                    s.Children.Add(tocaAhorro);
                }
            }

            filaBrillo.Children.Clear();
            // Tocar el sol lo vuelve al valor por defecto.
            var sol = Ui.Boton(Ui.Dibujo(Sol, 21), delegate
            {
                int v = Brillo.PorDefecto(pantalla);
                if (v < 0 || v == brillo.Valor) return;
                brillo.Valor = v; brillo.Mueve(v);
            });
            sol.Width = sol.Height = 34; sol.VerticalAlignment = VerticalAlignment.Center; sol.ToolTip = Tr.E("Brillo", "Brightness");
            sol.ToolTipOpening += delegate { int v = Brillo.PorDefecto(pantalla); sol.ToolTip = v < 0 ? Tr.E("Brillo del monitor, el mismo que cambian sus botones", "Monitor brightness, the same one its buttons change") : Tr.E("Volver al valor por defecto: ", "Back to the default: ") + v; };
            brillo.Mueve = delegate(int v) { Brillo.Poner(pantalla, v); numeroBrillo.Text = v.ToString(); };
            var arribaB = new DockPanel { Height = 18, Margin = new Thickness(10, 0, 6, 0) };
            DockPanel.SetDock(numeroBrillo, Dock.Right);
            arribaB.Children.Add(numeroBrillo); arribaB.Children.Add(cualBrillo);
            var pilaB = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            pilaB.Children.Add(arribaB); pilaB.Children.Add(brillo);
            DockPanel.SetDock(sol, Dock.Left);
            filaBrillo.Children.Add(sol); filaBrillo.Children.Add(pilaB);
            filaBrillo.Background = Brushes.Transparent;
            filaBrillo.MouseWheel += delegate(object o, MouseWheelEventArgs e)
            {
                e.Handled = true;
                int paso = Math.Max(1, (brillo.Hasta - brillo.Desde) / 20), v = Math.Max(brillo.Desde, Math.Min(brillo.Hasta, brillo.Valor + (e.Delta > 0 ? paso : -paso)));
                if (v == brillo.Valor) return;
                brillo.Valor = v; brillo.Mueve(v);
            };
            s.Children.Add(filaBrillo);

            var t = Ui.Texto(Tr.E("Escuchar por", "Listen on"), 12.5, false, 170);
            t.Height = 18; t.Margin = new Thickness(6, 5, 0, 3);
            s.Children.Add(t);
            rolloSalidas = new Rollo(salidas);
            s.Children.Add(rolloSalidas);

            mic = Ui.Boton(null, delegate { Sonido.SilenciarMic(!Sonido.MicMudo); });
            mic.Width = mic.Height = 34;
            DockPanel.SetDock(mic, Dock.Left);
            var elegir = new DockPanel { Margin = new Thickness(10, 0, 9, 0) };
            var ver = Ui.Dibujo(Dibujos.Derecha, 14, Ui.Blanco(170));
            DockPanel.SetDock(ver, Dock.Right);
            elegir.Children.Add(ver); elegir.Children.Add(nombreMic);
            filaMic.Children.Add(mic);
            filaMic.Children.Add(Ui.Boton(elegir, delegate { Ir(PaginaMicrofono()); }));
            s.Children.Add(filaMic);

            s.Children.Add(new Rectangle { Height = 1, Fill = Ui.Blanco(34), Margin = new Thickness(2, 10, 2, 10) });
            var g = new UniformGrid { Rows = 2, Columns = 2, Height = 120, Margin = new Thickness(-4, 0, -4, 0) };
            g.Children.Add(Grande(circuloRed, Tr.E("Red", "Network"), estadoRed, true, delegate { Ir(PaginaRed()); }));
            g.Children.Add(Grande(circuloAzul, "Bluetooth", estadoAzul, true, delegate { Ir(PaginaBluetooth()); }));
            g.Children.Add(Grande(circuloLuna, Tr.E("Luz nocturna", "Night light"), estadoLuna, false, delegate { Afuera("ms-settings:nightlight"); }));
            var tuerca = Circulo();
            Pintar(tuerca, Dibujos.Tuerca, false);
            g.Children.Add(Grande(tuerca, Tr.E("Configuración", "Settings"), Ui.Texto(Tr.E("De Windows", "From Windows"), 11.5, false, 175), false, delegate { Afuera("ms-settings:"); }));
            s.Children.Add(g);
            Pintar(circuloAzul, Dibujos.Azul, false);
            LeerLuna();

            principal = new Rollo(s) { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
            escena.Children.Add(principal);
            Poner(escena);
            LeerTodo();

            MouseWheel += delegate(object o, MouseWheelEventArgs e) { if (pagina != null) return; Sonido.Mover(e.Delta > 0 ? 2 : -2); };

            int pedido = 0;
            Action aviso = delegate
            {
                if (System.Threading.Interlocked.Exchange(ref pedido, 1) == 1) return;          // varios avisos juntos, una sola pasada
                Dispatcher.BeginInvoke((Action)delegate { pedido = 0; if (!cerrado) Ui.Probar(LeerTodo); }, DispatcherPriority.Background);
            };
            bool puesto = false; cerrado = true;
            mirarApps.Tick += delegate { Sonido.RefrescarApps(); };
            AlAbrir += delegate
            {
                if (puesto) return;
                puesto = true; cerrado = false;
                Registro.Medir("sonido: luz nocturna", LeerLuna, 4); Registro.Medir("sonido: leer todo", LeerTodo, 4);
                Apps.IconoListo += aviso; Energia.Cambio += aviso;
                Sonido.Cambio += aviso; Musica.Cambio += aviso; Brillo.Cambio += aviso; Redes.Cambio += aviso; Wifi.Cambio += aviso;
                Bluetooth.Cambio += aviso; Antena.Bluetooth.Cambio += aviso; Antena.Wifi.Cambio += aviso;
                // Se muestra lo que ya se sabía y, mientras, se vuelve a mirar por las dudas.
                Registro.Medir("sonido: refrescar sonido", Sonido.Refrescar, 4); Registro.Medir("sonido: refrescar apps", Sonido.RefrescarApps, 4); Registro.Medir("sonido: redes", Redes.Refrescar, 4); Registro.Medir("sonido: bluetooth", delegate { Bluetooth.Mirar(true); }, 4); Registro.Medir("sonido: brillo", delegate { Brillo.Preparar(new[] { pantalla }); }, 4);
            };
            AlCerrar += delegate
            {
                cerrado = true;
                mirarApps.Stop(); Apps.IconoListo -= aviso; Energia.Cambio -= aviso;
                Sonido.Cambio -= aviso; Musica.Cambio -= aviso; Brillo.Cambio -= aviso; Redes.Cambio -= aviso; Wifi.Cambio -= aviso;
                Bluetooth.Cambio -= aviso; Antena.Bluetooth.Cambio -= aviso; Antena.Wifi.Cambio -= aviso;
                DejarWifi();
                if (puesto) Bluetooth.Mirar(false);
                puesto = false;
                DePrincipio();
            };
        }

        void Afuera(string donde) { Abrir(donde); Close(); }

        void LeerLuna()
        {
            bool? luna = LuzNocturna.Prendida();
            estadoLuna.Text = luna == null ? Tr.E("Ajustar", "Adjust") : luna.Value ? Tr.E("Prendida", "On") : Tr.E("Apagada", "Off");
            Pintar(circuloLuna, Dibujos.Luna, luna == true);
        }

        protected override bool PuedeCambiar { get { return pagina == null; } }           // en otra página sigue tranquilo hasta que vuelvas
        protected override void CadaSegundo() { LeerLuna(); LeerModo(); if (pagina != null && pagina == deEnergia) alDia(); }                            // de esto Windows no avisa
        protected override bool DelMismoTamanio { get { return Alto(pantalla) == alto && Pila(Energia.Leer()) == pilaDicha; } }
        internal static Action<string> Abrir = Apps.Abrir;

        // ---------- piezas ----------

        static Border Circulo() { return new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), VerticalAlignment = VerticalAlignment.Center }; }

        static void Pintar(Border c, Geometry g, bool prendido)
        {
            var clave = Tuple.Create(g, prendido);
            if (clave.Equals(c.Tag)) return;
            c.Tag = clave;
            c.Background = prendido ? new SolidColorBrush(Ui.Azul) : Ui.Blanco(38);
            c.Child = Ui.Dibujo(g, 18);
        }

        static DockPanel FilaDe(FrameworkElement icono, Deslizador d, TextBlock n)
        {
            var f = new DockPanel { Height = Renglon };
            icono.Width = icono.Height = 34;
            Llenar(f, icono, d, n);
            return f;
        }

        static void Llenar(DockPanel f, FrameworkElement icono, Deslizador d, TextBlock n)
        {
            n.Width = 36; n.TextAlignment = TextAlignment.Right; n.Margin = new Thickness(0, 0, 6, 0);
            DockPanel.SetDock(icono, Dock.Left); DockPanel.SetDock(n, Dock.Right);
            f.Children.Add(icono); f.Children.Add(n); f.Children.Add(d);
        }

        static UIElement Grande(Border circulo, string titulo, TextBlock estado, bool sigue, Action a)
        {
            var d = new DockPanel { Margin = new Thickness(10, 0, 8, 0) };
            DockPanel.SetDock(circulo, Dock.Left);
            d.Children.Add(circulo);
            if (sigue)
            {
                var f = Ui.Dibujo(Dibujos.Derecha, 13, Ui.Blanco(150));
                DockPanel.SetDock(f, Dock.Right);
                d.Children.Add(f);
            }
            d.Children.Add(DosLineas(Ui.Texto(titulo, 13, true), estado, 9));
            var b = Ui.Boton(d, a, null, 20, 14);
            b.Margin = new Thickness(4, 0, 4, 8);
            return b;
        }

        static StackPanel DosLineas(TextBlock a, TextBlock b, double izq)
        {
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(izq, 0, 4, 1) };
            s.Children.Add(a); s.Children.Add(b);
            return s;
        }

        static TextBlock Nota_(string t)
        {
            return new TextBlock { Text = t, Foreground = Ui.Blanco(175), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 8, 8, 8) };
        }

        // ---------- página principal ----------

        void LeerTodo()
        {
            LeerMusica(); LeerVolumen(); LeerMuestra(); LeerBrillo(); LeerSalidas(); LeerMic(); LeerBotones(); LeerModo();
            // Si algo aparece con el panel abierto, la lista de salidas cede lugar. Si ni así entra, queda para la próxima vez que se abra.
            double libre = alto - Resto - (pilaDicha != "" ? AltoPila : 0) - (llaveAhorro != null ? AltoAhorro : 0);
            foreach (var f in new[] { Tuple.Create((FrameworkElement)filaMic, 42.0), Tuple.Create((FrameworkElement)filaBrillo, AltoBrillo), Tuple.Create((FrameworkElement)musica, Tarjeta) })
            {
                if (f.Item1.Visibility != Visibility.Visible) continue;
                if (libre - f.Item2 < Renglon) f.Item1.Visibility = Visibility.Collapsed; else libre -= f.Item2;
            }
            rolloSalidas.MaxHeight = libre;
            if (alDia != null) alDia();
        }

        void LeerMusica()
        {
            var t = Musica.Actual;
            musica.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
            if (t == tema) return;
            tema = t;
            if (t == null) { musica.Child = null; return; }

            var d = new DockPanel();
            var tapa = new Grid { Width = 68, Height = 68, Clip = new RectangleGeometry(new Rect(0, 0, 68, 68), 10, 10) };
            tapa.Children.Add(new Rectangle { Fill = Ui.Blanco(26) });
            if (t.Tapa == null) tapa.Children.Add(Ui.Dibujo(Nota, 28, Ui.Blanco(150)));
            else tapa.Children.Add(Ui.Imagen(t.Tapa, Math.Min(68, 68.0 * t.Tapa.PixelWidth / Pixeles(68))));        // las chicas, a su tamaño real
            DockPanel.SetDock(tapa, Dock.Left);
            d.Children.Add(tapa);

            var s = new StackPanel { Margin = new Thickness(12, 0, 2, 0) };
            var titulo = Ui.Texto(t.Titulo, 14, true); titulo.Height = 20;
            var artista = Ui.Texto(t.Artista, 12.5, false, 180); artista.Height = 17;
            if (t.Titulo.Length > 26) titulo.ToolTip = Ui.Corto(t.Titulo, 200);
            if (t.Artista.Length > 32) artista.ToolTip = Ui.Corto(t.Artista, 200);
            s.Children.Add(titulo); s.Children.Add(artista);
            var b = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-7, 1, 0, 0) };
            b.Children.Add(Mando(Atras, t.Anterior, Tr.E("Anterior", "Previous"), Musica.Anterior));
            b.Children.Add(Mando(t.Sonando ? Barras : Triangulo, t.Pausa, t.Sonando ? Tr.E("Pausar", "Pause") : Tr.E("Seguir", "Resume"), Musica.Pausa));
            b.Children.Add(Mando(Adelante, t.Siguiente, Tr.E("Siguiente", "Next"), Musica.Siguiente));
            s.Children.Add(b);
            d.Children.Add(s);
            musica.Child = d;
        }

        static UIElement Mando(Geometry g, bool sirve, string nombre, Action a)
        {
            var b = Ui.Boton(Relleno(g), a, null, 0, 15);
            b.Width = 38; b.Height = 30; b.Margin = new Thickness(0, 0, 4, 0); b.ToolTip = nombre;
            if (!sirve) { b.Opacity = 0.3; b.IsHitTestVisible = false; }
            return b;
        }

        static FrameworkElement Relleno(Geometry g)
        {
            var v = (Viewbox)Ui.Dibujo(g, 16);
            ((System.Windows.Shapes.Path)((Canvas)v.Child).Children[0]).Fill = Brushes.White;
            return v;
        }

        void LeerVolumen()
        {
            int v = Sonido.Volumen;
            if (v == dibujado) return;
            dibujado = v;
            if (!volumen.IsMouseCaptured) volumen.Valor = Math.Max(0, v);
            volumen.IsEnabled = v >= 0; volumen.Opacity = v < 0 ? 0.4 : 1;
            numero.Text = v < 0 ? "–" : v.ToString();
            parlante.Child = Ui.Dibujo(Dibujos.Parlante(v), 21);
            parlante.ToolTip = v == 0 ? Tr.E("Volver a escuchar", "Unmute") : Tr.E("Silenciar", "Mute");
        }

        void LeerBrillo()
        {
            int v = Brillo.Valor(pantalla);
            filaBrillo.Visibility = v < 0 ? Visibility.Collapsed : Visibility.Visible;
            if (v < 0 || brillo.IsMouseCaptured) return;
            brillo.Desde = Brillo.Minimo(pantalla); brillo.Hasta = Brillo.Tope(pantalla); brillo.Marca = Brillo.PorDefecto(pantalla);
            brillo.ToolTip = brillo.Marca < 0 ? null : Tr.E("La rayita es el valor por defecto: ", "The mark is the default: ") + brillo.Marca;
            cualBrillo.Text = Brillo.DeWindows(pantalla) ? Tr.E("Brillo de Windows", "Windows brightness") : Tr.E("Brillo del monitor", "Monitor brightness");
            brillo.Valor = v;
            numeroBrillo.Text = v.ToString();
        }

        void LeerSalidas()
        {
            var l = Sonido.Parlantes ?? new List<Salida>();
            string k = string.Join("\n", l.Select(x => x.Id + x.Nombre + x.Elegida));
            if (k == listaSalidas) return;
            listaSalidas = k;
            salidas.Children.Clear();
            Aparatos(salidas, l, delegate(string id)
            {
                Sonido.Elegir(id); Sonido.Despues(Oir);          // así escuchás enseguida por dónde sale
                foreach (var x in l) x.Elegida = x.Id == id;            // se marca ya, y enseguida se confirma con lo que diga Windows
                LeerSalidas();
            });
            if (l.Count == 0) salidas.Children.Add(Nota_(Tr.E("No hay parlantes ni auriculares conectados.", "No speakers or headphones connected.")));
        }

        static void Aparatos(Panel donde, List<Salida> l, Action<string> elegir)
        {
            foreach (var x in l)
            {
                var o = x;
                var d = new DockPanel { Margin = new Thickness(8, 0, 8, 0) };
                var tilde = Ui.Dibujo(Dibujos.Tilde, 17, new SolidColorBrush(Ui.Azul));
                tilde.Opacity = o.Elegida ? 1 : 0; tilde.Margin = new Thickness(0, 0, 10, 0);
                DockPanel.SetDock(tilde, Dock.Left);
                d.Children.Add(tilde); d.Children.Add(Ui.Texto(o.Nombre ?? "", 13.5, o.Elegida));
                var b = Ui.Boton(d, delegate { if (!o.Elegida) elegir(o.Id); }, null, (byte)(o.Elegida ? 22 : 0));
                b.Height = 38; b.Margin = new Thickness(0, 0, 0, 2);
                if (o.Nombre != null && o.Nombre.Length > 38) b.ToolTip = Ui.Corto(o.Nombre, 200);
                donde.Children.Add(b);
            }
        }

        bool? micDibujado;

        void LeerMic()
        {
            filaMic.Visibility = HayMic ? Visibility.Visible : Visibility.Collapsed;
            if (!HayMic) return;
            bool m = Sonido.MicMudo;
            var e = Sonido.Microfonos.FirstOrDefault(x => x.Elegida);
            nombreMic.Text = m ? Tr.E("Micrófono silenciado", "Microphone muted") : e == null ? Tr.E("Elegí un micrófono", "Choose a microphone") : Ui.UnaLinea(e.Nombre ?? "");
            nombreMic.Foreground = Ui.Blanco((byte)(m ? 170 : 255));
            if (micDibujado == m) return;
            micDibujado = m;
            mic.Child = Ui.Dibujo(m ? MicMudo : Microfono, 21);
            mic.ToolTip = m ? Tr.E("Volver a usar el micrófono", "Unmute the microphone") : Tr.E("Silenciar el micrófono", "Mute the microphone");
        }

        void LeerBotones()
        {
            var r = Redes.Lista;
            var c = r == null ? null : r.FirstOrDefault(x => x.Tipo != 3) ?? r.FirstOrDefault();
            var w = Wifi.Cercanas.FirstOrDefault(x => x.Conectada);
            estadoRed.Text = r == null ? "" : c == null ? Tr.E("Sin conexión", "No connection") : c.Tipo == 2 ? Tr.E("Por cable", "Wired") : c.Tipo == 3 ? "VPN" : w != null ? Ui.UnaLinea(w.Nombre) : "Wi-Fi";
            Pintar(circuloRed, c == null && r != null ? Dibujos.SinRed : c != null && c.Tipo == 2 ? Dibujos.Cable : Dibujos.Wifi, c != null);

            var a = Antena.Bluetooth;
            int n = Bluetooth.Conectados;
            estadoAzul.Text = !a.Sabe ? "" : !a.Hay ? Tr.E("No hay", "None") : !a.Prendida ? Tr.E("Apagado", "Off") : n == 0 ? Tr.E("Prendido", "On") : n == 1 ? Tr.E("1 conectado", "1 connected") : n + Tr.E(" conectados", " connected");
            Pintar(circuloAzul, Dibujos.Azul, a.Prendida);

        }

        // ---------- páginas de adentro ----------

        void Ir(FrameworkElement p)
        {
            FrameworkElement antes = pagina ?? principal;
            if (pagina != null) escena.Children.Remove(pagina);
            pagina = p;
            principal.Visibility = p == null ? Visibility.Visible : Visibility.Collapsed;
            if (p == null) { alDia = null; DejarPagina(); LeerTodo(); } else { escena.Children.Add(p); alDia(); }
            var llega = p ?? principal;
            var corre = new TranslateTransform();
            llega.RenderTransform = corre;
            corre.BeginAnimation(TranslateTransform.XProperty, Ui.Suave(p == null ? -26 : 26, 0, 170));
            llega.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 150));
        }

        void DejarPagina() { mirarApps.Stop(); DejarWifi(); }

        void DejarWifi() { if (!conWifi) return; conWifi = false; Wifi.Cerrar(); }

        internal void Volver() { Ir(null); }

        // Se cerró: la próxima vez abre en la página principal.
        void DePrincipio()
        {
            principal.ScrollToTop(); rolloSalidas.ScrollToTop();
            if (pagina == null) return;
            escena.Children.Remove(pagina); pagina = null; alDia = null;
            principal.Visibility = Visibility.Visible;
        }

        // Encabezado con flecha, cuerpo que se desplaza y un botón al pie.
        FrameworkElement Pagina(string titulo, UIElement derecha, UIElement cuerpo, string pie, string dondePie)
        {
            var d = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };
            var cab = new DockPanel { Height = 38, Margin = new Thickness(0, 0, 0, 8) };
            var volver = Ui.Boton(Ui.Dibujo(Dibujos.Izquierda, 18), Volver);
            volver.Width = volver.Height = 34; volver.ToolTip = Tr.E("Volver", "Back");
            DockPanel.SetDock(volver, Dock.Left);
            cab.Children.Add(volver);
            if (derecha != null) { DockPanel.SetDock(derecha, Dock.Right); cab.Children.Add(derecha); }
            var t = Ui.Texto(titulo, 15.5, true);
            t.Margin = new Thickness(8, 0, 8, 1);
            cab.Children.Add(t);
            DockPanel.SetDock(cab, Dock.Top);
            d.Children.Add(cab);
            var b = Accion(pie, delegate { Afuera(dondePie); }, 20);
            b.Margin = new Thickness(0, 10, 0, 0);
            DockPanel.SetDock(b, Dock.Bottom);
            d.Children.Add(b);
            d.Children.Add(new Rollo(cuerpo));
            return d;
        }

        static Border Accion(string t, Action a, byte fondo)
        {
            var x = Ui.Texto(t, 13, false);
            x.HorizontalAlignment = HorizontalAlignment.Center;
            var b = Ui.Boton(x, a, null, fondo);
            b.Height = 38;
            return b;
        }

        static TextBlock Rotulo(string t)
        {
            var x = Ui.Texto(t, 12.5, false, 170);
            x.Margin = new Thickness(6, 8, 0, 6);
            return x;
        }

        static DockPanel Ficha(FrameworkElement icono, string nombre, string estado, bool prendido, UIElement derecha)
        {
            var d = new DockPanel { Height = 48, Margin = new Thickness(8, 0, 8, 0) };
            DockPanel.SetDock(icono, Dock.Left);
            d.Children.Add(icono);
            if (derecha != null) { DockPanel.SetDock(derecha, Dock.Right); d.Children.Add(derecha); }
            var e = Ui.Texto(estado, 12, false, 165);
            if (prendido) e.Foreground = new SolidColorBrush(Color.FromRgb(122, 186, 255));
            d.Children.Add(DosLineas(Ui.Texto(nombre, 13.5, prendido), e, 12));
            if (nombre.Length > 34) d.ToolTip = Ui.Corto(nombre, 200);
            return d;
        }

        // ---------- volumen de cada app ----------

        ImageSource IconoDe(AppSonido a, double lado, out bool cargando)
        {
            cargando = false;
            return a.Programa == null ? null : Apps.IconoYa(a.Programa, Pixeles(lado), out cargando);
        }

        // En la fila de entrada, los íconos de las que están sonando.
        void LeerMuestra()
        {
            var l = (Sonido.PorApp ?? new List<AppSonido>()).Where(a => a.Suena && a.Programa != null).Take(4).ToList();
            bool carga;
            var ic = l.Select(a => IconoDe(a, 18, out carga)).ToList();
            string k = string.Join("\n", l.Select((a, i) => a.Clave + (ic[i] != null) + a.Mudo));
            if (k == muestraDe) return;
            muestraDe = k;
            muestra.Children.Clear();
            for (int i = 0; i < l.Count; i++)
            {
                if (ic[i] == null) continue;
                var im = Ui.Imagen(ic[i], 18);
                im.Margin = new Thickness(6, 0, 0, 0);
                muestra.Children.Add(im);
                im.BeginAnimation(OpacityProperty, Ui.Suave(0, l[i].Mudo ? 0.35 : 1, 160));
            }
        }

        // Un renglón por programa. Se queda en su lugar mientras la página está abierta, aunque cambie quién suena.
        class FilaApp
        {
            public AppSonido A;
            public DockPanel Fila;
            public Border Icono, Boca;
            public TextBlock Numero;
            public Deslizador Barra;
            public DateTime Tocada;
            public int Dibujado = -2, Previo = 50;      // Previo: a cuánto volver si estaba en cero
            public bool Yendo;
        }

        internal FrameworkElement PaginaApps()
        {
            var s = new StackPanel();
            var filas = new List<FilaApp>();
            TextBlock vacio = null;
            alDia = delegate
            {
                var l = Sonido.PorApp;
                if (l == null) return;
                foreach (var a in l)
                {
                    var f = filas.FirstOrDefault(x => !x.Yendo && x.A.Clave == a.Clave);
                    if (f == null)
                    {
                        f = NuevaFila(a);
                        filas.Add(f);
                        s.Children.Add(f.Fila);
                        f.Fila.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 170));
                    }
                    Mostrar(f, a);
                }
                foreach (var f in filas.Where(x => !x.Yendo && !l.Any(a => a.Clave == x.A.Clave)).ToList())
                {
                    var va = f;
                    va.Yendo = true; va.Fila.IsHitTestVisible = false;
                    var sale = Ui.Suave(1, 0, 150);
                    sale.Completed += delegate { s.Children.Remove(va.Fila); filas.Remove(va); };
                    va.Fila.BeginAnimation(OpacityProperty, sale);
                    va.Fila.BeginAnimation(HeightProperty, Ui.Suave(AltoFila, 0, 150));
                }
                bool nada = l.Count == 0;
                if (nada && vacio == null) s.Children.Add(vacio = Nota_(Tr.E("Ningún programa está usando el sonido. Aparecen acá apenas suenan.", "No program is using sound. They show up here as soon as they play.")));
                if (!nada && vacio != null) { s.Children.Remove(vacio); vacio = null; }
            };
            Sonido.RefrescarApps();
            mirarApps.Start();
            return Pagina(Tr.E("Volumen de cada app", "Volume per app"), null, s, Tr.E("Mezclador de Windows", "Windows mixer"), "ms-settings:apps-volume");
        }

        const double AltoFila = 58;

        FilaApp NuevaFila(AppSonido a)
        {
            var f = new FilaApp { A = a, Fila = new DockPanel { Height = AltoFila, Background = Brushes.Transparent }, Icono = new Border { Width = 28, Height = 28, Margin = new Thickness(6, 0, 4, 0) },
                Numero = Ui.Texto("", 13, true), Barra = new Deslizador { Margin = new Thickness(6, 0, 2, 0), Height = 24 } };
            f.Boca = Ui.Boton(null, delegate
            {
                bool m = !(f.A.Mudo || f.A.Nivel == 0);
                f.Tocada = DateTime.Now;
                if (!m && f.A.Nivel == 0) { f.Barra.Valor = f.A.Nivel = f.Previo; Sonido.VolumenDe(f.A.Clave, f.Previo); }
                else Sonido.Callar(f.A.Clave, m);
                f.A.Mudo = m;
                Pintar(f);
            });
            f.Boca.Width = f.Boca.Height = 34; f.Boca.VerticalAlignment = VerticalAlignment.Center;
            f.Barra.Mueve = delegate(int v)
            {
                f.Tocada = DateTime.Now; f.A.Nivel = v; if (v > 0) f.A.Mudo = false;
                Sonido.VolumenDe(f.A.Clave, v);
                Pintar(f);
            };
            f.Fila.MouseWheel += delegate(object o, MouseWheelEventArgs e)
            {
                if (!f.Barra.IsMouseOver) return;                // en el resto, la rueda mueve la lista
                e.Handled = true;
                int v = Math.Max(0, Math.Min(100, f.Barra.Valor + (e.Delta > 0 ? 2 : -2)));
                if (v != f.Barra.Valor) { f.Barra.Valor = v; f.Barra.Mueve(v); }
            };
            DockPanel.SetDock(f.Icono, Dock.Left); DockPanel.SetDock(f.Boca, Dock.Right);
            f.Fila.Children.Add(f.Icono); f.Fila.Children.Add(f.Boca);
            var arriba = new DockPanel { Margin = new Thickness(8, 0, 6, 0), Height = 18 };
            DockPanel.SetDock(f.Numero, Dock.Right);
            f.Numero.Margin = new Thickness(8, 0, 0, 0);
            arriba.Children.Add(f.Numero); arriba.Children.Add(Ui.Texto(a.Nombre, 13, false));
            if (a.Nombre.Length > 28) arriba.ToolTip = Ui.Corto(a.Nombre, 200);
            var medio = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            medio.Children.Add(arriba); medio.Children.Add(f.Barra);
            f.Fila.Children.Add(medio);
            if (a.Programa == null) f.Icono.Child = Ui.Dibujo(Dibujos.Parlante(100), 22);
            return f;
        }

        void Mostrar(FilaApp f, AppSonido a)
        {
            if (f.Icono.Child == null)
            {
                bool carga;
                var ic = IconoDe(a, 28, out carga);
                if (ic != null) { f.Icono.Child = Ui.Imagen(ic, 28); f.Icono.BeginAnimation(OpacityProperty, Ui.Suave(0, 1, 150)); }
                else if (!carga) f.Icono.Child = Ui.Dibujo(Nota, 22, Ui.Blanco(170));
            }
            // Lo que acabás de mover manda: Windows puede contestar todavía con el valor anterior.
            if (f.Barra.IsMouseCaptured || (DateTime.Now - f.Tocada).TotalMilliseconds < 700) return;
            f.A = a;
            f.Barra.Valor = a.Nivel;
            Pintar(f);
        }

        static void Pintar(FilaApp f)
        {
            int v = f.A.Mudo ? 0 : f.A.Nivel;
            if (v > 0) f.Previo = v;
            f.Numero.Text = v.ToString();
            f.Barra.Opacity = f.A.Mudo ? 0.45 : 1;
            int forma = v <= 0 ? 0 : v < 50 ? 1 : 2;
            if (forma == f.Dibujado) return;
            f.Dibujado = forma;
            f.Boca.Child = Ui.Dibujo(Dibujos.Parlante(v), 20);
            f.Boca.ToolTip = v == 0 ? Tr.E("Volver a escuchar", "Unmute") : Tr.E("Silenciar", "Mute");
        }

        internal FrameworkElement PaginaMicrofono()
        {
            var s = new StackPanel();
            string antes = null;
            var llave = new Interruptor(delegate(bool si) { Sonido.SilenciarMic(!si); });
            var nivel = new Deslizador();
            var cuanto = Ui.Texto("", 14, true);
            var dibujo = new Border { Child = Ui.Dibujo(Microfono, 21) };
            nivel.Mueve = delegate(int v) { Sonido.VolumenMic(v); cuanto.Text = v.ToString(); };
            var filaNivel = FilaDe(dibujo, nivel, cuanto);
            filaNivel.Background = Brushes.Transparent;
            filaNivel.MouseWheel += delegate(object o, MouseWheelEventArgs e)
            {
                e.Handled = true;
                int v = Math.Max(0, Math.Min(100, nivel.Valor + (e.Delta > 0 ? 2 : -2)));
                if (v != nivel.Valor) { nivel.Valor = v; nivel.Mueve(v); }
            };
            Interruptor seguro = null;
            seguro = new Interruptor(delegate(bool si) { Sonido.FijarMic(si); seguro.Prendido = si; });
            var filaSeguro = new DockPanel { Height = 50, Margin = new Thickness(8, 2, 6, 10) };
            DockPanel.SetDock(seguro, Dock.Right);
            filaSeguro.Children.Add(seguro);
            filaSeguro.Children.Add(DosLineas(Ui.Texto(Tr.E("Que no se mueva solo", "Keep this level"), 13.5, false), Ui.Texto(Tr.E("Si otra app lo baja, vuelve a este nivel", "If another app changes it, it goes back"), 12, false, 165), 0));
            var arribaMic = new StackPanel();
            arribaMic.Children.Add(filaNivel); arribaMic.Children.Add(filaSeguro);
            var todoMic = new StackPanel();
            todoMic.Children.Add(arribaMic); todoMic.Children.Add(s);
            alDia = delegate
            {
                var l = Sonido.Microfonos ?? new List<Salida>();
                llave.Prendido = !Sonido.MicMudo;
                llave.Visibility = l.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                int nm = Sonido.NivelMic;
                arribaMic.Visibility = l.Count > 0 && nm >= 0 ? Visibility.Visible : Visibility.Collapsed;
                if (!nivel.IsMouseCaptured && nm >= 0) { nivel.Valor = nm; cuanto.Text = nm.ToString(); }
                nivel.Opacity = Sonido.MicMudo ? 0.45 : 1;
                seguro.Prendido = Sonido.MicFijo;
                string k = string.Join("\n", l.Select(x => x.Id + x.Nombre + x.Elegida));
                if (k == antes) return;
                antes = k;
                s.Children.Clear();
                Aparatos(s, l, delegate(string id) { Sonido.Elegir(id); foreach (var x in l) x.Elegida = x.Id == id; LeerTodo(); });
                if (l.Count == 0) s.Children.Add(Nota_(Tr.E("No hay ningún micrófono conectado.", "No microphone connected.")));
            };
            return Pagina(Tr.E("Micrófono", "Microphone"), llave, todoMic, Tr.E("Más opciones de sonido", "More sound options"), "ms-settings:sound");
        }

        // ---------- modo de energía ----------

        static bool Enchufada { get { var e = Energia.Leer(); return e == null || e.Enchufada; } }
        static int Modo() { return Energia.LeerModo(Enchufada); }

        void LeerModo()
        {
            if (pilaDicha == "") return;
            modo.Text = Energia.Corto(Modo()); modo.Opacity = Energia.Ahorro == 1 ? 0.45 : 1;          // con el ahorro prendido, Windows no lo aplica
            // Recién tocado manda lo que elegiste: Windows tarda un instante en avisar. Después, siempre lo que diga Windows.
            if (llaveAhorro != null && (DateTime.Now - tocado).TotalMilliseconds > 1500) llaveAhorro.Prendido = Energia.Ahorro == 1;
        }

        static bool HayAhorro { get { return Energia.Ahorro >= 0 && Energia.Leer() != null; } }

        void Ahorrar(bool si)
        {
            if (!Energia.PonerAhorro(si)) { Afuera("ms-settings:batterysaver"); return; }
            tocado = DateTime.Now;
            if (llaveAhorro != null) llaveAhorro.Prendido = si;
        }

        internal FrameworkElement PaginaEnergia()
        {
            var s = new StackPanel();
            string antes = null;
            bool fallo = false;
            Action dibujar = null;
            dibujar = delegate
            {
                bool con = Enchufada;
                int n = Modo();
                bool ahorra = Energia.Ahorro == 1;
                string k = con + " " + n + fallo + ahorra;
                if (k == antes) return;
                antes = k;
                s.Children.Clear();
                if (ahorra)
                {
                    var aviso = new StackPanel();
                    aviso.Children.Add(new TextBlock { Text = Tr.E("Con el ahorro de energía prendido, Windows no aplica estos modos.", "While energy saver is on, Windows does not apply these modes."), FontSize = 13, Foreground = Ui.Blanco(215), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 10) });
                    aviso.Children.Add(Accion(Tr.E("Apagar el ahorro", "Turn energy saver off"), delegate { Ahorrar(false); }, 50));
                    s.Children.Add(new Border { Child = aviso, CornerRadius = new CornerRadius(14), Background = Ui.Blanco(22), Padding = new Thickness(12, 11, 12, 12) });
                }
                s.Children.Add(Rotulo(con ? Tr.E("Mientras está enchufada", "While plugged in") : Tr.E("Mientras usa la batería", "While on battery")));
                for (int i = 2; i >= 0; i--)
                {
                    int este = i;
                    bool si = i == n;
                    var d = new DockPanel { Margin = new Thickness(8, 0, 8, 0) };
                    var tilde = Ui.Dibujo(Dibujos.Tilde, 17, new SolidColorBrush(Ui.Azul));
                    tilde.Opacity = si ? 1 : 0;
                    DockPanel.SetDock(tilde, Dock.Left);
                    d.Children.Add(tilde); d.Children.Add(DosLineas(Ui.Texto(Energia.Largo(i), 13.5, si), Ui.Texto(Energia.Que(i), 12, false, 165), 10));
                    var b = Ui.Boton(d, delegate { fallo = !Energia.PonerModo(Enchufada, este); dibujar(); LeerModo(); }, null, (byte)(si ? 22 : 0));
                    b.Height = 52; b.Margin = new Thickness(0, 0, 0, 2);
                    s.Children.Add(b);
                }
                if (fallo) s.Children.Add(Nota_(Tr.E("Windows no dejó cambiarlo.", "Windows did not allow the change.")));
                s.Children.Add(Nota_(con ? Tr.E("Con la batería se usa otro, que se elige cuando está desenchufada.", "On battery it uses another one, which you choose while unplugged.") : Tr.E("Enchufada se usa otro, que se elige cuando está enchufada.", "Plugged in it uses another one, which you choose while plugged in.")));
            };
            alDia = dibujar;
            return Pagina(Tr.E("Modo de energía", "Power mode"), null, s, Tr.E("Más opciones de energía", "More power options"), "ms-settings:batterysaver");
        }

        internal FrameworkElement PaginaBluetooth()
        {
            var s = new StackPanel();
            bool confirmando = false;
            string antes = null;
            Action dibujar = null;
            var a = Antena.Bluetooth;
            var llave = new Interruptor(delegate(bool si)
            {
                a.Falla = null;
                if (si) { a.Poner(true); return; }
                confirmando = Bluetooth.Lista == null || Bluetooth.Conectados > 0;      // si no se sabe qué hay conectado, también se pregunta
                if (!confirmando) a.Poner(false);
                dibujar();
            });
            dibujar = delegate
            {
                llave.Visibility = a.Hay ? Visibility.Visible : Visibility.Collapsed;
                llave.Prendido = a.Prendida;
                if (!a.Prendida) confirmando = false;
                var l = Bluetooth.Lista;
                string k = confirmando + " " + a.Sabe + a.Hay + a.Prendida + a.Falla + (l == null ? "?" : string.Join("\n", l.Select(x => x.Direccion + x.Nombre + x.Conectado)));
                if (k == antes) return;
                antes = k;
                s.Children.Clear();
                if (a.Falla != null) s.Children.Add(Nota_(a.Falla));
                if (!a.Sabe) { s.Children.Add(Nota_(Tr.E("Mirando…", "Checking…"))); return; }
                if (!a.Hay) { s.Children.Add(Nota_(Tr.E("Esta PC no tiene Bluetooth, o está desconectado.", "This PC has no Bluetooth, or it is unplugged."))); return; }
                if (confirmando) { s.Children.Add(Confirmar(l, delegate { confirmando = false; a.Poner(false); dibujar(); }, delegate { confirmando = false; dibujar(); })); return; }
                if (!a.Prendida) s.Children.Add(Nota_(Tr.E("Bluetooth está apagado. Prendelo para usar tus aparatos.", "Bluetooth is off. Turn it on to use your devices.")));
                if (l == null) { s.Children.Add(Nota_(Tr.E("Mirando qué hay…", "Looking for devices…"))); return; }
                if (l.Count == 0) s.Children.Add(Nota_(Tr.E("Todavía no vinculaste ningún aparato.", "You have not paired any device yet.")));
                foreach (var x in l)
                {
                    bool si = x.Conectado && a.Prendida;
                    var c = Circulo();
                    Pintar(c, x.Clase == 1 ? Teclado : x.Clase == 2 ? Raton : x.Clase == 3 ? Auricular : x.Clase == 4 ? Celular : x.Clase == 5 ? Joystick : Dibujos.Azul, si);
                    var f = Ficha(c, x.Nombre, si ? Tr.E("Conectado", "Connected") : Tr.E("Sin conectar", "Not connected"), si, null);
                    if (!si) f.Opacity = 0.75;
                    s.Children.Add(f);
                }
            };
            alDia = dibujar;
            return Pagina("Bluetooth", llave, s, Tr.E("Agregar aparato", "Add device"), "ms-settings:bluetooth");
        }

        // Apagar Bluetooth puede dejarte sin teclado: antes se avisa.
        static UIElement Confirmar(List<Aparato> l, Action si, Action no)
        {
            var c = l == null ? new List<Aparato>() : l.Where(x => x.Conectado).ToList();
            var s = new StackPanel();
            s.Children.Add(new TextBlock { Text = Tr.E("¿Apagar Bluetooth?", "Turn Bluetooth off?"), FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
            string t = c.Count == 0 ? Tr.E("Se van a desconectar los aparatos que estés usando.", "The devices you are using will disconnect.") :
                Tr.E("Se ", "This will disconnect ") + (c.Count == 1 ? Tr.E("va a desconectar ", "") : Tr.E("van a desconectar ", "")) + string.Join(", ", c.Take(3).Select(x => Ui.Corto(x.Nombre, 26))) + (c.Count > 3 ? Tr.E(" y ", " and ") + (c.Count - 3) + Tr.E(" más", " more") : "") + ".";
            bool tec = c.Any(x => x.Clase == 1), rat = c.Any(x => x.Clase == 2);
            if (tec || rat) t += Tr.E(" Te quedás sin ", " You will lose ") + (tec && rat ? Tr.E("teclado y mouse Bluetooth", "your Bluetooth keyboard and mouse") : tec ? Tr.E("ese teclado", "that keyboard") : Tr.E("ese mouse", "that mouse")) + Tr.E(" hasta volver a prenderlo.", " until you turn it back on.");
            else if (c.Count == 0 || c.Any(x => x.Clase == 0)) t += Tr.E(" Si alguno es tu teclado o tu mouse, no lo vas a poder usar hasta volver a prenderlo.", " If one of them is your keyboard or mouse, you will not be able to use it until you turn it back on.");
            s.Children.Add(new TextBlock { Text = t, FontSize = 13, Foreground = Ui.Blanco(205), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 14) });
            var g = new UniformGrid { Rows = 1, Margin = new Thickness(-4, 0, -4, 0) };
            var b1 = Accion(Tr.E("Dejarlo prendido", "Keep it on"), no, 60); b1.Margin = new Thickness(4, 0, 4, 0);
            var b2 = Accion(Tr.E("Apagar", "Turn off"), si, 20); b2.Margin = new Thickness(4, 0, 4, 0);
            g.Children.Add(b1); g.Children.Add(b2);
            s.Children.Add(g);
            return new Border { Child = s, CornerRadius = new CornerRadius(14), Background = Ui.Blanco(22), Padding = new Thickness(16, 14, 16, 16) };
        }

        internal FrameworkElement PaginaRed()
        {
            var s = new StackPanel();
            var conexiones = new StackPanel();
            var redes = new StackPanel();
            var falla = Nota_("");
            var a = Antena.Wifi;
            var llave = new Interruptor(delegate(bool si) { a.Poner(si); });
            var cab = new DockPanel { Height = 40, Margin = new Thickness(0, 6, 8, 2) };
            DockPanel.SetDock(llave, Dock.Right);
            cab.Children.Add(llave);
            var t = Ui.Texto("Wi-Fi", 14.5, true); t.Margin = new Thickness(8, 0, 0, 1);
            cab.Children.Add(t);
            s.Children.Add(conexiones); s.Children.Add(cab); s.Children.Add(falla); s.Children.Add(redes);
            string antes1 = null, antes2 = null;
            alDia = delegate
            {
                var l = Redes.Lista;
                var cerca = Wifi.Cercanas;
                var mia = cerca.FirstOrDefault(x => x.Conectada);
                string k = l == null ? "?" : string.Join("\n", l.Select(x => x.Tipo + x.Nombre + x.Texto + x.Ip)) + "\n" + (mia == null ? "" : mia.Nombre);
                if (k != antes1)
                {
                    antes1 = k;
                    conexiones.Children.Clear();
                    if (l == null) conexiones.Children.Add(Nota_(Tr.E("Mirando…", "Checking…")));
                    else if (l.Count == 0) conexiones.Children.Add(Nota_(Tr.E("No hay ninguna red conectada.", "No network connected.")));
                    else foreach (var x in l)
                    {
                        var c = Circulo();
                        Pintar(c, x.Tipo == 1 ? Dibujos.Wifi : x.Tipo == 2 ? Dibujos.Cable : Escudo, true);
                        var f = Ficha(c, x.Tipo == 1 && mia != null ? mia.Nombre : x.Nombre, x.Texto, true, null);
                        if (x.Ip != "")
                        {
                            var ip = Ui.Texto("IP " + x.Ip, 12, false, 165);
                            ip.Margin = new Thickness(0, 0, 0, 0); ip.TextTrimming = TextTrimming.CharacterEllipsis;
                            ((StackPanel)f.Children[f.Children.Count - 1]).Children.Add(ip);
                            f.Height = 62;
                        }
                        conexiones.Children.Add(new Border { Child = f, CornerRadius = new CornerRadius(14), Background = Ui.Blanco(20), Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(2, 0, 2, 0) });
                    }
                }
                bool hay = Wifi.Hay || a.Hay;
                cab.Visibility = hay ? Visibility.Visible : Visibility.Collapsed;
                llave.Visibility = a.Hay ? Visibility.Visible : Visibility.Collapsed;
                llave.Prendido = a.Prendida;
                string mal = Wifi.Falla ?? a.Falla;
                falla.Text = mal ?? ""; falla.Visibility = mal == null || !hay ? Visibility.Collapsed : Visibility.Visible;
                bool apagada = a.Hay && !a.Prendida;
                k = hay + " " + apagada + Wifi.SinPermiso + Wifi.Conectando + "\n" + string.Join("\n", cerca.Select(x => x.Nombre + x.Senal / 25 + x.Clave + x.Guardada + x.Conectada));
                if (k == antes2) return;
                antes2 = k;
                redes.Children.Clear();
                if (!hay) return;
                if (apagada) { redes.Children.Add(Nota_(Tr.E("Wi-Fi está apagado.", "Wi-Fi is off."))); return; }
                if (Wifi.SinPermiso)
                {
                    redes.Children.Add(Nota_(Tr.E("Para ver las redes cercanas, Windows pide tener prendida la ubicación.", "To see nearby networks, Windows needs location turned on.")));
                    redes.Children.Add(Accion(Tr.E("Abrir el permiso de ubicación", "Open the location permission"), delegate { Afuera("ms-settings:privacy-location"); }, 20));
                    return;
                }
                if (cerca.Count == 0) { redes.Children.Add(Nota_(Tr.E("Buscando redes…", "Looking for networks…"))); return; }
                foreach (var x in cerca)
                {
                    var r = x;
                    if (r.Conectada && l != null && l.Any(z => z.Tipo == 1)) continue;      // ya está arriba
                    FrameworkElement candado = null;
                    if (r.Clave) { candado = Ui.Dibujo(Candado, 14, Ui.Blanco(150)); }
                    bool yendo = Wifi.Conectando == r.Nombre;
                    var f = Ficha(Senal(r.Senal), r.Nombre, yendo ? Tr.E("Conectando…", "Connecting…") : r.Conectada ? Tr.E("Conectada", "Connected") : r.Guardada ? Tr.E("Guardada", "Saved") : r.Clave ? Tr.E("Con clave", "Secured") : Tr.E("Abierta", "Open"), yendo || r.Conectada, candado);
                    redes.Children.Add(Ui.Boton(f, delegate
                    {
                        if (r.Conectada || Wifi.Conectando != null) return;
                        if (r.Guardada) Wifi.Conectar(r); else Afuera("ms-settings:network-wifi");
                    }, null, 0, 12));
                }
            };
            conWifi = true;
            Wifi.Abrir();
            return Pagina(Tr.E("Red", "Network"), null, s, Tr.E("Más opciones de red", "More network options"), "ms-settings:network");
        }

        // Tres ondas: las que faltan quedan apagadas.
        static FrameworkElement Senal(int v)
        {
            var g = new Canvas { Width = 18, Height = 18 };
            var o = new[] { Onda1, Onda2, Onda3 };
            for (int i = 0; i < 3; i++) g.Children.Add(new System.Windows.Shapes.Path { Data = o[i], Stroke = Ui.Blanco((byte)(v > i * 33 ? 255 : 70)), StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            var c = Circulo();
            c.Child = new Viewbox { Child = g, Width = 20, Height = 20, IsHitTestVisible = false };
            return c;
        }
    }
}
