using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Shoreglass
{
    // Llevar un ícono de la bandeja con el mouse: del cuadro de ocultos a la barra, de la barra al cuadro, o cambiarlo de lugar.
    // Mientras lo llevás, el lugar donde va a quedar se abre solo. Si lo soltás en cualquier otro lado, vuelve a donde estaba.
    static class Traslado
    {
        internal static Jefe Jefe_;
        static IconoOculto quien;
        static Window desde;                 // el panel o la barra donde empezó
        static bool delPanel, corriendo;
        static Punto inicio, ultimo;
        static Fantasma fantasma;
        static DateTime sobreFlecha, termino;

        internal static bool Activo { get; private set; }
        internal static bool Movio;          // este clic terminó siendo un arrastre: no cuenta como toque
        internal static bool Recien { get { return Activo || (DateTime.Now - termino).TotalMilliseconds < 400; } }
        internal static bool Lleva(IconoOculto i) { return Activo && i != null && i == quien; }
        internal static bool DeLaBarra { get { return Activo && !delPanel; } }

        // Se apretó el botón sobre un ícono. Recién es un arrastre si el mouse se corre.
        public static void Apretar(IconoOculto i, Window v, bool panel)
        {
            if (empezando) return;
            if (Activo) Cancelar();
            Movio = false; quien = i; desde = v; delPanel = panel; inicio = ultimo = Nativo.LeerMouse();
            if (corriendo) return;
            corriendo = true;
            CompositionTarget.Rendering += Paso;
        }

        static void Parar() { corriendo = false; CompositionTarget.Rendering -= Paso; }

        static void Paso(object s, EventArgs e) { Ui.Probar(Mirar); }

        static bool empezando;               // al mostrar una ventana Windows puede redibujar o avisar que soltaste antes de que termine de armarse todo

        static void Mirar()
        {
            if (empezando) return;
            if (!Nativo.Apretada(1)) { if (Activo) Soltar(); else Parar(); return; }
            Punto m = Nativo.LeerMouse();
            if (!Activo)
            {
                double lejos = 7 * Barra.Escala;
                if (Math.Abs(m.X - inicio.X) < lejos && Math.Abs(m.Y - inicio.Y) < lejos) return;
                empezando = true;
                try { Comenzar(); } finally { empezando = false; }
                if (fantasma == null) { Cancelar(); return; }
            }
            if (Nativo.Apretada(0x1B)) { Cancelar(); return; }
            if (m.X != ultimo.X || m.Y != ultimo.Y || sobreFlecha != DateTime.MinValue) { ultimo = m; fantasma.Ir(m); Destino(m); }
        }

        static void Comenzar()
        {
            Activo = Movio = true; sobreFlecha = DateTime.MinValue;
            Bandeja.Llevar(quien);
            var b = Jefe_.Barras.FirstOrDefault(z => z.Abierto is PanelBandeja);
            if (!delPanel) { if (b != null) b.RenovarBandeja(); else Jefe_.CerrarPaneles(); }        // el cuadro, con un lugar más
            Mouse.Capture(desde);
            var donde = delPanel ? b : desde as Barra;
            fantasma = new Fantasma(quien, donde == null ? 1 : donde.Tamano);
            fantasma.Show(); fantasma.Ir(ultimo);
            Refrescar();
        }

        // Dónde quedaría si lo soltara acá.
        static void Destino(Punto m)
        {
            var conPanel = Jefe_.Barras.FirstOrDefault(z => z.Abierto is PanelBandeja);
            var panel = conPanel == null ? null : (PanelBandeja)conPanel.Abierto;
            bool flecha = false, cambio;
            if (panel != null && panel.Contiene(m)) cambio = Bandeja.Ensayar(false, panel.LugarEn(m));
            else
            {
                var b = Jefe_.Barras.FirstOrDefault(z => z.SobreLaBarra(m));
                if (b == null) cambio = Bandeja.Ensayar(!delPanel, -1);                    // afuera de todo: a donde estaba
                else if (!delPanel && b.EnLaFlecha(m))
                {
                    cambio = Bandeja.Ensayar(false, int.MaxValue);
                    flecha = true;
                    if (panel == null || conPanel != b)       // un momento sobre la flechita y se abre, para elegir el lugar
                    {
                        if (sobreFlecha == DateTime.MinValue) sobreFlecha = DateTime.Now;
                        else if ((DateTime.Now - sobreFlecha).TotalMilliseconds > 280) { sobreFlecha = DateTime.MinValue; flecha = false; b.AbrirPanel(Barra.Tipo.Bandeja); }
                    }
                }
                else cambio = Bandeja.Ensayar(true, b.LugarEn(m));
            }
            if (!flecha) sobreFlecha = DateTime.MinValue;
            if (cambio) Refrescar();
        }

        static void Refrescar()
        {
            foreach (var b in Jefe_.Barras.ToList()) { b.PonerOcultos(); var p = b.Abierto as PanelBandeja; if (p != null) p.Llenar(); }
        }

        // Se soltó el botón. Devuelve si había un arrastre.
        public static bool Soltar()
        {
            if (!Activo || empezando) return Movio;              // si recién empieza, lo suelta el próximo cuadro
            Punto m = Nativo.LeerMouse();
            Destino(m);
            var i = quien;
            bool cambio = Bandeja.Dejar();
            Terminar();
            foreach (var b in Jefe_.Barras) b.Aterriza(i, m);
            if (cambio) Registro.Uso("movió un ícono de la bandeja");
            return true;
        }

        public static void Cancelar()
        {
            if (!Activo || empezando) return;
            Bandeja.Llevar(null);
            Terminar();
        }

        static void Terminar()
        {
            Activo = false; termino = DateTime.Now;
            Parar();
            if (Mouse.Captured == desde) Mouse.Capture(null);
            if (fantasma != null) fantasma.Irse();
            fantasma = null; quien = null; desde = null;
            Refrescar();
            foreach (var b in Jefe_.Barras) { var p = b.Abierto as PanelBandeja; if (p != null && !p.Justo) b.RenovarBandeja(); }       // cuadro nuevo, a la medida de lo que quedó
        }

        internal static Window Fantasma_ { get { return fantasma; } }

        // El ícono que va pegado al mouse. No recibe clics.
        class Fantasma : Window
        {
            readonly int lado;
            IntPtr mango;

            public Fantasma(IconoOculto i, double f)
            {
                double e = Barra.Escala; lado = (int)Math.Round(52 * f);
                Title = "Shoreglass arrastre";
                WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
                ShowInTaskbar = false; ShowActivated = false; Topmost = true; IsHitTestVisible = false;
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = Top = 30000; Width = Height = lado / e;
                int px = (int)Math.Round(20 * f);
                var s = i.Dibujo(px);
                var im = Ui.Imagen(s, s.Width == 0 ? px / e : Math.Min(px, ((System.Windows.Media.Imaging.BitmapSource)s).PixelWidth) / e);
                var ficha = new Border { Width = 38 * f / e, Height = 38 * f / e, CornerRadius = new CornerRadius(12 * f / e), Background = new SolidColorBrush(Color.FromArgb(225, 34, 40, 54)), BorderBrush = Ui.Blanco(70), BorderThickness = new Thickness(1 / e), Child = im, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var crece = new ScaleTransform(0.7, 0.7); ficha.RenderTransform = crece; ficha.RenderTransformOrigin = new Point(0.5, 0.5);
                Content = ficha;
                SourceInitialized += delegate { mango = Ui.SinFoco(this); Nativo.SetWindowLong(mango, -20, Nativo.GetWindowLong(mango, -20) | 0x20); };
                Loaded += delegate { crece.BeginAnimation(ScaleTransform.ScaleXProperty, Ui.Suave(0.7, 1, 120)); crece.BeginAnimation(ScaleTransform.ScaleYProperty, Ui.Suave(0.7, 1, 120)); };
            }

            public void Ir(Punto m) { Nativo.SetWindowPos(mango, (IntPtr)(-1), m.X - lado / 2, m.Y - lado / 2, 0, 0, 0x11); }

            public void Irse()
            {
                var a = Ui.Suave(1, 0, 90);
                a.Completed += delegate { Close(); };
                BeginAnimation(OpacityProperty, a);
            }
        }
    }
}
