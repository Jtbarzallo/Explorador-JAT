using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ExploradorJat.Recortes;

/// <summary>Foto de toda la pantalla (todos los monitores), en píxeles reales.</summary>
public sealed class FotoPantalla
{
    public required BitmapSource Imagen { get; init; }
    /// <summary>Esquina y tamaño de la pantalla virtual en píxeles.</summary>
    public int X { get; init; }
    public int Y { get; init; }
    public int Ancho { get; init; }
    public int Alto { get; init; }
    /// <summary>Puntos por pulgada de la pantalla principal (96 = 100 %), para medir en cm.</summary>
    public double Ppp { get; init; } = 96;
}

public static class CapturaPantalla
{
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc, int i);
    const int SRCCOPY = 0x00CC0020, CAPTUREBLT = 0x40000000, LOGPIXELSX = 88;

    /// <summary>Saca la foto de la pantalla en este instante.</summary>
    public static FotoPantalla Tomar()
    {
        int x = GetSystemMetrics(76), y = GetSystemMetrics(77), w = GetSystemMetrics(78), h = GetSystemMetrics(79);
        IntPtr pantalla = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(pantalla), bmp = CreateCompatibleBitmap(pantalla, w, h);
        IntPtr antes = SelectObject(dc, bmp);
        try
        {
            BitBlt(dc, 0, 0, w, h, pantalla, x, y, SRCCOPY | CAPTUREBLT);
            SelectObject(dc, antes);
            var img = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            img.Freeze();
            int ppp = GetDeviceCaps(pantalla, LOGPIXELSX);
            return new FotoPantalla { Imagen = img, X = x, Y = y, Ancho = w, Alto = h, Ppp = ppp > 0 ? ppp : 96 };
        }
        finally
        {
            DeleteObject(bmp); DeleteDC(dc); ReleaseDC(IntPtr.Zero, pantalla);
        }
    }

    /// <summary>Recorta un pedazo (en píxeles) de una imagen.</summary>
    public static BitmapSource Recortar(BitmapSource img, int x, int y, int ancho, int alto)
    {
        x = Math.Clamp(x, 0, img.PixelWidth - 1); y = Math.Clamp(y, 0, img.PixelHeight - 1);
        ancho = Math.Clamp(ancho, 1, img.PixelWidth - x); alto = Math.Clamp(alto, 1, img.PixelHeight - y);
        var c = new CroppedBitmap(img, new Int32Rect(x, y, ancho, alto));
        // copiar para que no dependa de la imagen grande
        var w = new WriteableBitmap(c);
        w.Freeze();
        return w;
    }

    /// <summary>Convierte cualquier imagen a 96 ppp (para que en el editor 1 píxel = 1 unidad).</summary>
    public static BitmapSource A96(BitmapSource img)
    {
        if (Math.Abs(img.DpiX - 96) < 0.5 && Math.Abs(img.DpiY - 96) < 0.5) return img;
        int stride = (img.PixelWidth * img.Format.BitsPerPixel + 7) / 8;
        var px = new byte[stride * img.PixelHeight];
        img.CopyPixels(px, stride, 0);
        var b = BitmapSource.Create(img.PixelWidth, img.PixelHeight, 96, 96, img.Format, img.Palette, px, stride);
        b.Freeze();
        return b;
    }
}
