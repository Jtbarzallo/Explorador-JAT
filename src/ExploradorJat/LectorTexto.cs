using System.IO;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;

namespace ExploradorJat;

/// <summary>
/// Lee el texto de una imagen con el lector de texto (OCR) que trae Windows 10/11:
/// sirve para fotos de documentos y PDF escaneados. No usa internet.
/// </summary>
static class LectorTexto
{
    static OcrEngine? Motor()
    {
        // primero el idioma de Windows; si no, español; si no, inglés
        return OcrEngine.TryCreateFromUserProfileLanguages()
            ?? TryIdioma("es") ?? TryIdioma("es-ES") ?? TryIdioma("en-US");
    }

    static OcrEngine? TryIdioma(string tag)
    {
        try
        {
            var l = new Windows.Globalization.Language(tag);
            return OcrEngine.IsLanguageSupported(l) ? OcrEngine.TryCreateFromLanguage(l) : null;
        }
        catch { return null; }
    }

    public static bool Disponible => Motor() != null;

    /// <summary>Texto de una foto (jpg, png…).</summary>
    public static async Task<string> DeImagen(string ruta)
    {
        var archivo = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(ruta));
        using var s = await archivo.OpenAsync(FileAccessMode.Read);
        return await Leer(s);
    }

    /// <summary>Texto de una página de PDF escaneado (la primera es 0).</summary>
    public static async Task<string> DePaginaPdf(string ruta, uint pagina)
    {
        var archivo = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(ruta));
        var doc = await PdfDocument.LoadFromFileAsync(archivo);
        using var p = doc.GetPage(pagina);
        using var ras = new InMemoryRandomAccessStream();
        // más grande = el lector entiende mejor las letras pequeñas
        await p.RenderToStreamAsync(ras, new PdfPageRenderOptions { DestinationWidth = (uint)Math.Min(OcrEngine.MaxImageDimension, 2400) });
        ras.Seek(0);
        return await Leer(ras);
    }

    static async Task<string> Leer(IRandomAccessStream s)
    {
        var motor = Motor() ?? throw new InvalidOperationException("Windows no tiene instalado el lector de texto (OCR) para español. Se agrega en Configuración › Hora e idioma › Idioma › Español › Opciones › Reconocimiento óptico de caracteres.");
        var dec = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(s);
        uint max = OcrEngine.MaxImageDimension;
        SoftwareBitmap bmp;
        if (dec.PixelWidth > max || dec.PixelHeight > max)
        {
            double f = Math.Min((double)max / dec.PixelWidth, (double)max / dec.PixelHeight);
            var t = new BitmapTransform { ScaledWidth = (uint)(dec.PixelWidth * f), ScaledHeight = (uint)(dec.PixelHeight * f), InterpolationMode = BitmapInterpolationMode.Fant };
            bmp = await dec.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, t, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
        }
        else bmp = await dec.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        using (bmp)
        {
            var r = await motor.RecognizeAsync(bmp);
            return string.Join("\r\n", r.Lines.Select(l => l.Text)).Trim();
        }
    }
}
