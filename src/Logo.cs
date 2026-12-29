using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shoreglass
{
    // La marca: una línea de vidrio que se levanta sobre el agua, igual que la barra debajo del mouse.
    // No usa nada del resto del programa, así la herramienta que arma el .ico dibuja con este mismo código.
    public static class Logo
    {
        // Hasta 32 píxeles va una versión simple, armada sobre píxeles enteros; de ahí en más, la completa.
        const int Chico = 32;

        public static BitmapSource Dibujar(int px)
        {
            px = Math.Max(8, Math.Min(1024, px));
            var v = new DrawingVisual();
            using (var d = v.RenderOpen())
            {
                if (px <= Chico) Simple(d, px);
                else
                {
                    d.PushTransform(new ScaleTransform(px / 256.0, px / 256.0));
                    Completo(d);
                    d.Pop();
                }
            }
            var b = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
            b.Render(v);
            b.Freeze();
            return b;
        }

        // En un cuadro de 256 x 256.
        static void Completo(DrawingContext d)
        {
            const double Orilla = 169, Cresta = 92, Grueso = 23;        // el medio de la línea: abajo y en lo más alto
            var todo = new Rect(0, 0, 256, 256);
            var cuadro = Cuadro(8, 128);
            var linea = Ola(256, Orilla, Cresta, 59, false);
            var agua = Ola(256, Orilla, Cresta, 59, true);

            d.PushClip(cuadro);
            d.DrawRectangle(Lineal(40, 0, 210, 220, "#FFB67C", 0, "#F96B69", 0.52, "#C23B74", 1), null, todo);
            d.DrawRectangle(Redondo(128, 100, 106, 88, "#C0FFE6B8", 0, "#58FFC795", 0.5, "#00FFB37C", 1), null, todo);       // luz detrás de la cresta

            d.DrawGeometry(Lineal(0, Cresta, 0, 248, "#1CA7B0", 0, "#0C7090", 0.45, "#0B4674", 1), null, agua);
            d.PushClip(agua);
            d.DrawRectangle(Redondo(128, Cresta + 16, 74, 70, "#C087F7E6", 0, "#487FF5E4", 0.5, "#007FF5E4", 1), null, todo);   // la luz que entra al agua
            for (int i = 4; i > 0; i--) d.DrawGeometry(null, new Pen(Color_("#14042A48"), Grueso + i * 5), linea);               // sombra de la línea
            d.Pop();

            d.DrawGeometry(null, new Pen(Lineal(0, Cresta - 12, 0, Orilla + 12, "#FFFFFF", 0, "#D2FFF5", 0.3, "#63DDD3", 1), Grueso), linea);
            d.PushTransform(new TranslateTransform(0, -Grueso / 2 + 2));
            d.DrawGeometry(null, new Pen(Lineal(20, 0, 236, 0, "#30FFFFFF", 0, "#FFFFFFFF", 0.5, "#30FFFFFF", 1), 4), linea);    // filo de luz
            d.Pop();
            d.DrawGeometry(null, new Pen(Lineal(0, 8, 0, 248, "#90FFFFFF", 0, "#14FFFFFF", 0.3, "#00FFFFFF", 0.6, "#2CFFFFFF", 1), 6), cuadro);
            d.Pop();
        }

        static void Simple(DrawingContext d, int px)
        {
            int m = px >= 24 ? 1 : 0, grueso = px >= 28 ? 3 : 2;
            int orilla = (int)Math.Round(px * 0.62), cresta = (int)Math.Round(px * 0.30);        // borde de arriba de la línea, en filas enteras
            double r = px * 0.25, medio = grueso / 2.0;
            var cuadro = new RectangleGeometry(new Rect(m, m, px - 2 * m, px - 2 * m), r, r);
            var linea = Ola(px, orilla + medio, cresta + medio, px * 0.235, false);
            var agua = Ola(px, orilla + medio, cresta + medio, px * 0.235, true);

            // El cuadro se pinta una sola vez y lo demás se recorta con él, para que las esquinas no junten un borde sucio.
            d.PushClip(cuadro);
            d.DrawRectangle(Lineal(0, 0, px, px, "#FFAE78", 0, "#F8646A", 0.55, "#D0447A", 1), null, new Rect(0, 0, px, px));
            d.DrawGeometry(Lineal(0, cresta, 0, px, "#1395A3", 0, "#0A5F82", 0.5, "#0B4A76", 1), null, agua);
            d.DrawGeometry(null, new Pen(Lineal(0, cresta, 0, orilla + grueso, "#FFFFFF", 0, "#E2FFF8", 0.5, "#7CEADF", 1), grueso), linea);
            d.Pop();
        }

        // Cuadrado de lados apenas curvos, sin el quiebre que deja un rectángulo de puntas redondas.
        static Geometry Cuadro(double margen, double medio)
        {
            const double n = 5;
            double r = medio - margen;
            var g = new StreamGeometry();
            using (var c = g.Open())
                for (int i = 0; i < 720; i++)
                {
                    double t = i * Math.PI / 360, x = Math.Cos(t), y = Math.Sin(t);
                    var p = new Point(medio + r * Math.Sign(x) * Math.Pow(Math.Abs(x), 2 / n), medio + r * Math.Sign(y) * Math.Pow(Math.Abs(y), 2 / n));
                    if (i == 0) c.BeginFigure(p, true, true); else c.LineTo(p, true, true);
                }
            g.Freeze();
            return g;
        }

        // Una línea quieta que se levanta en el medio. Cerrada incluye todo lo que tiene abajo.
        static Geometry Ola(double lado, double orilla, double cresta, double ancho, bool cerrada)
        {
            var g = new StreamGeometry();
            double fuera = lado * 0.1, paso = Math.Min(0.25, lado / 128);
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(-fuera, orilla), cerrada, false);
                for (double x = 0; x <= lado; x += paso)
                    c.LineTo(new Point(x, orilla - (orilla - cresta) * Math.Exp(-Math.Pow(Math.Abs(x - lado / 2) / ancho, 2.45))), true, true);
                c.LineTo(new Point(lado + fuera, orilla), true, true);
                if (cerrada) { c.LineTo(new Point(lado + fuera, lado + fuera), false, false); c.LineTo(new Point(-fuera, lado + fuera), false, false); }
            }
            g.Freeze();
            return g;
        }

        static Brush Color_(string s) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)); b.Freeze(); return b; }

        // tonos: color, lugar, color, lugar...
        static Brush Tonos(GradientBrush b, object[] tonos)
        {
            b.MappingMode = BrushMappingMode.Absolute;
            for (int i = 0; i < tonos.Length; i += 2) b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString((string)tonos[i]), Convert.ToDouble(tonos[i + 1])));
            b.Freeze();
            return b;
        }

        static Brush Lineal(double x0, double y0, double x1, double y1, params object[] tonos) { return Tonos(new LinearGradientBrush { StartPoint = new Point(x0, y0), EndPoint = new Point(x1, y1) }, tonos); }
        static Brush Redondo(double x, double y, double rx, double ry, params object[] tonos) { return Tonos(new RadialGradientBrush { Center = new Point(x, y), GradientOrigin = new Point(x, y), RadiusX = rx, RadiusY = ry }, tonos); }
    }
}
