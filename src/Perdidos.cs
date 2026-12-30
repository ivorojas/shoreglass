using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Shoreglass
{
    // Un ícono que llegó justo cuando la barra de Windows estaba primera en la fila le llega solo a ella, y ese programa no lo vuelve a mandar.
    // Windows anota qué programas le pusieron un ícono: al que está abierto, está anotado y acá no figura, se le pide de nuevo. Solo a ese.
    public static partial class Bandeja
    {
        class Pedido { public int Veces, Cuando; }
        static readonly Dictionary<uint, Pedido> pedidos = new Dictionary<uint, Pedido>();
        static readonly Dictionary<uint, string> deQuien = new Dictionary<uint, string>();
        static DispatcherTimer buscar;
        internal static int[] AlArrancar = { 1500, 5000, 14000 };       // cuándo se revisa después de empezar

        static HashSet<string> anotados = new HashSet<string>();
        static DateTime leidos;

        // Los programas que alguna vez le mandaron un ícono a Windows, por el nombre de su archivo.
        internal static Func<HashSet<string>> Anotados = delegate
        {
            if ((DateTime.Now - leidos).TotalSeconds < 20) return anotados;
            var r = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
                if (k != null) foreach (string n in k.GetSubKeyNames()) using (var u = k.OpenSubKey(n)) { string p = u == null ? null : u.GetValue("ExecutablePath") as string; if (!string.IsNullOrEmpty(p)) r.Add(p.Substring(p.LastIndexOf('\\') + 1)); }
            leidos = DateTime.Now;
            return anotados = r;
        };

        static void PrepararBusqueda()
        {
            pedidos.Clear(); deQuien.Clear();
            int perdio = Adelantadas, vuelta = 0, primero = 0;
            // Más adelante: cada vez que hubo que recuperar el lugar, cuando se calma.
            buscar = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            buscar.Tick += delegate { buscar.Stop(); Ui.Probar(delegate { PedirPerdidos(false, false); }); };
            var reloj = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(AlArrancar[0]) };
            reloj.Tick += delegate
            {
                reloj.Stop();
                if (vuelta == 0) primero = Cuantos();
                bool ultima = vuelta == AlArrancar.Length - 1, seperdio = Adelantadas > perdio;
                Ui.Probar(delegate { PedirPerdidos(true, vuelta == 0 && seperdio); });
                if (!ultima) { reloj.Interval = TimeSpan.FromMilliseconds(AlArrancar[vuelta + 1] - AlArrancar[vuelta]); vuelta++; reloj.Start(); return; }
                var fin = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                fin.Tick += delegate { fin.Stop(); int n = Cuantos(); Registro.Uso("íconos ocultos: " + n + (n > primero ? ", " + (n - primero) + " llegaron después de volver a pedirlos o más tarde" : "") + ", hubo que recuperar el lugar " + (Adelantadas - perdio) + " veces. " + Quienes()); };
                fin.Start();
            };
            reloj.Start();
        }

        static int Cuantos() { lock (lista) return lista.Count; }

        // Para el registro: de qué programas son, y cuáles están abiertos y anotados pero no mandaron ninguno (muchos es porque no quieren).
        static string Quienes()
        {
            List<string> con;
            lock (lista) con = lista.Select(i => { uint p; Nativo.GetWindowThreadProcessId(i.Ventana, out p); return Archivo(p) + (i.Escondido ? " (escondido)" : i.Imagen == null ? " (sin dibujo)" : ""); }).ToList();
            var sin = pedidos.Keys.Select(Archivo).Where(e => !con.Any(c => c.StartsWith(e, StringComparison.OrdinalIgnoreCase))).Distinct();
            return "De: " + string.Join(", ", con.GroupBy(c => c).Select(g => g.Key + (g.Count() > 1 ? " x" + g.Count() : ""))) + ". Sin ninguno: " + string.Join(", ", sin);
        }

        static string Archivo(uint pid)
        {
            string s, id;
            if (deQuien.TryGetValue(pid, out s)) return s;
            if (deQuien.Count > 500) deQuien.Clear();
            Nativo.Proceso(pid, out s, out id);
            return deQuien[pid] = Path.GetFileName(s);
        }

        // todos: también a los que ya tienen alguno acá, porque pueden tener otro que se perdió (el Explorador pone el de Bluetooth y el de los USB).
        static void PedirPerdidos(bool arranque, bool todos)
        {
            var an = Anotados();
            if (an.Count == 0) return;
            uint yo = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            var con = new HashSet<uint>();
            lock (lista) foreach (var i in lista) { uint p; Nativo.GetWindowThreadProcessId(i.Ventana, out p); con.Add(p); }
            var de = new Dictionary<uint, List<IntPtr>>();
            Nativo.EnumWindows(delegate(IntPtr h, IntPtr z)
            {
                uint p; Nativo.GetWindowThreadProcessId(h, out p);
                List<IntPtr> l;
                if (p != yo) { if (!de.TryGetValue(p, out l)) de[p] = l = new List<IntPtr>(); l.Add(h); }
                return true;
            }, IntPtr.Zero);
            foreach (uint p in pedidos.Keys.Where(k => !de.ContainsKey(k)).ToList()) { pedidos.Remove(p); deQuien.Remove(p); }
            int ya = Environment.TickCount;
            foreach (var x in de)
            {
                if (!an.Contains(Archivo(x.Key))) continue;
                bool tiene = con.Contains(x.Key);
                Pedido q;
                bool antes = pedidos.TryGetValue(x.Key, out q);
                // Hay programas anotados que ahora no quieren mostrar su ícono: no se los molesta sin fin.
                if (tiene ? !todos && (arranque || antes && ya - q.Cuando < 600000) : antes && (q.Veces >= 12 || !arranque && ya - q.Cuando < 5000)) continue;
                if (!antes) pedidos[x.Key] = q = new Pedido();
                q.Veces++; q.Cuando = ya;
                foreach (var h in x.Value) SendNotifyMessageW(h, creada, IntPtr.Zero, IntPtr.Zero);
            }
        }
    }
}
