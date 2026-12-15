using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using ExploradorJat.Core;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace ExploradorJat;

/// <summary>Muestra fotos, textos, PDF, audio y video sin abrir otro programa.</summary>
public partial class VistaPrevia : UserControl
{
    static readonly HashSet<string> Imagenes = new(StringComparer.OrdinalIgnoreCase)
    { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".ico", ".jfif", ".webp", ".heic" };
    static readonly HashSet<string> Textos = new(StringComparer.OrdinalIgnoreCase)
    { ".txt", ".csv", ".log", ".md", ".json", ".xml", ".html", ".htm", ".css", ".js", ".ts", ".cs", ".py", ".java", ".kt",
      ".ini", ".cfg", ".bat", ".cmd", ".ps1", ".sql", ".yml", ".yaml", ".hat", ".bak", ".srt", ".gitignore", ".reg", ".vbs", ".php" };
    static readonly HashSet<string> Medios = new(StringComparer.OrdinalIgnoreCase)
    { ".mp3", ".wav", ".wma", ".m4a", ".aac", ".mp4", ".wmv", ".avi", ".mov", ".m4v", ".mkv" };

    int _version;
    PdfDocument? _pdf;
    uint _paginaPdf;
    bool _reproduciendo;

    public VistaPrevia() => InitializeComponent();

    /// <summary>Se pide abrir la vista en grande (botón ⛶).</summary>
    public event Action? PedirGrande;
    public bool MostrarBotonGrande { set => BtnGrande.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }
    DispatcherTimer? _relojAviso;

    void Grande_Click(object s, RoutedEventArgs e) => PedirGrande?.Invoke();
    void Captura_Click(object s, RoutedEventArgs e) => CapturarYEnviar();

    /// <summary>📸 Saca la captura de lo que se ve, la guarda, la copia y abre WhatsApp.</summary>
    public void CapturarYEnviar()
    {
        try
        {
            var img = Capturar();
            if (img == null) { AvisarCaptura("⚠ No hay nada para capturar. Elige un archivo primero."); return; }
            var r = Capturas.Enviar(img, Nombre.Text);
            AvisarCaptura(r.WhatsAppAbierto
                ? "📸 Captura lista y copiada. En WhatsApp abre el chat y presiona Ctrl+V para pegarla."
                : "📸 Captura lista y copiada. Abre WhatsApp, entra al chat y presiona Ctrl+V.");
        }
        catch (Exception ex) { App.Anotar(ex); AvisarCaptura("⚠ No se pudo sacar la captura: " + ex.Message); }
    }

    void AvisarCaptura(string t)
    {
        AvisoCapturaTexto.Text = t;
        AvisoCaptura.Visibility = Visibility.Visible;
        _relojAviso?.Stop();
        _relojAviso = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _relojAviso.Tick += (_, _) => { _relojAviso?.Stop(); AvisoCaptura.Visibility = Visibility.Collapsed; };
        _relojAviso.Start();
    }

