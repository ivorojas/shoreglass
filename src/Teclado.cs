using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Shoreglass
{
    // Idioma y distribución del teclado en la ventana que estás usando.
    public static class Teclado
    {
        public class Opcion
        {
            public IntPtr Hkl;
            public string Corto = "", Nombre = "";      // "ESP" (o "ESP AR" si hay dos en español) y "Español (Argentina), teclado Latinoamericano"
            public bool Actual;
        }

        class Datos { public string Tres = "", Region = "", Idioma = "", Distribucion = ""; }

        // ---------- lo que se usa desde afuera ----------

        public static bool Hay { get { return Todas().Length > 1; } }
        public static string Actual { get { IntPtr h = Vigente(); return h == IntPtr.Zero ? "" : Corto(h, Todas()); } }
        public static string Nombre { get { IntPtr h = Vigente(); return h == IntPtr.Zero ? "" : Largo(h); } }

        public static List<Opcion> Lista()
        {
            IntPtr v = Vigente();
            var t = Todas();
            return t.Select(h => new Opcion { Hkl = h, Corto = Corto(h, t), Nombre = Largo(h), Actual = h == v }).ToList();
        }

        public static void Siguiente()
        {
            var t = Todas();
            if (t.Length > 1) Elegir(t[(Array.IndexOf(t, Vigente()) + 1) % t.Length]);
        }

        // El cambio lo hace la ventana activa, así que llega unos milisegundos después. False si no lo aceptó (un programa de administrador, por ejemplo).
        public static bool Elegir(IntPtr hkl)
        {
            try
            {
                IntPtr v = Ventana();
                return v != IntPtr.Zero && Todas().Contains(hkl) && Pedir(v, hkl);
            }
            catch (Exception e) { Registro.Error(e); return false; }
        }

        // ---------- Windows. Se pueden reemplazar para probar sin tocar el teclado de verdad ----------

        internal static Func<IntPtr[]> LeerTodas = delegate
        {
            int n = GetKeyboardLayoutList(0, null);
            var l = new IntPtr[Math.Max(0, n)];
            return n > 0 ? l.Take(GetKeyboardLayoutList(n, l)).ToArray() : l;
        };
        internal static Func<IntPtr> Ventana = Foco;
        internal static Func<IntPtr, IntPtr> LeerDe = delegate(IntPtr v)
        {
            uint pid;
            return GetKeyboardLayout(Nativo.GetWindowThreadProcessId(v, out pid));
        };
        internal static Func<IntPtr, IntPtr, bool> Pedir = delegate(IntPtr v, IntPtr hkl) { return Nativo.PostMessage(v, 0x50, IntPtr.Zero, hkl); };

        static IntPtr ultimo;

        static IntPtr[] Todas()
        {
            try { return LeerTodas(); }
            catch (Exception e) { Registro.Error(e); return new IntPtr[0]; }
        }

        static IntPtr Vigente()
        {
            try
            {
                IntPtr v = Ventana(), h = v == IntPtr.Zero ? IntPtr.Zero : LeerDe(v);
                if (h != IntPtr.Zero) return ultimo = h;       // las consolas viejas no lo dicen: vale el último
            }
            catch (Exception e) { Registro.Error(e); }
            if (ultimo != IntPtr.Zero) return ultimo;
            var t = Todas();
            return t.Length > 0 ? t[0] : IntPtr.Zero;
        }

        // La caja donde escribís puede ser de otro hilo que su ventana (pasa en las apps de la Tienda), y el teclado es de cada hilo.
        static IntPtr Foco()
        {
            IntPtr v = Nativo.GetForegroundWindow();
            if (v == IntPtr.Zero) return v;
            uint pid;
            var i = new InfoHilo();
            i.cb = Marshal.SizeOf(i);
            return GetGUIThreadInfo(Nativo.GetWindowThreadProcessId(v, out pid), ref i) && i.foco != IntPtr.Zero ? i.foco : v;
        }

        // ---------- nombres ----------

        static readonly ConcurrentDictionary<IntPtr, Datos> datos = new ConcurrentDictionary<IntPtr, Datos>();

        static Datos De(IntPtr h) { return datos.GetOrAdd(h, Averiguar); }

        static string Corto(IntPtr h, IntPtr[] todas)
        {
            var d = De(h);
            var iguales = todas.Where(z => De(z).Tres == d.Tres).ToList();
            if (iguales.Count < 2) return d.Tres;
            // Español de dos países: "ESP AR" y "ESP MX". Mismo país con dos distribuciones: "ENG 1" y "ENG 2".
            if (d.Region != "" && iguales.Count(z => De(z).Region == d.Region) < 2) return d.Tres + " " + d.Region;
            int i = iguales.IndexOf(h);
            return i < 0 ? d.Tres : d.Tres + " " + (i + 1);
        }

        static string Largo(IntPtr h)
        {
            var d = De(h);
            return d.Distribucion == "" ? d.Idioma : d.Idioma + Tr.E(", teclado ", ", keyboard ") + d.Distribucion;
        }

        static Datos Averiguar(IntPtr h)
        {
            uint v = (uint)h.ToInt64();
            int lengua = (int)(v & 0xFFFF);
            var d = new Datos { Tres = "TEC", Idioma = Tr.E("Teclado", "Keyboard") };
            try
            {
                CultureInfo c = Cultura(lengua);
                if (c != null)
                {
                    string propio = Catalogo.Plano((c.IsNeutralCulture ? c : c.Parent).NativeName);
                    d.Tres = (propio.Length >= 3 && propio.Take(3).All(z => z >= 'a' && z <= 'z') ? propio.Substring(0, 3) : c.ThreeLetterISOLanguageName).ToUpperInvariant();
                    int g = c.Name.LastIndexOf('-');
                    d.Region = c.IsNeutralCulture || g < 0 ? "" : c.Name.Substring(g + 1).ToUpperInvariant();
                    d.Idioma = c.DisplayName.Substring(0, 1).ToUpper() + c.DisplayName.Substring(1);
                }
                d.Distribucion = Distribucion(v);
            }
            catch (Exception e) { Registro.Error(e); }
            return d;
        }

        static CultureInfo Cultura(int lengua)
        {
            try { return CultureInfo.GetCultureInfo(lengua); }
            catch (CultureNotFoundException) { }
            // Idiomas sin número propio: Windows les presta uno y lo anota acá.
            using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\International\User Profile"))
                foreach (string n in k == null ? new string[0] : k.GetSubKeyNames())
                    using (var s = k.OpenSubKey(n))
                        if (s != null && s.GetValue("TransientLangId") is int && (int)s.GetValue("TransientLangId") == lengua)
                            try { return CultureInfo.GetCultureInfo(n); } catch (CultureNotFoundException) { }
            return null;
        }

        static string Distribucion(uint v)
        {
            uint alto = v >> 16;
            using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Keyboard Layouts"))
            {
                if (k == null) return "";
                string clave = alto >> 12 == 0xE ? v.ToString("x8") : alto.ToString("x8");       // E: métodos de escritura asiáticos
                if (alto >> 12 == 0xF)                                                           // F: variantes, se buscan por su número interno
                {
                    string numero = (alto & 0xFFF).ToString("x4");
                    clave = null;
                    foreach (string n in k.GetSubKeyNames())
                        using (var s = k.OpenSubKey(n))
                            if (s != null && numero.Equals(s.GetValue("Layout Id") as string, StringComparison.OrdinalIgnoreCase)) { clave = n; break; }
                    if (clave == null) return "";
                }
                using (var s = k.OpenSubKey(clave))
                {
                    if (s == null) return "";
                    var r = new StringBuilder(260);
                    string visible = s.GetValue("Layout Display Name") as string ?? "";
                    if (visible.StartsWith("@") && SHLoadIndirectString(visible, r, r.Capacity, IntPtr.Zero) == 0 && r.Length > 0) return r.ToString();
                    return s.GetValue("Layout Text") as string ?? "";
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct InfoHilo { public int cb, f; public IntPtr activa, foco, captura, menu, mover, cursor; public Rectangulo r; }

        [DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int n, [Out] IntPtr[] l);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint hilo);
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint hilo, ref InfoHilo i);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string s, StringBuilder r, int n, IntPtr x);
    }
}
