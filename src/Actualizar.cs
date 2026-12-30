using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace Shoreglass
{
    // Busca una versión nueva, la baja y la pone sola cuando no estás usando la barra.
    // Mira en GitHub y, si se instaló desde una carpeta que trae su version.txt (compartida o en la nube), también ahí. Con que ande una alcanza.
    public static class Actualizador
    {
        const string Repo = "ivorojas/shoreglass";

        public static volatile string Estado = Tr.E("Todavía no se buscó", "Not checked yet");
        public static event Action Cambio;                  // llega desde otro hilo
        static volatile string lista;                       // el archivo ya bajado y comprobado, esperando el momento
        static string cual;
        static int buscando;

        class Oferta { public string Version, De; public Func<string, bool> Bajar; }

        // De dónde se instaló, si esa carpeta también recibe las versiones nuevas.
        static string Anotada { get { return Path.Combine(Registro.Carpeta, "origen.txt"); } }
        internal static string Nube { get { try { return File.Exists(Anotada) ? File.ReadAllText(Anotada).Trim() : ""; } catch { return ""; } } }
        internal static void Recordar(string carpeta) { if (File.Exists(Path.Combine(carpeta, Esta.Nota))) File.WriteAllText(Anotada, carpeta); }

        // Se pueden reemplazar para probar.
        internal static Func<string> CarpetaNube = delegate { return Nube; };
        internal static Action<string> Instalar = delegate(string f) { Process.Start(new ProcessStartInfo(f, "--instalar --callada") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(f) }).Dispose(); };

        static string Bajadas { get { return Path.Combine(Instalador.Carpeta, "nueva"); } }

        public static void Empezar()
        {
            Task.Run(delegate
            {
                Thread.Sleep(Instalador.Prueba != "" ? 4000 : 60000);
                Instalador.Aprobar();                       // un minuto andando: esta versión sirve
                while (true) { Buscar(); Thread.Sleep(30 * 60000); }
            });
        }

        public static void Buscar()
        {
            if (Interlocked.Exchange(ref buscando, 1) == 1) return;
            try
            {
                if (lista != null) return;
                Decir(Tr.E("Buscando...", "Checking..."));
                var l = new List<Oferta>();
                bool alguno = false;
                foreach (var f in new Func<Oferta>[] { DeGitHub, DeLaNube })
                    try { var o = f(); if (o != null) { alguno = true; l.Add(o); } } catch (Exception e) { Registro.Error(e); }
                foreach (var o in l.Where(o => Mayor(o.Version, Instalador.Numero) && !Instalador.Mala(o.Version)).OrderByDescending(o => new Version(o.Version)))
                {
                    Decir(Tr.E("Bajando la versión ", "Downloading version ") + o.Version);
                    try { if (Directory.Exists(Bajadas)) Directory.Delete(Bajadas, true); } catch { }
                    Directory.CreateDirectory(Bajadas);
                    if (!o.Bajar(Bajadas) || !Sana(Bajadas, o.Version)) { Registro.Uso("la version " + o.Version + " de " + o.De + " no bajó bien"); continue; }
                    cual = o.Version; lista = Path.Combine(Bajadas, Esta.Exe + ".exe");
                    Registro.Uso("version " + o.Version + " lista, de " + o.De);
                    Decir(Tr.E("Versión ", "Version ") + o.Version + Tr.E(" lista: se pone sola cuando no uses ", " ready: it installs itself when you are not using ") + Tr.E("la barra", "the bar"));
                    return;
                }
                Decir(alguno ? Tr.E("Al día. Se fija sola cada media hora", "Up to date. It checks every half hour") : Tr.E("No pude buscar. Pruebo de nuevo en media hora", "Could not check. Trying again in half an hour"));
            }
            finally { buscando = 0; }
        }

        static void Decir(string s) { Estado = s; var c = Cambio; if (c != null) c(); }

        public static bool Lista { get { return lista != null; } }

        // El botón de los ajustes: busca y, si hay una nueva, la pone ya mismo.
        public static void AhoraMismo(Action<Action> enLaInterfaz)
        {
            Registro.Uso("buscó actualizaciones a mano");
            Task.Run(delegate { Ui.Probar(Buscar); if (Lista) enLaInterfaz(delegate { SiSePuede(true); }); });
        }

        // La llama la barra cada tanto. libre: no hay nada abierto, ni un juego en pantalla completa.
        public static void SiSePuede(bool libre)
        {
            string f = lista;
            if (f == null || !libre) return;
            lista = null;
            Registro.Uso("pasando a la version " + cual); Registro.Volcar();
            Ui.Probar(delegate { Instalar(f); });
        }

        internal static bool Mayor(string a, string b) { Version x, y; return System.Version.TryParse(a, out x) && System.Version.TryParse(b, out y) && x > y; }

        // El archivo tiene que ser exactamente el publicado y de la versión que dice ser.
        internal static bool Sana(string d, string version)
        {
            string exe = Path.Combine(d, Esta.Exe + ".exe"), nota = Path.Combine(d, Esta.Nota);
            if (!File.Exists(exe) || !File.Exists(nota)) return false;
            string[] l = File.ReadAllLines(nota);
            return l.Length >= 2 && l[0].Trim() == version && l[1].Trim() == Instalador.Huella(exe) && FileVersionInfo.GetVersionInfo(exe).FileVersion.StartsWith(version + ".");
        }

        static Oferta DeLaNube()
        {
            string d = CarpetaNube();
            if (d == "") return null;
            string nota = Path.Combine(d, Esta.Nota);
            if (!File.Exists(nota)) return null;
            string v = File.ReadAllLines(nota).FirstOrDefault() ?? "";
            return new Oferta { Version = v.Trim(), De = "su carpeta", Bajar = delegate(string a) { foreach (string f in new[] { Esta.Nota, Esta.Exe + ".exe" }) File.WriteAllBytes(Path.Combine(a, f), File.ReadAllBytes(Path.Combine(d, f))); return true; } };
        }

        // Sin cuenta ni nada, para cualquiera. Null si no se puede bajar (sin internet, por ejemplo).
        internal static Func<string, byte[]> Bajar = delegate(string archivo)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var p = (HttpWebRequest)WebRequest.Create("https://github.com/" + Repo + "/releases/latest/download/" + archivo);
            p.Timeout = 20000; p.ReadWriteTimeout = 60000; p.UserAgent = Esta.Exe;
            try { using (var r = p.GetResponse()) using (var s = r.GetResponseStream()) { var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); } }
            catch (WebException) { return null; }
        };

        static Oferta DeGitHub()
        {
            var nota_ = Bajar(Esta.Nota);
            if (nota_ != null)
            {
                string n_ = (System.Text.Encoding.UTF8.GetString(nota_).Split('\n')[0]).Trim().TrimStart('\uFEFF');
                return new Oferta { Version = n_, De = "GitHub", Bajar = delegate(string a) { var e = Bajar(Esta.Exe + ".exe"); if (e == null) return false; File.WriteAllBytes(Path.Combine(a, Esta.Nota), nota_); File.WriteAllBytes(Path.Combine(a, Esta.Exe + ".exe"), e); return true; } };
            }
            return null;
        }
    }
}
