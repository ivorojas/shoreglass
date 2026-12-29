using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Shoreglass
{
    // El cartel de aviso de Windows, abajo a la derecha. Cuando la isla se encarga de los avisos, ese se corre fuera de la pantalla para que no salgan los dos.
    // Windows no se entera y no se le toca ningún ajuste: sigue haciendo su sonido, y si Shoreglass se cierra o la isla se apaga, el próximo sale como siempre.
    public static class Carteles
    {
        delegate void Movio(IntPtr g, uint que, IntPtr h, int ob, int hijo, uint hilo, uint cuando);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, Movio f, uint pid, uint hilo, uint op);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr g);
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern bool PlaySoundW(string s, IntPtr m, uint op);

        // La ventana no tiene otra seña que su título. En un idioma que no esté acá quedan los dos carteles, que es lo que hace Windows solo.
        static readonly string[] Titulos = { "Nueva notificación", "New notification", "Nova notificação", "Nouvelle notification", "Neue Benachrichtigung", "Nuova notifica" };
        const int Afuera = 30000;

        internal static bool Real = true;
        internal static int Espera = 1800;
        internal static Func<IntPtr, bool> EsCartel = delegate(IntPtr h) { return Nativo.Clase(h) == "Windows.UI.Core.CoreWindow" && Titulos.Contains(Nativo.Titulo(h)); };
        internal static Action Sonar = delegate { PlaySoundW("Notification.Default", IntPtr.Zero, 0x210003); };       // el sonido de aviso que tenga elegido Windows

        static readonly Movio movio = delegate(IntPtr g, uint que, IntPtr h, int ob, int hijo, uint hilo, uint cuando) { if (ob == 0 && h != IntPtr.Zero && (que == 0x800B || que == 0x8018)) Ui.Probar(delegate { AlMover(h); }); };
        static IntPtr gancho;
        static uint vigilado;
        static Func<bool> recibe = delegate { return false; };
        static DateTime mostrado = DateTime.MinValue, dejar = DateTime.MinValue, ventana = DateTime.MinValue;
        static int corridas;
        static IntPtr corrido;
        static Rectangulo lugar;
        static DispatcherTimer control;

        // Desde el hilo de la interfaz, cada tanto: el programa que dibuja los carteles puede reiniciarse.
        public static void Vigilar(Dispatcher d, Func<bool> siRecibe)
        {
            recibe = siRecibe;
            if (!Real) return;
            Task.Run(delegate
            {
                uint pid = 0;
                foreach (var p in Process.GetProcessesByName("ShellExperienceHost")) using (p) pid = (uint)p.Id;
                if (pid == vigilado) return;
                d.BeginInvoke((Action)delegate
                {
                    if (gancho != IntPtr.Zero) UnhookWinEvent(gancho);
                    gancho = pid == 0 ? IntPtr.Zero : SetWinEventHook(0x800B, 0x8018, IntPtr.Zero, movio, pid, 0, 0);
                    vigilado = pid;
                });
            });
        }

        internal static void AlMover(IntPtr h)
        {
            if (!EsCartel(h) || Nativo.Fantasma(h)) return;
            Rectangulo r;
            DateTime ya = DateTime.Now;
            if (!Nativo.GetWindowRect(h, out r) || r.Izq >= Afuera - 5000 || ya < dejar || !recibe()) return;
            if ((ya - ventana).TotalSeconds > 5) { ventana = ya; corridas = 0; }
            if (++corridas > 40) { dejar = ya.AddSeconds(20); return; }          // si Windows insiste, no me peleo
            if (r.Aba > r.Arr) lugar = r;
            corrido = h;
            Nativo.SetWindowPos(h, IntPtr.Zero, Afuera, Afuera, 0, 0, 0x15);
            if (control == null) { control = new DispatcherTimer(); control.Tick += delegate { control.Stop(); if ((DateTime.Now - mostrado).TotalSeconds > 25) { Registro.Uso("aviso: la isla no lo mostró, queda el de Windows"); Dejar(); } }; }
            control.Interval = TimeSpan.FromMilliseconds(Espera);
            if (!control.IsEnabled) control.Start();
        }

        // La isla mostró un aviso. Windows pone varios en fila, por eso vale un rato.
        internal static void Mostrado() { mostrado = DateTime.Now; }

        // Este lo muestra Windows: devuelve el cartel si ya se había corrido.
        internal static void Dejar()
        {
            dejar = DateTime.Now.AddSeconds(10);
            Rectangulo r;
            if (corrido == IntPtr.Zero || lugar.Aba <= lugar.Arr || Nativo.Fantasma(corrido) || !Nativo.GetWindowRect(corrido, out r) || r.Izq < Afuera - 5000) return;
            Nativo.SetWindowPos(corrido, IntPtr.Zero, lugar.Izq, lugar.Arr, 0, 0, 0x15);
        }

        internal static void Olvidar() { mostrado = dejar = ventana = DateTime.MinValue; corridas = 0; if (control != null) control.Stop(); }
    }
}
