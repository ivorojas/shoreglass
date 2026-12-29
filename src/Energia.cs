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
    }
}
