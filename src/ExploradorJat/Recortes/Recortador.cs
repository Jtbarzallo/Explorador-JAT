using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ExploradorJat.Recortes;

/// <summary>Une todo: esconde la ventana, toma la pantalla, deja elegir el pedazo y abre el editor con la regla.</summary>
public static class Recortador
{
    static bool _ocupado;

    /// <summary>✂ Recortar cualquier parte de la pantalla.</summary>
    public static async Task RecortarPantalla(Window? esconder = null)
    {
        if (_ocupado) return;
        _ocupado = true;
        var estado = esconder?.WindowState;
        try
        {
            if (esconder != null && esconder.IsVisible)
            {
                esconder.WindowState = WindowState.Minimized;
                await Task.Delay(350); // que termine de esconderse antes de tomar la foto
            }
            var foto = CapturaPantalla.Tomar();
            var sel = new VentanaSeleccion(foto);
            sel.ShowDialog();
            if (esconder != null && estado != null) esconder.WindowState = estado.Value;
            if (sel.Resultado != null) AbrirEditor(sel.Resultado, foto.Ppp, "Recorte");
        }
        catch (Exception ex)
        {
            Registro.Anotar?.Invoke(ex);
            if (esconder != null && estado != null) esconder.WindowState = estado.Value;
            MessageBox.Show("No se pudo recortar la pantalla:\n" + ex.Message, "Recortes JAT", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { _ocupado = false; }
    }

    /// <summary>Abre el editor con una imagen (una foto o una página de PDF de la vista previa).</summary>
    public static EditorRecorte AbrirEditor(BitmapSource img, double ppp, string nombre, Window? dueño = null)
    {
        var ed = new EditorRecorte(img, ppp, nombre);
        ed.NuevoRecorte += () => _ = RecortarPantalla(ed);
        ed.Show();
        ed.Activate();
        return ed;
    }

    /// <summary>Dibuja una ventana completa a un PNG (para las imágenes de ayuda).</summary>
    public static void GuardarVentana(Window w, string ruta)
    {
        w.UpdateLayout();
        var el = (FrameworkElement)w.Content;
        int ancho = (int)Math.Ceiling(el.ActualWidth), alto = (int)Math.Ceiling(el.ActualHeight);
        if (ancho < 10 || alto < 10) return;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(w.Background ?? Brushes.White, null, new Rect(0, 0, ancho, alto));
            dc.DrawRectangle(new VisualBrush(el), null, new Rect(0, 0, ancho, alto));
        }
        var rtb = new RenderTargetBitmap(ancho, alto, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        GuardarPng(rtb, ruta);
    }

    public static void GuardarPng(BitmapSource img, string ruta)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(img));
        using var fs = File.Create(ruta);
        png.Save(fs);
    }
}
