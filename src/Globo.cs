using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Shoreglass
{
    // Lo que se ve al mover el volumen con el teclado: la misma barrita del panel, sola, y se va enseguida.
    // Hay uno por monitor, armado de antes y guardado, como los paneles: mostrarlo es moverlo a su lugar.
    public class GloboVolumen : Panel_
    {
        const double Dura = 850;       // milisegundos desde el último toque; el de Windows se queda unos 3 segundos
        readonly Deslizador barra = new Deslizador { IsHitTestVisible = false };
        readonly TextBlock numero = Ui.Texto("", 14, true);
        readonly Border icono = new Border { Width = 22, Height = 22 };
        readonly DispatcherTimer reloj = new DispatcherTimer(DispatcherPriority.Normal);
        public readonly Pantalla Donde;
        public bool Yendose { get; private set; }

        public GloboVolumen(Pantalla p, double piso) : base(p, p.Total.Izq + p.Total.Ancho / 2.0, piso, 270, 52, false)
        {
            Donde = p;
            var d = new DockPanel { Margin = new Thickness(18, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center };
            numero.Width = 30; numero.TextAlignment = TextAlignment.Right; numero.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(icono, Dock.Left); DockPanel.SetDock(numero, Dock.Right);
            d.Children.Add(icono); d.Children.Add(numero); d.Children.Add(barra);
            Poner(d);
            SourceInitialized += delegate { Nativo.SetWindowLong(Mango, -20, Nativo.GetWindowLong(Mango, -20) | 0x20); };      // los clics pasan de largo
            reloj.Interval = TimeSpan.FromMilliseconds(Dura);
            reloj.Tick += delegate { reloj.Stop(); Yendose = true; Close(); };
        }

        // Lo trae a la vista, o si ya estaba le cambia el número.
        internal void Ver(double piso, int v)
        {
            bool esta = Presente && !Yendose;
            Yendose = false;
            if (!esta && IsLoaded) Mudar(Donde.Total.Izq + Donde.Total.Ancho / 2.0, piso);
            Mostrar(v);
            if (!esta) { Queda = true; Aparecer(); }
        }

        void Mostrar(int v)
        {
            v = Math.Max(0, v);
            barra.Valor = v; numero.Text = v.ToString();
            icono.Child = Ui.Dibujo(Dibujos.Parlante(v), 20);
            reloj.Stop(); reloj.Start();
        }

        internal int Valor { get { return barra.Valor; } }
    }
}
