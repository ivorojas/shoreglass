using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Shoreglass
{
    // ---------- ajustes de Shoreglass ----------
    public class PanelAjustes : Panel_
    {
        const double Borde = 20, Cabeza = 40, Fila = 58, Junta = 3, Hueco = 16, Alto = Borde + Cabeza + Hueco + 2 * Fila + Junta + Hueco + 7 * Fila + 6 * Junta + Borde;

        // Lo que toca Windows. Se pueden reemplazar para probar sin tocar la PC.
        internal static Func<bool> LeerArranque = delegate { return Ajustes.ArrancaSola; };
        internal static Action<bool> PonerArranque = delegate(bool si) { Ajustes.ArrancaSola = si; };
        internal static Action<bool> PonerTecla = delegate(bool si) { TeclaWindows.Activa = si; };

        readonly StackPanel lista = new StackPanel { Margin = new Thickness(Borde) };
        bool tuvoFoco;

        public PanelAjustes(Pantalla p, double cx, double piso, Jefe j) : base(p, cx, piso, 380, Alto, true)
        {
            var a = j.Ajustes;
            lista.Children.Add(Arriba());
            // Las dos partes del programa. Cada una anda sin la otra.
            Sumar(new LlaveDeAjuste("Barra de tareas", "Si la apagás, vuelve la de Windows", 0, delegate { return a.Barra; }, delegate(bool si) { j.PonerBarra(si); DeLaBarra(si); }), Hueco);
            Sumar(new LlaveDeAjuste("Isla", "Arriba al medio: música, avisos y timers", 2, delegate { return a.Isla; }, delegate(bool si) { j.PonerIsla(si); }), Junta);
            Sumar(new LlaveDeAjuste("Ocultar sola", "Apagalo para dejar la barra siempre a la vista", 0, delegate { return a.Ocultar; }, delegate(bool si) { a.Ocultar = si; a.Guardar(); }), Hueco);
            Sumar(new LlaveDeAjuste("Bolita de vidrio", "Una gota que agranda lo que señalás", 1, delegate { return a.Bolita; }, delegate(bool si)
            {
                a.Bolita = si; a.Guardar();
                foreach (var b in j.Barras) b.Refrescar();
            }), Junta);
            Sumar(new LlaveDeAjuste("Historial del portapapeles", "Win+V muestra lo último que copiaste", 1, delegate { return a.Porta; }, delegate(bool si) { a.Porta = si; a.Guardar(); Portapapeles.Prender(si); }), Junta);
            Sumar(new LlaveDeAjuste("Tecla Windows abre este Inicio", "Si lo apagás, abre el de Windows", 1, delegate { return a.TeclaWindows; }, delegate(bool si) { a.TeclaWindows = si; a.Guardar(); PonerTecla(si && a.Barra); }), Junta);
            Sumar(new LlaveDeAjuste("Capturas con Win + Mayús + S", "Si lo apagás, abre la de Windows", 1, delegate { return a.Capturas; }, delegate(bool si) { a.Capturas = si; a.Guardar(); Capturas.Prender(j, si); }), Junta);
            Sumar(new LlaveDeAjuste("Iniciar con Windows", "Se abre sola al prender la PC", 1, delegate { return LeerArranque(); }, delegate(bool si) { PonerArranque(si); }), Junta);

            var act = new Actualizaciones();
            Sumar(act, Junta);
            Closed += delegate { act.Soltar(); };

            Poner(lista);
            DeLaBarra(a.Barra);

            KeyboardNavigation.SetTabNavigation(lista, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetDirectionalNavigation(lista, KeyboardNavigationMode.Cycle);
            PreviewKeyDown += Tecla;
            Focusable = true; FocusVisualStyle = null;
            Loaded += delegate
            {
                Nativo.SetForegroundWindow(Mango);
                Activate();
                Focus();                // la ventana misma: el recuadro recién aparece cuando se usa el teclado
            };
            Activated += delegate { tuvoFoco = true; };
        }

        // Con la barra apagada, lo que es solo de ella queda en gris.
        void DeLaBarra(bool si) { foreach (int i in new[] { 3, 4, 6 }) { lista.Children[i].IsEnabled = si; lista.Children[i].Opacity = si ? 1 : 0.4; } }

        public override bool PerdioElFoco { get { return tuvoFoco && Nativo.DeOtroPrograma(Nativo.GetForegroundWindow()); } }

        void Sumar(FrameworkElement x, double arriba) { x.Height = Fila; x.Margin = new Thickness(0, arriba, 0, 0); lista.Children.Add(x); }

        void Tecla(object s, KeyEventArgs e)
        {
            var b = Keyboard.FocusedElement as ButtonBase;
            if (e.IsRepeat && b != null && (e.Key == Key.Enter || e.Key == Key.Space)) { }        // dejarla apretada no lo prende y apaga
            else if (b == null && (e.Key == Key.Down || e.Key == Key.Up || e.Key == Key.Tab))
            {
                bool ultimo = e.Key == Key.Up || e.Key == Key.Tab && (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                Keyboard.Focus((IInputElement)lista.Children[ultimo ? lista.Children.Count - 1 : 1]);
            }
            else return;
            e.Handled = true;
        }

        FrameworkElement Arriba()
        {
            var d = new DockPanel { Height = Cabeza };
            var logo = Ui.Imagen(Logo.Dibujar(Pixeles(Cabeza)), Cabeza);
            logo.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(logo, Dock.Left);
            d.Children.Add(logo);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(Ui.Texto(Esta.Visible, 17, true));
            t.Children.Add(Ui.Texto(Version(), 12.5, false, 185));
            d.Children.Add(t);
            return d;
        }

        // La misma fecha que anota Principal al abrir: cuándo se armó el programa.
        static string Version()
        {
            try { return "Versión " + Instalador.Numero + " · " + File.GetLastWriteTime(Assembly.GetExecutingAssembly().Location).ToString("d 'de' MMMM 'de' yyyy", CultureInfo.GetCultureInfo("es-AR")); }
            catch (Exception e) { Registro.Error(e); return "Versión sin fecha"; }
        }
    }

    // Dice cómo está la versión y, al tocarlo, se fija en el momento.
    public class Actualizaciones : Button
    {
        readonly TextBlock detalle = Ui.Texto("", 12.5, false, 185);
        readonly Action aviso;

        public Actualizaciones()
        {
            FilaDeAjuste.Vestir(this, "Actualizaciones", " ", Ui.Dibujo(Geometry.Parse("M15,9 A6,6 0 1 1 13,4.5 M13.5,1.5 V5 H10"), 18, Ui.Blanco(200)), 2);
            var caja = (Border)((Grid)Content).Children[0];
            var t = (StackPanel)((DockPanel)caja.Child).Children[1];
            t.Children.RemoveAt(1); detalle.Margin = new Thickness(0, 1, 0, 0); t.Children.Add(detalle);
            aviso = delegate { Dispatcher.BeginInvoke((Action)Leer); };
            Actualizador.Cambio += aviso;
            Leer();
            Click += delegate { System.Threading.Tasks.Task.Run((Action)Actualizador.Buscar); };
        }

        void Leer() { detalle.Text = Actualizador.Estado; }
        public void Soltar() { Actualizador.Cambio -= aviso; }
    }

    // La caja de un renglón: título, explicación y algo a la derecha. Se ilumina al señalarla.
    static class FilaDeAjuste
    {
        // lugar: 0 la primera de un grupo, 1 del medio, 2 la última, 3 sola.
        public static void Vestir(ButtonBase b, string titulo, string detalle, FrameworkElement derecha, int lugar)
        {
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            var x = Ui.Texto(titulo, 14, true);
            var y = Ui.Texto(detalle, 12.5, false, 185);
            y.Margin = new Thickness(0, 1, 0, 0);
            t.Children.Add(x); t.Children.Add(y);
            var d = new DockPanel();
            DockPanel.SetDock(derecha, Dock.Right);
            d.Children.Add(derecha); d.Children.Add(t);
            double arriba = lugar == 0 || lugar == 3 ? 14 : 5, abajo = lugar >= 2 ? 14 : 5;
            var caja = new Border { Child = d, Padding = new Thickness(14, 0, 14, 0), CornerRadius = new CornerRadius(arriba, arriba, abajo, abajo) };
            var marca = new Border { BorderBrush = Ui.Blanco(210), BorderThickness = new Thickness(1.5), CornerRadius = caja.CornerRadius, IsHitTestVisible = false };
            var todo = new Grid();
            todo.Children.Add(caja); todo.Children.Add(marca);

            Action pintar = delegate
            {
                caja.Background = Ui.Blanco((byte)(b.IsPressed ? 30 : b.IsMouseOver ? 44 : 20));
                marca.Visibility = b.IsKeyboardFocused && InputManager.Current.MostRecentInputDevice is KeyboardDevice ? Visibility.Visible : Visibility.Hidden;      // solo si se usa el teclado
            };
            DependencyPropertyChangedEventHandler cambio = delegate { pintar(); };
            b.MouseEnter += delegate { pintar(); };
            b.MouseLeave += delegate { pintar(); };
            b.IsKeyboardFocusedChanged += cambio;
            b.PreviewMouseLeftButtonDown += delegate { b.Dispatcher.BeginInvoke(pintar); };
            b.PreviewMouseLeftButtonUp += delegate { b.Dispatcher.BeginInvoke(pintar); };
            pintar();

            var cara = new FrameworkElementFactory(typeof(ContentPresenter));
            cara.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ContentControl.ContentProperty));
            b.Template = new ControlTemplate(typeof(ButtonBase)) { VisualTree = cara };
            b.Content = todo;
            b.Cursor = Cursors.Hand;
            b.FocusVisualStyle = null;
            KeyboardNavigation.SetAcceptsReturn(b, true);
            AutomationProperties.SetName(b, titulo);
            AutomationProperties.SetHelpText(b, detalle);
        }
    }

    // Renglón que se prende y se apaga entero: con clic, Espacio o Enter.
    public class LlaveDeAjuste : ToggleButton
    {
        const double An = 44, Al = 24, Perilla = 18, Lejos = 10;
        readonly Func<bool> leer;
        readonly Border prendido, perilla;
        readonly TranslateTransform lugar = new TranslateTransform();

        // lugar: el que ocupa en su grupo (ver FilaDeAjuste).
        public LlaveDeAjuste(string titulo, string detalle, int enGrupo, Func<bool> leer, Action<bool> poner)
        {
            this.leer = leer;
            var apagado = new Border { CornerRadius = new CornerRadius(Al / 2), Background = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), BorderBrush = Ui.Blanco(120), BorderThickness = new Thickness(1.5) };
            prendido = new Border { CornerRadius = new CornerRadius(Al / 2), Background = new SolidColorBrush(Ui.Azul) };
            perilla = new Border { Width = Perilla, Height = Perilla, CornerRadius = new CornerRadius(Perilla / 2), Background = Brushes.White, VerticalAlignment = VerticalAlignment.Center, RenderTransform = lugar };
            var g = new Grid { Width = An, Height = Al, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(apagado); g.Children.Add(prendido); g.Children.Add(perilla);
            FilaDeAjuste.Vestir(this, titulo, detalle, g, enGrupo);

            IsChecked = Leer();
            Mover(false);
            Click += delegate
            {
                bool si = IsChecked == true;
                Ui.Probar(delegate { poner(si); });
                IsChecked = Leer();             // si Windows no dejó cambiarlo, vuelve a como estaba
                Mover(true);
            };
        }

        bool Leer() { bool si = false; Ui.Probar(delegate { si = leer(); }); return si; }

        // La perilla va de un lado al otro con un rebote corto y el color entra junto con ella.
        void Mover(bool animado)
        {
            bool si = IsChecked == true;
            double x = si ? Lejos : -Lejos, o = si ? 1 : 0;
            perilla.Background = si ? Brushes.White : Ui.Blanco(225);
            if (!animado) { lugar.X = x; prendido.Opacity = o; return; }
            lugar.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut } });
            prendido.BeginAnimation(OpacityProperty, new DoubleAnimation(o, TimeSpan.FromMilliseconds(170)));
        }
    }
}
