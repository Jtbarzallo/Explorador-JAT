using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ExploradorJat.Core;

namespace ExploradorJat.Recortes;

/// <summary>
/// Editor del recorte: pluma, líneas rectas, flechas, recuadros, resaltador, texto, medir y recortar,
/// con una REGLA que se mueve y gira para trazar líneas rectas en cualquier ángulo y medir distancias.
/// </summary>
public sealed class EditorRecorte : Window
{
    enum Herramienta { Pluma, Linea, Flecha, Recuadro, Resaltador, Texto, Medir, Recortar }
    sealed record Accion(UIElement? Elemento, BitmapSource? BaseAnterior = null, List<UIElement>? ElementosAnteriores = null);

    BitmapSource _base;
    readonly double _ppp;
    readonly string _nombre;
    readonly Grid _hoja = new() { ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    readonly Image _imagen = new() { Stretch = Stretch.None };
    readonly Canvas _dibujos = new() { Background = Brushes.Transparent };
    readonly Canvas _temporal = new() { IsHitTestVisible = false };
    readonly Canvas _capaRegla = new();
    readonly ScaleTransform _zoom = new(1, 1);
    readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = new SolidColorBrush(Color.FromRgb(225, 229, 234)) };
    readonly PilaDeshacer<Accion> _pila = new();
    readonly TextBlock _ayuda = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 15 };
    readonly Dictionary<Herramienta, ToggleButton> _botones = new();
    readonly List<Border> _botonesColor = new();
    Herramienta _herramienta = Herramienta.Linea;
    Color _color = Color.FromRgb(220, 40, 40);
    double _grosor = 5;
    string? _rutaGuardada;

    // Regla
    readonly Canvas _regla = new();
    readonly RotateTransform _giro = new();
    readonly TextBlock _anguloTexto = new() { FontSize = 18, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(14, 42, 71)) };
    Point _reglaOrigen;   // esquina de arriba-izquierda (borde de trazar)
    double _reglaAngulo;
    double _reglaLargo = 800;
    const double ReglaAlto = 74;
    Point? _arrastreRegla;

    // Dibujo en curso
    Point? _inicio;
    readonly List<Punto> _puntos = new();
    Shape? _actual;
    (Punto origen, double angulo)? _bordePegado;
    TextBlock? _medidaViva;

    /// <summary>Pide sacar un recorte nuevo de la pantalla.</summary>
    public event Action? NuevoRecorte;

    public EditorRecorte(BitmapSource imagen, double ppp = 96, string nombre = "Recorte")
    {
        _base = CapturaPantalla.A96(imagen);
        _ppp = ppp <= 0 ? 96 : ppp;
        _nombre = nombre;
        Title = "Recortes JAT — " + nombre;
        Width = 1200; Height = 800; WindowState = WindowState.Maximized; FontSize = 16;
        Background = (Brush)Application.Current.FindResource("Fondo");
        try { Icon = new BitmapImage(new Uri("pack://application:,,,/icono.ico")); } catch { }

        // Hoja = imagen + dibujos + regla (1 unidad = 1 píxel de la imagen)
        _hoja.Children.Add(_imagen);
        _hoja.Children.Add(_dibujos);
        _hoja.Children.Add(_temporal);
        _hoja.Children.Add(_capaRegla);
        _capaRegla.IsHitTestVisible = true;
        PonerImagen(_base);
        var conZoom = new Border { LayoutTransform = _zoom, Child = _hoja, Margin = new Thickness(20), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.35 } };
        _scroll.Content = conZoom;

        var raiz = new DockPanel();
        var barra = ArmarBarra();
        DockPanel.SetDock(barra, Dock.Top);
        raiz.Children.Add(barra);
        var pie = ArmarPie();
        DockPanel.SetDock(pie, Dock.Bottom);
        raiz.Children.Add(pie);
        raiz.Children.Add(_scroll);
        Content = raiz;

        ArmarRegla();
        _dibujos.MouseLeftButtonDown += Lienzo_Abajo;
        _dibujos.MouseMove += Lienzo_Mover;
        _dibujos.MouseLeftButtonUp += Lienzo_Arriba;
        _scroll.PreviewMouseWheel += (_, e) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            Zoom(_zoom.ScaleX * (e.Delta > 0 ? 1.15 : 1 / 1.15));
            e.Handled = true;
        };
        PreviewKeyDown += Teclas;
        Loaded += (_, _) => { Ajustar(); ElegirHerramienta(Herramienta.Linea); MostrarRegla(true); if (_nombre == "Recorte") GuardarRespaldo(_base, "original"); };
    }

    void PonerImagen(BitmapSource img)
    {
        _base = img;
        _imagen.Source = img;
        _hoja.Width = img.PixelWidth; _hoja.Height = img.PixelHeight;
        _dibujos.Width = _temporal.Width = _capaRegla.Width = img.PixelWidth;
        _dibujos.Height = _temporal.Height = _capaRegla.Height = img.PixelHeight;
    }

    // ===================== BARRA DE HERRAMIENTAS =====================
    UIElement ArmarBarra()
    {
        var b = new Border { Background = Brushes.White, BorderBrush = (Brush)FindResource("Borde"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(8, 6, 8, 6) };
        var wp = new WrapPanel();
        void Herr(Herramienta h, string texto, string ayuda)
        {
            var t = new ToggleButton { Content = texto, ToolTip = ayuda, FontSize = 16 };
            t.Click += (_, _) => ElegirHerramienta(h);
            _botones[h] = t; wp.Children.Add(t);
        }
        Herr(Herramienta.Linea, "／ Línea recta", "Arrastra para una línea recta. Con Shift: en pasos de 15°. Muestra cuánto mide.");
        Herr(Herramienta.Pluma, "✏ Pluma", "Dibuja a mano. Si empiezas junto al borde de la regla, sale recta.");
        Herr(Herramienta.Flecha, "➝ Flecha", "Arrastra para dibujar una flecha");
        Herr(Herramienta.Recuadro, "▭ Recuadro", "Arrastra para encerrar algo en un cuadro");
        Herr(Herramienta.Resaltador, "🖍 Resaltador", "Marca con color transparente (junto a la regla sale recto)");
        Herr(Herramienta.Texto, "T Texto", "Toca donde quieres escribir");
        Herr(Herramienta.Medir, "📐 Medir", "Arrastra entre dos puntos: queda la medida en px y cm");
        Herr(Herramienta.Recortar, "✂ Recortar", "Arrastra para quedarte solo con un pedazo");
        wp.Children.Add(Separador());

        var regla = new ToggleButton { Content = "📏 Regla", IsChecked = true, ToolTip = "Mostrar u ocultar la regla (R). Arrástrala para moverla; rueda del ratón encima = girarla." };
        regla.Click += (_, _) => MostrarRegla(regla.IsChecked == true);
        _botonRegla = regla;
        wp.Children.Add(regla);
        wp.Children.Add(Boton("↺", "Girar la regla 15° a la izquierda", () => GirarRegla(-15)));
        wp.Children.Add(Boton("↻", "Girar la regla 15° a la derecha", () => GirarRegla(15)));
        wp.Children.Add(Boton("— 0°", "Regla horizontal", () => FijarAngulo(0)));
        wp.Children.Add(Boton("| 90°", "Regla vertical", () => FijarAngulo(90)));
        wp.Children.Add(Separador());

        foreach (var c in new[] { Color.FromRgb(220, 40, 40), Color.FromRgb(30, 158, 90), Color.FromRgb(25, 103, 210), Color.FromRgb(250, 204, 21), Colors.Black, Colors.White })
        {
            var muestra = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(c), Margin = new Thickness(3), BorderThickness = new Thickness(3), BorderBrush = Brushes.LightGray, Cursor = Cursors.Hand, Tag = c, ToolTip = "Color" };
            muestra.MouseLeftButtonUp += (_, _) => ElegirColor(c);
            _botonesColor.Add(muestra); wp.Children.Add(muestra);
        }
        var grosor = new ComboBox { Margin = new Thickness(6, 2, 2, 2), Padding = new Thickness(6, 4, 6, 4), ToolTip = "Grosor" };
        foreach (var (t, v) in new[] { ("Fino", 3.0), ("Medio", 5.0), ("Grueso", 9.0) }) grosor.Items.Add(new ComboBoxItem { Content = t, Tag = v });
        grosor.SelectedIndex = 1;
        grosor.SelectionChanged += (_, _) => { if (grosor.SelectedItem is ComboBoxItem i) _grosor = (double)i.Tag; };
        wp.Children.Add(grosor);
        wp.Children.Add(Separador());
        wp.Children.Add(Boton("↶ Deshacer", "Ctrl+Z", Deshacer));
        wp.Children.Add(Boton("↷ Rehacer", "Ctrl+Y", Rehacer));
        wp.Children.Add(Boton("🗑 Borrar dibujos", "Quita todo lo dibujado (se puede deshacer)", BorrarTodo));
        wp.Children.Add(Boton("🔍 Ajustar", "Ver la imagen completa", Ajustar));
        b.Child = wp;
        ElegirColor(_color);
        return b;
    }

    ToggleButton? _botonRegla;

    UIElement ArmarPie()
    {
        var b = new Border { Background = Brushes.White, BorderBrush = (Brush)FindResource("Borde"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(10, 6, 10, 6) };
        var dp = new DockPanel();
        var firma = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), ToolTip = "JAT – Jorge Andrés Toledo · Cuenca, Ecuador · diciembre 2026" };
        firma.Inlines.Add(new System.Windows.Documents.Run("〰 Jan") { Foreground = (Brush)FindResource("Verde"), FontWeight = FontWeights.Bold });
        firma.Inlines.Add(new System.Windows.Documents.Run("Oceans") { Foreground = (Brush)FindResource("Azul"), FontWeight = FontWeights.Bold });
        DockPanel.SetDock(firma, Dock.Right); dp.Children.Add(firma);
        var acciones = new StackPanel { Orientation = Orientation.Horizontal };
        var wa = new Button { Content = "📸 Enviar por WhatsApp", Style = (Style)FindResource("BotonVerde"), FontSize = 17, ToolTip = "Guarda, copia y abre WhatsApp: pega con Ctrl+V" };
        wa.Click += (_, _) => EnviarWhatsApp();
        acciones.Children.Add(wa);
        acciones.Children.Add(Boton("📋 Copiar", "Ctrl+C: pega con Ctrl+V donde quieras", Copiar));
        acciones.Children.Add(Boton("💾 Guardar como…", "Ctrl+S", GuardarComo));
        acciones.Children.Add(Boton("✂ Nuevo recorte", "Ctrl+N: recortar otra parte de la pantalla", () => { NuevoRecorte?.Invoke(); }));
        DockPanel.SetDock(acciones, Dock.Right); dp.Children.Add(acciones);
        dp.Children.Add(_ayuda);
        b.Child = dp;
        return b;
    }

    Button Boton(string texto, string ayuda, Action accion)
    {
        var b = new Button { Content = texto, ToolTip = ayuda };
        b.Click += (_, _) => accion();
        return b;
    }

    static UIElement Separador() => new Border { Width = 1, Margin = new Thickness(6, 4, 6, 4), Background = Brushes.LightGray };

    void ElegirHerramienta(Herramienta h)
    {
        _herramienta = h;
        foreach (var (k, b) in _botones) b.IsChecked = k == h;
        _dibujos.Cursor = h == Herramienta.Texto ? Cursors.IBeam : Cursors.Cross;
        _ayuda.Text = h switch
        {
            Herramienta.Linea => "／ Arrastra para trazar una línea recta (Shift = ángulos de 15°). Junto al borde de la regla se pega a ella.",
            Herramienta.Pluma => "✏ Dibuja a mano. Si empiezas junto al borde de la regla, la línea sale recta.",
            Herramienta.Flecha => "➝ Arrastra desde donde sale hasta donde apunta.",
            Herramienta.Recuadro => "▭ Arrastra para encerrar algo.",
            Herramienta.Resaltador => "🖍 Pasa por encima del texto. Junto a la regla sale recto.",
            Herramienta.Texto => "T Toca donde quieres escribir. Enter = listo.",
            Herramienta.Medir => "📐 Arrastra de un punto a otro: queda la distancia en píxeles y centímetros.",
            Herramienta.Recortar => "✂ Arrastra para quedarte solo con ese pedazo (se puede deshacer).",
            _ => "",
        };
    }

    void ElegirColor(Color c)
    {
        _color = c;
        foreach (var m in _botonesColor) m.BorderBrush = (Color)m.Tag == c ? (Brush)FindResource("Azul") : Brushes.LightGray;
    }

    // ===================== REGLA =====================
    void ArmarRegla()
    {
        _regla.Height = ReglaAlto;
        _regla.Background = new SolidColorBrush(Color.FromArgb(215, 232, 240, 247));
        _regla.Cursor = Cursors.SizeAll;
        _regla.RenderTransform = _giro;
        _regla.ToolTip = "Arrastra para mover · Rueda del ratón = girar (Shift = 15°) · Traza junto al borde para líneas rectas";
        _capaRegla.Children.Add(_regla);
        _regla.MouseLeftButtonDown += (_, e) => { _arrastreRegla = e.GetPosition(_capaRegla); _regla.CaptureMouse(); e.Handled = true; };
        _regla.MouseMove += (_, e) =>
        {
            if (_arrastreRegla is not Point antes) return;
            var p = e.GetPosition(_capaRegla);
            _reglaOrigen += p - antes; _arrastreRegla = p;
            ColocarRegla();
        };
        _regla.MouseLeftButtonUp += (_, _) => { _arrastreRegla = null; _regla.ReleaseMouseCapture(); };
        _regla.MouseWheel += (_, e) =>
        {
            double paso = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 15 : 1;
            GirarRegla(e.Delta > 0 ? -paso : paso);
            e.Handled = true;
        };
    }

    void DibujarMarcasRegla()
    {
        _regla.Children.Clear();
        _regla.Width = _reglaLargo;
        var borde = new Rectangle { Width = _reglaLargo, Height = ReglaAlto, Stroke = (Brush)FindResource("Azul"), StrokeThickness = 1.5 };
        _regla.Children.Add(borde);
        double pxCm = _ppp / Geometria.CmPorPulgada; // píxeles de la imagen por centímetro de la pantalla
        var tinta = (Brush)FindResource("Azul");
        int mm = 0;
        for (double x = 0; x <= _reglaLargo; x += pxCm / 10, mm++)
        {
            bool cm = mm % 10 == 0, medio = mm % 5 == 0;
            double largo = cm ? 26 : medio ? 17 : 10;
            if (!cm && pxCm / 10 < 3) continue; // en pantallas chicas no se dibujan los milímetros
            _regla.Children.Add(new Line { X1 = x, X2 = x, Y1 = 0, Y2 = largo, Stroke = tinta, StrokeThickness = cm ? 1.6 : 1 });
            _regla.Children.Add(new Line { X1 = x, X2 = x, Y1 = ReglaAlto, Y2 = ReglaAlto - largo * 0.6, Stroke = tinta, StrokeThickness = cm ? 1.4 : 0.8 });
            if (cm && mm > 0)
            {
                var n = new TextBlock { Text = (mm / 10).ToString(), FontSize = 12, Foreground = tinta };
                Canvas.SetLeft(n, x + 2); Canvas.SetTop(n, 26);
                _regla.Children.Add(n);
            }
        }
        var centro = new Border { Background = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)), CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 1, 8, 1), Child = _anguloTexto, BorderBrush = (Brush)FindResource("Verde"), BorderThickness = new Thickness(1.5) };
        centro.Loaded += (_, _) => { Canvas.SetLeft(centro, (_reglaLargo - centro.ActualWidth) / 2); Canvas.SetTop(centro, (ReglaAlto - centro.ActualHeight) / 2 + 6); };
        _regla.Children.Add(centro);
        var cmTexto = new TextBlock { Text = "cm", FontSize = 11, Foreground = tinta };
        Canvas.SetLeft(cmTexto, 4); Canvas.SetTop(cmTexto, 28);
        _regla.Children.Add(cmTexto);
    }

    void MostrarRegla(bool si)
    {
        if (_botonRegla != null) _botonRegla.IsChecked = si;
        _capaRegla.Visibility = si ? Visibility.Visible : Visibility.Collapsed;
        if (si && _regla.Children.Count == 0)
        {
            _reglaLargo = Math.Clamp(Math.Max(_hoja.Width, _hoja.Height) * 0.75, 400, 3200);
            DibujarMarcasRegla();
            _reglaOrigen = new Point(Math.Max(10, (_hoja.Width - _reglaLargo) / 2), Math.Max(10, _hoja.Height * 0.55));
            _reglaAngulo = 0;
            ColocarRegla();
        }
    }

    void ColocarRegla()
    {
        Canvas.SetLeft(_regla, _reglaOrigen.X); Canvas.SetTop(_regla, _reglaOrigen.Y);
        _giro.Angle = _reglaAngulo;
        double a = Math.Round(_reglaAngulo, 1);
        _anguloTexto.Text = $"{(a == -0 ? 0 : a):0.#}°";
    }

    /// <summary>Gira alrededor del centro de la regla (no de la punta).</summary>
    void GirarRegla(double grados) => FijarAngulo(_reglaAngulo + grados);

    void FijarAngulo(double grados)
    {
        if (_capaRegla.Visibility != Visibility.Visible) MostrarRegla(true);
        var dAntes = Geometria.Direccion(_reglaAngulo); var nAntes = new Punto(-dAntes.Y, dAntes.X);
        var centro = new Punto(_reglaOrigen.X, _reglaOrigen.Y) + dAntes * (_reglaLargo / 2) + nAntes * (ReglaAlto / 2);
        _reglaAngulo = Geometria.ImanAngulo(grados, 1.5);
        var d = Geometria.Direccion(_reglaAngulo); var n = new Punto(-d.Y, d.X);
        var o = centro - d * (_reglaLargo / 2) - n * (ReglaAlto / 2);
        _reglaOrigen = new Point(o.X, o.Y);
        ColocarRegla();
    }

    /// <summary>Los dos bordes de la regla (el de arriba y el de abajo) donde se puede trazar.</summary>
    IEnumerable<Punto> BordesRegla()
    {
        var o = new Punto(_reglaOrigen.X, _reglaOrigen.Y);
        var d = Geometria.Direccion(_reglaAngulo);
        yield return o;
        yield return o + new Punto(-d.Y, d.X) * ReglaAlto;
    }

    (Punto, double)? BordeCercano(Punto p)
    {
        if (_capaRegla.Visibility != Visibility.Visible) return null;
        double imán = 26 / Math.Max(0.2, _zoom.ScaleX);
        foreach (var b in BordesRegla())
        {
            if (Geometria.DistanciaARecta(p, b, _reglaAngulo) > imán) continue;
            // y que esté a lo largo de la regla, no lejos de sus puntas
            var d = Geometria.Direccion(_reglaAngulo);
            double t = (p.X - b.X) * d.X + (p.Y - b.Y) * d.Y;
            if (t >= -imán && t <= _reglaLargo + imán) return (b, _reglaAngulo);
        }
        return null;
    }

    // ===================== DIBUJAR =====================
    Brush Pincel(byte alfa = 255) => new SolidColorBrush(Color.FromArgb(alfa, _color.R, _color.G, _color.B));

    void Lienzo_Abajo(object s, MouseButtonEventArgs e)
    {
        var p = e.GetPosition(_dibujos);
        if (_herramienta == Herramienta.Texto) { EmpezarTexto(p); e.Handled = true; return; }
        _inicio = p; _puntos.Clear(); _puntos.Add(new Punto(p.X, p.Y));
        _bordePegado = _herramienta is Herramienta.Pluma or Herramienta.Resaltador or Herramienta.Linea or Herramienta.Medir
            ? BordeCercano(new Punto(p.X, p.Y)) : null;
        _dibujos.CaptureMouse();
        _actual = _herramienta switch
        {
            Herramienta.Pluma when _bordePegado == null => new Polyline { Stroke = Pincel(), StrokeThickness = _grosor, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round },
            Herramienta.Resaltador when _bordePegado == null => new Polyline { Stroke = Pincel(110), StrokeThickness = _grosor * 4, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round },
            Herramienta.Recuadro => new Rectangle { Stroke = Pincel(), StrokeThickness = _grosor, RadiusX = 3, RadiusY = 3 },
            Herramienta.Recortar => new Rectangle { Stroke = Brushes.White, StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 4, 3 }, Fill = new SolidColorBrush(Color.FromArgb(40, 46, 204, 113)) },
            Herramienta.Flecha => new Path { Stroke = Pincel(), Fill = Pincel(), StrokeThickness = _grosor, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round },
            _ => new Line
            {
                Stroke = _herramienta == Herramienta.Resaltador ? Pincel(110) : _herramienta == Herramienta.Medir ? (Brush)FindResource("Azul") : Pincel(),
                StrokeThickness = _herramienta == Herramienta.Resaltador ? _grosor * 4 : _herramienta == Herramienta.Medir ? 2.5 : _grosor,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            },
        };
        (_herramienta == Herramienta.Recortar ? _temporal : _dibujos).Children.Add(_actual);
        Lienzo_Mover(s, e);
    }

    void Lienzo_Mover(object s, MouseEventArgs e)
    {
        if (_inicio is not Point a || _actual == null) return;
        var b = e.GetPosition(_dibujos);
        var pa = new Punto(a.X, a.Y); var pb = new Punto(b.X, b.Y);
        _puntos.Add(pb);
        switch (_actual)
        {
            case Polyline pl:
                pl.Points.Add(b);
                break;
            case Line ln:
                Punto x1 = pa, x2 = pb;
                if (_bordePegado is { } bp)
                {
                    var r = Geometria.PegarARegla(_puntos, bp.origen, bp.angulo, double.MaxValue);
                    if (r != null) { x1 = r.Value.a; x2 = r.Value.b; }
                }
                else if (_herramienta is Herramienta.Linea or Herramienta.Medir && (Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                    x2 = Geometria.AjustarAPasos(pa, pb);
                ln.X1 = x1.X; ln.Y1 = x1.Y; ln.X2 = x2.X; ln.Y2 = x2.Y;
                MostrarMedidaViva(x1, x2);
                break;
            case Rectangle rc:
                var rect = new Rect(a, b);
                Canvas.SetLeft(rc, rect.X); Canvas.SetTop(rc, rect.Y); rc.Width = rect.Width; rc.Height = rect.Height;
                break;
            case Path ph:
                var fin = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? Geometria.AjustarAPasos(pa, pb) : pb;
                ph.Data = GeometriaFlecha(pa, fin);
                break;
        }
    }

    void Lienzo_Arriba(object s, MouseButtonEventArgs e)
    {
        if (_inicio is not Point a || _actual == null) return;
        _dibujos.ReleaseMouseCapture();
        var b = e.GetPosition(_dibujos);
        _inicio = null;
        QuitarMedidaViva();
        UIElement elemento = _actual; _actual = null;
        var pa = new Punto(a.X, a.Y); var pb = new Punto(b.X, b.Y);

        if (_herramienta == Herramienta.Recortar)
        {
            _temporal.Children.Remove(elemento);
            var r = Geometria.Recuadro(pa, pb, _hoja.Width, _hoja.Height, 8);
            if (r != null) AplicarRecorte(r.Value);
            return;
        }
        // un clic sin mover no deja nada
        if (Geometria.Distancia(pa, pb) < 3 && elemento is not Polyline) { _dibujos.Children.Remove(elemento); return; }

        if (_herramienta == Herramienta.Medir && elemento is Line ln)
        {
            _dibujos.Children.Remove(elemento);
            elemento = ArmarMedida(new Punto(ln.X1, ln.Y1), new Punto(ln.X2, ln.Y2));
            _dibujos.Children.Add(elemento);
        }
        _pila.Agregar(new Accion(elemento));
    }

    static Geometry GeometriaFlecha(Punto a, Punto b)
    {
        double largo = Math.Max(14, Geometria.Distancia(a, b) * 0.12);
        var (i, d) = Geometria.PuntasFlecha(a, b, Math.Min(largo, 40));
        var g = new PathGeometry();
        var linea = new PathFigure { StartPoint = new Point(a.X, a.Y), IsClosed = false, IsFilled = false };
        linea.Segments.Add(new LineSegment(new Point(b.X, b.Y), true));
        var punta = new PathFigure { StartPoint = new Point(b.X, b.Y), IsClosed = true, IsFilled = true };
        punta.Segments.Add(new LineSegment(new Point(i.X, i.Y), true));
        punta.Segments.Add(new LineSegment(new Point(d.X, d.Y), true));
        g.Figures.Add(linea); g.Figures.Add(punta);
        return g;
    }

    /// <summary>📐 La medida queda dibujada: línea con topes y la distancia en px y cm.</summary>
    UIElement ArmarMedida(Punto a, Punto b)
    {
        var c = new Canvas();
        var tinta = (Brush)FindResource("Azul");
        c.Children.Add(new Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = tinta, StrokeThickness = 2.5 });
        var d = b - a; double l = Math.Max(0.001, d.Largo); var n = new Punto(-d.Y / l, d.X / l) * 9;
        foreach (var p in new[] { a, b })
            c.Children.Add(new Line { X1 = p.X - n.X, Y1 = p.Y - n.Y, X2 = p.X + n.X, Y2 = p.Y + n.Y, Stroke = tinta, StrokeThickness = 2.5 });
        var etiqueta = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(240, 255, 255, 255)), BorderBrush = tinta, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6, 1, 6, 1), Child = new TextBlock { Text = Geometria.TextoMedida(Geometria.Distancia(a, b), _ppp), FontSize = 15, FontWeight = FontWeights.Bold, Foreground = tinta },
        };
        var medio = (a + b) * 0.5;
        etiqueta.Loaded += (_, _) => { Canvas.SetLeft(etiqueta, medio.X - etiqueta.ActualWidth / 2); Canvas.SetTop(etiqueta, medio.Y - etiqueta.ActualHeight - 8); };
        Canvas.SetLeft(etiqueta, medio.X); Canvas.SetTop(etiqueta, medio.Y - 30);
        c.Children.Add(etiqueta);
        return c;
    }

    void MostrarMedidaViva(Punto a, Punto b)
    {
        if (_herramienta is not (Herramienta.Linea or Herramienta.Medir or Herramienta.Pluma or Herramienta.Resaltador)) return;
        if (_medidaViva == null)
        {
            _medidaViva = new TextBlock { FontSize = 15 / Math.Max(0.3, _zoom.ScaleX), FontWeight = FontWeights.Bold, Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromArgb(220, 14, 42, 71)), Padding = new Thickness(6, 2, 6, 2) };
            _temporal.Children.Add(_medidaViva);
        }
        _medidaViva.Text = $"{Geometria.TextoMedida(Geometria.Distancia(a, b), _ppp)} · {Math.Round(Geometria.NormalizarAngulo(-Geometria.Angulo(a, b)), 1)}°";
        Canvas.SetLeft(_medidaViva, b.X + 14); Canvas.SetTop(_medidaViva, b.Y + 14);
    }

    void QuitarMedidaViva()
    {
        if (_medidaViva != null) { _temporal.Children.Remove(_medidaViva); _medidaViva = null; }
    }

    void EmpezarTexto(Point p)
    {
        double tam = _grosor switch { <= 3 => 22, <= 5 => 30, _ => 44 };
        var caja = new TextBox { FontSize = tam, Foreground = Pincel(), Background = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)), BorderBrush = Pincel(), MinWidth = 120, AcceptsReturn = false, FontWeight = FontWeights.Bold };
        Canvas.SetLeft(caja, p.X); Canvas.SetTop(caja, p.Y - tam * 0.7);
        _dibujos.Children.Add(caja);
        bool listo = false;
        void Terminar()
        {
            if (listo) return; listo = true;
            _dibujos.Children.Remove(caja);
            if (string.IsNullOrWhiteSpace(caja.Text)) return;
            var t = new TextBlock { Text = caja.Text, FontSize = tam, FontWeight = FontWeights.Bold, Foreground = caja.Foreground, Background = new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)), Padding = new Thickness(4, 0, 4, 0) };
            Canvas.SetLeft(t, Canvas.GetLeft(caja)); Canvas.SetTop(t, Canvas.GetTop(caja));
            _dibujos.Children.Add(t);
            _pila.Agregar(new Accion(t));
        }
        caja.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { Terminar(); e.Handled = true; } };
        caja.LostKeyboardFocus += (_, _) => Terminar();
        Dispatcher.BeginInvoke(() => caja.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    // ===================== RECORTAR / DESHACER =====================
    void AplicarRecorte((double x, double y, double ancho, double alto) r)
    {
        var plano = Componer(); // la imagen con lo dibujado hasta ahora
        var anteriores = _dibujos.Children.Cast<UIElement>().ToList();
        var baseAntes = _base;
        _dibujos.Children.Clear();
        PonerImagen(CapturaPantalla.Recortar(plano, (int)r.x, (int)r.y, (int)r.ancho, (int)r.alto));
        _pila.Agregar(new Accion(null, baseAntes, anteriores));
        ReubicarRegla();
        Ajustar();
    }

    void ReubicarRegla()
    {
        _regla.Children.Clear();
        if (_capaRegla.Visibility == Visibility.Visible) { _capaRegla.Visibility = Visibility.Collapsed; MostrarRegla(true); }
    }

    void Deshacer()
    {
        var a = _pila.Deshacer();
        if (a == null) return;
        if (a.BaseAnterior != null)
        {
            // deshacer un recorte: vuelve la imagen y los dibujos de antes
                        var actualesBase = _base;
            PonerImagen(a.BaseAnterior);
            _dibujos.Children.Clear();
            foreach (var el in a.ElementosAnteriores!) _dibujos.Children.Add(el);
            // guardar lo necesario para Rehacer: la imagen recortada
            _rehacerRecorte.Push(actualesBase);
            ReubicarRegla(); Ajustar();
        }
        else if (a.Elemento != null) _dibujos.Children.Remove(a.Elemento);
    }

    readonly Stack<BitmapSource> _rehacerRecorte = new();

    void Rehacer()
    {
        var a = _pila.Rehacer();
        if (a == null) return;
        if (a.BaseAnterior != null && _rehacerRecorte.Count > 0)
        {
            _dibujos.Children.Clear();
            PonerImagen(_rehacerRecorte.Pop());
            ReubicarRegla(); Ajustar();
        }
        else if (a.Elemento != null && !_dibujos.Children.Contains(a.Elemento)) _dibujos.Children.Add(a.Elemento);
    }

    void BorrarTodo()
    {
        if (_pila.Elementos.Count == 0) return;
        // borrar dibujos hasta el último recorte (los recortes se deshacen con Deshacer)
        while (_pila.Elementos.Count > 0 && _pila.Elementos[^1].Elemento != null) Deshacer();
    }

    // ===================== ZOOM =====================
    void Zoom(double z)
    {
        z = Math.Clamp(z, 0.05, 8);
        _zoom.ScaleX = _zoom.ScaleY = z;
    }

    void Ajustar()
    {
        UpdateLayout();
        double w = Math.Max(200, _scroll.ActualWidth - 60), h = Math.Max(200, _scroll.ActualHeight - 60);
        Zoom(Math.Min(1.5, Math.Min(w / _hoja.Width, h / _hoja.Height)));
    }

    // ===================== TECLAS =====================
    void Teclas(object s, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox) return;
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        switch (e.Key)
        {
            case Key.Z when ctrl: Deshacer(); e.Handled = true; break;
            case Key.Y when ctrl: Rehacer(); e.Handled = true; break;
            case Key.C when ctrl: Copiar(); e.Handled = true; break;
            case Key.S when ctrl: GuardarComo(); e.Handled = true; break;
            case Key.N when ctrl: NuevoRecorte?.Invoke(); e.Handled = true; break;
            case Key.R when !ctrl: MostrarRegla(_capaRegla.Visibility != Visibility.Visible); e.Handled = true; break;
            case Key.Escape: if (_inicio != null) { _inicio = null; _dibujos.ReleaseMouseCapture(); } e.Handled = true; break;
        }
    }

    // ===================== RESULTADO =====================
    /// <summary>La imagen final (imagen + dibujos, sin la regla), al tamaño real.</summary>
    public BitmapSource Componer()
    {
        var reglaVisible = _capaRegla.Visibility;
        _capaRegla.Visibility = Visibility.Collapsed;
        _temporal.Visibility = Visibility.Collapsed;
        _hoja.UpdateLayout();
        double w = _hoja.Width, h = _hoja.Height;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var vb = new VisualBrush(_hoja) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h), Stretch = Stretch.Fill };
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(vb, null, new Rect(0, 0, w, h));
        }
        var rtb = new RenderTargetBitmap((int)Math.Round(w), (int)Math.Round(h), 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        _capaRegla.Visibility = reglaVisible;
        _temporal.Visibility = Visibility.Visible;
        return rtb;
    }

    /// <summary>Respaldo automático en Imágenes\Recortes JAT (regla fija: nada se pierde).</summary>
    string GuardarRespaldo(BitmapSource img, string sufijo)
    {
        try { return _rutaGuardada = Capturas.Guardar(img, _nombre + " " + sufijo, Capturas.CarpetaRecortes); }
        catch (Exception ex) { Registro.Anotar?.Invoke(ex); return ""; }
    }

    void EnviarWhatsApp()
    {
        var img = Componer();
        var r = Capturas.Enviar(img, _nombre + " marcado", Capturas.CarpetaRecortes);
        _ayuda.Text = r.WhatsAppAbierto
            ? "📸 Listo y copiado. En WhatsApp abre el chat y presiona Ctrl+V."
            : "📸 Listo y copiado. Abre WhatsApp, entra al chat y presiona Ctrl+V.";
    }

    void Copiar()
    {
        var img = Componer();
        var ruta = GuardarRespaldo(img, "marcado");
        Capturas.Copiar(img, ruta);
        _ayuda.Text = "📋 Copiado. Pégalo con Ctrl+V en WhatsApp, Word, correo… (también quedó guardado en Imágenes\\Recortes JAT)";
    }

    void GuardarComo()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Guardar recorte", FileName = $"{_nombre} {DateTime.Now:yyyy-MM-dd HH-mm}.png",
            Filter = "Imagen PNG (*.png)|*.png|Imagen JPG (*.jpg)|*.jpg", InitialDirectory = Capturas.CarpetaRecortes,
        };
        System.IO.Directory.CreateDirectory(Capturas.CarpetaRecortes);
        if (dlg.ShowDialog(this) != true) return;
        var img = Componer();
        BitmapEncoder enc = dlg.FileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ? new JpegBitmapEncoder { QualityLevel = 92 } : new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(img));
        using (var fs = System.IO.File.Create(dlg.FileName)) enc.Save(fs);
        _ayuda.Text = "💾 Guardado: " + dlg.FileName;
    }

    // ===================== SOLO PARA LAS CAPTURAS AUTOMÁTICAS =====================
    /// <summary>Dibuja un ejemplo (regla girada, línea recta, medida, flecha, recuadro y texto) para mostrar cómo se ve.</summary>
    public void DibujarEjemplo()
    {
        double w = _hoja.Width, h = _hoja.Height;
        MostrarRegla(true);
        FijarAngulo(-20);
        _reglaOrigen = new Point(w * 0.12, h * 0.62); ColocarRegla();
        var o = new Punto(_reglaOrigen.X, _reglaOrigen.Y); var d = Geometria.Direccion(_reglaAngulo);
        var ln = new Line { X1 = o.X + d.X * 40, Y1 = o.Y + d.Y * 40, X2 = o.X + d.X * 420, Y2 = o.Y + d.Y * 420, Stroke = Pincel(), StrokeThickness = 5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        _dibujos.Children.Add(ln); _pila.Agregar(new Accion(ln));
        var med = ArmarMedida(new Punto(w * 0.08, h * 0.18), new Punto(w * 0.45, h * 0.18));
        _dibujos.Children.Add(med); _pila.Agregar(new Accion(med));
        var fl = new Path { Stroke = Pincel(), Fill = Pincel(), StrokeThickness = 5, Data = GeometriaFlecha(new Punto(w * 0.78, h * 0.12), new Punto(w * 0.62, h * 0.32)) };
        _dibujos.Children.Add(fl); _pila.Agregar(new Accion(fl));
        var rc = new Rectangle { Stroke = Pincel(), StrokeThickness = 5, Width = w * 0.26, Height = h * 0.2, RadiusX = 3, RadiusY = 3 };
        Canvas.SetLeft(rc, w * 0.6); Canvas.SetTop(rc, h * 0.34);
        _dibujos.Children.Add(rc); _pila.Agregar(new Accion(rc));
        var t = new TextBlock { Text = "Revisar aquí", FontSize = 30, FontWeight = FontWeights.Bold, Foreground = Pincel(), Background = new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)), Padding = new Thickness(4, 0, 4, 0) };
        Canvas.SetLeft(t, w * 0.6); Canvas.SetTop(t, h * 0.56);
        _dibujos.Children.Add(t); _pila.Agregar(new Accion(t));
        ElegirHerramienta(Herramienta.Linea);
    }
}
