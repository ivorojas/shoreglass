using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Shoreglass
{
    // Todas las apps instaladas, las clásicas y las de la Tienda.
    public static class Catalogo
    {
        internal static Action AlTenerIconos;               // sin esto no se cargan los íconos de todas: solo los quiere el Inicio
        static volatile List<Programa> apps;
        static DateTime cuando = DateTime.MinValue;
        static int buscando;

        public static List<Programa> Todas { get { return apps; } }

        // El programa al que apunta una app instalada. Vacío si todavía no se sabe o es de la Tienda.
        public static string Destino(string id)
        {
            var l = apps;
            var a = l == null ? null : l.FirstOrDefault(z => z.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            return a == null ? "" : a.Exe;
        }

        public static void Buscar(Dispatcher d, Action listo)
        {
            if (apps != null && (DateTime.Now - cuando).TotalMinutes < 2 || Interlocked.Exchange(ref buscando, 1) == 1) return;
            var t = new Thread(delegate()
            {
                try
                {
                    var l = Leer();
                    if (l.Count > 0) { apps = l; cuando = DateTime.Now; }
                }
                catch (Exception e) { Registro.Error(e); }
                finally { buscando = 0; }
                if (listo != null) d.BeginInvoke(listo);
                // Los íconos van después y en este mismo hilo, así la barra nunca se traba por ellos.
                if (apps == null || AlTenerIconos == null) return;
                foreach (var a in apps.Where(z => z.Chico == null).ToList()) a.Chico = Apps.CargarChico(a, 96);
                d.BeginInvoke(AlTenerIconos);
            }) { IsBackground = true, Priority = ThreadPriority.Lowest };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        static object Pedir(object o, string que, BindingFlags como, params object[] a) { return o.GetType().InvokeMember(que, como, null, o, a); }

        static readonly string[] noSonApps = { ".txt", ".url", ".html", ".htm", ".chm", ".pdf", ".rtf" };

        static List<Programa> Leer()
        {
            var l = new List<Programa>();
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            object carpeta = Pedir(shell, "NameSpace", BindingFlags.InvokeMethod, "shell:AppsFolder");
            if (carpeta == null) return l;
            object items = Pedir(carpeta, "Items", BindingFlags.InvokeMethod);
            int n = Convert.ToInt32(Pedir(items, "Count", BindingFlags.GetProperty));
            var ya = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < n; i++)
            {
                object x = Pedir(items, "Item", BindingFlags.InvokeMethod, i);
                string nombre = Pedir(x, "Name", BindingFlags.GetProperty) as string, id = Pedir(x, "Path", BindingFlags.GetProperty) as string, destino = Pedir(x, "ExtendedProperty", BindingFlags.InvokeMethod, "System.Link.TargetParsingPath") as string ?? "";
                // Con opciones detrás no identifica nada: muchos accesos abren el Explorador o la consola con algo distinto.
                if (destino != "" && !string.IsNullOrWhiteSpace(Pedir(x, "ExtendedProperty", BindingFlags.InvokeMethod, "System.Link.Arguments") as string)) destino = "";
                if (!Programa.EsRuta(destino) || !destino.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) destino = "";
                Marshal.ReleaseComObject(x);
                if (string.IsNullOrWhiteSpace(nombre) || string.IsNullOrEmpty(id) || id.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;
                if (noSonApps.Any(z => id.EndsWith(z, StringComparison.OrdinalIgnoreCase)) || nombre.StartsWith("==")) continue;
                nombre = nombre.Trim();
                string b = Plano(nombre);
                if (b.StartsWith("desinstalar") || b.StartsWith("uninstall") || b.Contains(" uninstall") || !ya.Add(nombre)) continue;
                l.Add(new Programa { Id = id, Exe = destino, Abrir = "shell:AppsFolder\\" + id, Nombre = nombre });
            }
            Marshal.ReleaseComObject(shell);
            // Si ya las conocía, conservo sus íconos.
            var antes = apps;
            foreach (var a in l)
            {
                a.Sello = Apps.Sello(a);
                var v = antes == null ? null : antes.FirstOrDefault(z => z.Id == a.Id);
                if (v == null) continue;
                if (v.Sello == a.Sello) a.Chico = v.Chico; else Apps.Olvidar(a);          // se actualizó: se vuelve a pedir
            }
            return l.OrderBy(a => a.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // Sin tildes ni mayúsculas, para que "musica" encuentre "Música".
        public static string Plano(string s)
        {
            var r = new StringBuilder();
            foreach (char c in (s ?? "").Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) r.Append(char.ToLowerInvariant(c));
            return r.ToString().Trim();
        }

        // Menor es mejor. 99: no coincide.
        public static int Puntaje(string nombre, string extra, string q)
        {
            string n = Plano(nombre);
            if (n == q) return 0;
            if (n.StartsWith(q)) return 1;
            if ((" " + n).Contains(" " + q)) return 2;
            string[] p = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length > 1 && p.All(z => (" " + n + " " + extra).Contains(" " + z))) return 3;
            if ((" " + extra).Contains(" " + q)) return 4;
            return n.Contains(q) ? 5 : 99;
        }

        // nombre | qué abre | otras palabras
        static readonly string[] windows =
        {
            Tr.E("Configuración|ms-settings:|ajustes settings opciones", "Settings|ms-settings:|preferences options configuration"), Tr.E("Panel de control|control.exe|control panel", "Control Panel|control.exe|classic settings"), Tr.E("Administrador de tareas|taskmgr.exe|procesos task manager", "Task Manager|taskmgr.exe|processes performance"),
            Tr.E("Administrador de dispositivos|devmgmt.msc|drivers controladores", "Device Manager|devmgmt.msc|drivers hardware"), Tr.E("Administración de discos|diskmgmt.msc|particiones formatear", "Disk Management|diskmgmt.msc|partitions format"), Tr.E("Editor del Registro|regedit.exe|regedit", "Registry Editor|regedit.exe|regedit"),
            Tr.E("Símbolo del sistema|cmd.exe|cmd consola terminal", "Command Prompt|cmd.exe|cmd console terminal"), Tr.E("Aplicaciones instaladas|ms-settings:appsfeatures|desinstalar programas quitar", "Installed apps|ms-settings:appsfeatures|uninstall programs remove"), Tr.E("Aplicaciones de inicio|ms-settings:startupapps|arranque iniciar", "Startup apps|ms-settings:startupapps|boot autostart"),
            Tr.E("Aplicaciones predeterminadas|ms-settings:defaultapps|navegador abrir con", "Default apps|ms-settings:defaultapps|browser open with"), Tr.E("Windows Update|ms-settings:windowsupdate|actualizar actualizaciones", "Windows Update|ms-settings:windowsupdate|updates upgrade"), Tr.E("Seguridad de Windows|windowsdefender:|antivirus defender virus", "Windows Security|windowsdefender:|antivirus defender virus"),
            Tr.E("Pantalla|ms-settings:display|resolucion monitor escala hz brillo", "Display|ms-settings:display|resolution monitor scale hz brightness"), Tr.E("Sonido|ms-settings:sound|audio volumen parlantes microfono auriculares", "Sound|ms-settings:sound|audio volume speakers microphone headphones"), Tr.E("Bluetooth y dispositivos|ms-settings:bluetooth|auriculares", "Bluetooth and devices|ms-settings:bluetooth|headphones"),
            Tr.E("Red e Internet|ms-settings:network|wifi wi-fi ethernet conexion", "Network and internet|ms-settings:network|wifi wi-fi ethernet connection"), Tr.E("Conexiones de red|ncpa.cpl|adaptador ip dns", "Network connections|ncpa.cpl|adapter ip dns"), Tr.E("Impresoras|ms-settings:printers|imprimir escaner", "Printers|ms-settings:printers|print scanner"), Tr.E("Mouse|ms-settings:mousetouchpad|raton velocidad", "Mouse|ms-settings:mousetouchpad|pointer speed touchpad"),
            Tr.E("Teclado e idioma|ms-settings:regionlanguage|idioma español region", "Language and keyboard|ms-settings:regionlanguage|language region layout"), Tr.E("Fecha y hora|ms-settings:dateandtime|reloj zona horaria", "Date and time|ms-settings:dateandtime|clock time zone"), Tr.E("Personalización|ms-settings:personalization|fondo tema colores", "Personalization|ms-settings:personalization|background theme colors"), Tr.E("Fondo de pantalla|ms-settings:personalization-background|wallpaper imagen", "Desktop background|ms-settings:personalization-background|wallpaper picture"),
            Tr.E("Almacenamiento|ms-settings:storagesense|disco espacio liberar limpiar", "Storage|ms-settings:storagesense|disk space free up clean"), Tr.E("Energía y suspensión|ms-settings:powersleep|bateria pantalla dormir", "Power and sleep|ms-settings:powersleep|battery screen"), Tr.E("Opciones de energía|powercfg.cpl|plan rendimiento", "Power options|powercfg.cpl|plan performance"), Tr.E("Notificaciones|ms-settings:notifications|avisos no molestar", "Notifications|ms-settings:notifications|alerts do not disturb"),
            Tr.E("Variables de entorno|rundll32.exe sysdm.cpl,EditEnvironmentVariables|path", "Environment variables|rundll32.exe sysdm.cpl,EditEnvironmentVariables|path"), Tr.E("Acerca de esta PC|ms-settings:about|especificaciones version procesador ram nombre", "About this PC|ms-settings:about|specs version processor ram name"), Tr.E("Papelera de reciclaje|shell:RecycleBinFolder|basura", "Recycle Bin|shell:RecycleBinFolder|trash"), Tr.E("Descargas|shell:Downloads|carpeta downloads", "Downloads|shell:Downloads|folder"), "Documentos|shell:Personal|carpeta"
        };

        public static IEnumerable<Tuple<int, string, string>> DeWindows(string q)
        {
            return windows.Select(s => s.Split('|')).Select(p => Tuple.Create(Puntaje(p[0], p[2], q), p[0], p[1])).Where(t => t.Item1 < 99);
        }
    }
}
