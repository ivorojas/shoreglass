using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shoreglass
{
    // Una barra por monitor. La ventana está siempre lista fuera de la pantalla: mostrarla es solo moverla, por eso es instantáneo.
    public class Barra : Window
    {
        public enum Tipo { Inicio, App, Bandeja, Oculto, Idioma, Sistema, Reloj, Ajustes, Escenas }

        class Pieza
        {
            public Tipo T;
            public Programa A;
            public IconoOculto O;               // un ícono de la bandeja puesto a la vista
            public double X, W;
            public double Escala = 1, Vel;      // aumento del ícono señalado
            public double Salto, VelSalto;      // saltito al abrir
            public double Luz, VelLuz;          // la luz de atrás, en lo que no es un ícono
            public double Corre, VelCorre;      // cuánto está corrido de su lugar mientras se ordenan
            public double Nace = 1, VelNace;    // de 0 a 1: aparece al abrirse un programa y se va al cerrarse
        }

        class Lienzo : FrameworkElement
        {
            public Barra B;
            protected override void OnRender(DrawingContext d) { Registro.Medir("dibujar", delegate { B.Pintar(d); }); }
        }

        const int LejosDeTodo = 30000;

        // Escala de Windows (1 = 100 %, 1.25 = 125 %...). WPF mide en unidades, la pantalla en píxeles.
        internal static readonly double Escala = Nativo.Escala;
        static int Px(double v) { return (int)Math.Round(v * Escala); }

        public readonly Pantalla Monitor;
        readonly Rectangulo mon;
        readonly Jefe jefe;
        readonly Lienzo lienzo;
        // Tres capas: el vidrio, los íconos y la bolita (que se prende o se apaga desde el menú). Cada una se redibuja solo cuando cambia.
        readonly Image capaVidrio = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false }, capaGota = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false };
        readonly Canvas caja = new Canvas { IsHitTestVisible = false };
        readonly TranslateTransform baja = new TranslateTransform();
        Bloque bloque;
        double ondaX, velOndaX, onda, velOnda;                      // la onda: dónde y cuánto
        double gotaX = double.NaN, gotaY, gotaPiso, velGX, velGY, gotaT, velGT; // la bolita: lugar y tamaño
        int gotaEn = -1, ladoGota;
        int[] pxGota;
        WriteableBitmap lamina, laminaGota;
        double velBaja;

        double f;                                                   // tamaño del diseño en esta pantalla
        double tIcono, tPaso, tAlto, tMargen, tTecho, tLado, tBorde, tRadio;
        List<Pieza> piezas = new List<Pieza>();
        IntPtr mango;
        bool textoClaro = true, animando, renovando, menuAbierto, cerrada;
        double ancho, mouseX = -999;
        double caben, corrido, visto, velVisto;                     // la ventana es más ancha que la barra, así puede crecer sin moverse; visto es el ancho que se ve ahora
        int marcoIzq;                                               // dónde empieza esa ventana, en píxeles
        readonly List<Pieza> idas = new List<Pieza>();              // programas que se cerraron y se están yendo
        int foco = -1;
        Rectangulo zona;                                            // la barra en píxeles, hasta el borde de abajo
        ContextMenu menu;
        TimeSpan antes;
        DateTime fija = DateTime.MinValue, foto = DateTime.MinValue;
        string firma = "", estado = "", minuto = "";

        public bool Visible_ { get; private set; }
        public Window Abierto { get; private set; }                 // panel o ventanas desplegadas
        object duenio;                                              // qué ícono lo abrió
        DateTime aparecio;

        public Barra(Jefe j, Pantalla p)
        {
            jefe = j; Monitor = p; mon = p.Total;
            siempre = !j.Ajustes.Ocultar;
            Title = "Shoreglass";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = Top = LejosDeTodo; Width = 300; Height = 150;
            FontFamily = Ui.Letra;
            lienzo = new Lienzo { B = this };
            RenderOptions.SetBitmapScalingMode(lienzo, BitmapScalingMode.HighQuality);
            RenderOptions.SetBitmapScalingMode(capaVidrio, BitmapScalingMode.NearestNeighbor);
            var todo = new Grid();
            todo.RenderTransform = baja;
            baja.Y = 200;
            todo.Children.Add(capaVidrio); todo.Children.Add(lienzo); todo.Children.Add(caja);
            RenderOptions.SetBitmapScalingMode(capaGota, BitmapScalingMode.NearestNeighbor);
            caja.Children.Add(capaGota);
            Content = todo;
            SourceInitialized += delegate
            {
                mango = Ui.SinFoco(this, delegate { if (!cerrada) { Ubicar(); Animar(); lienzo.InvalidateVisual(); } }, delegate { return tAlto == 0 ? null : new[] { Px(caben + tLado * 2), Px(tTecho + tAlto + tMargen) }; });
                Rueda.Atender(mango, delegate { return mon; }, delegate(int v) { if (foco < 0 || piezas[foco].T != Tipo.Sistema) return false; Sonido.Mover(v > 0 ? 2 : -2); return true; });
            };
            Closed += delegate { cerrada = true; Lugar.Pedir(mango, mon, 0); CerrarAbierto(); foreach (var g in listos.Values.ToList()) Olvidar(g); if (Globo != null) Globo.Tirar(); CompositionTarget.Rendering -= Cuadro; };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                Apretar();
                Traslado.Movio = false;
                doble = e.ClickCount == 2 && foco >= 0 && piezas[foco].T == Tipo.Oculto;
                if (doble) TocarOculto(piezas[foco], false, true);
                else if (foco >= 0 && piezas[foco].T == Tipo.Oculto) Traslado.Apretar(piezas[foco].O, this, false);
            };
            MouseLeftButtonUp += delegate
            {
                if (Traslado.Soltar()) { Traslado.Movio = false; return; }
                if (doble) { doble = false; return; }
                bool movia = llevo != null;
                Soltar();
                if (!movia && foco >= 0) Tocar(foco);
            };
            MouseDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ChangedButton == MouseButton.Middle && foco >= 0 && piezas[foco].A != null) { Saltar(piezas[foco]); Apps.Lanzar(piezas[foco].A); }
            };
            MouseRightButtonUp += delegate { if (Traslado.Activo) return; if (foco >= 0 && piezas[foco].T == Tipo.Oculto) TocarOculto(piezas[foco], true, false); else if (foco >= 0 && piezas[foco].T == Tipo.Idioma) MenuIdioma(); else Menu(foco >= 0 ? piezas[foco].A : null, foco >= 0 ? piezas[foco].T : Tipo.App); };
            AllowDrop = true;
            DragEnter += delegate(object s, DragEventArgs e) { Ui.Probar(delegate { porFijar = Fijable(e.Data); }); };
            DragOver += delegate(object s, DragEventArgs e)
            {
                e.Effects = porFijar == null ? DragDropEffects.None : e.AllowedEffects & DragDropEffects.Link | e.AllowedEffects & DragDropEffects.Copy;
                e.Handled = true;
                if (porFijar == null) Ui.Probar(ConArchivo); else lienzo.InvalidateVisual();
            };
            DragLeave += delegate { sobre = null; if (porFijar != null) { porFijar = null; lienzo.InvalidateVisual(); } };
            Drop += delegate(object s, DragEventArgs e)
            {
                e.Handled = true;
                var a = porFijar; int en = Hueco();
                porFijar = null; lienzo.InvalidateVisual();
                if (a == null || en < 0) return;
                e.Effects = e.AllowedEffects & DragDropEffects.Link;           // nunca "mover": el archivo se queda donde está
                Ui.Probar(delegate { jefe.FijarEn(a, piezas.Where(z => z.T == Tipo.App).Select(z => z.A.Clave).ToList(), en); });
            };
        }

        // Arrastrás un archivo y te quedás sobre un ícono: viene su ventana, o se despliegan si tiene varias.
        Pieza sobre;
        DateTime sobreDesde;
        bool porArrastre;

        // ---------- soltar un programa en la barra para fijarlo ----------

        string porFijar;

        // Un solo programa o acceso directo a un programa. Un documento o una carpeta no se fijan.
        static string Fijable(IDataObject d)
        {
            var l = d.GetDataPresent(DataFormats.FileDrop) ? d.GetData(DataFormats.FileDrop) as string[] : null;
            if (l == null || l.Length != 1) return null;
            if (l[0].EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return l[0];
            if (!l[0].EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return null;
            var a = Apps.DesdeArchivo(l[0]);
            return a.Exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || a.Id != "" ? l[0] : null;
        }

        // Entre qué programas está el mouse: 0 es antes del primero.
        int Hueco()
        {
            if (mouseX < 0) return -1;
            var apps = piezas.Where(p => p.T == Tipo.App).ToList();
            return apps.Count(p => mouseX > p.X + p.W / 2);
        }

        internal void ConArchivo()
        {
            var p = foco >= 0 && piezas[foco].T == Tipo.App ? piezas[foco] : null;
            if (p != sobre) { sobre = p; sobreDesde = DateTime.Now; return; }
            if (p == null || (DateTime.Now - sobreDesde).TotalMilliseconds < 450) return;
            sobreDesde = DateTime.MaxValue;
            var v = p.A.Ventanas.Where(Nativo.IsWindow).ToList();
            if (v.Count == 0 || p.A.Clave.Equals(duenio)) return;
            if (v.Count == 1) { jefe.CerrarPaneles(); Apps.Traer(v[0]); }
            else { Abrir(p.A.Clave, p, delegate(double cx, double piso) { return new Vistas(p.A, Monitor, cx, piso); }); porArrastre = true; }
        }

        // ---------- contenido y medidas ----------

        public void Actualizar(List<Programa> apps)
        {
            if (llevo != null) return;             // mientras ordenás no cambio nada abajo de tu mano
            ultimas = apps;
            var ocultos = Bandeja.ALaVista();
            string x = Firma(apps.Select(a => a.Clave), ocultos);
            if (x != firma || piezas.Count == 0)
            {
                firma = x;
                var viejas = piezas;
                var donde = viejas.ToDictionary(p => p, p => p.X + p.Corre);
                piezas = new List<Pieza> { Buscar(viejas, Tipo.Inicio, null) };
                foreach (var a in apps) piezas.Add(Buscar(viejas, Tipo.App, a));
                piezas.Add(Buscar(viejas, Tipo.Bandeja, null));
                foreach (var o in ocultos) piezas.Add(Buscar(viejas, Tipo.Oculto, null, o));
                foreach (var t in new[] { Tipo.Idioma, Tipo.Sistema, Tipo.Reloj }) if (t != Tipo.Idioma || jefe.HayIdiomas) piezas.Add(Buscar(viejas, t, null));
                Acomodar(donde);
            }
            else
            {
                for (int i = 0; i < apps.Count; i++) piezas[i + 1].A = apps[i];
                for (int i = 0; i < ocultos.Count; i++) piezas[apps.Count + 2 + i].O = ocultos[i];
            }
            // Escondida no gasto: se redibuja solo si cambió algo que se ve.
            string e = string.Join("|", apps.Select(Estados));
            if (Visible_ || e != estado) { if (e != estado) Animar(); estado = e; lienzo.InvalidateVisual(); }
            var v = Abierto as Vistas;
            if (v != null) v.Refrescar(apps.FirstOrDefault(a => a.Clave == v.App.Clave));
        }

        public void Redibujar() { if (Visible_) lienzo.InvalidateVisual(); }

        static Pieza Buscar(List<Pieza> l, Tipo t, Programa a, IconoOculto o = null)
        {
            var p = l.FirstOrDefault(z => z.T == t && (a == null || z.A != null && z.A.Clave == a.Clave) && (o == null || z.O == o || z.O.Clave == o.Clave)) ?? new Pieza { T = t };
            p.A = a; p.O = o;
            return p;
        }

        List<Programa> ultimas;
        bool doble;

        string Firma(IEnumerable<string> apps, List<IconoOculto> ocultos) { return string.Join("|", apps) + "||" + string.Join("|", ocultos.Select(o => o.Clave)) + (jefe.HayIdiomas ? "|idioma" : ""); }

        // ---------- íconos de la bandeja puestos a la vista ----------

        // Cambió alguno, o su dibujo. Sin ninguno a la vista no hay nada que hacer.
        public void PonerOcultos()
        {
            if (cerrada || ultimas == null || !piezas.Any(z => z.T == Tipo.Oculto) && Bandeja.ALaVista().Count == 0) return;
            Actualizar(ultimas);
        }

        void PintarOculto(DrawingContext d, Pieza p, double cx, double medio)
        {
            if (Traslado.Lleva(p.O)) return;                // va con el mouse
            var s = p.O.Dibujo((int)Math.Round(20 * f)) as BitmapSource;
            if (s == null) return;
            bool quieto = p.Nace == 1 && p.Corre == 0;
            double an = s.PixelWidth / Escala, al = s.PixelHeight / Escala, z = p.Nace == 1 ? 1 : Math.Max(0.02, p.Nace);
            d.DrawImage(s, quieto ? new Rect(Entero(cx - an / 2), Entero(medio - al / 2), an, al) : new Rect(cx - an * z / 2, medio - al * z / 2, an * z, al * z));
        }

        // Igual que en el cuadro: el clic es para el programa, que abre lo suyo o saca su menú.
        void TocarOculto(Pieza p, bool derecho, bool doble_)
        {
            if (p.O == null) return;
            jefe.CerrarPaneles();
            Bandeja.Duenia = mango;
            double x = marcoIzq + (p.X - tLado) * Escala;
            Bandeja.Clic(p.O, derecho, doble_, new Rect(x, zona.Arr, p.W * Escala, Px(tAlto)));
        }

        internal double Tamano { get { return f; } }
        internal bool SobreLaBarra(Punto m) { return Visible_ && Dentro(zona, m); }
        double EnUnidades(Punto m) { return (m.X - marcoIzq) / Escala + tLado; }

        // De la flechita para la izquierda, lo que sacás de la barra se guarda.
        internal bool EnLaFlecha(Punto m) { var p = piezas.First(z => z.T == Tipo.Bandeja); return EnUnidades(m) < p.X + p.W; }

        // Entre qué íconos quedaría.
        internal int LugarEn(Punto m) { double x = EnUnidades(m); return piezas.Count(z => z.T == Tipo.Oculto && !Traslado.Lleva(z.O) && z.X + z.W / 2 < x); }

        // Lo soltaste acá: va del mouse a su lugar.
        internal void Aterriza(IconoOculto o, Punto m)
        {
            var p = piezas.FirstOrDefault(z => z.T == Tipo.Oculto && z.O == o);
            if (p == null || !SobreLaBarra(m)) return;
            p.Nace = 1; p.VelNace = 0; p.VelCorre = 0; p.Corre = EnUnidades(m) - (p.X + p.W / 2);
            Animar();
        }

        // El cuadro de ocultos cambió de cantidad: sale otro del tamaño justo y el de antes se desvanece abajo.
        internal void RenovarBandeja() { Renovar(Abierto as PanelBandeja); }

        void Renovar(Panel_ viejo)
        {
            if (viejo == null || viejo != Abierto || !(duenio is Tipo)) return;
            var tipo = (Tipo)duenio;
            var p = piezas.FirstOrDefault(z => z.T == tipo);
            if (p == null) return;
            // El nuevo aparece encima y recién ahí se saca el viejo: se ve que el cuadro crece o se achica, sin parpadear.
            foreach (var t in conPanel) { Panel_ x; if (listos.TryGetValue(t, out x) && x == viejo) listos.Remove(t); }
            viejo.IsHitTestVisible = false;
            var v = Nuevo(tipo, Centro(p), Piso);
            v.EnSuLugar = true;
            Abierto = v;
            Mostrar(v);
            var saca = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
            saca.Tick += delegate { saca.Stop(); v.EnSuLugar = false; viejo.Tirar(); };
            saca.Start();
        }

        // Redondea a píxeles enteros: así los íconos y las líneas quedan nítidos en cualquier pantalla.
        double M(double v) { return Math.Round(v * f) / Escala; }

        double Medir(double factor)
        {
            f = factor;
            tIcono = M(44); tPaso = M(56); tAlto = M(66); tMargen = M(siempre ? 16 : 26); tTecho = M(76); tLado = M(36); tBorde = M(12); tRadio = M(22);
            double x = tLado + tBorde;
            foreach (var p in piezas)
            {
                if (p.T == Tipo.Bandeja) x += M(16);
                p.W = p.T == Tipo.Bandeja ? M(34) : p.T == Tipo.Oculto ? M(30) : p.T == Tipo.Idioma ? M(36) : p.T == Tipo.Sistema ? M(jefe.Bateria == null ? 64 : 124) : p.T == Tipo.Reloj ? M(82) : tPaso;
                p.X = x; x += p.W;
            }
            return ancho = x + tBorde - tLado;
        }

        // La barra que no se oculta: es la misma, siempre a la vista, un poco más cerca del borde para no gastar pantalla.
        bool siempre;

        // Cuánto lugar tienen que dejarle abajo las demás ventanas, en píxeles. Cero si se oculta.
        public int Reserva { get { return siempre && !cerrada && jefe.Ajustes.Barra ? Px(tAlto + tMargen + M(6)) : 0; } }
        internal int Reservado;                 // lo último que se pidió
        public IntPtr Mango { get { return mango; } }

        // donde: el lugar que tenía cada ícono, para que se deslice desde ahí.
        void Acomodar(Dictionary<Pieza, double> donde = null)
        {
            double antesF = f, lugar = mon.Ancho / Escala - 40;
            // Con muchas apps se achica todo para que nunca se salga del monitor.
            if (Medir(Monitor.Factor) > lugar) while (Medir(f * 0.97) > lugar && f > 0.2) { }
            double sobra = caben - ancho;
            bool sirve = bloque != null && f == antesF && sobra >= 0 && (Visible_ || siempre || sobra >= tPaso * 2 && sobra <= tPaso * 6);
            if (!sirve)
            {
                foco = -1;
                // La fija nunca se esconde para agrandarse: tiene lugar de sobra desde el principio, así los íconos nuevos entran animados.
                caben = Math.Max(ancho, Math.Round(Math.Min(ancho + tPaso * (siempre ? 14 : 4), mon.Ancho / Escala - tLado * 2) * Escala) / Escala);
                marcoIzq = mon.Izq + (mon.Ancho - Px(caben)) / 2;
                Width = caben + tLado * 2;
                Height = tTecho + tAlto + tMargen;
            }
            corrido = Math.Floor((Px(caben) - Px(ancho)) / 2.0) / Escala;
            foreach (var p in piezas) p.X += corrido;
            int x = marcoIzq + Px(corrido);
            zona = new Rectangulo { Izq = x, Der = x + Px(ancho), Arr = mon.Aba - Px(tAlto + tMargen), Aba = mon.Aba + 2 };
            if (sirve)
            {
                if (Visible_ && donde != null)
                {
                    foreach (var p in piezas)
                    {
                        double d;
                        if (donde.TryGetValue(p, out d)) p.Corre = d - p.X;
                        else { p.Nace = 0; p.VelNace = 0; }
                    }
                    foreach (var p in donde.Keys) if (!piezas.Contains(p)) idas.Add(p);
                    foco = -1;              // el que estaba debajo del mouse pudo haber cambiado
                    Animar();
                }
                else Quietos();
                lienzo.InvalidateVisual();
                return;
            }
            Quietos();
            if (!Visible_) { baja.Y = Fuera; velBaja = 0; }
            bloque = null; lamina = null; laminaGota = null; capaVidrio.Source = capaGota.Source = null; gotaX = double.NaN; gotaT = 0; gotaEn = -1; foto = DateTime.MinValue;
            onda = velOnda = 0;
            if (mango != IntPtr.Zero) Ubicar();
            if (Visible_) { Fotografiar(true); return; }
            Dispatcher.BeginInvoke((Action)delegate { if (bloque == null) Fotografiar(); }, System.Windows.Threading.DispatcherPriority.Background);
        }

        // Todo en su lugar definitivo, sin animar.
        void Quietos()
        {
            idas.Clear();
            foreach (var p in piezas) { p.Corre = p.VelCorre = p.VelNace = 0; p.Nace = 1; }
            visto = ancho; velVisto = 0;
            if (Ensanchar()) PintarVidrio(true);
        }

        // Le pasa al vidrio el ancho que toca ahora. El corrimiento de los íconos usa el mismo resorte, así van juntos.
        bool Ensanchar()
        {
            if (bloque == null) return false;
            float x, an, texto;
            Bordes(out x, out an, out texto);
            return bloque.Medida(x, an, texto);
        }

        void Bordes(out float x, out float an, out float texto)
        {
            x = (float)((tLado + corrido + (ancho - visto) / 2) * Escala); an = (float)(visto * Escala);
            texto = x;
            foreach (var p in piezas) if (p.T == Tipo.Bandeja) texto = (float)((p.X + p.Corre) * Escala);
        }

        bool EnPantalla { get { return Visible_ || baja.Y < Fuera; } }
        double Fuera { get { return tAlto + tMargen + M(8); } }

        internal GloboVolumen Globo { get; private set; }

        internal void VerVolumen(int v)
        {
            if (cerrada) return;
            if (Globo == null) Globo = new GloboVolumen(Monitor, PisoDeCartel);
            Globo.Ver(PisoDeCartel, v);
        }

        // Hasta dónde baja un cartel: arriba de la barra si está a la vista, o cerca del borde.
        internal double PisoDeCartel { get { return Visible_ ? zona.Arr - 12 * Monitor.Factor : mon.Aba - 56 * Monitor.Factor; } }

        internal void Reparar() { if (cerrada) return; Blindaje.Volver(this, mango); Ubicar(); Animar(); }

        // Qué tiene mal, si tiene algo. Mira la ventana de verdad, no lo que la barra cree.
        internal string Falla()
        {
            if (cerrada || mango == IntPtr.Zero || !Nativo.IsWindow(mango)) return "sin ventana";
            if (Nativo.IsIconic(mango)) return "minimizada";
            if (!Nativo.IsWindowVisible(mango)) return "escondida";
            if (piezas.Count == 0) return "vacía";
            Rectangulo r;
            if (!Nativo.GetWindowRect(mango, out r) || Math.Abs(r.Ancho - Px(caben + tLado * 2)) > 4 || Math.Abs(r.Alto - Px(tTecho + tAlto + tMargen)) > 4) return "de otro tamaño";
            if (!Visible_ || (DateTime.Now - aparecio).TotalMilliseconds < 400) return "";
            if (r.Izq > zona.Izq + 4 || r.Der < zona.Der - 4 || r.Arr > zona.Arr + 4 || r.Aba < mon.Aba - 4) return "fuera de lugar";
            return baja.Y > Fuera / 2 && (DateTime.Now - aparecio).TotalMilliseconds > 1500 ? "no termina de subir" : "";
        }

        void Ubicar()
        {
            if (Nativo.IsIconic(mango)) Blindaje.Volver(this, mango);           // moverla minimizada le arruina el tamaño
            int x = EnPantalla ? marcoIzq - Px(tLado) : LejosDeTodo, y = EnPantalla ? mon.Aba - Px(Height) : LejosDeTodo;
            IntPtr tapa = EnPantalla ? Nativo.TapaTodo(mon) : IntPtr.Zero;       // si algo tapa todo el monitor a propósito, la barra va justo abajo
            Nativo.SetWindowPos(mango, tapa != IntPtr.Zero ? tapa : (IntPtr)(-1), x, y, 0, 0, 0x11);
        }

        // ---------- mostrar y esconder ----------

        static bool Dentro(Rectangulo r, Punto p) { return p.X >= r.Izq && p.X < r.Der && p.Y >= r.Arr && p.Y < r.Aba; }

        bool porBorde;
        volatile int apariciones;

        // Se llama cada vez que se mueve el mouse y, si está quieto, diez veces por segundo.
        // clic: dónde se apretó un botón desde la última vez, si pasó.
        public void Vigilar(Punto m, Punto? clic, DateTime ahora)
        {
            if (cerrada || piezas.Count == 0) return;
            bool enMonitor = m.X >= mon.Izq && m.X < mon.Der && m.Y >= mon.Arr && m.Y < mon.Aba + 2;
            bool borde = enMonitor && m.Y >= mon.Aba - 2, encima = Visible_ && Dentro(zona, m);
            // Si entraste por el borde fuera del ancho de la barra, se queda mientras sigas abajo: así un temblor del mouse
            // no la abre y la cierra sin parar. Salir un píxel del cuerpo de la barra la esconde como siempre.
            if (enMonitor && Dentro(zona, m) || !Visible_ && !borde) porBorde = false; else if (borde || Visible_ && enMonitor && m.Y >= mon.Aba - Px(tMargen)) porBorde = true;
            if (Visible_ && porBorde && enMonitor && m.Y >= zona.Arr) encima = true;
            VigilarAbierto(clic);

            // Antes de que llegues al borde ya tengo lista la foto de lo que hay detrás, y el reloj en hora.
            if (!Visible_ && jefe.Ajustes.Barra && enMonitor && m.Y > mon.Aba - mon.Alto / 4 && (ahora - foto).TotalMilliseconds > 250 && !PantallaCompleta()) Fotografiar();
            string hm = ahora.ToString("HH:mm");
            if (hm != minuto) { minuto = hm; lienzo.InvalidateVisual(); }

            if (porTecla >= 0 && (ahora >= fija || clic != null)) DejarDeRecorrer(false);
            if (apretada != null) Arrastrar();
            bool quiere = encima || menuAbierto || Visible_ && (Traslado.Activo || Afuera.HayAjeno && Bandeja.Duenia == mango) || llevo != null || Abierto != null || (borde || !jefe.Ajustes.Ocultar || ahora < fija) && !PantallaCompleta();
            if (!jefe.Ajustes.Barra) quiere = false;        // apagada: solo quedan los ajustes y su menú
            if (siempre == jefe.Ajustes.Ocultar)            // cambiaste el ajuste: se va, cambia de forma escondida y vuelve
            {
                if (Visible_ || EnPantalla) quiere = false;
                else { siempre = !jefe.Ajustes.Ocultar; bloque = null; Acomodar(); jefe.Reservar(); }
            }
            if (quiere != Visible_)
            {
                var r = Stopwatch.StartNew();
                Visible_ = quiere;
                if (quiere) { apariciones++; jefe.Pronto(15); Dispatcher.BeginInvoke((Action)delegate { MirarFondo(120); }, System.Windows.Threading.DispatcherPriority.Background); }
                if (quiere && bloque == null) Fotografiar(true);
                // Empieza a moverse en el acto, y si cambiás de idea a mitad de camino sigue desde donde está.
                Ubicar();
                Animar();
                if (!quiere) Mover(new Punto { X = int.MinValue });
                if (quiere) aparecio = ahora; else Registro.Uso("estuvo a la vista", (ahora - aparecio).TotalMilliseconds);
                if (r.Elapsed.TotalMilliseconds > 12) Registro.Uso(quiere ? "tardó en aparecer" : "tardó en irse", r.Elapsed.TotalMilliseconds);
            }
            if (!Visible_) return;
            Mover(m);
            if ((ahora - foto).TotalMilliseconds > (siempre ? 600 : 180)) Fotografiar();         // debajo de la fija casi nunca cambia nada
        }

        // Con algo abierto hay que mirar los clics de toda la PC, esté donde esté el mouse: si no, nunca se entera de que tocaste afuera.
        public bool Cerca(Punto m) { return Visible_ || Abierto != null || menuAbierto || siempre == jefe.Ajustes.Ocultar || m.X >= mon.Izq && m.X < mon.Der && m.Y > mon.Aba - mon.Alto / 4 && m.Y < mon.Aba + 2 || DateTime.Now < fija || !jefe.Ajustes.Ocultar; }

        // ---------- con el teclado ----------

        int porTecla = -1;

        internal void PorNumero(int n)
        {
            var l = piezas.Where(z => z.T == Tipo.App).ToList();
            if (n >= l.Count) return;
            var v = l[n].A.Ventanas.Where(Nativo.IsWindow).ToList();
            jefe.CerrarPaneles();
            if (v.Count == 0) Saltar(l[n]);
            if (v.Count > 1) Apps.Traer(v[(v.IndexOf(Apps.Duenia(Nativo.GetForegroundWindow())) + 1) % v.Count]);       // cada toque, la siguiente
            else Apps.Clic(l[n].A);
            jefe.Pronto();
        }

        internal void Recorrer(int paso)
        {
            int n = piezas.Count(z => z.T == Tipo.App);
            if (n == 0) return;
            jefe.CerrarPaneles();
            porTecla = porTecla < 0 ? 1 : (porTecla - 1 + paso + n) % n + 1;
            TeclaWindows.Recorriendo = true;
            MostrarUnRato(4);
            foco = porTecla;
            Animar(); lienzo.InvalidateVisual();
        }

        internal void DejarDeRecorrer(bool abrir)
        {
            int i = porTecla;
            if (i < 0) return;
            porTecla = -1; TeclaWindows.Recorriendo = false; fija = DateTime.MinValue; mouseX = -998;      // así Mover vuelve a mirar dónde está el mouse
            if (abrir && i < piezas.Count) Tocar(i);
        }

        public void MostrarUnRato(double segundos) { fija = DateTime.Now.AddSeconds(segundos); }

        internal bool Completa { get { return PantallaCompleta(); } }

        bool PantallaCompleta()
        {
            if (Todas.Abierta && jefe.Ajustes.Ocultar) return true;         // con todas las ventanas desplegadas no asoma
            return Nativo.HayCompleta(mon);
        }

        DateTime atento = DateTime.MinValue, desdeCuando;

        // Algo se está moviendo atrás (cambiaste de ventana): lo sigo cuadro a cuadro mientras dure, no cada tanto.
        public void MirarFondo(int ms = 600)
        {
            if (!Visible_) { foto = DateTime.MinValue; return; }
            DateTime ya = DateTime.Now;
            if (atento < ya) desdeCuando = ya;
            if (atento < ya.AddMilliseconds(ms)) atento = ya.AddMilliseconds(ms);
            Fotografiar();
        }

        void Seguir(bool cambio)
        {
            DateTime ya = DateTime.Now;
            if (!Visible_) return;
            if (cambio) { if (atento < ya) desdeCuando = ya; if (atento < ya.AddMilliseconds(300)) atento = ya.AddMilliseconds(300); }
            if (atento < ya) return;
            // Un video atrás cambia siempre: pasado un segundo y medio bajo el ritmo para no gastar.
            int pausa = (ya - desdeCuando).TotalMilliseconds > 1500 ? 45 : 12;
            Task.Delay(pausa).ContinueWith(delegate { Dispatcher.BeginInvoke((Action)delegate { if (Visible_) Fotografiar(); }); });
        }

        void Fotografiar(bool ya = false)
        {
            if (renovando && !ya) return;
            foto = DateTime.Now;
            int w = Px(Width), h = Px(Height), x = marcoIzq - Px(tLado), y = mon.Aba - h;
            float k = (float)f, techo = Px(tTecho), al = Px(tAlto), radio = Px(tRadio), lado, an, texto;
            Bordes(out lado, out an, out texto);
            bool tapa = EnPantalla && IsVisible;
            int veces = apariciones;
            long huella = bloque == null ? 0 : bloque.F.Huella;
            // El vidrio entero se arma fuera de la interfaz: así aparecer no espera nunca a que se dibuje.
            Func<Bloque> hacer = delegate
            {
                Fondo n = Fondo.Sacar(x, y, w, h, Math.Max(1, (int)Math.Round(1.6 * k)), huella);
                // Si apareció mientras sacaba la foto, puede haber salido ella misma: esa foto no sirve.
                if (n == null || !tapa && veces != apariciones) return null;
                var b = new Bloque { F = n, X = lado, Y = techo, An = an, Al = al, Radio = radio, K = k, Texto = texto, LetraClara = textoClaro };
                b.Dibujar(0, w);
                return b;
            };
            Action<Bloque> poner = delegate(Bloque n)
            {
                if (!tapa && veces != apariciones) foto = DateTime.MinValue;       // la repito ya, sin mí adentro
                if (n == null || cerrada || w != Px(Width) || h != Px(Height)) return;
                bool primera = bloque == null;
                var viejo = bloque;
                bloque = n;
                if (viejo != null && viejo != n) viejo.Soltar();
                Ensanchar();             // por si cambió de ancho mientras sacaba la foto
                PintarVidrio(true);
                if (jefe.Ajustes.Bolita) PintarGota();
                if (primera || bloque.LetraClara != textoClaro) { textoClaro = bloque.LetraClara; lienzo.InvalidateVisual(); }
            };
            if (ya) { poner(hacer()); UpdateLayout(); return; }
            renovando = true;
            Task.Run(hacer).ContinueWith(delegate(Task<Bloque> r)
            {
                Dispatcher.BeginInvoke((Action)delegate
                {
                    renovando = false;
                    if (r.IsFaulted) { Registro.Error(r.Exception); return; }
                    Registro.Medir("cambiar fondo", delegate { poner(r.Result); });
                    Seguir(r.Result != null);
                });
            });
        }

        // ---------- paneles ----------

        // El panel queda abierto, con la barra, hasta que hacés clic afuera, Escape o tocás el mismo ícono.
        void VigilarAbierto(Punto? clic)
        {
            if (menu != null && menuAbierto && Nativo.DeOtroPrograma(Nativo.GetForegroundWindow())) menu.IsOpen = false;
            if (Abierto == null || Ui.MenuAbierto) return;
            if (porArrastre && !Nativo.Apretada(1)) { porArrastre = false; CerrarAbierto(); return; }
            var c = (ICerrable)Abierto;
            bool adentro = clic != null && c.Contiene(clic.Value);
            // También se va si pasaste a otra ventana sin clic (Alt+Tab), o con uno que Windows no deja ver (sobre un programa de administrador).
            // Recién abierto, o si acabás de tocar algo del panel, el cambio puede ser cosa suya: ese no cuenta.
            DateTime ya = DateTime.Now;
            if (adentro) tolera = ya.AddMilliseconds(1500);
            IntPtr v = Nativo.LeerFrente();
            bool ajena = Nativo.DeOtroPrograma(v);
            if (ajena && ya < tolera) frente = v;
            bool paso = ajena && v != frente && !porArrastre;
            if (clic != null && !adentro && !SobreIcono(clic.Value) || Nativo.Apretada(0x1B) && !c.UsaEscape || c.PerdioElFoco || paso) CerrarAbierto();
        }

        IntPtr frente;                  // la ventana que estabas usando cuando se abrió el panel
        DateTime tolera;

        internal void CambioElFrente() { if (Abierto != null) VigilarAbierto(null); }

        // En un ícono de esta barra decide el ícono: el mismo cierra y otro cambia de panel.
        bool SobreIcono(Punto p)
        {
            if (!Visible_ || !Dentro(zona, p)) return false;
            double x = (p.X - marcoIzq) / Escala + tLado;
            return piezas.Any(z => x >= z.X && x < z.X + z.W);
        }

        // Nadie la está usando y no hay un juego en esta pantalla.
        internal bool Tranquila { get { return Abierto == null && !menuAbierto && llevo == null && !Traslado.Activo && !PantallaCompleta() && (!Visible_ || siempre && !Dentro(zona, Nativo.LeerMouse())); } }

        internal bool Muestra(Tipo t) { return Abierto != null && t.Equals(duenio); }

        public void CerrarAbierto()
        {
            var a = Abierto;
            Abierto = null; duenio = null; porArrastre = false;
            if (a != null) { a.Close(); Animar(); }
        }

        void Abrir(object quien, Pieza p, Func<double, double, Window> crear)
        {
            bool mismo = quien.Equals(duenio);
            jefe.CerrarPaneles();
            if (mismo) return;
            // Medio del ícono y techo de la barra, en píxeles de pantalla.
            double cx = Centro(p), piso = Piso;
            var r = Stopwatch.StartNew();
            frente = Nativo.LeerFrente(); tolera = DateTime.Now.AddMilliseconds(500);
            var v = crear(cx, piso);
            Abierto = v; duenio = quien;
            Mostrar(v);
            Animar();
            string nombre = v.GetType().Name;
            Dispatcher.BeginInvoke((Action)delegate { Registro.Uso("abrió " + nombre, r.Elapsed.TotalMilliseconds); }, System.Windows.Threading.DispatcherPriority.Loaded);
        }

        public void AbrirPanel(Tipo t)
        {
            var p = piezas.FirstOrDefault(z => z.T == (t == Tipo.Ajustes ? Tipo.Bandeja : t == Tipo.Escenas ? Tipo.Reloj : t));
            if (p == null) return;
            Abrir(t, p, delegate(double cx, double piso)
            {
                if (t == Tipo.Bandeja) Bandeja.Duenia = mango;
                switch (t)
                {
                    case Tipo.Inicio: case Tipo.Bandeja: case Tipo.Sistema: case Tipo.Reloj: return Sacar(t, cx, piso);
                    case Tipo.Ajustes: return new PanelAjustes(Monitor, mon.Izq + mon.Ancho / 2.0, piso, jefe);
                    default: return new PanelEscenas(Monitor, cx, piso, jefe);
                }
            });
        }

        // ---------- paneles listos de antemano ----------

        static readonly Tipo[] conPanel = { Tipo.Reloj, Tipo.Bandeja, Tipo.Sistema, Tipo.Inicio };
        readonly Dictionary<Tipo, Panel_> listos = new Dictionary<Tipo, Panel_>();
        static internal bool Listos_ = true;           // para comparar en las pruebas

        double Centro(Pieza p) { return marcoIzq + (p.X - tLado + p.W / 2) * Escala; }
        double Piso { get { return zona.Arr - 10 * f; } }

        Panel_ Crear(Tipo t, double cx, double piso)
        {
            return t == Tipo.Inicio ? new PanelInicio(jefe, Monitor, cx, piso) : t == Tipo.Bandeja ? new PanelBandeja(Monitor, cx, piso) : t == Tipo.Sistema ? (Panel_)new PanelSonido(Monitor, cx, piso) : new PanelReloj(Monitor, cx, piso);
        }

        Panel_ Nuevo(Tipo t, double cx, double piso)
        {
            var n = Crear(t, cx, piso);
            n.PideOtro = Renovar;
            if (Listos_) { n.Queda = true; listos[t] = n; }
            return n;
        }

        Panel_ Sacar(Tipo t, double cx, double piso)
        {
            Panel_ g;
            if (listos.TryGetValue(t, out g))
            {
                bool sirve = false;
                Registro.Medir("ver si el panel sirve", delegate { sirve = g.Sirve(piso); }, 4);
                if (sirve) { g.Mudar(cx, piso); return g; }
                Registro.Uso("rearmó " + t);
                Olvidar(g);
            }
            return Nuevo(t, cx, piso);
        }

        void Olvidar(Panel_ g)
        {
            foreach (var t in conPanel) { Panel_ x; if (listos.TryGetValue(t, out x) && x == g) listos.Remove(t); }
            g.Queda = false;
            if (g.Presente) g.Close(); else g.Tirar();
        }

        void Mostrar(Window v)
        {
            var p = v as Panel_;
            Action fin = delegate { if (Abierto == v) { Abierto = null; duenio = null; } Animar(); };
            if (p == null) { v.Closed += delegate { fin(); }; v.Show(); return; }
            if (!p.Enganchado) { p.Enganchado = true; p.AlCerrar += fin; }
            p.Aparecer();
        }

        // Con todo quieto, arma el que falte. De a uno, así no se siente. Devuelve si hizo algo.
        internal bool Alistar()
        {
            if (!Listos_ || !jefe.Ajustes.Barra || cerrada || bloque == null || animando || !Tranquila || Nativo.LeerMouse().Y > mon.Aba - mon.Alto / 5 && Dentro(mon, Nativo.LeerMouse())) return false;
            foreach (var t in conPanel)
            {
                Panel_ g;
                var p = piezas.FirstOrDefault(z => z.T == t);
                if (p == null) continue;
                if (listos.TryGetValue(t, out g)) { if (g.Presente || g.Sirve(Piso)) continue; Olvidar(g); }
                Nuevo(t, Centro(p), Piso).Preparar();
                return true;
            }
            if (Globo == null) { Globo = new GloboVolumen(Monitor, PisoDeCartel); Globo.Preparar(); return true; }
            return false;
        }

        // Con la barra apagada no hace falta tener paneles armados. El que esté abierto (los ajustes) sigue.
        internal void SoltarListos() { foreach (var g in listos.Values.ToList()) Olvidar(g); }

        internal void OlvidarTodo() { foreach (var g in listos.Values.ToList()) Olvidar(g); }

        // Para las pruebas: con todo quieto, cada cosa va pegada a la anterior, en su lugar y adentro de la barra.
        internal string Desacomodada()
        {
            string r = ""; double x = tLado + corrido + tBorde;
            foreach (var p in piezas) { if (p.T == Tipo.Bandeja) x += M(16); if (Math.Abs(p.X + p.Corre - x) > 0.6 || p.Nace != 1) r += p.T + " en " + (p.X + p.Corre).ToString("0") + " y va en " + x.ToString("0") + " "; x += p.W; }
            if (Math.Abs(visto - ancho) > 0.6 || Math.Abs(x + tBorde - tLado - corrido - ancho) > 0.6) r += "ancho " + visto.ToString("0") + " de " + ancho.ToString("0");
            return r;
        }

        internal int CuantosListos { get { return listos.Count; } }

        // ---------- animación ----------

        void Animar()
        {
            if (animando || cerrada) return;
            animando = true;
            antes = TimeSpan.Zero;
            CompositionTarget.Rendering += Cuadro;
        }

        static void Resorte(ref double x, ref double v, double meta, double fuerza, double freno, double dt)
        {
            for (int i = 0; i < 6; i++)
            {
                v += ((meta - x) * fuerza - v * freno) * dt / 6;
                x += v * dt / 6;
            }
        }

        void Cuadro(object s, EventArgs e) { Registro.Medir("animar", delegate { Paso(e); }); }

        void Paso(EventArgs e)
        {
            TimeSpan t = ((RenderingEventArgs)e).RenderingTime;
            if (t == antes) return;
            double dt = antes == TimeSpan.Zero ? 0.016 : Math.Min(0.03, (t - antes).TotalSeconds);
            // Fluidez de verdad: cuántos cuadros tuvo cada animación y cuál fue el más lento.
            double ahora = reloj.Elapsed.TotalMilliseconds, hueco = antes == TimeSpan.Zero ? 0 : ahora - ultimoCuadro;
            if (antes == TimeSpan.Zero) { cuadros = 0; peorCuadro = 0; empezo = ahora; }
            ultimoCuadro = ahora; cuadros++; peorCuadro = Math.Max(peorCuadro, hueco);
            if (AlCuadro != null) AlCuadro(this);
            antes = t;
            bool quieto = true, seMueven = false;
            double lugar = baja.Y, donde = Visible_ ? 0 : Fuera;
            Resorte(ref lugar, ref velBaja, donde, Visible_ ? 1500 : 1900, Visible_ ? 74 : 86, dt);
            if (Math.Abs(lugar - donde) < 0.3 && Math.Abs(velBaja) < 12) { lugar = donde; velBaja = 0; } else quieto = false;
            baja.Y = lugar;
            bool afuera = !Visible_ && lugar == donde;
            for (int i = 0; i < piezas.Count; i++)
            {
                var p = piezas[i];
                bool esIcono = p.T == Tipo.App || p.T == Tipo.Inicio, abierta = Abierta(p);
                double meta = esIcono && (i == foco || abierta) ? 1.18 : 1, luz = esIcono ? 0 : abierta ? 56 : i == foco ? 36 : 0;      // solo el señalado, o el que tiene algo abierto
                Resorte(ref p.Luz, ref p.VelLuz, luz, 700, 53, dt);
                if (Math.Abs(p.Luz - luz) > 0.5) { quieto = false; seMueven = true; } else { p.Luz = luz; p.VelLuz = 0; }
                Resorte(ref p.Escala, ref p.Vel, meta, 620, 30, dt);          // con un rebotecito
                Resorte(ref p.Salto, ref p.VelSalto, 0, 320, 15, dt);
                double corre = p == llevo ? mouseX - (p.X + p.W / 2) - agarre : 0;
                if (p == llevo) { p.Corre = corre; p.VelCorre = 0; } else Resorte(ref p.Corre, ref p.VelCorre, corre, 420, 34, dt);
                if (p == llevo || Math.Abs(p.Corre) > 0.2 || Math.Abs(p.VelCorre) > 3) { quieto = false; seMueven = true; } else p.Corre = p.VelCorre = 0;
                if (Math.Abs(p.Escala - meta) > 0.003 || Math.Abs(p.Vel) > 0.05 || Math.Abs(p.Salto) > 0.2 || Math.Abs(p.VelSalto) > 3) { quieto = false; seMueven = true; }
                else { p.Escala = meta; p.Vel = p.Salto = p.VelSalto = 0; }
            }
            foreach (var p in piezas)
            {
                if (p.Nace == 1 && p.VelNace == 0) continue;
                Resorte(ref p.Nace, ref p.VelNace, 1, 300, 23, dt);
                if (Math.Abs(p.Nace - 1) < 0.004 && Math.Abs(p.VelNace) < 0.05) { p.Nace = 1; p.VelNace = 0; } else quieto = false;
                seMueven = true;
            }
            for (int i = idas.Count - 1; i >= 0; i--)
            {
                var p = idas[i];
                Resorte(ref p.Nace, ref p.VelNace, 0, 420, 41, dt);
                Resorte(ref p.Corre, ref p.VelCorre, 0, 420, 34, dt);
                if (p.Nace < 0.03) idas.RemoveAt(i); else quieto = false;
                seMueven = true;
            }
            if (visto != ancho || velVisto != 0)
            {
                Resorte(ref visto, ref velVisto, ancho, 420, 34, dt);
                if (Math.Abs(visto - ancho) < 0.2 && Math.Abs(velVisto) < 3) { visto = ancho; velVisto = 0; } else quieto = false;
                crece = true;
            }
            bool conCartel = Visible_ && foco >= 0 && foco < piezas.Count && !menuAbierto && Abierto == null && llevo == null && !Traslado.Activo && !Afuera.HayAjeno;
            if (conCartel) deCartel = piezas[foco];
            Resorte(ref cartel, ref velCartel, conCartel ? 1 : 0, 700, 53, dt);
            if (Math.Abs(cartel - (conCartel ? 1 : 0)) > 0.01) { quieto = false; seMueven = true; } else { cartel = conCartel ? 1 : 0; velCartel = 0; }
            var avance = piezas.Any(z => z.T == Tipo.App && SinFin(z.A));
            if (avance) { quieto = false; seMueven = true; }
            if (!Liquido(dt)) quieto = false;
            if (crece && (toca || visto == ancho)) { crece = false; if (Ensanchar()) PintarVidrio(true); }
            if (afuera) { gotaT = velGT = 0; gotaEn = -1; capaGota.Visibility = Visibility.Hidden; }
            if (afuera) quieto = true;             // ya no se ve: no sigo dibujando
            // Los íconos y la onda se redibujan en el mismo cuadro: cada cuadro distinto obliga a Windows a recomponer toda la barra.
            if (iconosEnMovimiento || seMueven) faltanIconos = true;
            if (faltanIconos && (toca || !seMueven) && !Apagado.Contains("iconos")) { lienzo.InvalidateVisual(); faltanIconos = false; }
            iconosEnMovimiento = seMueven;
            if (!quieto) return;
            CompositionTarget.Rendering -= Cuadro;
            animando = false;
            if (peorCuadro > 45 && Visible_) Registro.Uso("animación con un tirón, " + cuadros + " cuadros en " + (ahora - empezo).ToString("0") + " ms, el peor", peorCuadro);
            if (Visible_) return;
            Ubicar();                         // terminó de irse: la guardo fuera de la pantalla
            Quietos();
            if (!siempre && caben - ancho < tPaso * 2 && caben < mon.Ancho / Escala - tLado * 2 - 1) Acomodar();       // y le dejo lugar para crecer la próxima
        }

        bool iconosEnMovimiento, crece;
        static readonly Stopwatch reloj = Stopwatch.StartNew();
        double ultimoCuadro, peorCuadro, empezo;
        int cuadros;
        internal static Action<Barra> AlCuadro = null;       // para las pruebas
        double cartel, velCartel;            // cuánto se ve el cartel de arriba, y de quién es
        Pieza deCartel;

        bool Abierta(Pieza p) { return duenio != null && (p.T == Tipo.App ? duenio.Equals(p.A.Clave) : duenio.Equals(p.T)); }
        static bool SinFin(Programa a) { var m = Progreso.De(a.Ventanas); return m != null && m.Estado == 1; }

        // Mueve la onda. Devuelve true cuando se quedó quieta.
        bool Liquido(double dt)
        {
            if (bloque == null) { toca = true; return true; }
            bool sobre = foco >= 0;
            double ax = ondaX, ao = onda, metaX = sobre ? foco < piezas.Count && (piezas[foco].T == Tipo.App || piezas[foco].T == Tipo.Inicio) ? piezas[foco].X + piezas[foco].W / 2 + piezas[foco].Corre : mouseX : ondaX;
            if (onda < 0.03 && sobre) { ondaX = metaX; velOndaX = 0; }           // nace debajo del mouse
            Resorte(ref ondaX, ref velOndaX, metaX, 330, 27, dt);
            Resorte(ref onda, ref velOnda, sobre ? 1 : 0, 300, 19, dt);
            bool q1 = Math.Abs(ondaX - metaX) < 0.2 && Math.Abs(velOndaX) < 3 && Math.Abs(onda - (sobre ? 1 : 0)) < 0.004 && Math.Abs(velOnda) < 0.04;
            if (q1) { ondaX = metaX; onda = sobre ? 1 : 0; velOnda = velOndaX = 0; }
            // Como mucho unas 120 veces por segundo, aunque el monitor sea de 180 o 240.
            sinPintar += dt;
            toca = sinPintar > 0.0078 || q1;
            if (Math.Abs(ax - ondaX) > 0.05 || Math.Abs(ao - onda) > 0.0005) falta = true;
            if (toca && falta && !Apagado.Contains("onda")) { PintarVidrio(false); falta = false; }

            bool q2 = Bolita(sobre, dt);
            if (toca) sinPintar = 0;
            return q1 && q2;
        }

        // La bolita se apoya arriba del ícono señalado, centrada a lo ancho. Cae y crece al apuntar, y se achica y se va al dejar de apuntar.
        bool Bolita(bool sobre, double dt)
        {
            if (!jefe.Ajustes.Bolita) { capaGota.Visibility = Visibility.Hidden; gotaT = velGT = 0; gotaEn = -1; return true; }
            sobre = sobre && foco < piezas.Count && (piezas[foco].T == Tipo.App || piezas[foco].T == Tipo.Inicio);
            int en = sobre ? foco : -1;
            double gx = gotaX, gy = gotaPiso - 9 * f / Escala, tam = 0;
            if (en >= 0)
            {
                var p = piezas[en];
                gx = p.X + p.W / 2 + p.Corre;
                gy = tTecho + tAlto / 2 + tIcono / 2 - 3 * f / Escala + p.Salto - tIcono * p.Escala - 1 * f / Escala;
                gotaPiso = gy;
                tam = 1;
            }
            if (double.IsNaN(gx) || en < 0 && gotaT < 0.05) { gotaT = velGT = 0; gotaEn = -1; capaGota.Visibility = Visibility.Hidden; return true; }
            if (double.IsNaN(gotaX) || gotaT < 0.04) { gotaX = gx; gotaY = gy - 16 * f / Escala; velGX = velGY = 0; }      // entra desde arriba
            if (en != gotaEn)      // cambia de ícono: salta en arco, más alto cuanto más lejos
            {
                if (gotaEn >= 0 && en >= 0) velGY -= Math.Min(620, 170 + Math.Abs(gx - gotaX) * 2.1) * f / Escala;
                gotaEn = en;
            }
            Resorte(ref gotaX, ref velGX, gx, 185, 19, dt);
            Resorte(ref gotaY, ref velGY, gy, 250, 19, dt);
            if (en >= 0) Resorte(ref gotaT, ref velGT, tam, 280, 20, dt); else Resorte(ref gotaT, ref velGT, 0, 520, 46, dt);     // al irse, sin rebote
            bool q = Math.Abs(gotaX - gx) < 0.15 && Math.Abs(gotaY - gy) < 0.15 && Math.Abs(velGX) < 2 && Math.Abs(velGY) < 2 && Math.Abs(gotaT - tam) < 0.005 && Math.Abs(velGT) < 0.05;
            if (q) { gotaX = gx; gotaY = gy; gotaT = tam; velGX = velGY = velGT = 0; }
            if (toca || q) PintarGota();
            return q;
        }

        public void Refrescar() { Animar(); }

        // Después de suspender, lo primero que se dibuja tarda: lo hago ahora, escondida, y no cuando me llamás.
        public void Entibiar()
        {
            if (Visible_ || cerrada || bloque == null) return;
            PintarVidrio(true);
            lienzo.InvalidateVisual();
            Fotografiar();
        }

        double ondaPintada, sinPintar;
        internal static string Apagado = "";       // solo para medir en las pruebas
        bool falta, toca, faltanIconos;

        void PintarVidrio(bool todo)
        {
            int w = bloque.F.W, h = bloque.F.H;
            if (lamina == null || lamina.PixelWidth != w || lamina.PixelHeight != h) { lamina = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null); capaVidrio.Source = lamina; todo = true; }
            // En las puntas la cresta se queda un poco adentro y más baja, para no deformar la esquina.
            float punta = (float)(56 * f), izq = bloque.X + punta, der = bloque.X + bloque.An - punta, quiero = (float)(ondaX * Escala);
            float cresta = der > izq ? Math.Max(izq, Math.Min(der, quiero)) : quiero;
            bloque.OndaX = cresta; bloque.Onda = (float)Math.Max(0, onda) * Math.Max(0.55f, 1 - Math.Abs(cresta - quiero) / punta);
            int a = 0, b = w;
            if (!todo)       // solo la parte que la onda toca ahora o tocaba recién
            {
                double r = 86 * f;
                a = Math.Max(0, (int)(Math.Min(ondaX, ondaPintada) * Escala - r)); b = Math.Min(w, (int)(Math.Max(ondaX, ondaPintada) * Escala + r));
            }
            ondaPintada = ondaX;
            if (b <= a) return;
            bloque.Dibujar(a, b);
            lamina.WritePixels(new Int32Rect(a, 0, b - a, todo ? h : bloque.HastaFila), bloque.Px, w * 4, a);
        }

        void PintarGota()
        {
            if (bloque == null || double.IsNaN(gotaX) || gotaT < 0.05) { capaGota.Visibility = Visibility.Hidden; return; }
            double radio = 11 * f * gotaT;
            int lado = (int)Math.Ceiling(11 * f * 1.25 * 4.4) + 4;
            if (laminaGota == null || lado != ladoGota)
            {
                ladoGota = lado; pxGota = new int[lado * lado];
                capaGota.Source = laminaGota = new WriteableBitmap(lado, lado, 96, 96, PixelFormats.Pbgra32, null);
                capaGota.Width = capaGota.Height = lado / Escala;
            }
            double cx = gotaX * Escala, cy = gotaY * Escala, vel = Math.Sqrt(velGX * velGX + velGY * velGY);
            int ox = (int)Math.Floor(cx - lado / 2.0), oy = (int)Math.Floor(cy - lado / 2.0);
            PrepararMirada();
            Gota.Dibujar(pxGota, lado, ox, oy, (float)cx, (float)cy, (float)radio, (float)Math.Min(0.34, vel / 1900), vel < 1 ? 1 : (float)(velGX / vel), vel < 1 ? 0 : (float)(velGY / vel), Mirada);
            laminaGota.WritePixels(new Int32Rect(0, 0, lado, lado), pxGota, lado * 4, 0);
            Canvas.SetLeft(capaGota, ox / Escala); Canvas.SetTop(capaGota, oy / Escala);
            capaGota.Visibility = Visibility.Visible;
        }

        // Lo que la gota ve abajo: fondo, vidrio e íconos cercanos.
        struct IconoCerca { public int[] Px; public int Lado; public float X, Y, Z; }
        IconoCerca[] cerca = new IconoCerca[0];

        void PrepararMirada()
        {
            var l = new List<IconoCerca>();
            bool carga;
            foreach (var p in piezas)
            {
                if (p.T != Tipo.App || Math.Abs(p.X + p.W / 2 - gotaX) > tPaso * 1.6) continue;
                double z = tIcono * p.Escala;
                var s = Apps.IconoYa(p.A, (int)Math.Round(tIcono * Escala), out carga) as BitmapSource;
                if (s == null) continue;
                l.Add(new IconoCerca { Px = Nitido.Crudo(s), Lado = s.PixelWidth, X = (float)((p.X + p.W / 2 + p.Corre - z / 2) * Escala), Y = (float)((tTecho + tAlto / 2 + tIcono / 2 - 3 * f / Escala - z + p.Salto) * Escala), Z = (float)(z * Escala) });
            }
            cerca = l.ToArray();
        }

        void Mirada(float x, float y, out float r, out float g, out float b)
        {
            var F = bloque.F;
            r = F.Canal(F.Px, x, y, 16); g = F.Canal(F.Px, x, y, 8); b = F.Canal(F.Px, x, y, 0);
            Encimar(bloque.Px, F.W, F.H, x, y, ref r, ref g, ref b);
            foreach (var i in cerca) Encimar(i.Px, i.Lado, i.Lado, (x - i.X) / i.Z * i.Lado, (y - i.Y) / i.Z * i.Lado, ref r, ref g, ref b);
        }

        static void Encimar(int[] p, int w, int h, float x, float y, ref float r, ref float g, ref float b)
        {
            x -= 0.5f; y -= 0.5f;
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
            if (i < 0 || j < 0 || i >= w - 1 || j >= h - 1) return;
            float u = x - i, v = y - j, a = 0, rr = 0, gg = 0, bb = 0;
            for (int q = 0; q < 4; q++)
            {
                float peso = ((q & 1) == 0 ? 1 - u : u) * (q < 2 ? 1 - v : v);
                int c = p[(j + (q >> 1)) * w + i + (q & 1)];
                a += peso * (c >> 24 & 255); rr += peso * (c >> 16 & 255); gg += peso * (c >> 8 & 255); bb += peso * (c & 255);
            }
            a = 1 - a / 255;
            r = r * a + rr; g = g * a + gg; b = b * a + bb;
        }

        // ---------- arrastrar para ordenar ----------

        Pieza apretada, llevo;
        double apretadaX, agarre;

        void Arrastrar()
        {
            if (!Nativo.Apretada(1)) { Soltar(); return; }
            if (llevo == null)
            {
                if (mouseX < 0 || Math.Abs(mouseX - apretadaX) < 7 * f / Escala) return;
                llevo = apretada;
                agarre = apretadaX - (llevo.X + llevo.W / 2);
                jefe.CerrarPaneles();
            }
            double x = mouseX < 0 ? llevo.X + llevo.W / 2 : mouseX - agarre;
            var apps = piezas.Where(p => p.T == Tipo.App).ToList();
            int de = apps.IndexOf(llevo), a = Math.Max(0, Math.Min(apps.Count - 1, (int)Math.Floor((x - apps[0].X) / tPaso)));
            if (a != de)
            {
                double x0 = apps[0].X;
                apps.RemoveAt(de); apps.Insert(a, llevo);
                for (int i = 0; i < apps.Count; i++)
                {
                    double nueva = x0 + i * tPaso;
                    if (apps[i] != llevo) apps[i].Corre += apps[i].X - nueva;       // se ve donde estaba y se desliza a su lugar
                    apps[i].X = nueva;
                    piezas[i + 1] = apps[i];
                }
                foco = piezas.IndexOf(llevo);
            }
            Animar();
        }

        void Soltar()
        {
            apretada = null;
            if (llevo == null) return;
            llevo = null;
            var claves = piezas.Where(p => p.T == Tipo.App).Select(p => p.A.Clave).ToList();
            firma = Firma(claves, piezas.Where(p => p.T == Tipo.Oculto).Select(p => p.O).ToList());
            jefe.Ordenar(claves);
            Animar();
        }

        void Saltar(Pieza p) { p.VelSalto = -300 * f; Animar(); }

        void Mover(Punto m)
        {
            bool dentro = Dentro(zona, m);
            double x = dentro ? (m.X - marcoIzq) / Escala + tLado : -999;
            int nuevo = dentro ? piezas.FindIndex(z => x >= z.X && x < z.X + z.W) : -1;
            if (porTecla >= 0) { if (Math.Abs(x - mouseX) < 0.5) return; DejarDeRecorrer(false); }
            if (Math.Abs(x - mouseX) < 0.5 && nuevo == foco) return;
            mouseX = x;
            if (nuevo == foco)
            {
                if (foco >= 0 && piezas[foco].T != Tipo.App && piezas[foco].T != Tipo.Inicio) Animar();      // la onda acompaña al mouse
                return;
            }
            foco = nuevo;
            Panel_ listo;
            if (foco >= 0 && Abierto == null && listos.TryGetValue(piezas[foco].T, out listo)) listo.Apuntado(Centro(piezas[foco]), Piso);
            Cursor = foco >= 0 ? Cursors.Hand : Cursors.Arrow;
            Animar();
            lienzo.InvalidateVisual();
        }

        // ---------- clics ----------

        internal void Tocar(int i)
        {
            var p = piezas[i];
            if (p.T == Tipo.Idioma) { jefe.CerrarPaneles(); Teclado.Siguiente(); jefe.IdiomaPronto(); return; }
            if (p.T == Tipo.Oculto) { TocarOculto(p, false, false); return; }
            if (p.T != Tipo.App) { AbrirPanel(p.T); return; }
            var v = p.A.Ventanas.Where(Nativo.IsWindow).ToList();
            if (v.Count > 1 && !Nativo.Apretada(0x10))
            {
                Abrir(p.A.Clave, p, delegate(double cx, double piso) { return new Vistas(p.A, Monitor, cx, piso); });
                return;
            }
            jefe.CerrarPaneles();
            if (v.Count > 0 && Nativo.Apretada(0x10)) { Saltar(p); Apps.Lanzar(p.A); return; }       // Mayúsculas + clic: otra ventana
            if (v.Count == 0) Saltar(p);
            Apps.Clic(p.A);
            jefe.Pronto();
        }

        // Como en Windows: en una app, solo lo de esa app; en el resto de la barra, lo de la barra.
        internal void Menu(Programa a, Tipo donde = Tipo.App)
        {
            var p = a != null ? piezas.FirstOrDefault(z => z.A != null && z.A.Clave == a.Clave) : piezas.FirstOrDefault(z => z.T == donde && donde != Tipo.App);
            jefe.CerrarPaneles();
            var m = Ui.NuevoMenu();
            if (a != null)
            {
                foreach (var g in Recientes.De(a))
                {
                    if (g.Cosas.Count == 0) continue;
                    Ui.Titulo(m, g.Titulo);
                    foreach (var c in g.Cosas)
                    {
                        var abrir = c.Abrir;
                        Ui.Opcion(m, Ui.Corto(c.Nombre, 46), abrir);
                    }
                    Ui.Raya(m);
                }
                Ui.Opcion(m, a.Ventanas.Count > 0 ? Tr.E("Abrir otra ventana", "Open another window") : Tr.E("Abrir", "Open"), delegate { Apps.Lanzar(a); });
                Ui.Opcion(m, a.Fijado ? Tr.E("Desfijar de la barra", "Unpin from the bar") : Tr.E("Fijar en la barra", "Pin to the bar"), delegate { jefe.Fijar(a); });
                Ui.Final(m, a.Ventanas.Count == 0 ? null : a.Ventanas.Count == 1 ? Tr.E("Cerrar ventana", "Close window") : Tr.E("Cerrar todas las ventanas", "Close all windows"), delegate
                {
                    foreach (IntPtr v in a.Ventanas) Nativo.Cerrar(v);
                    jefe.Pronto();
                });
                Desplegar(m, p);
                return;
            }
            // Lo que en Windows sale con clic derecho en cada lugar.
            foreach (string o in donde == Tipo.Inicio ? new[] { Tr.E("Configuración|ms-settings:", "Settings|ms-settings:"), Tr.E("Explorador de archivos|explorer.exe", "File Explorer|explorer.exe"), "Terminal|wt.exe", Tr.E("Aplicaciones instaladas|ms-settings:appsfeatures", "Installed apps|ms-settings:appsfeatures"), Tr.E("Administrador de dispositivos|devmgmt.msc", "Device Manager|devmgmt.msc") }
                : donde == Tipo.Sistema ? new[] { Tr.E("Mezclador de volumen|ms-settings:apps-volume", "Volume mixer|ms-settings:apps-volume"), Tr.E("Configuración de sonido|ms-settings:sound", "Sound settings|ms-settings:sound"), Tr.E("Configuración de red|ms-settings:network", "Network settings|ms-settings:network") }.Concat(jefe.Bateria == null ? new string[0] : new[] { Tr.E("Batería y energía|ms-settings:batterysaver", "Power and battery|ms-settings:batterysaver") }).ToArray()
                : donde == Tipo.Reloj ? new[] { Tr.E("Ajustar fecha y hora|ms-settings:dateandtime", "Adjust date and time|ms-settings:dateandtime"), Tr.E("Configurar notificaciones|ms-settings:notifications", "Notification settings|ms-settings:notifications") }
                : donde == Tipo.Bandeja ? new[] { Tr.E("Aplicaciones de inicio|ms-settings:startupapps", "Startup apps|ms-settings:startupapps") } : new string[0])
            {
                string[] q = o.Split('|');
                Ui.Opcion(m, q[0], delegate { Apps.Abrir(q[1]); });
            }
            if (m.Items.Count > 0) Ui.Raya(m);
            Ui.Opcion(m, Tr.E("Escenas", "Scenes"), delegate { AbrirPanel(Tipo.Escenas); });
            Ui.Opcion(m, Tr.E("Mostrar el escritorio", "Show desktop"), Apps.Escritorio);
            Ui.Raya(m);
            Ui.Opcion(m, Tr.E("Ajustes de Shoreglass", "Shoreglass settings"), delegate { AbrirPanel(Tipo.Ajustes); });
            Ui.Final(m);
            Desplegar(m, p);
        }

        // El del ícono de Shoreglass, en la flechita: el único lugar desde donde se cierra.
        public void MenuPropio()
        {
            jefe.CerrarPaneles();
            var m = Ui.NuevoMenu();
            Ui.Opcion(m, Tr.E("Ajustes", "Settings"), delegate { AbrirPanel(Tipo.Ajustes); });
            var a = jefe.Ajustes;
            Ui.Raya(m);
            Ui.Opcion(m, (a.Barra ? "✓  " : "     ") + Tr.E("Barra de tareas", "Taskbar"), delegate { jefe.PonerBarra(!a.Barra); });
            Ui.Opcion(m, (a.Isla ? "✓  " : "     ") + Tr.E("Isla", "Island"), delegate { jefe.PonerIsla(!a.Isla); });
            if (a.Isla && jefe.Nucleo != null)
            {
                Ui.Raya(m);
                foreach (int min in new[] { 5, 10, 25, 60 }) { int q = min; Ui.Opcion(m, Tr.E("Timer de ", "") + (q == 60 ? Tr.E("una hora", "1 hour timer") : q + Tr.E(" minutos", " minute timer")), delegate { jefe.Nucleo.Timer(q); }); }
            }
            Ui.Final(m, Tr.E("Cerrar Shoreglass", "Quit Shoreglass"), delegate { Application.Current.Shutdown(); });
            Desplegar(m);
        }

        void MenuIdioma()
        {
            var l = Teclado.Lista();            // antes de abrir el menú, que se queda con el foco
            jefe.CerrarPaneles();
            var m = Ui.NuevoMenu();
            foreach (var o in l)
            {
                var hkl = o.Hkl;
                IntPtr v = jefe.Activa;
                Ui.Opcion(m, (o.Actual ? "✓  " : "     ") + o.Nombre, delegate { Nativo.SetForegroundWindow(v); Teclado.Elegir(hkl); jefe.IdiomaPronto(); });
            }
            Ui.Raya(m);
            Ui.Opcion(m, Tr.E("Configurar idiomas", "Language settings"), delegate { Apps.Abrir("ms-settings:regionlanguage"); });
            Ui.Final(m);
            Desplegar(m, piezas.FirstOrDefault(z => z.T == Tipo.Idioma));
        }

        // Sale arriba de la barra, centrado en el ícono y del tamaño de esta pantalla. Sin pieza, donde está el mouse.
        void Desplegar(ContextMenu m, Pieza p = null)
        {
            menuAbierto = true; menu = m;
            IntPtr v = Nativo.GetForegroundWindow(), volver = Nativo.DeOtroPrograma(v) ? v : jefe.Activa;
            m.Closed += delegate
            {
                if (menu != m) return;      // el aviso llega 150 ms tarde: puede haber otro abierto
                menuAbierto = false; menu = null; Animar();
                // El menú le dio el foco a la barra. Si lo que elegiste no abrió nada, vuelve a la ventana que estabas usando.
                Task.Delay(250).ContinueWith(delegate
                {
                    Dispatcher.BeginInvoke((Action)delegate
                    {
                        if (!menuAbierto && Nativo.LeerFrente() == mango && Nativo.IsWindowVisible(volver) && !Nativo.IsIconic(volver)) Nativo.PonerFrente(volver);
                    });
                });
            };
            m.LayoutTransform = new ScaleTransform(f / Escala, f / Escala);
            m.Placement = PlacementMode.MousePoint;
            if (p != null)
            {
                m.PlacementTarget = lienzo; m.Placement = PlacementMode.Custom;
                m.CustomPopupPlacementCallback = delegate(Size s, Size t, Point o) { return new[] { new CustomPopupPlacement(new Point((p.X + p.W / 2) * Escala - s.Width / 2, tTecho * Escala - s.Height - 20 * f), PopupPrimaryAxis.None) }; };
            }
            Nativo.PonerFrente(mango);
            m.IsOpen = true;
            Animar();
        }

        // ---------- dibujo ----------

        readonly Dictionary<Tuple<string, double, FontWeight, Color>, FormattedText> textos = new Dictionary<Tuple<string, double, FontWeight, Color>, FormattedText>();

        FormattedText Texto(string s, double t, FontWeight g, Brush b)
        {
            // Armar un texto es caro y casi siempre es el mismo del cuadro anterior.
            var k = Tuple.Create(s, t * f, g, ((SolidColorBrush)b).Color);
            FormattedText r;
            if (textos.TryGetValue(k, out r)) return r;
            if (textos.Count > 60) textos.Clear();
            return textos[k] = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyles.Normal, g, FontStretches.Normal), t * f / Escala, b, Escala);
        }

        double Entero(double v) { return Math.Round(v * Escala) / Escala; }

        void Trazo(DrawingContext d, Geometry g, double cx, double cy, double lado, Brush b)
        {
            double k = f / Escala;
            var p = new Pen(b, 1.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            d.PushTransform(new TranslateTransform(cx - lado / 2 * k, cy - lado / 2 * k));
            d.PushTransform(new ScaleTransform(k, k));
            d.DrawGeometry(null, p, g);
            d.Pop(); d.Pop();
        }

        void Pintar(DrawingContext d)
        {
            if (bloque == null || piezas.Count == 0) return;
            double k = f / Escala;

            Color tinta = textoClaro ? Colors.White : Color.FromRgb(14, 18, 28);
            var letra = new SolidColorBrush(tinta);
            double medio = tTecho + tAlto / 2;

            // El que llevás se dibuja último, por encima de los demás.
            foreach (int i in Enumerable.Range(-idas.Count, idas.Count + piezas.Count).OrderBy(z => z >= 0 && piezas[z] == llevo ? 1 : 0))
            {
                var p = i < 0 ? idas[-i - 1] : piezas[i];
                double cx = p.X + p.W / 2 + p.Corre;
                bool naciendo = p.Nace < 1 && (i < 0 || p.VelNace != 0 || p.Nace < 0.99);
                if (naciendo) d.PushOpacity(Math.Max(0, Math.Min(1, p.Nace * 1.4)));
                if (p.T == Tipo.Bandeja)
                    d.DrawRectangle(new SolidColorBrush(Color.FromArgb(70, tinta.R, tinta.G, tinta.B)), null, new Rect(Entero(p.X + p.Corre - 8 * k), tTecho + M(17), 1 / Escala, tAlto - M(34)));
                if (p.Luz > 0.5)
                    d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)p.Luz, tinta.R, tinta.G, tinta.B)), null, new Rect(p.X + p.Corre, tTecho + M(7), p.W, tAlto - M(14)), 12 * k, 12 * k);

                if (p.T == Tipo.Bandeja) Trazo(d, Dibujos.Flecha, cx, medio, 18, letra);
                else if (p.T == Tipo.Oculto) PintarOculto(d, p, cx, medio);
                else if (p.T == Tipo.Idioma)
                {
                    // "ESP", o en dos renglones "ESP / AR" si hay dos del mismo idioma.
                    string[] partes = jefe.Idioma.Split(new[] { ' ' }, 2);
                    var a = Texto(partes[0], 12.5, FontWeights.SemiBold, letra);
                    var b = partes.Length > 1 ? Texto(partes[1], 10.5, FontWeights.Normal, letra) : null;
                    double alto = a.Height + (b == null ? 0 : b.Height - 2 * k);
                    d.DrawText(a, new Point(Entero(cx - a.Width / 2), Entero(medio - alto / 2)));
                    if (b != null) d.DrawText(b, new Point(Entero(cx - b.Width / 2), Entero(medio - alto / 2 + a.Height - 2 * k)));
                }
                else if (p.T == Tipo.Sistema)
                {
                    double c2 = jefe.Bateria == null ? cx : cx - 30 * k;
                    Trazo(d, jefe.Red == 0 ? Dibujos.SinRed : jefe.Red == 2 ? Dibujos.Cable : Dibujos.Wifi, c2 - 14 * k, medio, 18, letra);
                    Trazo(d, Dibujos.Parlante(jefe.Volumen), c2 + 14 * k, medio, 18, letra);
                    if (jefe.Bateria != null) Pila(d, jefe.Bateria, cx + 8 * k, medio, k, letra);
                }
                else if (p.T == Tipo.Reloj)
                {
                    var es = Tr.Fechas;
                    var a = Texto(DateTime.Now.ToString("HH:mm", es), 18.5, FontWeights.SemiBold, letra);
                    var b = Texto(DateTime.Now.ToString(Tr.E("ddd d MMM", "ddd, MMM d"), es).Replace(".", ""), 12, FontWeights.Normal, letra);
                    double alto = a.Height + b.Height - 2 * k;
                    d.DrawText(a, new Point(Entero(cx - a.Width / 2), Entero(medio - alto / 2)));
                    d.DrawText(b, new Point(Entero(cx - b.Width / 2), Entero(medio - alto / 2 + a.Height - 2 * k)));
                    if (jefe.SinVer > 0) d.DrawEllipse(new SolidColorBrush(Color.FromRgb(64, 156, 255)), null, new Point(cx + a.Width / 2 + 7 * k, medio - alto / 2 + 8 * k), 3.2 * k, 3.2 * k);
                }
                else
                {
                    // Quieto cae en píxeles enteros y se dibuja 1 a 1; mientras crece, se mueve suave.
                    bool fijo = p.Vel == 0 && p.Salto == 0 && p.Nace == 1;
                    double z = tIcono * p.Escala * Math.Max(0.02, p.Nace), abajo = Entero(medio + tIcono / 2 - 3 * k);
                    if (fijo) z = Entero(z);
                    var r = new Rect(fijo ? Entero(cx - z / 2) : cx - z / 2, abajo - z + p.Salto, z, z);
                    if (p.T == Tipo.Inicio) PintarInicio(d, r);
                    else
                    {
                        PintarIcono(d, p.A, r);
                        if (i >= 0) { Avance(d, p.A, r, k); Marca(d, p.A, cx, tinta, k); }
                    }
                }
                if (naciendo) d.Pop();
            }
            if (porFijar != null && Hueco() >= 0)      // dónde va a quedar
            {
                var apps = piezas.Where(z => z.T == Tipo.App).ToList(); int en = Hueco();
                double xh = apps.Count == 0 ? piezas[0].X + piezas[0].W : en < apps.Count ? apps[en].X : apps[en - 1].X + apps[en - 1].W;
                d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(64, 156, 255)), null, new Rect(Entero(xh) - 1.5 * k, tTecho + M(10), 3 * k, tAlto - M(20)), 1.5 * k, 1.5 * k);
                return;
            }
            if (cartel == 1 && deCartel != null && piezas.Contains(deCartel)) Cartel(d, deCartel, k);
            else if (deCartel != null && cartel > 0.02 && piezas.Contains(deCartel)) { d.PushOpacity(Math.Min(1, cartel)); d.PushTransform(new TranslateTransform(0, (1 - cartel) * 6 * k)); Cartel(d, deCartel, k); d.Pop(); d.Pop(); }
        }

        void PintarIcono(DrawingContext d, Programa a, Rect r)
        {
            // En reposo va ya achicado a su tamaño exacto: más nítido y mucho más barato de dibujar.
            bool carga;
            var ic = Apps.IconoYa(a, (int)Math.Round((r.Width > tIcono * 1.01 ? tIcono * 1.18 : tIcono) * Escala), out carga);
            if (ic != null) { d.DrawImage(ic, r); return; }
            if (carga) return;               // llega en un instante: mejor nada que un ícono provisorio que parpadea
            d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(70, 90, 130)), null, r, r.Width * 0.24, r.Width * 0.24);
            var n = Texto((a.Nombre + "?").Substring(0, 1).ToUpper(), 22, FontWeights.Bold, Brushes.White);
            d.DrawText(n, new Point(r.X + (r.Width - n.Width) / 2, r.Y + (r.Height - n.Height) / 2));
        }

        // El avance de una descarga y el dibujito que el programa pone sobre su ícono.
        void Avance(DrawingContext d, Programa a, Rect r, double k)
        {
            var m = Progreso.De(a.Ventanas);
            if (m == null || r.Width < 20 * k) return;          // recién está naciendo: todavía no entra
            if (m.Estado > 0)
            {
                double an = r.Width - 8 * k, al = 6 * k, x = r.X + 4 * k, y = r.Bottom - al - 3 * k, t = Environment.TickCount % 1400 / 1400.0;
                double x0 = m.Estado == 1 ? Math.Max(0, t * 1.4 - 0.4) : 0, x1 = m.Estado == 1 ? Math.Min(1, t * 1.4) : m.Valor;
                d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(200, 14, 18, 28)), null, new Rect(x - 1.5 * k, y - 1.5 * k, an + 3 * k, al + 3 * k), al * 0.75, al * 0.75);
                if (x1 > x0) d.DrawRoundedRectangle(new SolidColorBrush(m.Estado == 4 ? Color.FromRgb(240, 72, 72) : m.Estado == 8 ? Color.FromRgb(255, 190, 50) : Color.FromRgb(70, 205, 110)), null, new Rect(x + an * x0, y, Math.Max(al, an * (x1 - x0)), al), al / 2, al / 2);
            }
            // Chrome y Edge mandan la cara del perfil, que su ícono ya trae puesta.
            string exe = a.Exe.ToLowerInvariant();
            if (m.Encima != null && !exe.EndsWith("\\chrome.exe") && !exe.EndsWith("\\msedge.exe")) { double z = r.Width * 0.44; d.DrawImage(m.Encima, new Rect(r.Right - z + 3 * k, r.Bottom - z + 3 * k - (m.Estado > 0 ? 9 * k : 0), z, z)); }
        }

        static void PintarInicio(DrawingContext d, Rect r)
        {
            double z = r.Width, m = z * 0.15, g = z * 0.06, l = (z - m * 2 - g) / 2;
            var b = new LinearGradientBrush(Color.FromRgb(104, 205, 255), Color.FromRgb(24, 118, 242), 60);
            for (int i = 0; i < 4; i++)
                d.DrawRoundedRectangle(b, null, new Rect(r.X + m + (i & 1) * (l + g), r.Y + m + (i >> 1) * (l + g), l, l), z * 0.05, z * 0.05);
        }

        // La pila se llena según la carga. Verde si está enchufada, roja cuando queda poco.
        void Pila(DrawingContext d, Energia.Estado e, double x, double medio, double k, Brush letra)
        {
            double an = Entero(21 * k), al = Entero(11 * k), y = Entero(medio - al / 2), g = Math.Max(1 / Escala, 1.4 * k);
            x = Entero(x);
            d.DrawRoundedRectangle(null, new Pen(letra, g), new Rect(x, y, an, al), 3 * k, 3 * k);
            d.DrawRoundedRectangle(letra, null, new Rect(x + an + 1.6 * k, medio - 2.2 * k, 1.8 * k, 4.4 * k), 0.9 * k, 0.9 * k);
            var color = e.Enchufada ? new SolidColorBrush(textoClaro ? Color.FromRgb(92, 214, 128) : Color.FromRgb(20, 140, 62)) : e.Porciento <= 15 ? new SolidColorBrush(Color.FromRgb(240, 72, 72)) : letra;
            double hueco = 2.4 * k;
            d.DrawRoundedRectangle(color, null, new Rect(x + hueco, y + hueco, Math.Max(1.5 * k, (an - hueco * 2) * e.Porciento / 100), al - hueco * 2), 1.2 * k, 1.2 * k);
            var t = Texto(e.Porciento.ToString(), 12.5, FontWeights.SemiBold, letra);
            d.DrawText(t, new Point(Entero(x + an + 7 * k), Entero(medio - t.Height / 2)));
        }

        internal void Reacomodar() { Acomodar(piezas.ToDictionary(p => p, p => p.X + p.Corre)); }

        void Marca(DrawingContext d, Programa a, double cx, Color c, double k)
        {
            if (a.Ventanas.Count == 0) return;
            double y = tTecho + tAlto - 7 * k;
            // Una marca por ventana, en el mismo orden que las miniaturas, y cada una habla de la suya: azul si se ve en alguna pantalla
            // (más larga la que estás usando), naranja si te llama y blanca si está abierta pero tapada o minimizada. Con más de cuatro, el número.
            const int tope = 4;
            var azul = new SolidColorBrush(Color.FromRgb(64, 156, 255));
            var naranja = new SolidColorBrush(Color.FromRgb(255, 150, 40));
            var gris = new SolidColorBrush(textoClaro ? Color.FromArgb(235, c.R, c.G, c.B) : Color.FromRgb(92, 98, 110));
            var borde = new SolidColorBrush(textoClaro ? Color.FromArgb(80, 0, 0, 0) : Color.FromArgb(150, 255, 255, 255));
            var estados = Estados(a);
            if (a.Ventanas.Count > tope)
            {
                var t = Texto(a.Ventanas.Count > 99 ? "99+" : a.Ventanas.Count.ToString(), 10.5, FontWeights.Bold, Brushes.White);
                double an = Math.Max(16 * k, t.Width + 9 * k), al = 13 * k;
                d.DrawRoundedRectangle(estados.Any(e => e == 'U' || e == 'V') ? azul : estados.Contains('L') ? naranja : new SolidColorBrush(Color.FromRgb(74, 82, 98)), null, new Rect(cx - an / 2, y - al / 2 - 1 * k, an, al), al / 2, al / 2);
                d.DrawText(t, new Point(cx - t.Width / 2, y - 1 * k - t.Height / 2));
                return;
            }
            int n = estados.Length;
            Func<char, double> largo = e => (e == 'U' ? n == 1 ? 18 : 13 : e == 'V' ? n == 1 ? 11 : 8 : 5) * k;
            double junta = 4 * k, x = cx - (estados.Sum(largo) + (n - 1) * junta) / 2;
            foreach (char e in estados)
            {
                double an1 = largo(e);
                d.DrawRoundedRectangle(borde, null, new Rect(x - 1.2 * k, y - 3.7 * k, an1 + 2.4 * k, 7.4 * k), 3.7 * k, 3.7 * k);       // para que se distinga sobre cualquier color
                d.DrawRoundedRectangle(e == 'O' ? gris : e == 'L' ? naranja : azul, null, new Rect(x, y - 2.5 * k, an1, 5 * k), 2.5 * k, 2.5 * k);
                x += an1 + junta;
            }
        }

        // De cada ventana: U la estás usando, V se ve en alguna pantalla, L te llama, O está abierta pero no se ve.
        internal string Estados(Programa a)
        {
            var ve = Apps.ALaVista;
            return new string(a.Ventanas.Select(v => v == jefe.Activa ? 'U' : ve.Contains(v) ? 'V' : jefe.Atencion.Contains(v) ? 'L' : 'O').ToArray());
        }

        void Cartel(DrawingContext d, Pieza p, double k)
        {
            string s = p.T == Tipo.Inicio ? Tr.E("Inicio", "Start") : p.T == Tipo.Bandeja ? Tr.E("Íconos ocultos", "Hidden icons") :
                p.T == Tipo.Sistema ? (jefe.Red == 0 ? Tr.E("Sin conexión", "No connection") : jefe.Red == 2 ? Tr.E("Red por cable", "Wired network") : "Wi-Fi") + "  ·  " + (jefe.Volumen < 0 ? Tr.E("Sin sonido", "No sound") : jefe.Volumen == 0 ? Tr.E("Silenciado", "Muted") : Tr.E("Volumen ", "Volume ") + jefe.Volumen + " %") + (jefe.Bateria == null ? "" : "  ·  " + jefe.Bateria.Corto) :
                p.T == Tipo.Idioma ? jefe.IdiomaLargo :
                p.T == Tipo.Oculto ? p.O.Texto :
                p.T == Tipo.Reloj ? DateTime.Now.ToString(Tr.E("dddd d 'de' MMMM", "dddd, MMMM d"), Tr.Fechas) + (jefe.SinVer == 0 ? "" : jefe.SinVer == 1 ? Tr.E("  ·  1 notificación", "  ·  1 notification") : "  ·  " + jefe.SinVer + Tr.E(" notificaciones", " notifications")) :
                p.A.Ventanas.Count == 1 ? Nativo.Titulo(p.A.Ventanas[0]) : p.A.Ventanas.Count > 1 ? p.A.Nombre + " (" + p.A.Ventanas.Count + Tr.E(" ventanas)", " windows)") : p.A.Nombre;
            if (string.IsNullOrEmpty(s)) return;
            var t = Texto(Ui.UnaLinea(s), 13, FontWeights.SemiBold, Brushes.White);
            t.MaxTextWidth = 320 * k; t.MaxLineCount = 1; t.Trimming = TextTrimming.CharacterEllipsis;
            double an = Entero(t.Width + 24 * k), al = M(29), x = Entero(Math.Max(2, Math.Min(Width - an - 2, p.X + p.Corre + p.W / 2 - an / 2))), y = tTecho - al - M(p.T == Tipo.App || p.T == Tipo.Inicio ? 24 : 26);
            d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(238, 22, 27, 38)), new Pen(new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)), 1 / Escala), new Rect(x, y, an, al), 9 * k, 9 * k);
            d.DrawText(t, new Point(x + 12 * k, Entero(y + (al - t.Height) / 2)));
        }

        // ---------- pruebas ----------

        internal BitmapSource Retrato()
        {
            UpdateLayout();
            var b = new RenderTargetBitmap(Px(Width), Px(Height), 96 * Escala, 96 * Escala, PixelFormats.Pbgra32);
            b.Render((Visual)Content);
            return b;
        }

        internal long HuellaFondo { get { return bloque == null ? 0 : bloque.F.Huella; } }
        internal ContextMenu MenuActual { get { return menu; } }
        internal Programa AppDe(int i) { return piezas[i].A; }
        internal double TamBolita { get { return capaGota.Visibility == Visibility.Visible ? gotaT : 0; } }
        // Para las pruebas: dónde se ve cada cosa en este cuadro, en píxeles.
        internal double[] Vistos { get { return piezas.Select(p => (p.X + p.Corre) * Escala).ToArray(); } }
        internal double AnchoVisto { get { return visto * Escala; } }
        internal double[] Nacidos { get { return piezas.Select(p => p.Nace).ToArray(); } }
        internal int Yendose { get { return idas.Count; } }
        internal bool ConMenu { get { return menuAbierto; } }
        // Un panel que se abrió con un clic, no el que asoma mientras arrastrás un archivo.
        internal bool AbiertoFijo { get { return Abierto != null && !porArrastre && !cerrada; } }

        internal void CerrarMenu() { if (menu != null) menu.IsOpen = false; }
        internal int Donde(Tipo t) { return piezas.FindIndex(p => p.T == t); }

        internal string Costos()
        {
            var r = Stopwatch.StartNew(); string s = "";
            Action<string, Action> m = delegate(string n, Action a) { r.Restart(); for (int i = 0; i < 40; i++) a(); s += n + " " + (r.Elapsed.TotalMilliseconds / 40).ToString("0.00") + " ms, "; };
            onda = 1; ondaX = tLado + corrido + ancho / 3;
            m("onda", delegate { ondaX += 1; PintarVidrio(false); }); m("vidrio entero", delegate { PintarVidrio(true); });
            m("iconos", delegate { var v = new DrawingVisual(); using (var d = v.RenderOpen()) Pintar(d); });
            return s;
        }
        // A cuántos píxeles de su lugar (arriba del ícono, al medio) está la bolita (1000 si no se ve).
        internal double DondeBolita(int i)
        {
            var p = piezas[i];
            double y = tTecho + tAlto / 2 + tIcono / 2 - 4 * f / Escala - tIcono * p.Escala;
            return capaGota.Visibility != Visibility.Visible ? 1000 : Math.Max(Math.Abs(gotaX - p.X - p.W / 2), Math.Abs(gotaY - y)) * Escala;
        }
        internal bool Quieta { get { return baja.Y == (Visible_ ? 0 : Fuera); } }
        internal void Apretar() { apretada = foco >= 0 && piezas[foco].T == Tipo.App ? piezas[foco] : null; apretadaX = mouseX; }
        internal Rectangulo Zona { get { return zona; } }
        internal int Foco { get { return foco; } }
        internal Rectangulo Centro(int i) { double x = marcoIzq + (piezas[i].X - tLado + piezas[i].W / 2) * Escala; return new Rectangulo { Izq = (int)x, Arr = (zona.Arr + mon.Aba) / 2 }; }
        internal IEnumerable<double> Aumentos { get { return piezas.Select(p => p.Escala); } }
        internal IEnumerable<string> Orden { get { return piezas.Select(p => p.A == null ? p.T.ToString() : p.A.Nombre); } }
    }
}
