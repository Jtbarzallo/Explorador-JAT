using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ExploradorJat.Core;

namespace ExploradorJat.Recortes;

/// <summary>
/// Pantalla congelada y oscurecida: arrastra el ratón para elegir el pedazo a recortar.
/// Esc = cancelar · Enter = toda la pantalla.
/// </summary>
public sealed class VentanaSeleccion : Window
{
    readonly FotoPantalla _foto;
    readonly Canvas _lienzo = new();
    readonly Rectangle _marco = new() { Stroke = new SolidColorBrush(Color.FromRgb(46, 204, 113)), StrokeThickness = 3, Visibility = Visibility.Collapsed };
    readonly Rectangle _sombra = new() { IsHitTestVisible = false, Fill = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)) };
    readonly Border _medida = new() { Background = new SolidColorBrush(Color.FromArgb(220, 14, 42, 71)), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3), Visibility = Visibility.Collapsed };
    readonly TextBlock _medidaTexto = new() { Foreground = Brushes.White, FontSize = 15 };
    Point? _inicio;
    double _escala = 1; // píxeles de la foto por unidad de la ventana

    /// <summary>El pedazo elegido (null si se canceló).</summary>
    public BitmapSource? Resultado { get; private set; }

    public VentanaSeleccion(FotoPantalla foto, string? ayuda = null)
    {
        _foto = foto;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Topmost = true; ShowInTaskbar = false;
        AllowsTransparency = false; Cursor = Cursors.Cross;
        // cubrir toda la pantalla virtual (todos los monitores)
        double k = foto.Ppp / 96.0;
        Left = foto.X / k; Top = foto.Y / k; Width = foto.Ancho / k; Height = foto.Alto / k;
        WindowStartupLocation = WindowStartupLocation.Manual;

        var raiz = new Grid();
        raiz.Children.Add(new Image { Source = foto.Imagen, Stretch = Stretch.Fill });
        raiz.Children.Add(_sombra); // oscurece todo menos lo elegido
        _lienzo.Children.Add(_marco);
        _medida.Child = _medidaTexto;
        _lienzo.Children.Add(_medida);
        raiz.Children.Add(_lienzo);

        // barra de ayuda arriba al centro
        var barra = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 8, 14, 8),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 18, 0, 0),
            BorderBrush = new SolidColorBrush(Color.FromRgb(30, 158, 90)), BorderThickness = new Thickness(2), Cursor = Cursors.Arrow,
        };
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(new TextBlock { Text = ayuda ?? "✂ Arrastra el ratón sobre lo que quieres recortar", FontSize = 18, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) });
        var todo = new Button { Content = "🖥 Toda la pantalla (Enter)", FontSize = 16 };
        todo.Click += (_, _) => Terminar(0, 0, foto.Ancho, foto.Alto);
        var cancelar = new Button { Content = "✖ Cancelar (Esc)", FontSize = 16 };
        cancelar.Click += (_, _) => { Resultado = null; Close(); };
        sp.Children.Add(todo); sp.Children.Add(cancelar);
        barra.Child = sp;
        raiz.Children.Add(barra);
        Content = raiz;

        Loaded += (_, _) =>
        {
            _escala = foto.Ancho / Math.Max(1, ActualWidth);
            Sombra(null);
            Activate(); Focus();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Resultado = null; Close(); }
            else if (e.Key == Key.Enter) Terminar(0, 0, foto.Ancho, foto.Alto);
        };
        _lienzo.Background = Brushes.Transparent; // para recibir el ratón
        _lienzo.MouseLeftButtonDown += (_, e) => { _inicio = e.GetPosition(_lienzo); _lienzo.CaptureMouse(); Actualizar(_inicio.Value); };
        _lienzo.MouseMove += (_, e) => { if (_inicio != null) Actualizar(e.GetPosition(_lienzo)); };
        _lienzo.MouseLeftButtonUp += (_, e) =>
        {
            if (_inicio == null) return;
            _lienzo.ReleaseMouseCapture();
            var a = _inicio.Value; var b = e.GetPosition(_lienzo);
            _inicio = null;
            var r = Geometria.Recuadro(new Punto(a.X * _escala, a.Y * _escala), new Punto(b.X * _escala, b.Y * _escala), foto.Ancho, foto.Alto, 6);
            if (r == null) { Sombra(null); _marco.Visibility = _medida.Visibility = Visibility.Collapsed; return; } // fue solo un clic
            Terminar((int)r.Value.x, (int)r.Value.y, (int)r.Value.ancho, (int)r.Value.alto);
        };
    }

    void Actualizar(Point b)
    {
        var a = _inicio!.Value;
        var rect = new Rect(a, b);
        Canvas.SetLeft(_marco, rect.X); Canvas.SetTop(_marco, rect.Y);
        _marco.Width = rect.Width; _marco.Height = rect.Height;
        _marco.Visibility = Visibility.Visible;
        Sombra(rect);
        _medidaTexto.Text = $"{Math.Round(rect.Width * _escala)} × {Math.Round(rect.Height * _escala)} px";
        _medida.Visibility = Visibility.Visible;
        Canvas.SetLeft(_medida, rect.X); Canvas.SetTop(_medida, Math.Max(0, rect.Y - 32));
    }

    /// <summary>Oscurece todo menos lo elegido.</summary>
    void Sombra(Rect? hueco)
    {
        if (hueco is not Rect h) { _sombra.Clip = null; return; }
        var todo = new RectangleGeometry(new Rect(0, 0, Math.Max(1, _sombra.ActualWidth), Math.Max(1, _sombra.ActualHeight)));
        _sombra.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, todo, new RectangleGeometry(h));
    }

    /// <summary>Solo para las imágenes de ayuda: muestra un recuadro como si se estuviera arrastrando.</summary>
    public void MostrarEjemplo()
    {
        UpdateLayout();
        _inicio = new Point(ActualWidth * 0.25, ActualHeight * 0.3);
        Actualizar(new Point(ActualWidth * 0.7, ActualHeight * 0.75));
        _inicio = null;
    }

    void Terminar(int x, int y, int ancho, int alto)
    {
        Resultado = CapturaPantalla.Recortar(_foto.Imagen, x, y, ancho, alto);
        Close();
    }
}
