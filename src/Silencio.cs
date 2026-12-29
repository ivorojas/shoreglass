using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Shoreglass
{
    // El "No molestar" de Windows: con él prendido los avisos no saltan en la pantalla, pero quedan en la lista.
    // Microsoft no documenta cómo cambiarlo; este es el mismo servicio que usa la campanita de Windows.
    public static class Silencio
    {
        [ComImport, Guid("6bff4732-81ec-4ffb-ae67-b6c1bc29631f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IHoras { [PreserveSig] int Leer(out IntPtr s); [PreserveSig] int Poner([MarshalAs(UnmanagedType.LPWStr)] string s); }

        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid c, IntPtr fuera, int donde, ref Guid i, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [DllImport("ntdll.dll")] static extern int NtQueryWnfStateData(ref long nombre, IntPtr t, IntPtr s, out uint sello, byte[] b, ref int largo);

        const string Todo = "Microsoft.QuietHoursProfile.Unrestricted", Callado = "Microsoft.QuietHoursProfile.PriorityOnly";

        // Lo que está pasando de verdad, también si lo prendió una regla o una sesión de concentración. Null: no se puede saber.
        internal static Func<bool?> Leer = delegate { int n = Nivel(); return n < 0 ? (bool?)null : n != 0; };

        // Windows lo prende solo cuando ve algo en pantalla completa, en cualquier monitor y hasta para sacar una captura. Eso no es que lo hayas pedido vos.
        internal static Func<bool> Solo = delegate { return Nivel() == 2; };

        static int Nivel()
        {
            long n = 0x0D83063EA3BF1C75;
            uint sello;
            var b = new byte[64];
            int largo = b.Length;
            return NtQueryWnfStateData(ref n, IntPtr.Zero, IntPtr.Zero, out sello, b, ref largo) != 0 || largo < 4 ? -1 : BitConverter.ToInt32(b, 0);
        }

        // Devuelve si Windows aceptó.
        internal static Func<bool, bool> Mandar = delegate(bool si)
        {
            Guid c = new Guid("f53321fa-34f8-4b7f-b9a3-361877cb94cf"), i = typeof(IHoras).GUID;
            object o;
            if (CoCreateInstance(ref c, IntPtr.Zero, 4, ref i, out o) != 0) return false;
            try { return ((IHoras)o).Poner(si ? Callado : Todo) == 0; }
            finally { Marshal.ReleaseComObject(o); }
        };

        public static bool? Prendido { get { try { return Leer(); } catch { return null; } } }

        // Avisa cómo quedó de verdad: Windows lo aplica un instante después.
        public static void Poner(bool si, Action<bool?> listo)
        {
            Task.Run(delegate
            {
                bool ok = false;
                try { ok = Mandar(si); } catch (Exception e) { Registro.Error(e); }
                for (int i = 0; ok && i < 60 && Prendido != si; i++) Thread.Sleep(25);
                bool? quedo = Prendido;
                Registro.Uso("no molestar " + (si ? "prendido" : "apagado") + (quedo == si ? "" : ": NO FUNCIONÓ"));
                listo(quedo);
            });
        }
    }
}
