using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Shoreglass
{
    // El nivel del micrófono en uso, y que nadie lo mueva solo.
    // Las llamadas del navegador, Slack y otros traen un control automático que le baja el nivel a Windows cada vez que la voz satura, y nunca lo devuelven.
    public static partial class Sonido
    {
        public static volatile int NivelMic = -1;                   // -1: no hay, o todavía no se sabe
        public static volatile bool MicFijo = true;
        internal static List<string> SinAviso = new List<string>();        // programas que usan el micrófono seguido: la isla no avisa. Van en ajustes2.txt, uno por renglón: mic_sin_aviso=nombre
        static readonly Dictionary<string, int> metas = new Dictionary<string, int>();        // a cuánto lo dejaste, por aparato
        internal static Action<string, int> AlFijarMic;             // para guardarlo

        internal static Func<int> LeerMic = delegate { var v = Actual(1); float x; return v == null || v.GetMasterVolumeLevelScalar(out x) != 0 ? -1 : (int)Math.Round(x * 100); };
        internal static Action<int> PonerMicReal = delegate(int n) { var v = Actual(1); if (v != null) v.SetMasterVolumeLevelScalar(n / 100f, IntPtr.Zero); };
        internal static Func<string> QuienEscucha = Escuchando;
        internal static Func<bool> LoMueveIvo = EnConfiguracion;
        internal static int[] Esperas = { 1500, 5000, 20000, 60000 };

        static string MicActual { get { var l = Microfonos; var e = l == null ? null : l.FirstOrDefault(z => z.Elegida); return e == null ? "" : e.Id; } }

        public static void Recordar(string id, int nivel) { lock (metas) metas[id] = nivel; }

        // Lo movés vos desde Shoreglass: ese es el nivel que vale.
        public static void VolumenMic(int n)
        {
            n = Math.Max(0, Math.Min(100, n));
            Meta(n);
            NivelMic = n;
            Aparte(delegate { int m; lock (metas) if (!metas.TryGetValue(MicActual, out m)) m = n; if (m == n) PonerMicReal(n); });        // al arrastrar, solo el último
        }

        static void Meta(int n)
        {
            string id = MicActual;
            if (id == "") return;
            lock (metas) { int era; if (metas.TryGetValue(id, out era) && era == n) return; metas[id] = n; }
            var a = AlFijarMic;
            if (a != null) a(id, n);
        }

        public static void FijarMic(bool si)
        {
            MicFijo = si;
            if (NivelMic < 0) return;
            Meta(NivelMic);
            var a = AlFijarMic;
            if (a != null && MicActual != "") a(MicActual, NivelMic);           // que también quede guardado si lo prendiste o apagaste
        }

        static int devoluciones;
        static DateTime ultimaDevolucion;
        static bool devolviendo;

        // Cambió el nivel: llega de Windows, sea quien sea el que lo movió.
        internal static void CambioMic(int n)
        {
            int antes = NivelMic, meta;
            NivelMic = n;
            bool hay;
            lock (metas) hay = metas.TryGetValue(MicActual, out meta);
            if (!hay) { Meta(n); return; }                           // la primera vez, vale como está
            if (Math.Abs(n - meta) <= 1) return;                       // fui yo
            Task.Run(delegate { Ui.Probar(delegate { Ajeno(antes, n, meta); }); });
        }

        static void Ajeno(int antes, int n, int meta)
        {
            if (LoMueveIvo()) { Meta(n); return; }                   // lo estás cambiando en la Configuración de Windows
            lock (metas) { if (devolviendo) return; devolviendo = true; }
            try
            {
                string quien = QuienEscucha().Replace("\n", ", ");
                Registro.Uso("el micrófono pasó solo de " + (antes < 0 ? meta : antes) + " a " + n + (quien == "" ? "" : ", lo estaba usando: " + quien) + (MicFijo ? "" : " (sin devolver)"));
                if (!MicFijo) return;
                // Si vuelven a bajarlo enseguida no me pongo a pelear: espero cada vez más.
                if ((DateTime.Now - ultimaDevolucion).TotalMinutes > 5) devoluciones = 0;
                System.Threading.Thread.Sleep(Esperas[Math.Min(devoluciones, Esperas.Length - 1)]);
                lock (metas) if (!metas.TryGetValue(MicActual, out meta)) return;
                int hoy = LeerMic();
                if (!MicFijo || hoy < 0 || Math.Abs(hoy - meta) <= 1) return;
                devoluciones++; ultimaDevolucion = DateTime.Now;
                PonerMicReal(meta);
                Registro.Uso("micrófono devuelto a " + meta);
            }
            finally { lock (metas) devolviendo = false; }
        }

        // Al arrancar y al cambiar de micrófono. Si mientras tanto quedó bajo, también se corrige.
        static void RepasarMic() { int n = LeerMic(); if (n < 0) NivelMic = -1; else if (n != NivelMic || MicFijo) CambioMic(n); }

        static bool EnConfiguracion()
        {
            uint pid; string exe, id;
            Nativo.GetWindowThreadProcessId(Nativo.GetForegroundWindow(), out pid);
            Nativo.Proceso(pid, out exe, out id);
            string n = System.IO.Path.GetFileName(exe).ToLowerInvariant();
            return n == "applicationframehost.exe" || n == "systemsettings.exe" || n == "sndvol.exe" || n == "rundll32.exe" || n == "control.exe";
        }

        // Qué programas están tomando el micrófono en este momento.
        static string Escuchando()
        {
            var l = new List<string>();
            EnSesiones(delegate(string k, AppSonido a, IVolumenSesion s, bool suena) { if (suena && !l.Contains(a.Nombre)) l.Add(a.Nombre); }, 1);
            return string.Join("\n", l);
        }
    }
}
