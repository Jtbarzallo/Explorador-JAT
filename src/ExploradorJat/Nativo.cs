using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ExploradorJat.Core;

namespace ExploradorJat;

/// <summary>Funciones de Windows que .NET no trae listas.</summary>
static class Nativo
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

    const uint FO_DELETE = 3;
    const ushort FOF_SILENT = 0x4, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_NOERRORUI = 0x400;

    /// <summary>Manda a la Papelera de reciclaje (como Explorador de Windows).</summary>
    public static void APapelera(string ruta)
    {
        var op = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE,
            pFrom = ruta + "\0\0",
            fFlags = (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI),
        };
        int r = SHFileOperation(ref op);
        if (r != 0 || op.fAnyOperationsAborted)
            throw new IOException($"Windows no pudo mandar a la Papelera \"{Path.GetFileName(ruta)}\" (código {r}). Puede estar abierto en otro programa.");
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO
    {
        public IntPtr hIcon; public int iIcon; public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string pszPath, uint attr, ref SHFILEINFO psfi, uint cb, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    const uint SHGFI_ICON = 0x100, SHGFI_SMALLICON = 0x1, SHGFI_LARGEICON = 0x0, SHGFI_USEFILEATTRIBUTES = 0x10;
    const uint FILE_ATTRIBUTE_DIRECTORY = 0x10, FILE_ATTRIBUTE_NORMAL = 0x80;

    public static ImageSource? Icono(string ruta, bool carpeta, bool grande, bool porExtension)
    {
        var info = new SHFILEINFO();
        uint flags = SHGFI_ICON | (grande ? SHGFI_LARGEICON : SHGFI_SMALLICON) | (porExtension ? SHGFI_USEFILEATTRIBUTES : 0);
        uint attr = carpeta ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL;
        if (SHGetFileInfo(ruta, attr, ref info, (uint)Marshal.SizeOf(info), flags) == IntPtr.Zero || info.hIcon == IntPtr.Zero)
            return null;
        try
        {
            var img = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            img.Freeze();
            return img;
        }
        finally { DestroyIcon(info.hIcon); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHELLEXECUTEINFO
    {
        public int cbSize; public uint fMask; public IntPtr hwnd;
        public string? lpVerb; public string? lpFile; public string? lpParameters; public string? lpDirectory;
        public int nShow; public IntPtr hInstApp; public IntPtr lpIDList; public string? lpClass;
        public IntPtr hkeyClass; public uint dwHotKey; public IntPtr hIcon; public IntPtr hProcess;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO info);

    /// <summary>Abre la ventana "Propiedades" de Windows.</summary>
    public static void Propiedades(string ruta)
    {
        var i = new SHELLEXECUTEINFO { lpVerb = "properties", lpFile = ruta, nShow = 1, fMask = 0x0000000C };
        i.cbSize = Marshal.SizeOf(i);
        ShellExecuteEx(ref i);
    }

    /// <summary>Abre con el programa que Windows tenga para ese archivo.</summary>
    public static void Abrir(string ruta) =>
        Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true });

    public static void AbrirEnExplorador(string ruta)
    {
        if (File.Exists(ruta)) Process.Start("explorer.exe", $"/select,\"{ruta}\"");
        else Process.Start("explorer.exe", $"\"{ruta}\"");
    }

    public static bool EsDeRed(string ruta)
    {
        if (ruta.StartsWith(@"\\")) return true;
        try { var r = Path.GetPathRoot(ruta); return r != null && new DriveInfo(r).DriveType == DriveType.Network; }
        catch { return false; }
    }
}

/// <summary>La Papelera de reciclaje de Windows, con "sacar de la Papelera" para Deshacer.</summary>
sealed class PapeleraWindows : IPapelera
{
    public void Enviar(string ruta) => Nativo.APapelera(ruta);

    public bool Restaurar(string original)
    {
        try
        {
            var tipo = Type.GetTypeFromProgID("Shell.Application");
            if (tipo == null) return false;
            dynamic shell = Activator.CreateInstance(tipo)!;
            dynamic papelera = shell.NameSpace(10); // 10 = Papelera de reciclaje
            dynamic items = papelera.Items();
            string carpeta = (Path.GetDirectoryName(original) ?? "").TrimEnd('\\');
            string nombre = Path.GetFileName(original);
            dynamic? mejor = null; DateTime fechaMejor = DateTime.MinValue;
            int total = items.Count;
            for (int i = 0; i < total; i++)
            {
                dynamic item = items.Item(i);
                string desde = (Convert.ToString(item.ExtendedProperty("System.Recycle.DeletedFrom")) ?? "").TrimEnd('\\');
                if (!string.Equals(desde, carpeta, StringComparison.OrdinalIgnoreCase)) continue;
                string n = Convert.ToString(item.Name) ?? "";
                string rutaEnPapelera = Convert.ToString(item.Path) ?? "";
                bool coincide = string.Equals(n, nombre, StringComparison.OrdinalIgnoreCase) ||
                    (string.Equals(n, Path.GetFileNameWithoutExtension(nombre), StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(Path.GetExtension(rutaEnPapelera), Path.GetExtension(nombre), StringComparison.OrdinalIgnoreCase));
                if (!coincide) continue;
                object? f = item.ExtendedProperty("System.Recycle.DateDeleted");
                DateTime fecha = f is DateTime dt ? dt : DateTime.MinValue;
                if (mejor == null || fecha >= fechaMejor) { mejor = item; fechaMejor = fecha; }
            }
            if (mejor == null) return false;
            string enPapelera = Convert.ToString(mejor.Path) ?? "";
            try { mejor.InvokeVerb("undelete"); } catch { }
            for (int i = 0; i < 20 && !Existe(original); i++) Thread.Sleep(100);
            if (Existe(original)) return true;
            // Plan B: sacarlo a mano
            if (File.Exists(enPapelera)) { File.Move(enPapelera, original); return true; }
            if (Directory.Exists(enPapelera)) { Directory.Move(enPapelera, original); return true; }
            return false;
        }
        catch (Exception ex) { App.Anotar(ex); return false; }
    }

    static bool Existe(string r) => File.Exists(r) || Directory.Exists(r);
}

/// <summary>Íconos de Windows guardados en memoria por extensión (rápido aunque haya 100.000 archivos).</summary>
static class Iconos
{
    static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Propios = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".lnk", ".ico", ".url" };

    public static ImageSource? Para(Entrada e, bool grande = false)
    {
        string clave;
        if (e.EsCarpeta) clave = (grande ? "G" : "P") + (e.Ruta.Length <= 3 ? "disco:" + e.Ruta : "<carpeta>");
        else if (Propios.Contains(e.Extension) && !e.DentroDeZip) clave = (grande ? "G" : "P") + e.Ruta;
        else clave = (grande ? "G" : "P") + e.Extension;
        if (Cache.TryGetValue(clave, out var img)) return img;
        try
        {
            if (e.EsCarpeta && e.Ruta.Length <= 3) img = Nativo.Icono(e.Ruta, true, grande, false);
            else if (e.EsCarpeta) img = Nativo.Icono("carpeta", true, grande, true);
            else if (Propios.Contains(e.Extension) && !e.DentroDeZip) img = Nativo.Icono(e.Ruta, false, grande, false);
            else img = Nativo.Icono("x" + e.Extension, false, grande, true);
        }
        catch { img = null; }
        if (Cache.Count > 5000) Cache.Clear();
        Cache[clave] = img;
        return img;
    }
}
