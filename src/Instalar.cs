using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using Microsoft.Win32;

[assembly: AssemblyTitle(Shoreglass.Esta.Visible)]
[assembly: AssemblyProduct(Shoreglass.Esta.Visible)]
[assembly: AssemblyDescription(Shoreglass.Esta.Que)]
[assembly: AssemblyCompany("ivorojas")]
[assembly: AssemblyVersion(Shoreglass.Instalador.Numero + ".0")]
[assembly: AssemblyFileVersion(Shoreglass.Instalador.Numero + ".0")]

namespace Shoreglass
{
    // Un solo archivo: se abre desde cualquier carpeta y se instala solo, sin permisos de administrador.
    // Vive en su propia carpeta para que las actualizaciones no dependan de Descargas ni de OneDrive.
    public static class Instalador
    {
        public const string Numero = Esta.Numero;

        // Lo propio de cada programa: qué hacer si no quedó ninguno andando, y qué borrar al desinstalarlo.
        internal static Action QuedoNadie = delegate { }, AlDesinstalar = delegate { };

        // Para probarla entera sin tocar la que está instalada: con otro nombre en todo.
        internal static readonly string Prueba = Environment.GetEnvironmentVariable("ORILLA_PRUEBA") ?? "";
        public static string Nombre(string q) { return Esta.Exe + Prueba + "." + q; }

        internal static string Carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\" + Esta.Exe + Prueba);
        public static string Casa { get { return Path.Combine(Carpeta, Esta.Exe + ".exe"); } }
        static string Anterior { get { return Path.Combine(Carpeta, Esta.Exe + ".anterior.exe"); } }
        static string Estreno { get { return Path.Combine(Carpeta, "estreno.txt"); } }
        static string Rechazada { get { return Path.Combine(Carpeta, "rechazada.txt"); } }
        static string Pasando { get { return Path.Combine(Registro.Carpeta, "actualizando.txt"); } }
        static readonly string Lista = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Esta.Exe + Prueba;

        static string Yo { get { return Assembly.GetExecutingAssembly().Location; } }
        public static bool EnCasa { get { return string.Equals(Path.GetFullPath(Yo), Path.GetFullPath(Casa), StringComparison.OrdinalIgnoreCase); } }

        // Se está cambiando por otra versión: la guardia no tiene que devolver la barra de Windows por dos segundos.
        public static bool Cambiando { get { try { return File.Exists(Pasando) && (DateTime.Now - File.GetLastWriteTime(Pasando)).TotalSeconds < 40; } catch { return false; } } }

        // Devuelve si quedó andando.
        public static bool Instalar(bool callada)
        {
            bool primera = !File.Exists(Casa);
            // Un archivo viejo que quedó en Descargas no pisa a uno más nuevo: abre el que ya está.
            if (!primera && Actualizador.Mayor(VersionDe(Casa), Numero)) { if (!Corriendo()) return Lanzar(callada); if (!callada) Tocar(Instalador.Nombre("mostrar")); return true; }
            try
            {
                Directory.CreateDirectory(Carpeta); Directory.CreateDirectory(Registro.Carpeta);
                byte[] nuevo = File.ReadAllBytes(Yo);
                if (primera && Prueba == "") Ui.Probar(delegate { Mudanza.Traer(Registro.Carpeta); });
                if (!string.Equals(Path.GetDirectoryName(Yo), Path.Combine(Carpeta, "nueva"), StringComparison.OrdinalIgnoreCase)) Ui.Probar(delegate { Actualizador.Recordar(Path.GetDirectoryName(Yo)); });
                File.WriteAllText(Pasando, Numero);
                Cerrar();
                if (!primera) { Soltar(Anterior); File.Move(Casa, Anterior); }
                try { Escribir(Casa, nuevo); }
                catch { if (!primera && !File.Exists(Casa)) File.Copy(Anterior, Casa); throw; }
                File.WriteAllText(Estreno, Numero);
                Anotar(primera);
                Registro.Uso("instalada la version " + Numero + (primera ? ", por primera vez" : "")); Registro.Volcar();
                if (Lanzar(callada)) return true;
                Registro.Uso("la version " + Numero + " no arrancó"); Registro.Volcar();
                if (!primera) { Volver(); Lanzar(true); }
            }
            catch (Exception e)
            {
                Registro.Error(e);
                if (!Corriendo() && File.Exists(Casa)) Lanzar(true);
                if (!callada) MessageBox.Show(Tr.E("No se pudo instalar ", "Could not install ") + Esta.Visible + ": " + e.Message + Tr.E("\n\nCerralo desde los íconos ocultos y abrí este archivo de nuevo.", "\n\nQuit it from the hidden icons and open this file again."), Esta.Visible);
            }
            finally { try { File.Delete(Pasando); } catch { } }
            if (!Corriendo()) QuedoNadie();
            return false;
        }

        static string VersionDe(string f) { try { var v = FileVersionInfo.GetVersionInfo(f); return v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart; } catch { return ""; } }
        static void Tocar(string que) { EventWaitHandle e; if (EventWaitHandle.TryOpenExisting(que, out e)) { e.Set(); e.Dispose(); } }

        // Escribe de cero en vez de copiar: así no arrastra la marca de "bajado de internet", que haría preguntar a Windows en cada arranque.
        static void Escribir(string a, byte[] que)
        {
            string t = a + ".nuevo";
            File.WriteAllBytes(t, que);
            Soltar(a);
            File.Move(t, a);
        }

