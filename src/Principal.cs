using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Shoreglass
{
    public class Ajustes
    {
        public bool Ocultar = true, TeclaWindows = true, Bolita = false, Acceso = false, Barra = true, Isla = true, MicFijo = true, Capturas = true, Porta = true;
        public readonly Dictionary<string, int> Mics = new Dictionary<string, int>();       // a cuánto dejaste cada micrófono
        public List<Programa> Fijados = new List<Programa>(), Anclados = new List<Programa>();
        public List<string> Vistos = new List<string>(), Guardados = new List<string>(), SinAviso = new List<string>();       // íconos de la bandeja: los que van en la barra y el orden de los ocultos

        static string Archivo { get { return Path.Combine(Registro.Carpeta, "ajustes2.txt"); } }

        // Ajustes que vienen de otra carpeta (o de otra compu): se dejan al lado del programa y se toman la primera vez.
        static void Mudar()
        {
            try
            {
                string viene = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ajustes_para_traer.txt");
                if (!File.Exists(viene)) return;
                if (!File.Exists(Archivo)) File.Copy(viene, Archivo);
                File.Delete(viene);
            }
            catch (Exception e) { Registro.Error(e); }
        }

        bool ajeno;         // no se pudo leer el archivo: no se guarda nada encima

        static bool Sano(string[] l) { return l.Any(x => x.StartsWith("ocultar=", StringComparison.Ordinal)); }

        public static Ajustes Leer()
        {
            var a = new Ajustes();
            string[] l = null;
            Mudar();
            bool hay = File.Exists(Archivo);
            for (int i = 0; hay && l == null; i++)
                try { l = File.ReadAllLines(Archivo); }
                catch (Exception e)
                {
                    if (i < 15) { Thread.Sleep(100); continue; }
                    Registro.Error(e); a.ajeno = true; a.Fijados = Apps.FijadosDeWindows(); a.Anclados = a.Fijados.ToList(); return a;      // en uso: no lo piso
                }
            if (l != null && !Sano(l)) try { var c = File.ReadAllLines(Archivo + ".bak"); if (Sano(c)) l = c; } catch { }       // un corte de luz lo deja en ceros
            if (l == null || !Sano(l))
            {
                if (hay) try { File.Copy(Archivo, Archivo + ".roto", true); } catch { }       // estaba dañado: guardo copia y arranco de cero
                a.Fijados = Apps.FijadosDeWindows();
                a.Guardar();
                return a;
            }
            foreach (string x in l)
            {
                if (x.StartsWith("ocultar=")) a.Ocultar = x != "ocultar=no";
                if (x.StartsWith("barra=")) a.Barra = x != "barra=no";
                if (x.StartsWith("isla=")) a.Isla = x != "isla=no";
                if (x.StartsWith("acceso=")) a.Acceso = x == "acceso=si";
                if (x.StartsWith("capturas=")) a.Capturas = x != "capturas=no";
                if (x.StartsWith("portapapeles=")) a.Porta = x != "portapapeles=no";
                if (x.StartsWith("micfijo=")) a.MicFijo = x != "micfijo=no";
                int nm, co = x.LastIndexOf('|');
                if (x.StartsWith("mic=") && co > 4 && int.TryParse(x.Substring(co + 1), out nm)) a.Mics[x.Substring(4, co - 4)] = nm;
                if (x.StartsWith("ala_vista=")) a.Vistos.Add(x.Substring(10));
                if (x.StartsWith("mic_sin_aviso=") && x.Length > 14) a.SinAviso.Add(x.Substring(14));
                if (x.StartsWith("oculto=")) a.Guardados.Add(x.Substring(7));
                if (x.StartsWith("bolita=")) a.Bolita = x == "bolita=si";
                if (x.StartsWith("teclawindows=")) a.TeclaWindows = x != "teclawindows=no";
                string[] p = x.Split('\t');
                if (p.Length != 5 && p.Length != 6 || p[0] != "fijado" && p[0] != "anclado" || p[1] == "" && p[2] == "") continue;
                var b = new Programa { Id = p[1], Exe = p[2], Abrir = p[3], Nombre = p[4], Comando = p.Length > 5 ? p[5] : "", Fijado = p[0] == "fijado" };
                (b.Fijado ? a.Fijados : a.Anclados).Add(b);
            }
            return a;
        }

        static string Linea(string t, Programa a) { return string.Join("\t", t, a.Id, a.Exe, a.Abrir, a.Nombre.Replace('\t', ' ')) + (a.Comando == "" ? "" : "\t" + a.Comando.Replace('\t', ' ')); }

        public void Guardar()
        {
            if (ajeno) return;
            try
            {
                var l = new List<string> { "ocultar=" + (Ocultar ? "si" : "no"), "barra=" + (Barra ? "si" : "no"), "isla=" + (Isla ? "si" : "no"), "teclawindows=" + (TeclaWindows ? "si" : "no"), "bolita=" + (Bolita ? "si" : "no"), "acceso=" + (Acceso ? "si" : "no"), "micfijo=" + (MicFijo ? "si" : "no"), "capturas=" + (Capturas ? "si" : "no"), "portapapeles=" + (Porta ? "si" : "no") };
                lock (Mics) l.AddRange(Mics.Select(m => "mic=" + m.Key + "|" + m.Value));
                l.AddRange(Vistos.Select(k => "ala_vista=" + k)); l.AddRange(Guardados.Select(k => "oculto=" + k)); l.AddRange(SinAviso.Select(k => "mic_sin_aviso=" + k));
                l.AddRange(Fijados.Select(a => Linea("fijado", a)));
                l.AddRange(Anclados.Select(a => Linea("anclado", a)));
                string t = Archivo + ".tmp";
                File.WriteAllLines(t, l);
                if (File.Exists(Archivo)) File.Replace(t, Archivo, Archivo + ".bak"); else File.Move(t, Archivo);
            }
            catch (Exception e) { Registro.Error(e); }
        }

        public void Anclar(Programa a)
        {
            if (Anclados.RemoveAll(z => z.EsEl(a)) == 0) Anclados.Add(a);
            Guardar();
        }

        static readonly string[] deEntrada =
        {
            "microsoft edge", "copilot", "outlook", "microsoft store", Tr.E("configuracion", "settings"), Tr.E("fotos", "photos"), "xbox", "solitaire & casual games", "paint", "linkedin",
            Tr.E("calculadora", "calculator"), Tr.E("reloj", "clock"), Tr.E("bloc de notas", "notepad"), Tr.E("herramienta recortes", "snipping tool"), Tr.E("explorador de archivos", "file explorer"), "google chrome"
        };

        // La primera vez, el Inicio arranca con lo mismo que trae anclado el de Windows.
        public void PrimerosAnclados(List<Programa> todas)
        {
            if (Anclados.Count > 0 || todas == null) return;
            foreach (string n in deEntrada)
            {
                var a = todas.FirstOrDefault(z => Catalogo.Plano(z.Nombre) == n);
                if (a != null) Anclados.Add(a);
            }
            foreach (var f in Fijados) if (Anclados.Count < 18 && !Anclados.Any(z => z.EsEl(f) || z.Nombre == f.Nombre)) Anclados.Add(f);
            Guardar();
        }

        // La primera vez se agrega al menú Inicio, para poder abrirla buscándola por su nombre. Si después lo borrás, no vuelve.
        public void AlMenuInicio()
        {
            if (Acceso) return;
            Acceso = true;
            Guardar();
            AccesoDirecto();
        }

        internal static string Acceso_ { get { return Arranque.Acceso; } }
        internal static void AccesoDirecto() { Arranque.AccesoDirecto(); }
        public static bool ArrancaSola { get { return Arranque.ArrancaSola; } set { Arranque.ArrancaSola = value; } }
    }

    // La barra de Windows: solo se oculta la ventana, nunca se cambia su configuración.
    public static class BarraDeWindows
    {
        delegate void Aviso(IntPtr g, uint que, IntPtr h, int obj, int hijo, uint hilo, uint ms);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, Aviso f, uint pid, uint hilo, uint op);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr g);

        static readonly Aviso aviso = AlMostrarse;
        static IntPtr gancho;
        static uint vigilado;

        // Windows avisa en el momento en que la barra intenta volver, en vez de preguntarlo todo el tiempo.
        public static void MantenerOculta()
        {
            uint pid = 0;
            foreach (IntPtr h in Todas()) { Nativo.GetWindowThreadProcessId(h, out pid); break; }
            if (pid != vigilado)            // la primera vez, o si se reinició el Explorador
            {
                if (gancho != IntPtr.Zero) UnhookWinEvent(gancho);
                gancho = pid == 0 ? IntPtr.Zero : SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, aviso, pid, 0, 0);
                vigilado = pid;
            }
            Ocultar();
        }

        static void AlMostrarse(IntPtr g, uint que, IntPtr h, int obj, int hijo, uint hilo, uint ms)
        {
            if (obj != 0) return;
            string c = Nativo.Clase(h);
            if (vigilado != 0 && (c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd")) Nativo.ShowWindowAsync(h, 0);
        }

        static IEnumerable<IntPtr> Todas()
        {
            foreach (string c in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            {
                IntPtr h = IntPtr.Zero;
                while ((h = Nativo.FindWindowEx(IntPtr.Zero, h, c, null)) != IntPtr.Zero) if (Nativo.DeOtroPrograma(h)) yield return h;
            }
        }

        // Apagaste la barra: la de Windows vuelve y ya no se la esconde.
        public static void Devolver()
        {
            if (gancho != IntPtr.Zero) UnhookWinEvent(gancho);
            gancho = IntPtr.Zero; vigilado = 0;
            Mostrar();
        }

        public static void Ocultar() { foreach (IntPtr h in Todas()) if (Nativo.IsWindowVisible(h)) Nativo.ShowWindowAsync(h, 0); }
        public static void Mostrar() { foreach (IntPtr h in Todas()) Nativo.ShowWindowAsync(h, 8); }
    }

    // Tocar y soltar la tecla Windows abre este Inicio. Las combinaciones (Win+E, Win+D...) siguen igual.
    public static class TeclaWindows
    {
        delegate IntPtr Proc(int n, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int t, Proc p, IntPtr m, uint hilo);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string s);

        static readonly Proc proc = Paso;
        static bool sola;
        public static volatile bool Activa, Recorriendo, ConPorta;        // ConPorta: Win+V abre el portapapeles de Shoreglass
        public static Action Tocada;
        public static Action<int> Combinada;        // Win+A (sonido y red) y Win+N (avisos y calendario)
        static readonly HashSet<int> tragadas = new HashSet<int>();
        internal static Action Anular = delegate { Nativo.Teclas(0xE8); };       // tecla que no existe: Windows cree que fue una combinación

        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        static Dispatcher hilo;
        static IntPtr gancho;

        // Primero el nuevo y después saco el viejo, así no se escapa ninguna tecla en el medio.
        static void Enganchar()
        {
            IntPtr n = SetWindowsHookEx(13, proc, GetModuleHandleW(null), 0);
            if (n == IntPtr.Zero) return;
            if (gancho != IntPtr.Zero) UnhookWindowsHookEx(gancho);
            gancho = n;
        }

        // Windows saca el gancho sin avisar si alguna vez tarda en contestar (al despertar, por ejemplo): lo renuevo cada tanto.
        public static void Reponer() { if (hilo != null) hilo.BeginInvoke((Action)Enganchar); }

        public static void Empezar()
        {
            new Thread(delegate()
            {
                hilo = Dispatcher.CurrentDispatcher;
                Enganchar();
                var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
                t.Tick += delegate { Enganchar(); };
                t.Start();
                Dispatcher.Run();
            }) { IsBackground = true, Name = "Tecla Windows", Priority = ThreadPriority.Highest }.Start();
        }

        static IntPtr Paso(int n, IntPtr w, IntPtr l)
        {
            // Bloquear la PC (Win+L), Ctrl+Alt+Supr y los permisos de administrador se quedan con el "soltar": lo que ya no está apretado se olvida.
            if (n >= 0 && apretada && !Nativo.Apretada(0x5B) && !Nativo.Apretada(0x5C)) { apretada = sola = false; tragadas.Clear(); }
            if (n >= 0 && otras.Count > 0) otras.RemoveWhere(k => !Nativo.Apretada(k));
            // Primero los demás: si otro programa se queda con la tecla (uno que la manda a otra PC, o que bloquea el teclado), para este no existió.
            IntPtr r = CallNextHookEx(IntPtr.Zero, n, w, l);
            if (Salud.Colgada) { apretada = sola = false; return r; }           // no va a contestar nadie: que las atienda Windows
            if (n >= 0 && r == IntPtr.Zero && Volumen(Marshal.ReadInt32(l), w.ToInt32() == 0x100 || w.ToInt32() == 0x104)) return (IntPtr)1;
            if (n >= 0 && r == IntPtr.Zero && Captura(Marshal.ReadInt32(l), w.ToInt32() == 0x100 || w.ToInt32() == 0x104)) return (IntPtr)1;
            if (n >= 0 && (Activa || ConPorta) && Tecla(Marshal.ReadInt32(l), w.ToInt32() == 0x100 || w.ToInt32() == 0x104, r != IntPtr.Zero)) return (IntPtr)1;
            return r;
        }

        public static Action<int> DeVolumen;        // -1 baja, 1 sube, 0 silencio

        // Las del volumen las atiende Shoreglass, así no aparece el cartel de Windows. Si no hay parlantes, que siga su camino.
        static bool mudoAbajo;
        internal static bool Volumen(int k, bool baja)
        {
            if (k < 0xAD || k > 0xAF || DeVolumen == null || Sonido.Volumen < 0) return false;
            bool repite = k == 0xAD && baja && mudoAbajo;            // mantener apretado el silencio no lo prende y apaga
            if (k == 0xAD) mudoAbajo = baja;
            if (baja && !repite) DeVolumen(k == 0xAD ? 0 : k == 0xAE ? -1 : 1);
            return true;
        }

        public static Action DeCaptura;             // Win+Mayús+S. Null: la atiende Windows

        // Va aparte de las otras combinaciones: anda aunque la tecla Windows abra el Inicio de Windows. Win+S sin Mayús sigue abriendo el buscador.
        static bool capturando;
        static int ultimaS;
        internal static bool Captura(int k, bool baja)
        {
            if (k != 0x53) return false;
            if (!baja) { bool era = capturando; capturando = false; return era; }
            bool sigue = capturando && Environment.TickCount - ultimaS < 1200;      // la dejaste apretada. Si pasó más, se perdió el soltar (Win+L) y es otra
            ultimaS = Environment.TickCount;
            if (sigue) return true;
            capturando = false;
            if (DeCaptura == null || !Nativo.Apretada(0x5B) && !Nativo.Apretada(0x5C) || !Nativo.Apretada(0x10) || Nativo.Apretada(0x11) || Nativo.Apretada(0x12)) return false;
            capturando = true; sola = false;
            Anular();
            DeCaptura();
            return true;
        }

        // Devuelve true si la tecla no tiene que llegarle a nadie más.
        // Las que manda un programa (el teclado de la otra PC) valen como las de verdad, menos 0xE8, que es la nuestra.
        internal static bool Tecla(int k, bool baja, bool ajena)
        {
            if (k == 0xE8) return false;
            if (ajena) { if (k == 0x5B || k == 0x5C) apretada = sola = false; return false; }
            if (!baja && tragadas.Remove(k)) return true;
            if (baja && apretada && (ConPorta && k == 0x56 || (Activa || !ConPorta) && (k == 0x41 || k == 0x4E || k == 0x42 || k == 0x51 || k == 0x53 || k == 0x54 || k == 0x09 || k >= 0x30 && k <= 0x39 || k >= Escenas.Tecla1 && k < Escenas.Tecla1 + Escenas.ConTecla || Recorriendo && k == 0x0D)) && otras.Count == 0 && Combinada != null)
            {
                if (tragadas.Add(k)) { sola = false; Anular(); Combinada(k); }
                return true;
            }
            // Después de Win+T: flechas, Enter y Escape manejan la barra.
            if (baja && Recorriendo && (k == 0x0D || k == 0x1B || k == 0x25 || k == 0x27)) { tragadas.Add(k); Combinada(k); return true; }
            bool win = k == 0x5B || k == 0x5C;
            if (win && baja) { if (!apretada) { apretada = true; sola = true; } }
            else if (win)
            {
                apretada = false;
                if (!sola || ConPorta && !Activa) return false;
                sola = false;
                Anular();
                if (Tocada != null) Tocada();
            }
            else if (baja) { sola = false; if (k >= 0xA0 && k <= 0xA5 || k >= 0x10 && k <= 0x12) otras.Add(k); }
            else otras.Remove(k);
            return false;
        }

        static readonly HashSet<int> otras = new HashSet<int>();      // Mayúsculas, Ctrl o Alt: con ellas es otra combinación

        static bool apretada;
    }

    // Maneja las barras de todos los monitores.
    public class Jefe
    {
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);

        public readonly Ajustes Ajustes = Ajustes.Leer();
        public IntPtr Activa;
        public int Volumen = -1, Red = 1, SinVer;
        readonly DispatcherTimer guardar = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };       // al arrastrar no escribo en cada paso
        public Energia.Estado Bateria;              // null: no tiene
        public bool HayIdiomas;
        public string Idioma = "", IdiomaLargo = "";
        internal volatile List<Barra> Barras = new List<Barra>();
        List<Pantalla> pantallas = new List<Pantalla>();
        readonly List<string> orden = new List<string>();
        readonly Dispatcher d = Dispatcher.CurrentDispatcher;
        volatile bool pendiente;
        internal bool OcultarLaDeWindows = true;
        internal Func<List<Programa>> LeerAbiertas = Apps.Abiertas;

        public Jefe()
        {
            LeerIdioma();
            Bateria = Energia.Leer();
            Repasar();
            EscucharVentanas();
            Cada(15000, LeerBateria);
            Cada(5000, delegate { Actualizador.SiSePuede(Libre); });
            Cada(20000, delegate { if (Barras.All(b => b.Tranquila && b.Quieta) && GC.GetTotalMemory(false) > 90 << 20) GC.Collect(2, GCCollectionMode.Optimized, false); });      // en segundo plano y con todo quieto
            // Solo con el mouse quieto: armar un panel lleva más que un cuadro.
            var estaba = new Punto(); int veces = 0;
            Cada(900, delegate { Punto m = Nativo.LeerMouse(); bool quieto = m.X == estaba.X && m.Y == estaba.Y; estaba = m; if (!quieto && ++veces < 12) return; veces = 0; if (!Ui.MenuAbierto && !Todas.Abierta && !Capturas.Ocupada && Barras.All(b => b.Tranquila)) foreach (var b in Barras.ToList()) if (b.Alistar()) break; });
            Cada(1000, delegate { Salud.Mirar(this); });
            Cada(2000, delegate { if (OcultarLaDeWindows && Ajustes.Barra && !Salud.Rendida) BarraDeWindows.MantenerOculta(); Repasar(); Lugar.Revisar(); });      // red de seguridad, por si se pierde un aviso
            if (OcultarLaDeWindows && Ajustes.Barra) BarraDeWindows.MantenerOculta();
            Cada(400, delegate { if (Barras.Any(b => b.Visible_)) LeerIdioma(); });
            Cada(5000, delegate { if (Barras.Any(b => b.Visible_)) Sonido.Refrescar(); });      // Windows avisa los cambios; esto es la red de seguridad, en otro hilo
            Apps.IconoListo += delegate { d.BeginInvoke((Action)delegate { Pronto(10); Redibujar(); }); };
            Sonido.Cambio += delegate { d.BeginInvoke((Action)delegate { if (Sonido.Volumen != Volumen) { Volumen = Sonido.Volumen; Redibujar(); } }); };
            Sonido.MicFijo = Ajustes.MicFijo; Sonido.SinAviso = Ajustes.SinAviso;
            foreach (var m in Ajustes.Mics) Sonido.Recordar(m.Key, m.Value);
            Sonido.AlFijarMic = delegate(string id, int n) { d.BeginInvoke((Action)delegate { lock (Ajustes.Mics) Ajustes.Mics[id] = n; Ajustes.MicFijo = Sonido.MicFijo; guardar.Stop(); guardar.Start(); }); };
            guardar.Tick += delegate { guardar.Stop(); Ajustes.Guardar(); };
            PanelSonido.Empezar();
            NetworkChange.NetworkAddressChanged += delegate { Red = LeerRed(); d.BeginInvoke((Action)Redibujar); };
            Task.Run(delegate { Red = LeerRed(); d.BeginInvoke((Action)Redibujar); });
            Traslado.Jefe_ = this;
            lock (Bandeja.Vistos) { Bandeja.Vistos.Clear(); Bandeja.Vistos.AddRange(Ajustes.Vistos); Bandeja.Guardados.Clear(); Bandeja.Guardados.AddRange(Ajustes.Guardados); }
            Bandeja.AlOrdenar = delegate { lock (Bandeja.Vistos) { Ajustes.Vistos = Bandeja.Vistos.ToList(); Ajustes.Guardados = Bandeja.Guardados.ToList(); } Ajustes.Guardar(); };
            int pedido = 0;
            Bandeja.Cambio += delegate { if (Interlocked.Exchange(ref pedido, 1) == 0) d.BeginInvoke((Action)delegate { pedido = 0; Ui.Probar(delegate { foreach (var b in Barras) b.PonerOcultos(); }); }, DispatcherPriority.Input); };
            Avisos.Cambio += delegate { int n = Avisos.SinVer; if (n != SinVer) d.BeginInvoke((Action)delegate { SinVer = n; Redibujar(); }); };
            Progreso.Cambio += delegate { d.BeginInvoke((Action)delegate { foreach (var b in Barras) if (b.Visible_) { b.Redibujar(); b.Refrescar(); } }); };
            Avisos.Empezar();
            Bandeja.Propio = new IconoOculto { Texto = Tr.E("Shoreglass: doble clic para los ajustes, clic derecho para cerrarla", "Shoreglass: double-click for settings, right-click for more"), Tocado = delegate(bool derecho, bool doble) { d.BeginInvoke((Action)delegate { if (derecho) MenuPropio(); else if (doble) Abrir(Barra.Tipo.Ajustes); }); } };
            Catalogo.AlTenerIconos = PanelInicio.PonerIconos;
            Catalogo.Buscar(d, delegate { Ajustes.PrimerosAnclados(Catalogo.Todas); Pronto(); Recientes.Preparar(Ajustes.Fijados.ToList()); d.BeginInvoke((Action)Calentar, DispatcherPriority.ApplicationIdle); });
            Consumo();
            Cada(600000, Consumo);
            Clima.Pedir(); Cada(1800000, delegate { Clima.Pedir(); });
            Teclas();
            TeclaWindows.Tocada = delegate { d.BeginInvoke((Action)Inicio); };
            Capturas.Prender(this, Ajustes.Capturas);
            TeclaWindows.Combinada = delegate(int k) { d.BeginInvoke((Action)delegate { Ui.Probar(delegate { Combinada(k); }); }); };
            new Thread(Mouse) { IsBackground = true, Name = "Mouse", Priority = ThreadPriority.AboveNormal }.Start();
        }

        // ---------- prender y apagar cada parte ----------

        internal NucleoIsla Nucleo;

        // Con la barra apagada, la tecla Windows, sus combinaciones y el volumen vuelven a ser los de Windows.
        internal void Teclas()
        {
            bool si = Ajustes.Barra && !Salud.Rendida;
            TeclaWindows.Activa = si && Ajustes.TeclaWindows;
            TeclaWindows.DeVolumen = !si ? (Action<int>)null : delegate(int q) { d.BeginInvoke((Action)delegate { VolumenPorTecla(q); }, DispatcherPriority.Send); };
        }

        // Los íconos de los programas los recibe esta barra solo si está. Apagada, queda un ícono propio al lado del reloj de Windows para volver.
        internal static Action<bool> PonerBandeja = delegate(bool si) { if (si) Bandeja.Empezar(); else Bandeja.Terminar(); };
        internal static Action<Jefe, bool> PonerIcono = delegate(Jefe j, bool si) { if (si) Icono.Empezar(Logo.Dibujar, delegate { j.d.BeginInvoke((Action)j.MenuPropio); }); else Icono.Terminar(); };

        public void PonerBarra(bool si)
        {
            if (Ajustes.Barra == si) return;
            Ajustes.Barra = si; Ajustes.Guardar();
            Registro.Uso(si ? "prendió la barra" : "apagó la barra");
            Teclas();
            if (si) { PonerIcono(this, false); PonerBandeja(true); if (OcultarLaDeWindows) BarraDeWindows.MantenerOculta(); }
            else { PonerBandeja(false); if (OcultarLaDeWindows) BarraDeWindows.Devolver(); foreach (var b in Barras) b.SoltarListos(); Task.Delay(700).ContinueWith(delegate { d.BeginInvoke((Action)delegate { if (!Ajustes.Barra) PonerIcono(this, true); }); }); }
            Reservar();
            Pronto(10);
        }

        public void PonerIsla(bool si)
        {
            if (Ajustes.Isla != si) { Ajustes.Isla = si; Ajustes.Guardar(); Registro.Uso(si ? "prendió la isla" : "apagó la isla"); }
            if (si && Nucleo == null) Nucleo = new NucleoIsla();
            if (Nucleo != null) Nucleo.Prender(si);
        }

        // Al arrancar, según cómo la dejaste.
        internal void Partes()
        {
            if (Ajustes.Barra) PonerBandeja(true); else PonerIcono(this, true);
            if (Ajustes.Isla) PonerIsla(true);
        }

        // Arma los paneles una vez sin mostrarlos, cuando la PC está libre, para que el primero abra tan rápido como los demás.
        void Calentar()
        {
            if (Barras.Count == 0) return;
            var p = Barras[0].Monitor;
            double x = p.Total.Izq + p.Total.Ancho / 2, y = p.Total.Aba - 100;
            foreach (Func<Window> f in new Func<Window>[] { () => new PanelAjustes(p, x, y, this), () => new PanelEscenas(p, x, y, this), () => new PanelPorta(p, new Rectangulo { Izq = (int)x, Der = (int)x, Arr = (int)y, Aba = (int)y }, 0) })
            {
                var g = f;
                d.BeginInvoke((Action)delegate { Ui.Probar(delegate { var w = g(); ((FrameworkElement)w.Content).Measure(new Size(2000, 2000)); w.Close(); }); }, DispatcherPriority.ApplicationIdle);
            }
        }

        TimeSpan cpu;
        DateTime medido = DateTime.MinValue;

        void Consumo()
        {
            using (var p = Process.GetCurrentProcess())
            {
                string s = "consumo " + (p.PrivateMemorySize64 >> 20) + " MB, " + p.HandleCount + " manijas, " + p.Threads.Count + " hilos";
                if (medido != DateTime.MinValue) s += ", CPU " + ((p.TotalProcessorTime - cpu).TotalMilliseconds / (DateTime.Now - medido).TotalMilliseconds * 100).ToString("0.00") + " % de un núcleo";
                cpu = p.TotalProcessorTime; medido = DateTime.Now;
                Registro.Uso(s);
            }
        }

        void Redibujar() { foreach (var b in Barras) b.Redibujar(); }

        // Para cambiar de versión sin que te enteres: nada abierto, el mouse lejos y ningún juego en pantalla completa.
        bool Libre { get { return (Nucleo == null || !Nucleo.Prendida || Nucleo.Libre) && !Capturas.Ocupada && Globo == null && !Todas.Abierta && !Escenas.Ocupada && !Ui.MenuAbierto && Barras.Count > 0 && Barras.All(b => b.Tranquila) && !Portapapeles.Abierto; } }

        internal void LeerBateria()
        {
            var e = Energia.Leer();
            if (e == null ? Bateria == null : e.Igual(Bateria)) { Bateria = e; return; }
            bool cambia = (e == null) != (Bateria == null);
            Bateria = e;
            if (cambia) foreach (var b in Barras) b.Reacomodar();
            Redibujar();
        }

        [DllImport("user32.dll")] static extern bool RegisterShellHookWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string s);
        System.Windows.Interop.HwndSource oreja;

        // Windows avisa cuando se abre, se cierra o cambia una ventana: solo ahí se vuelve a mirar la lista.
        delegate void Movio(IntPtr g, uint que, IntPtr h, int ob, int hijo, uint hilo, uint cuando);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, Movio f, uint pid, uint hilo, uint op);
        Movio movio, cambio;               // guardado para que no lo borre el recolector

        void EscucharVentanas()
        {
            oreja = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("Shoreglass events") { WindowStyle = unchecked((int)0x80000000), Width = 0, Height = 0 });
            uint avisos = RegisterWindowMessageW("SHELLHOOK");
            oreja.AddHook(delegate(IntPtr h, int m, IntPtr w, IntPtr l, ref bool ok)
            {
                if (m == 0x218 && (w.ToInt32() == 7 || w.ToInt32() == 0x12)) Despertar();
                if (m == 0x218 && w.ToInt32() == 10) LeerBateria();              // la enchufaste o la desenchufaste
                if (m == 0x7E) { Escenas.Cambiaron(); Pronto(300); }                                      // cambiaron las pantallas
                if (m != avisos) return IntPtr.Zero;
                int que = w.ToInt32();
                if (que == 0x8006 && l != Activa) Atencion.Add(l);              // un programa te está llamando
                if (que != 6) foreach (var b in Barras) b.MirarFondo();
                Pronto(que == 6 ? 700 : 40);                                    // 6: solo cambió el título
                return IntPtr.Zero;
            });
            RegisterShellHookWindow(oreja.Handle);
            // Mover o minimizar una ventana cambia qué se ve en cada pantalla.
            movio = delegate(IntPtr g, uint que, IntPtr h, int ob, int hijo, uint hilo, uint cuando) { if (que == 0xB || que >= 0x16) Pronto(60); };
            SetWinEventHook(0xB, 0x17, IntPtr.Zero, movio, 0, 0, 2);
            cambio = delegate(IntPtr g, uint que, IntPtr h, int ob, int hijo, uint hilo, uint cuando) { Ui.Probar(delegate { Afuera.Usaste(h); foreach (var b in Barras.ToList()) b.CambioElFrente(); }); };
            SetWinEventHook(3, 3, IntPtr.Zero, cambio, 0, 0, 2);                 // pasaste a otra ventana
        }

        // Mira el mouse cada pocos milisegundos y solo molesta a la interfaz cuando hace falta.
        volatile string culpable = "";
        int limpiezas;

        // Un clic afuera que no le llegó a nadie más: cierra lo que haya abierto.
        void Tocaron(Punto p)
        {
            d.BeginInvoke((Action)delegate { Ui.Probar(delegate { Afuera.CerrarAjeno(); Ui.CerrarMenu(); foreach (var b in Barras.ToList()) b.Vigilar(p, p, DateTime.Now); Portapapeles.Vigilar(p); Afuera.IrALaTocada(); }); }, DispatcherPriority.Send);
        }

        void Mouse()
        {
            timeBeginPeriod(1);
            Punto antes = new Punto();
            int quieto = 0;
            bool apretado = false;
            Punto? clic = null;
            object llave = new object();
            var desde = new Stopwatch();
            bool cerca = false, alguna = false;
            while (true)
            {
                Salud.Raton = Environment.TickCount;
                Thread.Sleep(cerca ? 4 : quieto > 50 ? 16 : 8);
                Punto p = Nativo.LeerMouse();
                bool igual = p.X == antes.X && p.Y == antes.Y;
                quieto = igual ? quieto + 1 : 0;
                // El clic se anota acá: aunque la interfaz esté ocupada, no se pierde.
                bool boton = Nativo.LeerBoton(1) | Nativo.LeerBoton(2) | Nativo.LeerBoton(4) | Nativo.LeerBoton(5) | Nativo.LeerBoton(6);
                if (Capturas.Mirar(p, boton && !apretado)) { apretado = boton; clic = null; continue; }       // la pantalla está congelada: la barra no reacciona
                if (boton && !apretado) lock (llave) clic = p;
                apretado = boton;
                // Lleva un rato sin contestar: anoto en qué está ahora, que es lo que la traba.
                if (pendiente && culpable == "" && desde.Elapsed.TotalMilliseconds > 90) { string h = Registro.Haciendo; culpable = h == "" ? "nada nuestro" : h; limpiezas = GC.CollectionCount(2); }
                Afuera.Mirar(Ui.MenuAbierto || Portapapeles.Abierto || Barras.ToArray().Any(b => b.AbiertoFijo), Tocaron);
                if (pendiente || igual && !boton && clic == null && !Nativo.Apretada(0x1B) && quieto % 25 != 0) continue;
                antes = p;
                cerca = false;
                foreach (var b in Barras.ToArray()) if (b.Cerca(p)) cerca = true;
                if (Portapapeles.Abierto) cerca = true;
                if (!cerca && !alguna) { clic = null; continue; }
                alguna = cerca;
                pendiente = true;
                desde.Restart();
                d.BeginInvoke((Action)delegate
                {
                    pendiente = false;
                    double demora = desde.Elapsed.TotalMilliseconds;
                    if (demora > 60) Registro.Uso("trabada" + (culpable == "" ? "" : " por " + culpable + (GC.CollectionCount(2) > limpiezas ? ", limpiando memoria" : "")), demora);        // la interfaz estuvo ocupada
                    culpable = "";
                    Punto? c;
                    lock (llave) { c = clic; clic = null; }
                    Registro.Medir("mirar el mouse", delegate { Ui.Probar(delegate { DateTime t = DateTime.Now; if (c != null && Ui.MenuAbierto && !Nativo.Propio(c.Value)) Ui.CerrarMenu(); foreach (var b in Barras.ToList()) b.Vigilar(p, c, t); Portapapeles.Vigilar(c); }); });
                }, DispatcherPriority.Send);
            }
        }

        static void Cada(int ms, Action a)
        {
            var t = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { Registro.Medir("cada " + ms, delegate { Ui.Probar(a); }); };
            t.Start();
        }

        // 0: sin conexión. 1: Wi-Fi. 2: cable.
        static int LeerRed()
        {
            try
            {
                int r = 0;
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.GetIPProperties().GatewayAddresses.Count == 0) continue;
                    if (n.NetworkInterfaceType != NetworkInterfaceType.Wireless80211) return 2;
                    r = 1;
                }
                return r;
            }
            catch { return 1; }
        }

        DispatcherTimer pronto;
        DateTime cita;
        public readonly HashSet<IntPtr> Atencion = new HashSet<IntPtr>();

        // Junta varios avisos seguidos en una sola pasada.
        public void Pronto(int ms = 120)
        {
            if (pronto == null)
            {
                pronto = new DispatcherTimer();
                pronto.Tick += delegate { pronto.Stop(); Registro.Medir("repasar", delegate { Ui.Probar(Repasar); }); };
            }
            DateTime t = DateTime.Now.AddMilliseconds(ms);
            if (pronto.IsEnabled && cita <= t) return;
            pronto.Stop();
            cita = t;
            pronto.Interval = TimeSpan.FromMilliseconds(ms);
            pronto.Start();
        }

        internal static int EsperaPantallas = 700;
        List<Pantalla> posibles;
        DateTime desdePosibles;

        static bool Iguales(List<Pantalla> a, List<Pantalla> b) { return b != null && a.Count == b.Count && !a.Where((p, i) => !p.Igual(b[i])).Any(); }

        // Al suspender, despertar o enchufar un monitor, Windows pasa por varios estados en un segundo. Rehago las barras recién cuando uno se queda quieto.
        bool Estable(List<Pantalla> m)
        {
            if (pantallas.Count == 0 || EsperaPantallas == 0) return true;
            if (m.Count == 0) return false;
            if (!Iguales(m, posibles)) { posibles = m; desdePosibles = DateTime.Now; return false; }
            return (DateTime.Now - desdePosibles).TotalMilliseconds >= EsperaPantallas - 50;
        }

        // La PC volvió de estar suspendida.
        void Despertar()
        {
            Registro.Uso("la PC despertó");
            Sonido.Refrescar();
            Task.Run(delegate { Red = LeerRed(); d.BeginInvoke((Action)Redibujar); });
            TeclaWindows.Reponer();
            foreach (int ms in new[] { 200, 1500, 4000 }) Task.Delay(ms).ContinueWith(delegate { d.BeginInvoke((Action)delegate { Pronto(10); foreach (var b in Barras) Ui.Probar(b.Entibiar); }, DispatcherPriority.Background); });
        }

        // Con la barra fija, las demás ventanas no usan su franja.
        internal void Reservar()
        {
            foreach (var b in Barras)
            {
                if (b.Reservado == b.Reserva) continue;
                b.Reservado = b.Reserva;
                Lugar.Pedir(b.Mango, b.Monitor.Total, b.Reserva);
            }
        }

        // Tira las barras y las arma otra vez.
        internal void Rearmar() { pantallas = new List<Pantalla>(); Repasar(); }

        internal void Repasar()
        {
            var m = Nativo.LeerPantallas();
            if (Iguales(m, pantallas)) posibles = null;          // volvió a como estaba: si cambia otra vez, la espera empieza de cero
            if (!Iguales(m, pantallas) && !Estable(m)) Pronto(EsperaPantallas);
            else if (!Iguales(m, pantallas))     // se conectó, movió o desconectó una pantalla
            {
                pantallas = m; Afuera.Monitores = m;
                Registro.Uso("pantallas " + string.Join(" y ", m.Select(p => p.Total.Ancho + "x" + p.Total.Alto + " a " + p.Factor.ToString("0.00"))));
                var viejas = Barras;
                var nuevas = m.Select(p => new Barra(this, p)).ToList();
                Barras = nuevas;                    // de una: el hilo del mouse la está leyendo
                foreach (var b in viejas) b.Close();
                foreach (var b in nuevas) b.Show();
                Brillo.Preparar(m);
                Capturas.Preparar();
            }

            IntPtr v = Nativo.LeerFrente();
            Afuera.Usaste(v);
            if (Nativo.DeOtroPrograma(v)) Activa = Apps.Duenia(v);
            LeerIdioma();
            if (Atencion.Count > 0) { Atencion.Remove(Activa); Atencion.RemoveWhere(h => !Nativo.IsWindow(h)); }

            var l = Ajustes.Fijados.Select(a => new Programa { Id = a.Id, Exe = a.Exe, Abrir = a.Abrir, Nombre = a.Nombre, Comando = a.Comando, Fijado = true }).ToList();
            l.ForEach(Apps.Completar);
            List<Programa> abiertas = null;
            Registro.Medir("ver qué hay abierto", delegate { abiertas = LeerAbiertas(); }, 20);
            foreach (var a in abiertas)
            {
                var ya = l.FirstOrDefault(z => z.EsEl(a));
                if (ya != null) ya.Ventanas.AddRange(a.Ventanas); else l.Add(a);
            }
            foreach (var a in l) if (!orden.Contains(a.Clave)) orden.Add(a.Clave);
            orden.RemoveAll(k => l.All(a => a.Clave != k));
            l = l.OrderBy(a => orden.IndexOf(a.Clave)).ToList();
            Apps.MirarIconos(l);
            foreach (var b in Barras) { var esta = b; Registro.Medir("acomodar la barra", delegate { esta.Actualizar(l); }, 20); }
            Reservar();                 // recién ahora se sabe cuánto mide cada barra
            Registro.Medir("mirar dónde está cada ventana", delegate { Escenas.Mirar(this, abiertas); }, 20);
        }

        // El orden que armaste arrastrando vale para todas las pantallas, y el de los fijados queda guardado.
        public void Ordenar(List<string> claves)
        {
            orden.Clear();
            orden.AddRange(claves);
            Ajustes.Fijados = Ajustes.Fijados.OrderBy(a => { int i = claves.IndexOf(a.Clave); return i < 0 ? int.MaxValue : i; }).ToList();
            Ajustes.Guardar();
            Registro.Uso("ordenó los íconos");
            Repasar();
        }

        // Soltaron un programa entre los íconos.
        public void FijarEn(string archivo, List<string> claves, int en)
        {
            if (archivo.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                // Me guardo una copia: si después borrás el acceso del escritorio, el fijado sigue andando.
                string copia = Path.Combine(Directory.CreateDirectory(Path.Combine(Registro.Carpeta, "fijados")).FullName, Path.GetFileName(archivo));
                if (!archivo.Equals(copia, StringComparison.OrdinalIgnoreCase)) File.Copy(archivo, copia, true);
                archivo = copia;
            }
            var a = Apps.DesdeArchivo(archivo);
            if (archivo.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { string n = null; try { n = FileVersionInfo.GetVersionInfo(archivo).FileDescription; } catch { } if (!string.IsNullOrWhiteSpace(n)) a.Nombre = n.Trim(); }
            Apps.Completar(a);
            var ya = Ajustes.Fijados.FirstOrDefault(z => { var c = new Programa { Id = z.Id, Exe = z.Exe, Comando = z.Comando }; Apps.Completar(c); return c.EsEl(a); });
            if (ya == null) Ajustes.Fijados.Add(a); else a = ya;           // si ya estaba, solo cambia de lugar
            int antes = claves.IndexOf(a.Clave);
            if (antes >= 0) { claves.RemoveAt(antes); if (antes < en) en--; }
            claves.Insert(Math.Max(0, Math.Min(claves.Count, en)), a.Clave);
            Registro.Uso("fijó un programa soltándolo");
            Ordenar(claves);
        }

        public void Fijar(Programa a)
        {
            if (a.Fijado) Ajustes.Fijados.RemoveAll(z => z.EsEl(a));
            else Ajustes.Fijados.Add(new Programa { Id = a.Id, Exe = a.Exe, Abrir = a.Abrir, Nombre = a.Nombre, Comando = a.Comando, Fijado = true });
            Ajustes.Guardar();
            Pronto();
        }

        public void CerrarPaneles() { Portapapeles.Cerrar(); foreach (var b in Barras) b.CerrarAbierto(); }

        // Teclas de Windows: abren lo de esta barra en la pantalla donde está el mouse.
        public void Inicio() { Todas.Cerrar(); Abrir(Barra.Tipo.Inicio); }

        public void Abrir(Barra.Tipo que)
        {
            // Si ya está abierto en cualquiera de las pantallas, la misma tecla lo cierra.
            if (Barras.Any(z => z.Muestra(que))) { CerrarPaneles(); return; }
            var b = Donde();
            if (b != null) b.AbrirPanel(que);
        }

        // Win+A sonido, Win+N avisos, Win+B ocultos, Win+S y Win+Q buscar, Win+1 a Win+0 los íconos en el orden en que se ven, Win+T los recorre.
        internal void Combinada(int k)
        {
            if (k == 0x56) { Portapapeles.Tocar(this); return; }
            if (k == 0x09) { Todas.Alternar(this); return; }          // Win+Tab: todas las ventanas a la vista
            Todas.Cerrar();
            var b = Donde();
            if (b == null) return;
            if (k >= 0x30 && k <= 0x39) b.PorNumero((k - 0x31 + 10) % 10);
            else if (k >= Escenas.Tecla1 && k < Escenas.Tecla1 + Escenas.ConTecla) CartelDeEscena.PorTecla(this, k - Escenas.Tecla1);
            else if (k == 0x54 || k == 0x25 || k == 0x27) b.Recorrer(k == 0x25 ? -1 : 1);
            else if (k == 0x0D || k == 0x1B) foreach (var z in Barras.ToList()) z.DejarDeRecorrer(k == 0x0D);
            else Abrir(k == 0x41 ? Barra.Tipo.Sistema : k == 0x4E ? Barra.Tipo.Reloj : k == 0x42 ? Barra.Tipo.Bandeja : Barra.Tipo.Inicio);
        }

        // ---------- volumen con el teclado ----------

        internal GloboVolumen Globo;
        DateTime ultimaTecla = DateTime.MinValue;

        internal void VolumenPorTecla(int q)
        {
            if ((DateTime.Now - ultimaTecla).TotalSeconds > 3) Registro.Uso("volumen con el teclado");
            ultimaTecla = DateTime.Now;
            Sonido.Teclear(q * 2, delegate(int v) { d.BeginInvoke((Action)delegate { VerVolumen(v); }, DispatcherPriority.Send); });
        }

        void VerVolumen(int v)
        {
            Volumen = v; Redibujar();
            if (Barras.Any(b => b.Abierto is PanelSonido)) return;             // ya se ve ahí
            var en = Donde();
            if (en == null || v < 0) return;
            if (Globo != null && !Globo.Yendose && Globo.Donde.Igual(en.Monitor)) { Globo.Mostrar(v); return; }
            if (Globo != null && !Globo.Yendose) Globo.Close();
            Globo = new GloboVolumen(en.Monitor, en.Visible_ ? en.Zona.Arr - 12 * en.Monitor.Factor : en.Monitor.Total.Aba - 56 * en.Monitor.Factor, v);
            var este = Globo; este.Closed += delegate { if (Globo == este) Globo = null; };        // si quedara anotado, Shoreglass se creería ocupada y no se actualizaría más
            Globo.Show();
        }

        // La barra de la pantalla donde está el mouse.
        internal Barra Donde()
        {
            Punto p = Nativo.LeerMouse();
            return Barras.FirstOrDefault(z => p.X >= z.Monitor.Total.Izq && p.X < z.Monitor.Total.Der && p.Y >= z.Monitor.Total.Arr && p.Y < z.Monitor.Total.Aba) ?? Barras.FirstOrDefault();
        }

        internal void MenuPropio()
        {
            var b = Donde();
            if (b != null) b.MenuPropio();
        }

        internal void IdiomaPronto() { foreach (int ms in new[] { 60, 250 }) Task.Delay(ms).ContinueWith(delegate { d.BeginInvoke((Action)LeerIdioma); }); }

        // Cambia según la ventana que estás usando.
        internal void LeerIdioma()
        {
            if (Barras.Count > 0 && !Nativo.DeOtroPrograma(Nativo.GetForegroundWindow())) return;      // un menú nuestro abierto
            bool hay = Teclado.Hay;
            string corto = hay ? Teclado.Actual : "", largo = hay ? Teclado.Nombre : "";
            if (hay && corto == "") return;             // no se pudo saber ahora: queda el último
            if (hay == HayIdiomas && corto == Idioma && largo == IdiomaLargo) return;
            HayIdiomas = hay; Idioma = corto; IdiomaLargo = largo;
            Redibujar();
        }

        public void MostrarUnRato() { foreach (var b in Barras) b.MostrarUnRato(3); }
    }

    public static class Principal
    {
        // Shoreglass ya decide el tamaño de todo en cada pantalla: que WPF no lo agrande otra vez al pasar de una a otra.
        internal static void PixelesDeVerdad() { Comun_.PixelesDeVerdad(); }

        [STAThread]
        static int Main(string[] a)
        {
            PixelesDeVerdad();
            Registro.Nombre = Esta.Exe + Instalador.Prueba;
            Instalador.QuedoNadie = BarraDeWindows.Mostrar;
            Instalador.AlDesinstalar = Historial.Eliminar;          // lo copiado no queda dando vueltas
            if (a.Length == 2 && a[0] == "--guardia")
            {
                // Copia que reserva el lugar de la barra fija y espera: si la barra muere, devuelve la de Windows.
                try { var de = Process.GetProcessById(int.Parse(a[1])); Task.Run(delegate { Ui.Probar(delegate { Salud.Cuidar(de, BarraDeWindows.Mostrar); }); }); Lugar.Servir(de); } catch { }
                Mutex m;
                if (Instalador.Cambiando) return 0;
                if (Mutex.TryOpenExisting(Instalador.Nombre("unica"), out m)) m.Dispose();
                else if (!Instalador.Recuperar()) BarraDeWindows.Mostrar();
                return 0;
            }
            if (a.Contains("--cerrar")) { Comun_.Avisar(Instalador.Nombre("salir")); return 0; }
            if (a.Contains("--desinstalar")) { Instalador.Desinstalar(); return 0; }
            // Abierta desde cualquier otra carpeta (Descargas, OneDrive, un pendrive): se instala y sigue desde su lugar.
            if (a.Contains("--instalar") || !Instalador.EnCasa) return Instalador.Instalar(a.Contains("--callada")) ? 0 : 1;

            bool nueva;
            using (var unica = new Mutex(true, Instalador.Nombre("unica"), out nueva))
            {
                if (!nueva) { Comun_.Avisar(Instalador.Nombre("mostrar")); return 0; }
                // Con la PC exigida por otra cosa, la barra tiene que seguir respondiendo. Quieta no gasta casi nada.
                try { using (var yo = Process.GetCurrentProcess()) yo.PriorityClass = ProcessPriorityClass.AboveNormal; } catch (Exception e) { Registro.Error(e); }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Registro.Uso("se cayó"); Registro.Error(e.ExceptionObject as Exception ?? new Exception("" + e.ExceptionObject)); Registro.Volcar(); };
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e) { Registro.Error(e.Exception); e.Handled = true; };
                Jefe j = null;
                app.Startup += delegate
                {
                    Task.Run((Action)LanzarGuardia);
                    Registro.Uso("abre version " + File.GetLastWriteTime(Assembly.GetExecutingAssembly().Location).ToString("yyyy-MM-dd HH:mm"));
                    j = new Jefe();
                    if (!a.Contains("--callada")) j.MostrarUnRato();        // al actualizarse sola no molesta
                    j.Ajustes.AlMenuInicio();
                    if (a.Contains("--bienvenida")) { var jj = j; Task.Delay(900).ContinueWith(delegate { app.Dispatcher.BeginInvoke((Action)delegate { jj.Abrir(Barra.Tipo.Ajustes); }); }); }
                    Actualizador.Empezar();
                    j.Partes();
                    TeclaWindows.Empezar();
                    Portapapeles.Empezar(j.Ajustes.Porta);
                    Comun_.Escuchar(app, Instalador.Nombre("salir"), delegate { app.Shutdown(); });
                    Comun_.Escuchar(app, Instalador.Nombre("mostrar"), delegate { j.Abrir(Barra.Tipo.Ajustes); });      // doble clic en el programa cuando ya está andando
                };
                app.Exit += delegate { saliendo = true; Instalador.Aprobar(); Lugar.SoltarTodo(); Registro.Uso("cierra"); Registro.Volcar(); Bandeja.Terminar(); Icono.Terminar(); if (!Instalador.Cambiando) BarraDeWindows.Mostrar(); };
                app.Run();
                GC.KeepAlive(unica);
            }
            return 0;
        }

        static volatile bool saliendo;

        // Si matan a la guardia, se lanza otra. Va con otro nombre: así, si se fuerza el cierre de "Shoreglass", sobrevive y devuelve la barra.
        static void LanzarGuardia()
        {
            if (saliendo) return;
            try
            {
                string copia = Comun_.CopiaPara(Esta.Exe + "Guard") ?? Assembly.GetExecutingAssembly().Location;
                if (saliendo) return;
                var g = Process.Start(new ProcessStartInfo(copia, "--guardia " + Process.GetCurrentProcess().Id) { UseShellExecute = false });
                g.EnableRaisingEvents = true;
                g.Exited += delegate { Thread.Sleep(500); LanzarGuardia(); };
            }
            catch (Exception e) { Registro.Error(e); }
        }
    }
}
