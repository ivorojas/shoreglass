using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace Shoreglass
{
    // Que nunca te quedes sin barra. Se revisa sola una vez por segundo: si algo está mal se arregla,
    // y si no hay caso devuelve la de Windows hasta que vuelva a andar.
    public static class Salud
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr p, IntPtr a, string c, string t);

        // ---------- la revisión ----------

        public static volatile bool Rendida;                // está la de Windows en lugar de esta
        static int mal, bien;
        internal static volatile int Latido, Raton;         // la última vez que la interfaz y el que mira el mouse dieron señales
        internal static Action Devolver = BarraDeWindows.Devolver, Esconder = BarraDeWindows.MantenerOculta;

        static bool Hace(int cuando, int ms) { return cuando != 0 && Environment.TickCount - cuando > ms; }

        // Si la interfaz se colgó, las teclas son de Windows: la tecla Windows abre su Inicio.
        internal static bool Colgada { get { return Hace(Latido, 4000); } }

        internal static void Mirar(Jefe j)
        {
            Latido = Environment.TickCount;
            var torcidas = Blindaje.Revisar();
            if (torcidas.Count > 0) Registro.Uso("ventanas arregladas: " + string.Join(", ", torcidas));
            if (!j.Ajustes.Barra) { mal = bien = 0; Rendida = false; return; }
            string que = Falla(j);
            if (que == "")
            {
                mal = 0;
                if (Rendida && ++bien >= 3) { Rendida = false; Registro.Uso("volvió a andar: se va la de Windows"); j.Teclas(); if (j.OcultarLaDeWindows) Esconder(); }
                return;
            }
            bien = 0; mal++;
            if (mal == 1) foreach (var b in j.Barras.ToList()) b.Reparar();
            else if (mal == 2 || mal % 10 == 0) { Registro.Uso("la barra no está bien (" + que + "): la armo de nuevo"); Ui.Probar(j.Rearmar); }
            else if (mal >= 4 && !Rendida) { Rendida = true; Registro.Uso("la barra no se arregla (" + que + "): vuelve la de Windows"); j.Teclas(); if (j.OcultarLaDeWindows) Devolver(); }
        }

        internal static Func<Jefe, string> Falla = delegate(Jefe j)
        {
            if (Hace(Raton, 5000)) return "no mira el mouse";
            if (j.Barras.Count == 0) return "no hay barra";
            return j.Barras.Select(b => b.Falla()).FirstOrDefault(s => s != "") ?? "";
        };

        // ---------- desde afuera: la guardia mira que conteste ----------

        // Cuelgues largos: nadie adentro puede hacer nada, así que la de Windows la muestra la guardia. Cuando se destraba, la barra la vuelve a esconder.
        internal static void Cuidar(Process de, Action mostrar, int cada = 1000, int veces = 3)
        {
            int sin = 0; uint pid = (uint)de.Id;
            while (!de.WaitForExit(cada))
            {
                try
                {
                    if (Contesta(pid)) { sin = 0; continue; }
                    if (++sin == veces || sin > veces && sin % 10 == 0) mostrar();
                }
                catch (Exception e) { Registro.Error(e); }
            }
        }

        static bool Contesta(uint pid)
        {
            IntPtr h = IntPtr.Zero, r;
            while ((h = FindWindowExW(IntPtr.Zero, h, null, "Shoreglass events")) != IntPtr.Zero)
            {
                uint p; Nativo.GetWindowThreadProcessId(h, out p);
                if (p == pid) return Nativo.SendMessageTimeout(h, 0, IntPtr.Zero, IntPtr.Zero, 0, 1000, out r) != IntPtr.Zero;
            }
            return false;
        }
    }
}
