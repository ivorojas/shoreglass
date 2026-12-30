using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace Shoreglass
{
    // Cuál de los programas es este. Son independientes: comparten piezas de código, pero cada uno se compila, se instala y se cierra solo.
    // El nombre del programa, en un solo lugar.
    static class Esta
    {
        public const string Exe = "Shoreglass", Visible = "Shoreglass", Que = "Glass taskbar and island for Windows 11", Nota = "version.txt", Numero = Numeros.Shoreglass;
    }

    public static class Registro
    {
        internal static string Nombre = Esta.Exe;

        public static string Carpeta
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Nombre);
                Directory.CreateDirectory(d);
                return d;
            }
        }

        static readonly System.Collections.Concurrent.ConcurrentQueue<string> cola = new System.Collections.Concurrent.ConcurrentQueue<string>();
        static int escribiendo;

        // Diario para encontrar lentitudes y fallas: queda en esta PC y no guarda títulos de ventanas ni lo que se busca.
        public static void Uso(string que, double ms = -1)
        {
            cola.Enqueue(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "\t" + que + (ms < 0 ? "" : "\t" + ms.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)));
            if (Interlocked.Exchange(ref escribiendo, 1) == 1) return;
            Task.Delay(2000).ContinueWith(delegate { escribiendo = 0; Volcar(); });      // junta varias líneas y las escribe aparte
        }

        internal static double Umbral = 40;
        internal static volatile string Haciendo = "";       // en qué anda el hilo de la interfaz

        // Anota qué trabó la interfaz, para no tener que adivinarlo.
        public static void Medir(string que, Action a, double tope = 0)
        {
            long t = Stopwatch.GetTimestamp();
            string antes = Haciendo;
            Haciendo = que;
            try { a(); }
            finally
            {
                Haciendo = antes;
                double ms = (Stopwatch.GetTimestamp() - t) * 1000.0 / Stopwatch.Frequency;
                if (ms > (tope > 0 ? tope : Umbral)) Uso("lento: " + que, ms);
            }
        }

        public static void Volcar()
        {
            try
            {
                string f = Path.Combine(Carpeta, "uso.txt"), l;
                var s = new System.Text.StringBuilder();
                while (cola.TryDequeue(out l)) s.AppendLine(l);
                if (s.Length == 0) return;
                lock (cola)
                {
                    if (File.Exists(f) && new FileInfo(f).Length > 1000000) { File.Delete(f + ".viejo"); File.Move(f, f + ".viejo"); }
                    File.AppendAllText(f, s.ToString());
                }
            }
            catch { }
        }

        // Todo en un archivo: versión, Windows, pantallas, errores y las últimas horas de uso. Sin el nombre de tu usuario.
        public static string Informe()
        {
            Volcar();
            var s = new System.Text.StringBuilder();
            s.AppendLine(Esta.Visible + " " + Instalador.Numero + ", " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) if (k != null) s.AppendLine("Windows " + k.GetValue("DisplayVersion") + " build " + k.GetValue("CurrentBuild") + "." + k.GetValue("UBR") + ", " + System.Globalization.CultureInfo.CurrentUICulture.Name);
            s.AppendLine("Screens " + string.Join(", ", Nativo.LeerPantallas().Select(p => p.Total.Ancho + "x" + p.Total.Alto + " x" + p.Factor.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))));
            foreach (var x in new[] { new { F = "errores.txt", T = "ERRORS", N = 400 }, new { F = "uso.txt", T = "LOG", N = 3000 } })
            {
                string f = Path.Combine(Carpeta, x.F);
                s.AppendLine().AppendLine("== " + x.T);
                if (!File.Exists(f)) { s.AppendLine("(none)"); continue; }
                var l = File.ReadAllLines(f);
                foreach (string r in l.Skip(Math.Max(0, l.Length - x.N))) s.AppendLine(r);
            }
            string casa = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), a = Path.Combine(Carpeta, Esta.Exe + " log.txt");
            File.WriteAllText(a, System.Text.RegularExpressions.Regex.Replace(s.ToString(), System.Text.RegularExpressions.Regex.Escape(casa), "%USERPROFILE%", System.Text.RegularExpressions.RegexOptions.IgnoreCase), System.Text.Encoding.UTF8);
            return a;
        }

        public static void Error(Exception e)
        {
            try
            {
                string f = Path.Combine(Carpeta, "errores.txt");
                lock (typeof(Registro))
                {
                    if (File.Exists(f) && new FileInfo(f).Length > 500000) File.Delete(f);
                    File.AppendAllText(f, DateTime.Now + " " + e + "\r\n\r\n");
                }
            }
            catch { }
        }
    }

    // El acceso del menú Inicio y el arranque con Windows.
    static class Arranque
    {
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";

        internal static string Acceso { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Esta.Visible + Instalador.Prueba + ".lnk"); } }

        internal static void AccesoDirecto()
        {
            try
            {
                string yo = Instalador.Casa;
                object sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                object l = sh.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { Acceso });
                Action<string, object> pone = delegate(string k, object v) { l.GetType().InvokeMember(k, BindingFlags.SetProperty, null, l, new[] { v }); };
                pone("TargetPath", yo); pone("WorkingDirectory", Path.GetDirectoryName(yo)); pone("Description", Esta.Que);
                l.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, l, null);
            }
            catch (Exception e) { Registro.Error(e); }
        }

        public static bool ArrancaSola
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(Run)) return k != null && k.GetValue(Esta.Exe + Instalador.Prueba) != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Run))
                    if (value) k.SetValue(Esta.Exe + Instalador.Prueba, "\"" + Instalador.Casa + "\" --callada");
                    else k.DeleteValue(Esta.Exe + Instalador.Prueba, false);
            }
        }
    }

    static class Comun_
    {
        // El programa decide el tamaño de todo en cada pantalla: que WPF no lo agrande otra vez al pasar de una a otra.
        internal static void PixelesDeVerdad() { AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", true); }

        internal static void Avisar(string n)
        {
            EventWaitHandle e;
            if (EventWaitHandle.TryOpenExisting(n, out e)) { e.Set(); e.Dispose(); }
        }

        // Una copia de este programa, con otro nombre y afuera de su carpeta, para el proceso que lo cuida: así no traba el archivo cuando hay que cambiarlo.
        // El que cuidaba antes puede estar yéndose todavía y tener agarrada la suya: en ese caso uso otra y no espero, porque mientras tanto nadie cuida.
        internal static string CopiaPara(string nombre)
        {
            string yo = Assembly.GetExecutingAssembly().Location;
            for (int i = 0; i < 40; i++)
                foreach (string fin in new[] { ".exe", "2.exe" })
                {
                    string c = Path.Combine(Registro.Carpeta, nombre + fin);
                    try { File.Copy(yo, c, true); return c; }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    if (fin != ".exe") Thread.Sleep(100);
                }
            return null;
        }

        static readonly List<object> vivos = new List<object>();

        internal static void Escuchar(Application app, string n, Action f)
        {
            var e = new EventWaitHandle(false, EventResetMode.AutoReset, n);
            vivos.Add(e);
            vivos.Add(ThreadPool.RegisterWaitForSingleObject(e, delegate { app.Dispatcher.BeginInvoke(f); }, null, -1, false));
        }
    }
}
