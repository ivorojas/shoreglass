using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Shoreglass
{
    // Un pedazo de pantalla, en píxeles de verdad.
    public class Foto
    {
        public int X, Y, W, H;
        public int[] Px;

        public BitmapSource Imagen()
        {
            var b = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgr32, null, Px, W * 4);
            b.Freeze();
            return b;
        }
    }

    // Win+Mayús+S: congela las pantallas, elegís una zona o una ventana y queda copiada. Después se puede guardar, marcar, sacarle el texto o dejarla flotando.
    public static class Capturas
    {
        internal enum Paso { Nada, Elegir, Suelta, Marcar }

        // Lo que toca Windows. Se puede reemplazar para probar sin tocar la PC.
        internal static Func<Pantalla, Foto> LeerPantalla = SacarFoto.De;
        internal static Func<List<Rectangulo>> LeerVentanas = VentanasALaVista;
        internal static Func<Foto, bool> CopiarImagen = CopiarAWindows.Imagen;
        internal static Func<string, bool> CopiarTexto = CopiarAWindows.Texto;
        internal static Func<string> Carpeta = CarpetaDeWindows;
        internal static Action<IntPtr> Enfocar = delegate(IntPtr h) { Nativo.SetForegroundWindow(h); };
        internal static Action<string> MostrarArchivo = delegate(string f) { Process.Start("explorer.exe", "/select,\"" + f + "\""); };

        internal static volatile Paso Es;
        static Dispatcher d;
        static Jefe jefe;
        static int pidiendo;
        static Stopwatch reloj = new Stopwatch();
        internal static double Fotos, Mostradas, Tardo;  // de la tecla a la pantalla congelada, en milisegundos

        // Si hay algo abierto que no se puede cortar para cambiar de versión.
        public static bool Ocupada { get { return Es != Paso.Nada || Flotante.Todas.Count > 0; } }

        // Se llama desde la interfaz. Apagada, la combinación le llega a Windows como siempre.
        public static void Prender(Jefe j, bool si)
        {
            jefe = j;
            d = Dispatcher.CurrentDispatcher;
            TeclaWindows.DeCaptura = si ? delegate { Pedir(j.Barras.Select(b => b.Monitor).ToList()); } : (Action)null;
            if (si) { SacarFoto.Preparar(); Preparar(); } else Soltarlas();
        }

        // Con la PC libre, deja todo listo para que la próxima abra en el acto. También cuando cambian las pantallas.
        internal static void Preparar() { if (d != null) d.BeginInvoke((Action)delegate { if (TeclaWindows.DeCaptura != null && Es == Paso.Nada && Tapas.Count == 0) Ui.Probar(delegate { Alistar(jefe.Barras.Select(b => b.Monitor).ToList()); }); }, DispatcherPriority.ApplicationIdle); }

        // Llega desde el hilo del teclado: la foto arranca ya mismo, mientras la interfaz va armando las ventanas.
        internal static void Pedir(List<Pantalla> pantallas)
        {
            if (pantallas.Count == 0 || Es == Paso.Elegir || Es == Paso.Marcar || Interlocked.Exchange(ref pidiendo, 1) == 1) return;
            reloj = Stopwatch.StartNew();
            var l = Fotografiar(pantallas);
            var v = Task.Run(() => LeerVentanas());
            d.BeginInvoke((Action)delegate { try { Abrir(pantallas, l, v); } catch (Exception e) { Registro.Error(e); Terminar(); } finally { pidiendo = 0; } }, DispatcherPriority.Send);
        }

        // En la foto sale todo lo que se ve, también la barra y la isla. Solo faltan las ventanas de esta función, que se esconden ese instante y nada más.
        static List<Task<Foto>> Fotografiar(List<Pantalla> pantallas)
        {
            var mias = Mias;
            if (mias.Length == 0) return pantallas.Select(p => Task.Run(() => LeerPantalla(p))).ToList();
            var antes = Task.Run(delegate { foreach (var h in mias) Nativo.SetWindowDisplayAffinity(h, 0x11); Nativo.DwmFlush(); Nativo.DwmFlush(); });
            var l = pantallas.Select(p => antes.ContinueWith(t => LeerPantalla(p), TaskContinuationOptions.None)).ToList();
            Task.WhenAll(l).ContinueWith(delegate { foreach (var h in mias) Nativo.SetWindowDisplayAffinity(h, 0); });
            return l;
        }

        static volatile IntPtr[] mias = new IntPtr[0];
        static IntPtr[] Mias { get { return mias; } }
        internal static void Anotar(IntPtr h) { mias = mias.Concat(new[] { h }).ToArray(); }
        internal static void Borrar(IntPtr h) { mias = mias.Where(z => z != h).ToArray(); }

        // La ventana que tapa esta pantalla mientras está congelada, para que la isla no se ponga encima.
        internal static IntPtr Tapa(Pantalla p) { var t = Es == Paso.Elegir || Es == Paso.Marcar ? Tapas.FirstOrDefault(z => z.Pant.Igual(p)) : null; return t == null ? IntPtr.Zero : t.Mango; }

        // ---------- pantalla congelada ----------

        static List<Foto> fotos = new List<Foto>();
        static List<Rectangulo> ventanas = new List<Rectangulo>();
        internal static List<Congelada> Tapas = new List<Congelada>();
        internal static volatile Barrita Barra_;
        static IntPtr antes;                             // la ventana que estabas usando
        static volatile bool escape = true;

        static void Abrir(List<Pantalla> pantallas, List<Task<Foto>> l, Task<List<Rectangulo>> v)
        {
            Frenar();                       // la anterior todavía se estaba yendo
            if (Barra_ != null) { Barra_.Close(); Barra_ = null; }
            pizarra = null;
            apretado = arrastra = false; hay = false; osc = 0; metaOsc = 1; escape = true;
            antes = Nativo.LeerFrente();
            Es = Paso.Elegir;
            Congelar(pantallas, l, null, new Rect());
            // Lo que estaba abierto ya salió en la foto. Si queda abierto, un menú se guarda el teclado y el mouse, y no se puede ni elegir ni salir con Escape.
            Ui.CerrarMenu();
            foreach (var b in jefe.Barras) b.CerrarMenu();
            jefe.CerrarPaneles();
            try { ventanas = v.Result; } catch (Exception e) { Registro.Error(e); ventanas = new List<Rectangulo>(); }
            ventanas.InsertRange(0, DeOrilla());
            Mover(Nativo.LeerMouse());
        }

        // Las ventanas se arman invisibles y aparecen todas juntas recién cuando ya están dibujadas: así no parpadea.
        static void Congelar(List<Pantalla> pantallas, List<Task<Foto>> l, Pizarra pizarra, Rect dondePizarra)
        {
            Alistar(pantallas);
            Tapas = pantallas.Select(p => listas.First(z => z.Pant.Igual(p))).ToList();
            var nuevas = Tapas;
            fotos = l.Select(t => t.Result).ToList();
            Fotos = reloj.Elapsed.TotalMilliseconds;
            for (int i = 0; i < nuevas.Count; i++)
            {
                nuevas[i].Poner(fotos[i]);
                if (pizarra != null && nuevas[i].Pant.Igual(pizarra.Pant)) nuevas[i].Poner(pizarra);
            }
            foreach (var c in nuevas) c.Mostrarse();
            Mostradas = reloj.Elapsed.TotalMilliseconds;
            // El segundo cuadro empieza cuando el primero ya está dibujado: recién ahí se ven, todas juntas.
            int cuadros = 0; TimeSpan previo = TimeSpan.Zero;
            EventHandler f = null;
            Action aparecer = null;
            var tope = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(50) };       // a veces WPF se toma su tiempo para el segundo
            tope.Tick += delegate { tope.Stop(); if (cuadros == 1) aparecer(); };
            f = delegate(object o, EventArgs ev)
            {
                var t0 = ((RenderingEventArgs)ev).RenderingTime;
                if (Tapas != nuevas) { CompositionTarget.Rendering -= f; tope.Stop(); return; }
                if (t0 == previo) return;
                previo = t0;
                if (++cuadros == 1) tope.Start(); else aparecer();
            };
            aparecer = delegate
            {
                CompositionTarget.Rendering -= f; tope.Stop();
                if (Tapas != nuevas) return;
                Nativo.DwmFlush();
                foreach (var t in nuevas) t.Aparecer();
                Tardo = reloj.Elapsed.TotalMilliseconds;
                Registro.Uso("captura: foto", Fotos); Registro.Uso("captura: pantalla congelada", Tardo);
                var con = nuevas.FirstOrDefault(t => pizarra != null ? t.Pant.Igual(pizarra.Pant) : Dentro(t.Pant.Total, Nativo.LeerMouse())) ?? nuevas[0];
                con.TomarTeclado();
                if (Barra_ != null) Barra_.Arriba();
                Animar();
            };
            CompositionTarget.Rendering += f;
        }

        // Crear una ventana del tamaño de la pantalla es lo que más demora: quedan armadas y escondidas.
        static List<Congelada> listas = new List<Congelada>();

        internal static void Alistar(List<Pantalla> pantallas)
        {
            if (listas.Count == pantallas.Count && pantallas.All(p => listas.Any(z => z.Pant.Igual(p)))) return;
            Soltarlas();
            foreach (var p in pantallas) { var c = new Congelada(p); listas.Add(c); c.Show(); c.Hide(); }
        }

        static void Soltarlas() { foreach (var c in listas) c.Close(); listas = new List<Congelada>(); }

        internal static bool Dentro(Rectangulo r, Punto p) { return p.X >= r.Izq && p.X < r.Der && p.Y >= r.Arr && p.Y < r.Aba; }

        static Rectangulo Union
        {
            get
            {
                var l = Tapas.Select(t => t.Pant.Total).ToList();
                return new Rectangulo { Izq = l.Min(r => r.Izq), Arr = l.Min(r => r.Arr), Der = l.Max(r => r.Der), Aba = l.Max(r => r.Aba) };
            }
        }

        static Rectangulo Cruce(Rectangulo a, Rectangulo b) { return new Rectangulo { Izq = Math.Max(a.Izq, b.Izq), Arr = Math.Max(a.Arr, b.Arr), Der = Math.Min(a.Der, b.Der), Aba = Math.Min(a.Aba, b.Aba) }; }

        static bool apretado, arrastra, hay;
        static Punto inicio;
        static Rectangulo meta;                          // la zona elegida
        internal static Rect Vista;                      // la que se ve, que va hacia ella con un resorte
        internal static double Osc { get { return osc; } }
        static double osc, metaOsc;
        static readonly double[] vel = new double[4];

        internal static Rectangulo Zona { get { return meta; } }
        internal static bool Arrastrando { get { return arrastra; } }

        // La ventana que está debajo del mouse o, si no hay ninguna, la pantalla entera.
        static Rectangulo Debajo(Punto p)
        {
            foreach (var r in ventanas) if (Dentro(r, p)) { var c = Cruce(r, Union); if (c.Ancho > 0 && c.Alto > 0) return c; }
            return EnteraDe(p).Total;
        }

        static Pantalla EnteraDe(Punto p) { return (Tapas.FirstOrDefault(t => Dentro(t.Pant.Total, p)) ?? Tapas[0]).Pant; }

        internal static void Apretar(Punto p) { if (Es != Paso.Elegir) return; inicio = p; apretado = true; arrastra = false; }

        internal static void Mover(Punto p)
        {
            if (Es != Paso.Elegir || Tapas.Count == 0) return;
            if (apretado && !arrastra) arrastra = Math.Abs(p.X - inicio.X) + Math.Abs(p.Y - inicio.Y) > 5 * EnteraDe(inicio).Factor;
            Rectangulo r;
            if (arrastra)
            {
                r = Cruce(Union, new Rectangulo { Izq = Math.Min(p.X, inicio.X), Der = Math.Max(p.X, inicio.X) + 1, Arr = Math.Min(p.Y, inicio.Y), Aba = Math.Max(p.Y, inicio.Y) + 1 });
                Vista = new Rect(r.Izq, r.Arr, Math.Max(0, r.Ancho), Math.Max(0, r.Alto));        // acompaña al mouse sin demora
                Array.Clear(vel, 0, 4);
            }
            else r = Debajo(apretado ? inicio : p);
            if (!hay) { hay = true; Vista = new Rect(r.Izq, r.Arr, r.Ancho, r.Alto); }
            meta = r;
            Animar();
        }

        internal static void Soltar(Punto p)
        {
            if (Es != Paso.Elegir || !apretado) return;
            Mover(p);
            apretado = false;
            if (meta.Ancho < 1 || meta.Alto < 1) return;
            Elegir(meta);
        }

        internal static void Entera() { if (Es == Paso.Elegir) Elegir(EnteraDe(Nativo.LeerMouse()).Total); }

        static bool animando;
        static TimeSpan ultimo;
        static void Animar() { if (animando) { return; } animando = true; ultimo = TimeSpan.Zero; CompositionTarget.Rendering += Cuadro; }

        internal static void Resorte(ref double x, ref double v, double a, double f, double r, double dt) { for (int i = 0; i < 6; i++) { v += ((a - x) * f - v * r) * dt / 6; x += v * dt / 6; } }

        static void Cuadro(object s, EventArgs ev)
        {
            TimeSpan t = ((RenderingEventArgs)ev).RenderingTime;
            if (t == ultimo) return;
            double dt = ultimo == TimeSpan.Zero ? 0.016 : Math.Min(0.03, (t - ultimo).TotalSeconds);
            ultimo = t;
            osc += (metaOsc - osc) * Math.Min(1, dt * (metaOsc > 0 ? 22 : 34));
            if (Math.Abs(osc - metaOsc) < 0.01) osc = metaOsc;
            double a = Vista.Left, b = Vista.Top, c = Vista.Right, e = Vista.Bottom;
            if (!arrastra)
            {
                Resorte(ref a, ref vel[0], meta.Izq, 1500, 74, dt); Resorte(ref b, ref vel[1], meta.Arr, 1500, 74, dt);
                Resorte(ref c, ref vel[2], meta.Der, 1500, 74, dt); Resorte(ref e, ref vel[3], meta.Aba, 1500, 74, dt);
            }
            bool quieto = osc == metaOsc && Math.Abs(a - meta.Izq) + Math.Abs(b - meta.Arr) + Math.Abs(c - meta.Der) + Math.Abs(e - meta.Aba) < 1;
            if (quieto) { a = meta.Izq; b = meta.Arr; c = meta.Der; e = meta.Aba; Array.Clear(vel, 0, 4); }
            Vista = new Rect(new Point(a, b), new Point(Math.Max(a, c), Math.Max(b, e)));
            foreach (var x in Tapas) x.Refrescar();
            if (!quieto) return;
            CompositionTarget.Rendering -= Cuadro;
            animando = false;
            if (metaOsc == 0) Destapar();
        }

        static void Destapar()
        {
            foreach (var t in Tapas) t.Guardarse();
            Tapas = new List<Congelada>(); fotos = new List<Foto>(); ventanas = new List<Rectangulo>();
            // Las fotos de dos pantallas son decenas de megas: que no queden dando vueltas.
            Task.Delay(1500).ContinueWith(delegate { if (Es != Paso.Elegir && Es != Paso.Marcar) GC.Collect(2, GCCollectionMode.Forced, false); });
        }

        // Vuelve a verse la pantalla de siempre, y seguís en la ventana donde estabas.
        static void Irse()
        {
            metaOsc = 0;
            arrastra = false;
            foreach (var t in Tapas) t.Irse();
            if (antes != IntPtr.Zero && Nativo.IsWindow(antes)) Enfocar(antes);
            Animar();
            // Aunque la placa esté ocupada y no llegue a dibujar la salida, la pantalla se suelta igual.
            var estas = Tapas;
            Task.Delay(230).ContinueWith(delegate { d.BeginInvoke((Action)delegate { if (Tapas == estas && metaOsc == 0) Frenar(); }, DispatcherPriority.Send); });
        }

        static void Frenar()
        {
            if (animando) { CompositionTarget.Rendering -= Cuadro; animando = false; }
            osc = 0;
            if (Tapas.Count > 0) Destapar();
        }

        // Algo falló o cambiaron las pantallas: que nunca quede una pantalla congelada.
        internal static void Terminar()
        {
            Es = Paso.Nada;
            Frenar();
            if (Barra_ != null) { Barra_.Close(); Barra_ = null; }
            pieza = null; pizarra = null;
        }

        // Junta lo que se ve en una zona, aunque toque dos pantallas.
        internal static Foto Componer(Rectangulo z)
        {
            var r = new Foto { X = z.Izq, Y = z.Arr, W = z.Ancho, H = z.Alto, Px = new int[z.Ancho * z.Alto] };
            foreach (var f in fotos)
            {
                int x0 = Math.Max(z.Izq, f.X), x1 = Math.Min(z.Der, f.X + f.W);
                if (x1 <= x0) continue;
                for (int y = Math.Max(z.Arr, f.Y); y < Math.Min(z.Aba, f.Y + f.H); y++)
                    Array.Copy(f.Px, (y - f.Y) * f.W + x0 - f.X, r.Px, (y - z.Arr) * r.W + x0 - z.Izq, x1 - x0);
            }
            return r;
        }

        // Lo que hay detrás de la barrita, sacado de la misma foto.
        internal static Fondo Detras(Rectangulo z, int esmeril, double luz)
        {
            var c = Componer(z);
            if (luz < 1) { int m = (int)(luz * 256); for (int i = 0; i < c.Px.Length; i++) { int p = c.Px[i]; c.Px[i] = (p >> 16 & 255) * m >> 8 << 16 | (p >> 8 & 255) * m >> 8 << 8 | (p & 255) * m >> 8; } }
            return Fondo.De(c.Px, c.W, c.H, esmeril);
        }

        // ---------- la zona ya está elegida ----------

        static Foto pieza;
        static Rectangulo lugar;                         // dónde estaba
        internal static Foto Pieza { get { return pieza; } }

        static void Elegir(Rectangulo z)
        {
            pieza = Componer(z); lugar = z; meta = z; Vista = new Rect(z.Izq, z.Arr, z.Ancho, z.Alto);
            Copiar(pieza, delegate(bool ok) { if (Barra_ != null) Barra_.Copiada(ok); });
            var p = MasEn(z);
            var b = new Barrita(p, z);
            b.Mirar(1);
            b.Principal_();
            Barra_ = b;
            Es = Paso.Suelta;
            b.Show();
            Irse();
            Registro.Uso("captura: elegida");
        }

        // La pantalla donde está la mayor parte de la zona.
        static Pantalla MasEn(Rectangulo z) { return Tapas.Select(t => t.Pant).OrderByDescending(p => { var c = Cruce(z, p.Total); return c.Ancho > 0 && c.Alto > 0 ? (double)c.Ancho * c.Alto : 0; }).First(); }

        static void Copiar(Foto f, Action<bool> listo)
        {
            Task.Run(delegate
            {
                bool ok = false;
                try { ok = CopiarImagen(f); } catch (Exception e) { Registro.Error(e); }
                d.BeginInvoke((Action)delegate { Ui.Probar(delegate { listo(ok); }); }, DispatcherPriority.Send);
            });
        }

        internal static void CopiarOtraVez() { Copiar(pieza, delegate(bool ok) { if (Barra_ != null) Barra_.Copiada(ok); }); }

        // La llama el hilo que mira el mouse. True: la pantalla está congelada y la barra no tiene que reaccionar.
        internal static bool Mirar(Punto p, bool clic)
        {
            var e = Es;
            if (Flotante.MenuDe && Ui.MenuAbierto && (clic && !Nativo.Propio(p) || Nativo.Apretada(0x1B))) d.BeginInvoke((Action)Ui.CerrarMenu);
            if (e == Paso.Nada) return false;
            bool esc = Nativo.Apretada(0x1B), nueva = esc && !escape;
            escape = esc;
            if (e == Paso.Suelta)
            {
                var b = Barra_;
                if (b != null && (nueva || clic && !b.Contiene(p) || b.Vencida(p))) d.BeginInvoke((Action)delegate { if (Barra_ == b && Es == Paso.Suelta) Cerrar(); });
                return false;
            }
            // Escape sale siempre. Si la ventana no lo atendió enseguida (no tiene el teclado, o algo se lo quedó), lo atiendo yo.
            if (nueva)
            {
                int eran = escapes;
                d.BeginInvoke((Action)delegate { if (escapes == eran && !Tapas.Any(t => t.IsActive)) Escapar(); });
                Task.Delay(90).ContinueWith(delegate { d.BeginInvoke((Action)delegate { if (escapes == eran) Escapar(); }, DispatcherPriority.Send); });
            }
            return true;
        }

        internal static void Cerrar()
        {
            var b = Barra_;
            Barra_ = null; Es = Paso.Nada; pieza = null; pizarra = null;
            if (b != null) b.Close();
        }

        static volatile int escapes, ultimoEscape;             // cuántos se atendieron, y cuándo el último

        internal static void Escapar()
        {
            if (Environment.TickCount - ultimoEscape < 130) return;          // la misma tecla, que llegó por los dos lados
            ultimoEscape = Environment.TickCount; escapes++;
            if (Es == Paso.Elegir) { Es = Paso.Nada; Irse(); }
            else if (Es == Paso.Marcar) { if (pizarra != null && pizarra.Escribiendo) { pizarra.DejarTexto(false); return; } Irse(); Cerrar(); }
            else if (Es == Paso.Suelta) Cerrar();
        }

        // ---------- marcar ----------

        internal static Pizarra pizarra;

        internal static void Marcar()
        {
            if (Es != Paso.Suelta || Tapas.Count > 0 && metaOsc > 0) return;
            if (Tapas.Count > 0) { Frenar(); Nativo.DwmFlush(); }
            Es = Paso.Marcar; escape = true;
            var b = Barra_;
            var pantallas = Nativo.LeerPantallas();
            var p = pantallas.FirstOrDefault(z => z.Igual(b.Pant)) ?? pantallas[0];
            // Si no entra entera en esta pantalla, se muestra achicada y al medio.
            var t = p.Total;
            var donde = lugar; double z_ = 1;
            if (lugar.Izq < t.Izq || lugar.Arr < t.Arr || lugar.Der > t.Der || lugar.Aba > t.Aba)
            {
                z_ = Math.Min(1, Math.Min((t.Ancho - 80 * p.Factor) / pieza.W, (t.Alto - 220 * p.Factor) / pieza.H));
                int w = (int)(pieza.W * z_), h = (int)(pieza.H * z_), x = t.Izq + (t.Ancho - w) / 2, y = t.Arr + (t.Alto - h) / 2;
                donde = new Rectangulo { Izq = x, Arr = y, Der = x + w, Aba = y + h };
            }
            reloj = Stopwatch.StartNew();
            antes = Nativo.LeerFrente();
            osc = 0; metaOsc = 1; arrastra = false; hay = true; meta = donde; Vista = new Rect(donde.Izq, donde.Arr, donde.Ancho, donde.Alto);
            pizarra = new Pizarra(pieza, p, donde, z_);
            var l = Fotografiar(pantallas);
            Congelar(pantallas, l, pizarra, new Rect());
            if (!donde.Equals(lugar)) { b.Close(); b = new Barrita(p, donde); b.Mirar(1 - Velo.Fuerza); b.Herramientas(pizarra); Barra_ = b; b.Show(); }
            else { b.Mirar(1 - Velo.Fuerza); b.Herramientas(pizarra); }
            Registro.Uso("captura: marcar");
        }

        // Lo que se ve ahora, con las marcas puestas.
        internal static Foto ConMarcas() { if (pizarra == null) return pieza; pizarra.DejarTexto(true); return pizarra.Marcas.Count == 0 ? pieza : pizarra.Resultado(); }

        // Sale de marcar y deja copiado el resultado.
        internal static void Listo()
        {
            if (Es != Paso.Marcar) return;
            bool con = pizarra.Escribiendo || pizarra.Marcas.Count > 0;
            pieza = ConMarcas();
            con = con && pizarra.Marcas.Count > 0;
            Es = Paso.Suelta; escape = true;
            Copiar(pieza, delegate(bool ok) { if (Barra_ != null) Barra_.Mensaje(ok ? Iconos.Tilde : Iconos.Cruz, ok ? con ? Tr.E("Copiada con las marcas", "Copied with your marks") : Tr.E("Copiada", "Copied") : Tr.E("No se pudo copiar", "Could not copy"), ok ? 1300 : 3000, null); });
            Irse();
        }

        // ---------- guardar, texto y flotar ----------

        internal static void Guardar()
        {
            var f = ConMarcas();
            pieza = f;
            if (Es == Paso.Marcar) { Es = Paso.Suelta; escape = true; Copiar(f, delegate { }); Irse(); }
            var b = Barra_;
            Task.Run(delegate
            {
                string donde = null;
                try { donde = Escribir(f); } catch (Exception e) { Registro.Error(e); }
                d.BeginInvoke((Action)delegate
                {
                    if (Barra_ != b || b == null) return;
                    if (donde == null) b.Mensaje(Iconos.Cruz, Tr.E("No se pudo guardar", "Could not save"), 3000, null);
                    else b.Mensaje(Iconos.Tilde, Tr.E("Guardada. Tocá para verla", "Saved. Click to see it"), 3500, delegate { MostrarArchivo(donde); Cerrar(); });
                });
            });
            Registro.Uso("captura: guardar");
        }

        internal static string Escribir(Foto f)
        {
            string c = Carpeta(), n = Path.Combine(c, Tr.E("Captura de pantalla ", "Screenshot ") + DateTime.Now.ToString("yyyy-MM-dd HHmmss"));
            Directory.CreateDirectory(c);
            string r = n + ".png";
            for (int i = 2; File.Exists(r); i++) r = n + " (" + i + ").png";
            var e = new PngBitmapEncoder();
            e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(f.Imagen()));
            using (var s = new FileStream(r, FileMode.CreateNew)) e.Save(s);
            return r;
        }

        internal static void Texto()
        {
            var f = pieza; var b = Barra_;
            if (f == null || b == null) return;
            b.Mensaje(Iconos.Texto, Tr.E("Leyendo el texto", "Reading the text"), 20000, null);
            Task.Run(async delegate
            {
                string t = null; bool ok = false, falla = false;
                try { t = await LectorDeTexto.Leer(f); if (!string.IsNullOrEmpty(t)) ok = CopiarTexto(t); }
                catch (Exception e) { falla = true; Registro.Error(e); }
                var nada = d.BeginInvoke((Action)delegate
                {
                    if (Barra_ != b) return;
                    if (falla || t == null) b.Mensaje(Iconos.Cruz, Tr.E("Windows no tiene instalado el lector de texto", "Windows does not have text recognition installed"), 4000, null);
                    else if (t == "") b.Mensaje(Iconos.Cruz, Tr.E("No encontré texto", "No text found"), 2200, null);
                    else b.Mensaje(ok ? Iconos.Tilde : Iconos.Cruz, ok ? Tr.E("Texto copiado", "Text copied") : Tr.E("No se pudo copiar", "Could not copy"), 1800, null);
                });
            });
            Registro.Uso("captura: texto");
        }

        internal static void Flotar()
        {
            var f = ConMarcas(); var donde = Es == Paso.Marcar ? meta : lugar; var p = Barra_.Pant;
            if (Es == Paso.Marcar) Irse();
            Cerrar();
            new Flotante(f, p, donde).Show();
            Registro.Uso("captura: flotar");
        }

        // ---------- Windows ----------

        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out Rectangulo r, int n);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint color, out byte alfa, out uint que);
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid id, uint f, IntPtr t, out IntPtr s);

        // La barra y el panel abierto, si se están viendo.
        static List<Rectangulo> DeOrilla()
        {
            var l = new List<Rectangulo>();
            if (jefe == null) return l;
            foreach (var b in jefe.Barras)
            {
                var p = b.Abierto as Panel_;
                if (p != null) l.Add(p.Caja);
                if (b.Visible_) l.Add(b.Zona);
            }
            return l;
        }

        // De arriba hacia abajo. Sin nombres: solo dónde está cada una.
        static List<Rectangulo> VentanasALaVista()
        {
            var l = new List<Rectangulo>();
            Nativo.EnumWindows(delegate(IntPtr h, IntPtr x)
            {
                if (!Nativo.IsWindowVisible(h) || Nativo.IsIconic(h) || Nativo.Fantasma(h)) return true;
                int ex = Nativo.GetWindowLong(h, -20);
                uint c, q; byte a;
                if ((ex & 0x20) != 0 || (ex & 0x80000) != 0 && GetLayeredWindowAttributes(h, out c, out a, out q) && (q & 2) != 0 && a < 20) return true;      // las que dejan pasar el mouse o no se ven
                string n = Nativo.Clase(h);
                if (n == "Progman" || n == "WorkerW" || !Nativo.DeOtroPrograma(h)) return true;          // las de Shoreglass tienen aire alrededor: van aparte, con su medida justa
                Rectangulo r;
                if (DwmGetWindowAttribute(h, 9, out r, 16) != 0 && !Nativo.GetWindowRect(h, out r)) return true;      // 9: sin la sombra
                if (r.Ancho >= 24 && r.Alto >= 16) l.Add(r);
                return true;
            }, IntPtr.Zero);
            return l;
        }

        // Imágenes\Capturas de pantalla, esté donde esté (OneDrive la suele mudar).
        static string CarpetaDeWindows()
        {
            var id = new Guid("b7bede81-df94-4682-a7d8-57a52620b86f");
            IntPtr s;
            if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out s) == 0) try { return Marshal.PtrToStringUni(s); } finally { Marshal.FreeCoTaskMem(s); }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Tr.E("Capturas de pantalla", "Screenshots"));
        }
    }

    // El portapapeles de Windows, sin pasar por el de WPF, que se traba si otro programa lo está usando.
    static class CopiarAWindows
    {
        [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr h);
        [DllImport("user32.dll")] static extern bool CloseClipboard();
        [DllImport("user32.dll")] static extern bool EmptyClipboard();
        [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint f, IntPtr m);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint f, UIntPtr n);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr m);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr m);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr m);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(int ex, string c, string t, int s, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);

        // Imagen sin transparencia, al revés y con filas de a 4 bytes: la forma que entienden todos los programas.
        internal static byte[] Dib(Foto f)
        {
            int fila = (f.W * 3 + 3) / 4 * 4;
            var r = new byte[40 + fila * f.H];
            Action<int, int> n = delegate(int en, int v) { r[en] = (byte)v; r[en + 1] = (byte)(v >> 8); r[en + 2] = (byte)(v >> 16); r[en + 3] = (byte)(v >> 24); };
            n(0, 40); n(4, f.W); n(8, f.H); r[12] = 1; r[14] = 24; n(20, fila * f.H);
            Parallel.For(0, f.H, y =>
            {
                int o = y * f.W, q = 40 + (f.H - 1 - y) * fila;
                for (int x = 0; x < f.W; x++) { int p = f.Px[o++]; r[q++] = (byte)p; r[q++] = (byte)(p >> 8); r[q++] = (byte)(p >> 16); }
            });
            return r;
        }

        internal static bool Imagen(Foto f) { return Poner(8, Dib(f)); }
        internal static bool Texto(string s) { return Poner(13, Encoding.Unicode.GetBytes(s + "\0")); }

        static readonly object turno = new object();

        static bool Poner(uint formato, byte[] b)
        {
            lock (turno)
            {
                IntPtr duena = CreateWindowExW(0, "Static", "", 0, 0, 0, 0, 0, (IntPtr)(-3), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero), m = IntPtr.Zero;      // solo para firmar
                try
                {
                    bool abierto = false;
                    for (int i = 0; i < 20 && !(abierto = OpenClipboard(duena)); i++) Thread.Sleep(25);       // lo está usando otro programa
                    if (!abierto) return false;
                    try
                    {
                        m = GlobalAlloc(2, (UIntPtr)(uint)b.Length);
                        IntPtr p = m == IntPtr.Zero ? IntPtr.Zero : GlobalLock(m);
                        if (p == IntPtr.Zero) return false;
                        Marshal.Copy(b, 0, p, b.Length);
                        GlobalUnlock(m);
                        if (!EmptyClipboard() || SetClipboardData(formato, m) == IntPtr.Zero) return false;
                        m = IntPtr.Zero;                // ahora es de Windows
                        return true;
                    }
                    finally { CloseClipboard(); }
                }
                finally { if (m != IntPtr.Zero) GlobalFree(m); if (duena != IntPtr.Zero) DestroyWindow(duena); }
            }
        }
    }

    // Saca el texto de una imagen con el lector que ya trae Windows. No sale nada de esta PC.
    static class LectorDeTexto
    {
        static readonly HashSet<string> es = new HashSet<string>("de la que el en y a los se del las un por con no una su para es al lo como más pero sus le ya o este sí porque esta son entre está cuando muy sin sobre ser también me hasta hay donde".Split(' '));
        static readonly HashSet<string> en = new HashSet<string>("the of and to in is that for it with as was on are be this have from or by not but you at your we an can will all more if our has their they which".Split(' '));

        // Vacío: no hay texto. Null: Windows no tiene ningún idioma para leer.
        public static async Task<string> Leer(Foto f)
        {
            var hay = OcrEngine.AvailableRecognizerLanguages.ToList();
            var usar = new[] { "es", "en" }.Select(p => hay.FirstOrDefault(l => l.LanguageTag.StartsWith(p, StringComparison.OrdinalIgnoreCase))).Where(l => l != null).ToList();
            var motores = usar.Select(OcrEngine.TryCreateFromLanguage).Where(m => m != null).ToList();
            if (motores.Count == 0) { var m = OcrEngine.TryCreateFromUserProfileLanguages(); if (m == null) return null; motores.Add(m); }
            using (var b = Mapa(f, (int)OcrEngine.MaxImageDimension))
            {
                var l = new List<string>();
                foreach (var m in motores)
                {
                    var r = await m.RecognizeAsync(b).Tarea();
                    l.Add(string.Join("\r\n", r.Lines.Select(z => z.Text)));
                }
                if (usar.Count > 0 && usar[0].LanguageTag.StartsWith("es")) l[0] = System.Text.RegularExpressions.Regex.Replace(l[0], @"\bEI\b", "El");       // siempre confunde esa ele con una i
                if (l.Count < 2) return l[0].Trim();
                // Leído en los dos idiomas: gana aquel del que son las palabras más comunes. Empatados, español, que no pierde los acentos.
                var todas = l[1].ToLowerInvariant().Split(" \r\n.,;:()".ToCharArray(), StringSplitOptions.RemoveEmptyEntries);
                return (todas.Count(en.Contains) > todas.Count(es.Contains) ? l[1] : l[0]).Trim();
            }
        }

        // La letra chica se lee mucho mejor al doble.
        static SoftwareBitmap Mapa(Foto f, int max)
        {
            int z = Math.Max(f.W, f.H) * 2 <= max && (long)f.W * f.H < 4000000 ? 2 : 1, marco = 16;       // con un margen: pegado al borde no lo ve
            double achica = Math.Min(1, (max - 2.0 * marco) / Math.Max(f.W, f.H));
            int w = z == 2 ? f.W * 2 : (int)(f.W * achica), h = z == 2 ? f.H * 2 : (int)(f.H * achica), W = w + marco * 2, H = h + marco * 2;
            if (z == 2 && Math.Max(W, H) > max) marco = 0;
            W = w + marco * 2; H = h + marco * 2;
            var b = new byte[W * H * 4];
            double paso = (double)f.W / w, pasoY = (double)f.H / h;
            Parallel.For(0, H, y =>
            {
                double sy = Math.Max(0, Math.Min(f.H - 1.0, (y - marco + 0.5) * pasoY - 0.5)); int j = Math.Min(f.H - 1, (int)sy), j2 = Math.Min(f.H - 1, j + 1); double v = sy - j;
                for (int x = 0; x < W; x++)
                {
                    double sx = Math.Max(0, Math.Min(f.W - 1.0, (x - marco + 0.5) * paso - 0.5)); int i = Math.Min(f.W - 1, (int)sx), i2 = Math.Min(f.W - 1, i + 1); double u = sx - i;
                    int p = f.Px[j * f.W + i], q = f.Px[j * f.W + i2], r = f.Px[j2 * f.W + i], s = f.Px[j2 * f.W + i2], d = (y * W + x) * 4;
                    for (int c = 0; c < 3; c++)
                    {
                        int t = c * 8;
                        b[d + c] = (byte)(((p >> t & 255) * (1 - u) + (q >> t & 255) * u) * (1 - v) + ((r >> t & 255) * (1 - u) + (s >> t & 255) * u) * v + 0.5);
                    }
                    b[d + 3] = 255;
                }
            });
            using (var e = new DataWriter()) { e.WriteBytes(b); return SoftwareBitmap.CreateCopyFromBuffer(e.DetachBuffer(), BitmapPixelFormat.Bgra8, W, H, BitmapAlphaMode.Premultiplied); }
        }
    }
}