        // Un antivirus o el cierre anterior pueden tenerlo agarrado un momento.
        static void Soltar(string f)
        {
            for (int i = 0; File.Exists(f); i++)
                try { File.Delete(f); }
                catch (Exception) { if (i >= 40) throw; Thread.Sleep(150); }
        }

        internal static Func<bool> Corriendo = delegate { Mutex m; if (!Mutex.TryOpenExisting(Instalador.Nombre("unica"), out m)) return false; m.Dispose(); return true; };

        static void Cerrar()
        {
            for (int i = 0; i < 80 && Corriendo(); i++)
            {
                if (i % 20 == 0) Tocar(Instalador.Nombre("salir"));
                Thread.Sleep(100);
            }
            if (Prueba == "") foreach (var p in Process.GetProcessesByName(Esta.Exe).Where(p => p.Id != Process.GetCurrentProcess().Id))
                using (p) try { if (string.Equals(p.MainModule.FileName, Yo, StringComparison.OrdinalIgnoreCase)) continue; p.Kill(); p.WaitForExit(3000); } catch { }
        }

        // Arranca la instalada y espera a que esté andando de verdad.
        internal static Func<bool, bool> Lanzar = delegate(bool callada)
        {
            using (var p = Process.Start(new ProcessStartInfo(Casa, callada ? "--callada" : "--bienvenida") { UseShellExecute = false, WorkingDirectory = Carpeta }))
                for (int i = 0; i < 100; i++)
                {
                    Thread.Sleep(200);
                    if (p.HasExited) return false;
                    EventWaitHandle e;
                    if (EventWaitHandle.TryOpenExisting(Instalador.Nombre("mostrar"), out e)) { e.Dispose(); return true; }        // lo crea cuando ya armó las barras
                }
            return false;
        };

        // ---------- si una versión nueva sale mala ----------

        // La versión nueva ya lleva un rato andando bien.
        public static void Aprobar() { try { File.Delete(Estreno); } catch { } }

        // Lo pregunta la guardia cuando Shoreglass se cae: si era una recién puesta, vuelve la anterior.
        public static bool Recuperar()
        {
            try
            {
                if (!File.Exists(Estreno) || !File.Exists(Anterior) || Cambiando) return false;
                Registro.Uso("se cayó recién actualizada: vuelve la versión anterior"); Registro.Volcar();
                Volver();
                Process.Start(new ProcessStartInfo(Casa, "--callada") { UseShellExecute = false, WorkingDirectory = Carpeta }).Dispose();
                return true;
            }
            catch (Exception e) { Registro.Error(e); return false; }
        }

        static void Volver()
        {
            string mala = File.Exists(Estreno) ? File.ReadAllText(Estreno).Trim() : Numero;
            File.WriteAllText(Rechazada, mala);
            Escribir(Casa, File.ReadAllBytes(Anterior));
            Aprobar();
        }

        public static bool Mala(string version) { try { return File.Exists(Rechazada) && File.ReadAllText(Rechazada).Trim() == version; } catch { return false; } }

        // ---------- lo que queda anotado en Windows ----------

        static void Anotar(bool primera)
        {
            Ui.Probar(delegate { Arranque.AccesoDirecto(); });
            if (primera || Arranque.ArrancaSola) Ui.Probar(delegate { Arranque.ArrancaSola = true; });
            Ui.Probar(delegate
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Lista))
                {
                    k.SetValue("DisplayName", Esta.Visible); k.SetValue("DisplayVersion", Numero); k.SetValue("Publisher", "ivorojas"); k.SetValue("DisplayIcon", Casa);
                    k.SetValue("InstallLocation", Carpeta); k.SetValue("UninstallString", "\"" + Casa + "\" --desinstalar");
                    k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1); k.SetValue("EstimatedSize", (int)(new FileInfo(Casa).Length / 1024));
                }
            });
        }

        // Desde Configuración, Aplicaciones. Los ajustes quedan, por si la volvés a instalar.
        public static void Desinstalar()
        {
            Ui.Probar(delegate { File.WriteAllText(Pasando, Numero); });       // que el vigía no la vuelva a abrir
            Cerrar();
            Thread.Sleep(1500);                    // la guardia devuelve la barra de Windows
            Ui.Probar(delegate { Arranque.ArrancaSola = false; });
            Ui.Probar(delegate { File.Delete(Arranque.Acceso); });
            Ui.Probar(AlDesinstalar);
            Ui.Probar(delegate { Registry.CurrentUser.DeleteSubKeyTree(Lista, false); });
            QuedoNadie();
            try { File.Delete(Pasando); } catch { }
            // Un programa no puede borrarse a sí mismo mientras corre.
            Process.Start(new ProcessStartInfo("cmd.exe", "/c for /l %i in (1,1,15) do @if exist \"" + Carpeta + "\" (ping -n 3 127.0.0.1 >nul & rd /s /q \"" + Carpeta + "\")") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() }).Dispose();
        }

        internal static string Huella(string f) { using (var s = SHA256.Create()) using (var a = File.OpenRead(f)) return BitConverter.ToString(s.ComputeHash(a)).Replace("-", "").ToLowerInvariant(); }
    }
}
