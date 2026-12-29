using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace Shoreglass
{
    // Antes eran dos programas sueltos: Orilla (la barra) e Isla. La primera vez que se instala este, trae lo que tenías configurado y los desinstala.
    static class Mudanza
    {
        internal static string Datos = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Programas = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
        internal static Action<string, string> Correr = delegate(string exe, string que) { using (var p = Process.Start(new ProcessStartInfo(exe, que) { UseShellExecute = false })) p.WaitForExit(20000); };
        internal static Func<string, bool> Anda = delegate(string n) { Mutex m; if (!Mutex.TryOpenExisting(n + ".unica", out m)) return false; m.Dispose(); return true; };
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";

        static bool Hay(string n) { return File.Exists(Path.Combine(Programas, n, n + ".exe")); }

        // Devuelve si había algo. Los datos viejos quedan donde estaban, por las dudas.
        public static bool Traer(string destino)
        {
            string orilla = Path.Combine(Datos, "Orilla"), isla = Path.Combine(Datos, "Isla");
            bool habia = Hay("Orilla") || Hay("Isla");
            if (!habia && !File.Exists(Path.Combine(orilla, "ajustes2.txt"))) return false;
            foreach (string n in new[] { "Orilla", "Isla" })
            {
                if (!Hay(n)) continue;
                Ui.Probar(delegate { Correr(Path.Combine(Programas, n, n + ".exe"), "--cerrar"); });
                for (int i = 0; i < 80 && Anda(n); i++) Thread.Sleep(100);          // que termine de guardar
            }
            Ui.Probar(delegate { if (!File.Exists(Path.Combine(destino, "ajustes2.txt"))) Copiar(orilla, destino, !Hay("Isla") && Hay("Orilla") || Apagada(isla)); });
            foreach (string n in new[] { "Orilla", "Isla" }) if (Hay(n)) { string q = n; Ui.Probar(delegate { Correr(Path.Combine(Programas, q, q + ".exe"), "--desinstalar"); }); }
            Registro.Uso("trajo los ajustes de los programas de antes");
            return true;
        }

        static bool Apagada(string isla) { string f = Path.Combine(isla, "ajustes.txt"); return File.Exists(f) && File.ReadAllLines(f).Contains("prendido=no"); }

        static void Copiar(string de, string a, bool sinIsla)
        {
            if (!Directory.Exists(de)) return;
            string[] no = { "uso.txt", "errores.txt", "actualizando.txt", "caidas.txt" };
            foreach (string f in Directory.GetFiles(de, "*", SearchOption.AllDirectories))
            {
                string n = f.Substring(de.Length + 1);
                if (no.Contains(n) || n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".bak")) continue;
                string va = Path.Combine(a, n);
                Directory.CreateDirectory(Path.GetDirectoryName(va));
                if (n != "ajustes2.txt") { File.Copy(f, va, true); continue; }
                // Los accesos directos fijados guardan su ruta entera.
                var l = File.ReadAllLines(f).Where(x => !x.StartsWith("isla=") && !x.StartsWith("barra=")).Select(x => x.Replace(de + "\\", a + "\\")).ToList();
                l.Insert(Math.Min(1, l.Count), "isla=" + (sinIsla ? "no" : "si"));
                l.Insert(Math.Min(2, l.Count), "mic_sin_aviso=dictado");           // aquella isla ya lo ignoraba
                File.WriteAllLines(va, l);
            }
        }
    }
}
