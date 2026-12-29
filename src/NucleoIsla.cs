using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Shoreglass
{
    // Lo que la isla necesita para andar sola: las pantallas, el mouse y un tic por segundo.
    public class NucleoIsla
    {
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

        internal volatile Isla[] Islas = new Isla[0];
        internal Isla Isla { get { return Islas.FirstOrDefault(); } }
        internal bool Prendida;
        List<Pantalla> pantallas = new List<Pantalla>();
        readonly Dispatcher d = Dispatcher.CurrentDispatcher;
        HwndSource oreja;
        volatile bool pendiente;

        public NucleoIsla()
        {
            Repasar();
            oreja = new HwndSource(new HwndSourceParameters("Isla avisos") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80, Width = 0, Height = 0 });
            oreja.AddHook(delegate(IntPtr h, int m, IntPtr w, IntPtr l, ref bool ok)
            {
                if (m == 0x7E) Pronto(300);                                                               // cambiaron las pantallas
                if (m == 0x218 && (w.ToInt32() == 7 || w.ToInt32() == 0x12)) { Sonido.Refrescar(); Pronto(200); }        // la PC despertó
                return IntPtr.Zero;
            });
            Cada(1000, delegate { foreach (var i in Islas) i.Tic(Nativo.HayCompleta(i.Pant.Total)); });
            Cada(2000, Repasar);                                   // red de seguridad, por si se pierde un aviso
            Action carteles = delegate { Carteles.Vigilar(d, delegate { return Islas.Any(i => i.Recibe); }); };
            carteles(); Cada(10000, carteles);
            Avisos.Empezar();
            Catalogo.Buscar(d, null);                              // para saber el nombre y el ícono de quien manda cada aviso
            new Thread(Mouse) { IsBackground = true, Name = "Mouse", Priority = ThreadPriority.AboveNormal }.Start();
        }

        public bool Libre { get { return !Cuenta.Hay && Islas.All(z => z.Es <= Shoreglass.Isla.Modo.Rayita && z.Archivos == 0) && !pantallas.Any(p => Nativo.HayCompleta(p.Total)); } }

        public void Prender(bool si) { Prendida = si; PonerIsla(); }

        // Una isla por monitor, la del principal primero.
        internal void PonerIsla()
        {
            var quiero = !Prendida ? new List<Pantalla>() : pantallas.OrderBy(z => z.Total.Izq == 0 && z.Total.Arr == 0 ? 0 : 1).ToList();
            var habia = Islas;
            var l = new List<Isla>(); var nuevas = new List<Isla>();
            foreach (var p in quiero)
            {
                var i = habia.FirstOrDefault(z => z.Pant.Igual(p) && !l.Contains(z));
                if (i == null) nuevas.Add(i = new Isla(this, p));
                l.Add(i);
            }
            Islas = l.ToArray();
            foreach (var i in habia) if (!l.Contains(i)) i.Close();
            foreach (var i in nuevas) i.Show();
        }

        public void Timer(int minutos)
        {
            Cuenta.Poner(minutos);
            var m = Nativo.LeerMouse();
            var i = Islas.FirstOrDefault(z => m.X >= z.Pant.Total.Izq && m.X < z.Pant.Total.Der && m.Y >= z.Pant.Total.Arr && m.Y < z.Pant.Total.Aba) ?? Isla;
            if (i != null) i.Asomar(3000);
        }

        // ---------- las pantallas ----------

        internal static int EsperaPantallas = 700;
        List<Pantalla> posibles;
        DateTime desdePosibles;
        DispatcherTimer pronto;

        void Pronto(int ms)
        {
            if (pronto == null) { pronto = new DispatcherTimer(); pronto.Tick += delegate { pronto.Stop(); Ui.Probar(Repasar); }; }
            pronto.Stop(); pronto.Interval = TimeSpan.FromMilliseconds(ms); pronto.Start();
        }

        static bool Iguales(List<Pantalla> a, List<Pantalla> b) { return b != null && a.Count == b.Count && !a.Where((p, i) => !p.Igual(b[i])).Any(); }

        // Al suspender, despertar o enchufar un monitor, Windows pasa por varios estados en un segundo: espero a que uno se quede quieto.
        bool Estable(List<Pantalla> m)
        {
            if (pantallas.Count == 0 || EsperaPantallas == 0) return true;
            if (m.Count == 0) return false;
            if (!Iguales(m, posibles)) { posibles = m; desdePosibles = DateTime.Now; return false; }
            return (DateTime.Now - desdePosibles).TotalMilliseconds >= EsperaPantallas - 50;
        }

        internal void Repasar()
        {
            var m = Nativo.LeerPantallas();
            if (Iguales(m, pantallas)) { posibles = null; return; }
            if (!Estable(m)) { Pronto(EsperaPantallas); return; }
            pantallas = m;
            Registro.Uso("pantallas " + string.Join(" y ", m.Select(p => p.Total.Ancho + "x" + p.Total.Alto + " a " + p.Factor.ToString("0.00"))));
            PonerIsla();
        }

        // ---------- el mouse ----------

        // Lo mira cada pocos milisegundos y solo molesta a la interfaz cuando está cerca.
        void Mouse()
        {
            timeBeginPeriod(1);
            bool fino = true, apretado = false, cerca = false, alguna = false;
            Punto antes = new Punto();
            Punto? clic = null;
            object llave = new object();
            int quieto = 0;
            while (true)
            {
                var l = Islas;
                if (l.Length == 0) { if (fino) { timeEndPeriod(1); fino = false; } Thread.Sleep(200); continue; }
                if (!fino) { timeBeginPeriod(1); fino = true; }
                Thread.Sleep(cerca ? 4 : quieto > 50 ? 16 : 8);
                Punto p = Nativo.LeerMouse();
                bool igual = p.X == antes.X && p.Y == antes.Y;
                quieto = igual ? quieto + 1 : 0;
                bool boton = Nativo.LeerBoton(1) | Nativo.LeerBoton(2) | Nativo.LeerBoton(4) | Nativo.LeerBoton(5) | Nativo.LeerBoton(6);
                if (boton && !apretado) lock (llave) clic = p;                  // aunque la interfaz esté ocupada, no se pierde
                apretado = boton;
                if (pendiente || igual && !boton && clic == null && quieto % 25 != 0) continue;
                antes = p;
                cerca = l.Any(z => z.Cerca(p, boton));
                if (!cerca && !alguna) { clic = null; continue; }
                alguna = cerca;
                pendiente = true;
                d.BeginInvoke((Action)delegate
                {
                    pendiente = false;
                    Punto? c;
                    lock (llave) { c = clic; clic = null; }
                    Registro.Medir("mirar el mouse", delegate { Ui.Probar(delegate { foreach (var z in Islas) z.Vigilar(p, c, Nativo.Apretada(1)); }); });
                }, DispatcherPriority.Send);
            }
        }

        static void Cada(int ms, Action a)
        {
            var t = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { Registro.Medir("cada " + ms, delegate { Ui.Probar(a); }); };
            t.Start();
        }
    }
}
