using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace ExploradorJat;

/// <summary>Capturas de la vista previa para mandar por WhatsApp.</summary>
public static class Capturas
{
    /// <summary>Imágenes\Capturas Explorador JAT (quedan guardadas aunque se desinstale el programa).</summary>
    public static string Carpeta => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Capturas Explorador JAT");

    /// <summary>Imágenes\Recortes JAT: aquí quedan todos los recortes (respaldo automático).</summary>
    public static string CarpetaRecortes => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Recortes JAT");

    /// <summary>Solo para las capturas automáticas de GitHub: no abre WhatsApp.</summary>
    public static bool NoAbrirWhatsApp;

    public sealed record Resultado(string Ruta, bool WhatsAppAbierto);

    public static Resultado Enviar(BitmapSource img, string nombreArchivo, string? carpeta = null)
    {
        string ruta = Guardar(img, nombreArchivo, carpeta);
        Copiar(img, ruta);
        bool abierto = !NoAbrirWhatsApp && AbrirWhatsApp();
        return new Resultado(ruta, abierto);
    }

    public static string Guardar(BitmapSource img, string nombreArchivo, string? carpeta = null)
    {
        carpeta ??= Carpeta;
        Directory.CreateDirectory(carpeta);
        string baseN = Path.GetFileNameWithoutExtension(nombreArchivo ?? "");
        foreach (var c in Path.GetInvalidFileNameChars()) baseN = baseN.Replace(c, '_');
        if (baseN.Length > 60) baseN = baseN[..60];
        string ruta = Path.Combine(carpeta, $"{(carpeta == CarpetaRecortes ? "Recorte" : "Captura")} {DateTime.Now:yyyy-MM-dd HH-mm-ss}" + (baseN.Length > 0 ? " - " + baseN : "") + ".png");
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(img));
        using (var fs = File.Create(ruta)) enc.Save(fs);
        return ruta;
    }

    /// <summary>Copia la imagen y también el archivo: WhatsApp acepta las dos cosas al pegar (Ctrl+V).</summary>
    public static void Copiar(BitmapSource img, string ruta)
    {
        var datos = new DataObject();
        datos.SetImage(img);
        var col = new StringCollection { ruta };
        datos.SetFileDropList(col);
        for (int i = 0; i < 5; i++) // el portapapeles a veces está ocupado por otro programa
        {
            try { Clipboard.SetDataObject(datos, true); return; }
            catch { Thread.Sleep(100); }
        }
    }

    /// <summary>Abre WhatsApp de escritorio si está instalado; si no, WhatsApp Web.</summary>
    public static bool AbrirWhatsApp()
    {
        try
        {
            using var k = Registry.ClassesRoot.OpenSubKey("whatsapp");
            if (k != null) { Process.Start(new ProcessStartInfo("whatsapp://") { UseShellExecute = true }); return true; }
        }
        catch { }
        try { Process.Start(new ProcessStartInfo("https://web.whatsapp.com/") { UseShellExecute = true }); return true; }
        catch { return false; }
    }
}