    /// <summary>Imagen de lo que se ve (la foto, la página del PDF, el texto o el video), a la resolución de la pantalla.</summary>
    public BitmapSource? Capturar()
    {
        FrameworkElement el = Imagen.Visibility == Visibility.Visible ? Imagen
            : Texto.Visibility == Visibility.Visible ? Texto
            : Medio.Visibility == Visibility.Visible ? Medio
            : Zona;
        if (Info.Visibility == Visibility.Visible && el == Zona && IconoGrande.Source == null) return null;
        el.UpdateLayout();
        double w = el.ActualWidth, h = el.ActualHeight;
        if (w < 4 || h < 4) return null;
        var dpi = VisualTreeHelper.GetDpi(this);
        // al menos 1200 píxeles de ancho para que se lea bien en el celular
        double escala = Math.Max(dpi.DpiScaleX, Math.Min(3, 1200 / w));
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(el), null, new Rect(0, 0, w, h));
        }
        var rtb = new RenderTargetBitmap((int)Math.Ceiling(w * escala), (int)Math.Ceiling(h * escala), 96 * escala, 96 * escala, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    public void Limpiar() => _ = Mostrar(null);

    public async Task Mostrar(Entrada? e)
    {
        int v = ++_version;
        Medio.Stop(); Medio.Source = null; _reproduciendo = false;
        Imagen.Source = null; Texto.Text = "";
        Imagen.Visibility = Texto.Visibility = Medio.Visibility = Visibility.Collapsed;
        Controles.Visibility = Visibility.Collapsed;
        Info.Visibility = Visibility.Visible;
        _pdf = null;

        AvisoCaptura.Visibility = Visibility.Collapsed;
        if (e == null)
        {
            IconoGrande.Source = null;
            Mensaje.Text = "Elige un archivo para verlo aquí.\n\nBarra espaciadora = verlo en grande.";
            Nombre.Text = ""; Detalle.Text = "";
            return;
        }

        IconoGrande.Source = Iconos.Para(e, grande: true);
        Nombre.Text = e.Nombre;
        Detalle.Text = Detalles(e);

        if (e.EsCarpeta)
        {
            Mensaje.Text = "Carpeta";
            if (e.Ruta.Length > 3 && !e.DentroDeZip)
            {
                try
                {
                    int n = await Task.Run(() => Directory.EnumerateFileSystemEntries(e.Ruta).Take(10001).Count());
                    if (v == _version) Mensaje.Text = n > 10000 ? "Más de 10.000 elementos" : $"{n} elementos adentro";
                }
                catch { if (v == _version) Mensaje.Text = "No se puede leer esta carpeta."; }
            }
            return;
        }

        string ext = e.Extension;
        bool conocido = Imagenes.Contains(ext) || Textos.Contains(ext) || Medios.Contains(ext) || ext == ".pdf";
        if (!conocido)
        {
            Mensaje.Text = e.EsZip ? "ZIP: presiona Enter para entrar como carpeta." : "No hay vista previa para este tipo.\nDoble clic para abrirlo.";
            return;
        }

        Mensaje.Text = "⏳ Cargando…";
        string ruta;
        try
        {
            ruta = e.DentroDeZip ? await Task.Run(() => OperacionesArchivo.ExtraerTemporal(e.Ruta)) : e.Ruta;
        }
        catch (Exception ex) { if (v == _version) Mensaje.Text = "No se pudo sacar del ZIP: " + ex.Message; return; }
        if (v != _version) return;

        try
        {
            if (Imagenes.Contains(ext)) await MostrarImagen(ruta, v);
            else if (Textos.Contains(ext)) await MostrarTexto(ruta, v);
            else if (ext == ".pdf") await MostrarPdf(ruta, v);
            else MostrarMedio(ruta);
        }
        catch (Exception ex)
        {
            if (v != _version) return;
            Imagen.Visibility = Texto.Visibility = Medio.Visibility = Visibility.Collapsed;
            Info.Visibility = Visibility.Visible;
            Mensaje.Text = "No se pudo mostrar: " + ex.Message;
        }
    }

    static string Detalles(Entrada e)
    {
        var sb = new StringBuilder();
        sb.Append(e.TipoTexto);
        if (!e.EsCarpeta) sb.Append("  ·  ").Append(Formato.Tamano(e.Tamano));
        if (e.Modificado != default) sb.Append("\nModificado: ").Append(e.ModificadoTexto);
        if (e.DentroDeZip) sb.Append("\nDentro de un ZIP");
        return sb.ToString();
    }

    async Task MostrarImagen(string ruta, int v)
    {
        double ancho = Math.Max(400, ActualWidth * 1.5);
        var (img, dimensiones) = await Task.Run(() =>
        {
            using var fs = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            var f = dec.Frames[0];
            string dim = $"{f.PixelWidth} × {f.PixelHeight} píxeles";
            fs.Position = 0;
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.StreamSource = fs;
            if (f.PixelWidth > ancho) b.DecodePixelWidth = (int)ancho; // no cargar fotos gigantes completas
            b.EndInit();
            b.Freeze();
            return (b, dim);
        });
        if (v != _version) return;
        Imagen.Source = img;
        Imagen.Visibility = Visibility.Visible;
        Info.Visibility = Visibility.Collapsed;
        Detalle.Text += "\n" + dimensiones;
    }

    async Task MostrarTexto(string ruta, int v)
    {
        const int Maximo = 256 * 1024;
        var (texto, cortado) = await Task.Run(() =>
        {
            using var fs = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var buf = new byte[Math.Min(Maximo, fs.Length)];
            int n = fs.Read(buf, 0, buf.Length);
            string t;
            try { t = new UTF8Encoding(false, true).GetString(buf, 0, n); }
            catch (DecoderFallbackException)
            {
                try { t = Encoding.GetEncoding(1252).GetString(buf, 0, n); }
                catch { t = Encoding.Latin1.GetString(buf, 0, n); }
            }
            return (t.TrimStart('﻿'), fs.Length > Maximo);
        });
        if (v != _version) return;
        Texto.Text = cortado ? texto + "\n\n… (solo se muestra el inicio del archivo)" : texto;
        Texto.FontSize = FontSize;
        Texto.Visibility = Visibility.Visible;
        Info.Visibility = Visibility.Collapsed;
    }

    async Task MostrarPdf(string ruta, int v)
    {
        var archivo = await StorageFile.GetFileFromPathAsync(ruta);
        var doc = await PdfDocument.LoadFromFileAsync(archivo);
        if (v != _version) return;
        _pdf = doc; _paginaPdf = 0;
        Detalle.Text += $"\n{doc.PageCount} páginas";
        await PintarPaginaPdf(v);
    }

    async Task PintarPaginaPdf(int v)
    {
        if (_pdf == null) return;
        using var pagina = _pdf.GetPage(_paginaPdf);
        using var ras = new InMemoryRandomAccessStream();
        uint ancho = (uint)Math.Clamp(double.IsNaN(ActualWidth) ? 900 : ActualWidth * 1.6, 500, 2000);
        await pagina.RenderToStreamAsync(ras, new PdfPageRenderOptions { DestinationWidth = ancho });
        if (v != _version) return;
        ras.Seek(0);
        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.StreamSource = ras.AsStream();
        b.EndInit();
        b.Freeze();
        Imagen.Source = b;
        Imagen.Visibility = Visibility.Visible;
        Info.Visibility = Visibility.Collapsed;
        Controles.Visibility = Visibility.Visible;
        BtnPlay.Visibility = Visibility.Collapsed;
        BtnAnterior.Visibility = BtnSiguiente.Visibility = Pagina.Visibility = Visibility.Visible;
        Pagina.Text = $"{_paginaPdf + 1} de {_pdf.PageCount}";
        BtnAnterior.IsEnabled = _paginaPdf > 0;
        BtnSiguiente.IsEnabled = _paginaPdf + 1 < _pdf.PageCount;
    }

    async void Anterior_Click(object s, RoutedEventArgs e)
    { if (_pdf != null && _paginaPdf > 0) { _paginaPdf--; await PintarPaginaPdf(_version); } }
    async void Siguiente_Click(object s, RoutedEventArgs e)
    { if (_pdf != null && _paginaPdf + 1 < _pdf.PageCount) { _paginaPdf++; await PintarPaginaPdf(_version); } }

    void MostrarMedio(string ruta)
    {
        Medio.Source = new Uri(ruta);
        Medio.Visibility = Visibility.Visible;
        Controles.Visibility = Visibility.Visible;
        BtnPlay.Visibility = Visibility.Visible;
        BtnAnterior.Visibility = BtnSiguiente.Visibility = Pagina.Visibility = Visibility.Collapsed;
        Mensaje.Text = "Toca ⏯ para reproducir";
        _reproduciendo = false;
    }

    void Play_Click(object s, RoutedEventArgs e)
    {
        if (Medio.Source == null) return;
        if (_reproduciendo) { Medio.Pause(); Mensaje.Text = "⏸ En pausa"; Info.Visibility = Visibility.Visible; }
        else
        {
            Medio.Play();
            Mensaje.Text = "▶ Reproduciendo…";
            // si es video se ve la imagen; si es solo audio se deja el mensaje
            Info.Visibility = Medio.HasVideo ? Visibility.Collapsed : Visibility.Visible;
            Medio.MediaOpened += (_, _) => { if (Medio.HasVideo) Info.Visibility = Visibility.Collapsed; };
        }
        _reproduciendo = !_reproduciendo;
    }

    /// <summary>Para el audio/video (al cerrar la ventana grande).</summary>
    public void Detener() { Medio.Stop(); _reproduciendo = false; }
}
