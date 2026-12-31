using System;
using System.Runtime.InteropServices;

namespace Shoreglass
{
    // La batería, en las notebooks. En una PC de escritorio no aparece nada.
    public static class Energia
    {
        [StructLayout(LayoutKind.Sequential)] struct Datos { public byte enchufe, carga, porciento, ahorro; public int queda, total; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Datos d);

        public class Estado
        {
            public int Porciento;
            public bool Enchufada, Cargando;
            public int Minutos;             // cuánto queda sin enchufar. -1: Windows todavía no lo sabe

            public string Corto { get { return Tr.E("Batería ", "Battery ") + Porciento + " %" + (Cargando ? Tr.E(", cargando", ", charging") : Enchufada ? Tr.E(", enchufada", ", plugged in") : ""); } }
            public string Detalle
            {
                get
                {
                    if (Cargando) return Tr.E("Cargando", "Charging");
                    if (Enchufada) return Porciento >= 95 ? Tr.E("Cargada", "Charged") : Tr.E("Enchufada, sin cargar", "Plugged in, not charging");
                    if (Minutos < 0) return Tr.E("En uso", "In use");
                    return Tr.E("Quedan ", "") + (Minutos >= 60 ? Minutos / 60 + " h " : "") + Minutos % 60 + Tr.E(" min", " min left");
                }
            }
            public bool Igual(Estado o) { return o != null && o.Porciento == Porciento && o.Enchufada == Enchufada && o.Cargando == Cargando; }
        }

        // Null: no tiene batería, o no se puede saber.
        internal static Func<Estado> Leer = delegate
        {
            Datos d;
            if (!GetSystemPowerStatus(out d) || (d.carga & 128) != 0 || d.carga == 255 || d.porciento > 100) return null;
            return new Estado { Porciento = d.porciento, Enchufada = d.enchufe == 1, Cargando = (d.carga & 8) != 0, Minutos = d.queda < 0 ? -1 : d.queda / 60 };
        };

        // ---------- el modo de energía de Windows ----------

        [DllImport("powrprof.dll")] static extern uint PowerGetUserConfiguredACPowerMode(out Guid g);
        [DllImport("powrprof.dll")] static extern uint PowerGetUserConfiguredDCPowerMode(out Guid g);
        [DllImport("powrprof.dll")] static extern uint PowerSetUserConfiguredACPowerMode(ref Guid g);
        [DllImport("powrprof.dll")] static extern uint PowerSetUserConfiguredDCPowerMode(ref Guid g);

        // En este orden: eficiencia, equilibrado y rendimiento.
        static readonly Guid[] modos = { new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a"), Guid.Empty, new Guid("ded574b5-45a0-4f42-8737-46345c09c238") };

        internal const int NoSePuede = -2, Otro = -1;       // Otro: uno que puso el fabricante u otro programa

        // Windows guarda uno para cuando está enchufada y otro para la batería: se lee y se cambia el de ahora.
        internal static Func<bool, int> LeerModo = delegate(bool enchufada)
        {
            try
            {
                Guid g;
                uint r = enchufada ? PowerGetUserConfiguredACPowerMode(out g) : PowerGetUserConfiguredDCPowerMode(out g);
                return r != 0 ? NoSePuede : Array.IndexOf(modos, g);
            }
            catch (EntryPointNotFoundException) { return NoSePuede; }          // Windows más viejos
            catch (DllNotFoundException) { return NoSePuede; }
        };

        internal static Func<bool, int, bool> PonerModo = delegate(bool enchufada, int n)
        {
            Guid g = modos[n];
            uint r = enchufada ? PowerSetUserConfiguredACPowerMode(ref g) : PowerSetUserConfiguredDCPowerMode(ref g);
            Registro.Uso("modo de energía " + n + (enchufada ? ", enchufada" : ", con batería") + (r == 0 ? "" : ": NO FUNCIONÓ, error " + r));
            return r == 0;
        };

        internal static string Corto(int n) { return n == 0 ? Tr.E("Eficiencia", "Efficiency") : n == 1 ? Tr.E("Equilibrado", "Balanced") : n == 2 ? Tr.E("Rendimiento", "Performance") : n == Otro ? Tr.E("Personalizado", "Custom") : ""; }
        internal static string Largo(int n) { return n == 0 ? Tr.E("Mejor eficiencia energética", "Best power efficiency") : n == 1 ? Tr.E("Equilibrado", "Balanced") : Tr.E("Máximo rendimiento", "Best performance"); }
        internal static string Que(int n) { return n == 0 ? Tr.E("La batería dura más", "The battery lasts longer") : n == 1 ? Tr.E("Un punto medio, para todos los días", "A middle ground, for every day") : Tr.E("Más rápida, pero gasta y calienta más", "Faster, but uses more power and runs warmer"); }
    }
}
