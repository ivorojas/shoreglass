using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Shoreglass
{
    public class Salida { public string Id, Nombre; public bool Elegida; }

    // Volumen y salidas de audio de Windows (Core Audio).
    public static partial class Sonido
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerador { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumerador
        {
            [PreserveSig] int EnumAudioEndpoints(int flujo, int estado, out IColeccion c);
            [PreserveSig] int GetDefaultAudioEndpoint(int flujo, int rol, out IDispositivo d);
            [PreserveSig] int GetDevice(IntPtr id, out IDispositivo d);
            [PreserveSig] int RegisterEndpointNotificationCallback(IAvisoAparatos a);
        }

        [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAvisoAparatos
        {
            [PreserveSig] int OnDeviceStateChanged(IntPtr id, int estado);
            [PreserveSig] int OnDeviceAdded(IntPtr id);
            [PreserveSig] int OnDeviceRemoved(IntPtr id);
            [PreserveSig] int OnDefaultDeviceChanged(int flujo, int rol, IntPtr id);
            [PreserveSig] int OnPropertyValueChanged(IntPtr id, ClaveProp k);
        }

        [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAvisoVolumen { [PreserveSig] int OnNotify(IntPtr datos); }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IColeccion { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IDispositivo d); }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDispositivo
        {
            [PreserveSig] int Activate(ref Guid g, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int OpenPropertyStore(int modo, out IPropiedadesAudio p);
            [PreserveSig] int GetId(out IntPtr s);
        }

        [StructLayout(LayoutKind.Sequential)] struct ClaveProp { public Guid g; public int n; }
        [StructLayout(LayoutKind.Sequential)] struct Valor { public ushort tipo, a, b, c; public IntPtr p, q; }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropiedadesAudio
        {
            [PreserveSig] int GetCount(out uint n);
            [PreserveSig] int GetAt(uint i, out ClaveProp k);
            [PreserveSig] int GetValue(ref ClaveProp k, out Valor v);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolumen
        {
            [PreserveSig] int RegisterControlChangeNotify(IAvisoVolumen a); [PreserveSig] int UnregisterControlChangeNotify(IAvisoVolumen a); [PreserveSig] int c(out uint n);
            [PreserveSig] int d(float v, IntPtr g);
            [PreserveSig] int SetMasterVolumeLevelScalar(float v, IntPtr g);
            [PreserveSig] int e(out float v);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
            [PreserveSig] int f(uint c, float v, IntPtr g); [PreserveSig] int g(uint c, float v, IntPtr p);
            [PreserveSig] int h(uint c, out float v); [PreserveSig] int i(uint c, out float v);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr g);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }

        // Microsoft no documenta cómo cambiar la salida predeterminada; todos los programas de audio usan esto.
        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class Politica { }

        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolitica
        {
            [PreserveSig] int a(); [PreserveSig] int b(); [PreserveSig] int c(); [PreserveSig] int d(); [PreserveSig] int e();
            [PreserveSig] int f(); [PreserveSig] int g(); [PreserveSig] int h(); [PreserveSig] int i(); [PreserveSig] int j();
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int rol);
        }

        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Valor v);

        // ---------- lo que se sabe, siempre a mano ----------

        public static volatile List<Salida> Parlantes, Microfonos;         // null: todavía no se leyó
        public static volatile int Volumen = -1;                             // -1: no hay parlantes. 0: en silencio
        public static volatile bool MicMudo;
        public static event Action Cambio;                                   // llega desde otro hilo

        // Se pueden reemplazar para probar sin tocar la PC. Aparatos: 0 para escuchar, 1 para hablar.
        internal static Func<int, List<Salida>> LeerAparatos = Aparatos;
        internal static Func<int> LeerVolumen = VolumenReal;
        internal static Func<bool> LeerMicMudo = delegate { var v = Actual(1); bool m; return v != null && v.GetMute(out m) == 0 && m; };
        internal static Action<int> PonerVolumen = VolumenAWindows;
        internal static Action CambiarSilencio = SilencioAWindows;
        internal static Action<bool> PonerMicMudo = delegate(bool m) { var v = Actual(1); if (v != null) v.SetMute(m, IntPtr.Zero); };
        internal static Action<string> ElegirAparato = ElegirEnWindows;

        class AvisoAparatos : IAvisoAparatos
        {
            public int OnDeviceStateChanged(IntPtr id, int estado) { Refrescar(); return 0; }
            public int OnDeviceAdded(IntPtr id) { Refrescar(); return 0; }
            public int OnDeviceRemoved(IntPtr id) { Refrescar(); return 0; }
            public int OnDefaultDeviceChanged(int flujo, int rol, IntPtr id) { Refrescar(); return 0; }
            public int OnPropertyValueChanged(IntPtr id, ClaveProp k) { return 0; }
        }

        // Windows manda el volumen nuevo adentro del aviso: no hace falta preguntarle nada.
        class AvisoVolumen : IAvisoVolumen
        {
            public bool Mic;
            public int OnNotify(IntPtr d)
            {
                try
                {
                    bool mudo = Marshal.ReadInt32(d, 16) != 0;
                    if (Mic) { MicMudo = mudo; CambioMic((int)Math.Round(BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(d, 20)), 0) * 100)); }
                    else Volumen = mudo ? 0 : (int)Math.Round(BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(d, 20)), 0) * 100);
                    Avisar();
                }
                catch (Exception e) { Registro.Error(e); }
                return 0;
            }
        }

        static void Avisar() { var c = Cambio; if (c != null) c(); }

        static readonly object llave = new object();
        static readonly AvisoAparatos avisoAparatos = new AvisoAparatos();
        static readonly AvisoVolumen[] avisoVolumen = { new AvisoVolumen(), new AvisoVolumen { Mic = true } };
        static readonly IVolumen[] oidos = new IVolumen[2];
        static readonly string[] oidosDe = { "", "" };
        static IEnumerador oreja;
        static int pedido;
        internal static bool SinAvisos = false;                                      // para las pruebas

        public static void Empezar() { Refrescar(); }

        // Vuelve a leer todo en otro hilo. Varios pedidos seguidos se juntan en uno.
        public static void Refrescar()
        {
            if (Interlocked.Exchange(ref pedido, 1) == 1) return;
            Task.Delay(Parlantes == null ? 0 : 80).ContinueWith(delegate
            {
                Volatile.Write(ref pedido, 0);
                try { lock (llave) Repasar(); } catch (Exception e) { Registro.Error(e); }
                Avisar();
            });
        }

        static void Repasar()
        {
            if (oreja == null && !SinAvisos)
            {
                var o = (IEnumerador)new Enumerador();
                if (o.RegisterEndpointNotificationCallback(avisoAparatos) == 0) oreja = o;
            }
            Parlantes = LeerAparatos(0);
            Microfonos = LeerAparatos(1);
            for (int i = 0; i < 2 && !SinAvisos; i++)
            {
                var e = (i == 0 ? Parlantes : Microfonos).FirstOrDefault(z => z.Elegida);
                string id = e == null ? "" : e.Id;
                if (id == oidosDe[i] && id != "") continue;
                if (oidos[i] != null) try { oidos[i].UnregisterControlChangeNotify(avisoVolumen[i]); } catch { }
                oidos[i] = id == "" ? null : Actual(i);
                oidosDe[i] = oidos[i] != null && oidos[i].RegisterControlChangeNotify(avisoVolumen[i]) == 0 ? id : "";
            }
            Volumen = LeerVolumen();
            MicMudo = LeerMicMudo();
            RepasarMic();
        }

        static IVolumen Actual(int flujo = 0)
        {
            IDispositivo d;
            if (((IEnumerador)new Enumerador()).GetDefaultAudioEndpoint(flujo, 1, out d) != 0) return null;
            Guid g = typeof(IVolumen).GUID;
            object o;
            return d.Activate(ref g, 23, IntPtr.Zero, out o) == 0 ? (IVolumen)o : null;
        }

        // -1: no hay parlantes. 0: en silencio.
        public static int Leer() { return LeerVolumen(); }
        public static void Poner(int p) { Aparte(delegate { PonerVolumen(Math.Max(0, Math.Min(100, p))); }); }

        static Task fila = Task.FromResult(0);

        // Las órdenes van en otro hilo y en orden: el servicio de audio puede tardar segundos (recién despierta la PC, por ejemplo).
        static void Aparte(Action a)
        {
            lock (avisoVolumen) fila = fila.ContinueWith(delegate
            {
                try { a(); Volumen = LeerVolumen(); } catch (Exception e) { Registro.Error(e); }
                Avisar();
            }, TaskScheduler.Default);
        }
        // Corre cuando terminaron las órdenes anteriores.
        public static void Despues(Action a) { lock (avisoVolumen) fila = fila.ContinueWith(delegate { Ui.Probar(a); }, TaskScheduler.Default); }

        internal static Func<int> LeerNivel = NivelReal;        // el volumen aunque esté en silencio

        static int NivelReal()
        {
            var v = Actual(); float x;
            return v == null || v.GetMasterVolumeLevelScalar(out x) != 0 ? -1 : (int)Math.Round(x * 100);
        }

        // Teclas de volumen. Subir saca el silencio y sigue desde donde estaba, como en Windows. Avisa el valor que quedó.
        public static void Teclear(int cuanto, Action<int> listo)
        {
            Aparte(delegate
            {
                int v = LeerVolumen();
                if (cuanto == 0) CambiarSilencio();
                else if (v > 0 || v == 0 && cuanto > 0) { int n = v > 0 ? v : Math.Max(0, LeerNivel()); PonerVolumen(Math.Max(0, Math.Min(100, n + cuanto))); }
                listo(LeerVolumen());
            });
        }

        public static void Silencio() { Aparte(delegate { CambiarSilencio(); }); }

        public static void SilenciarMic(bool m)
        {
            Aparte(delegate { PonerMicMudo(m); MicMudo = m; });
        }

        static int VolumenReal()
        {
            try
            {
                var v = Actual();
                float x; bool m;
                if (v == null || v.GetMasterVolumeLevelScalar(out x) != 0) return -1;
                v.GetMute(out m);
                return m ? 0 : (int)Math.Round(x * 100);
            }
            catch { return -1; }
        }

        static void VolumenAWindows(int p)
        {
            try
            {
                var v = Actual();
                if (v == null) return;
                v.SetMasterVolumeLevelScalar(p / 100f, IntPtr.Zero);
                v.SetMute(p == 0, IntPtr.Zero);
            }
            catch (Exception e) { Registro.Error(e); }
        }

        public static void Mover(int cuanto) { Aparte(delegate { int v = LeerVolumen(); if (v >= 0) PonerVolumen(Math.Max(0, Math.Min(100, v + cuanto))); }); }

        static void SilencioAWindows()
        {
            try
            {
                var v = Actual();
                bool m;
                if (v != null && v.GetMute(out m) == 0) v.SetMute(!m, IntPtr.Zero);
            }
            catch (Exception e) { Registro.Error(e); }
        }

        static string Id(IDispositivo d)
        {
            IntPtr p;
            if (d.GetId(out p) != 0) return "";
            string s = Marshal.PtrToStringUni(p);
            Marshal.FreeCoTaskMem(p);
            return s;
        }

        public static List<Salida> Salidas() { return LeerAparatos(0); }

        static List<Salida> Aparatos(int flujo)
        {
            var l = new List<Salida>();
            try
            {
                var e = (IEnumerador)new Enumerador();
                IColeccion c;
                IDispositivo d;
                if (e.EnumAudioEndpoints(flujo, 1, out c) != 0) return l;
                string elegida = e.GetDefaultAudioEndpoint(flujo, 1, out d) == 0 ? Id(d) : "";
                int n;
                c.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    if (c.Item(i, out d) != 0) continue;
                    var s = new Salida { Id = Id(d), Nombre = (flujo == 0 ? Tr.E("Salida ", "Output ") : Tr.E("Micrófono ", "Microphone ")) + (i + 1) };
                    s.Elegida = s.Id == elegida;
                    IPropiedadesAudio p;
                    var k = new ClaveProp { g = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), n = 14 };
                    Valor v;
                    if (d.OpenPropertyStore(0, out p) == 0 && p.GetValue(ref k, out v) == 0)
                    {
                        if (v.tipo == 31) s.Nombre = Marshal.PtrToStringUni(v.p);
                        PropVariantClear(ref v);
                    }
                    l.Add(s);
                }
            }
            catch (Exception e) { Registro.Error(e); }
            return l;
        }

        // Sirve para salidas y para micrófonos.
        public static void Elegir(string id)
        {
            Aparte(delegate { ElegirAparato(id); Refrescar(); });
        }

        static void ElegirEnWindows(string id)
        {
            var p = (IPolitica)new Politica();
            for (int rol = 0; rol < 3; rol++) p.SetDefaultEndpoint(id, rol);
        }
    }
}
