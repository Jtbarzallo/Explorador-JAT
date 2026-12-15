using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ExploradorJat.Core;

namespace ExploradorJat;

/// <summary>Ventanita para escribir un nombre (renombrar, nueva carpeta).</summary>
sealed class VentanaTexto : Window
{
    readonly TextBox _caja;
    readonly TextBlock _error;
    readonly Func<string, string?>? _validar;

    VentanaTexto(Window dueno, string titulo, string mensaje, string valor, Func<string, string?>? validar, bool soloNombre)
    {
        Owner = dueno; Title = titulo; _validar = validar;
        SizeToContent = SizeToContent.Height; Width = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        FontSize = dueno.FontSize;
        var sp = new StackPanel { Margin = new Thickness(16) };
        sp.Children.Add(new TextBlock { Text = mensaje, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        _caja = new TextBox { Text = valor };
        sp.Children.Add(_caja);
        _error = new TextBlock { Foreground = (Brush)Application.Current.FindResource("Rojo"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        sp.Children.Add(_error);
        var botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var ok = new Button { Content = "Aceptar", IsDefault = true, Style = (Style)Application.Current.FindResource("BotonVerde"), MinWidth = 100 };
        ok.Click += (_, _) => Aceptar();
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, MinWidth = 100 };
        botones.Children.Add(ok); botones.Children.Add(cancelar);
        sp.Children.Add(botones);
        Content = sp;
        _caja.TextChanged += (_, _) => _error.Text = _validar?.Invoke(_caja.Text) ?? "";
        Loaded += (_, _) =>
        {
            _caja.Focus();
            // al renombrar se marca solo el nombre, no la extensión (como Windows)
            int punto = soloNombre ? valor.LastIndexOf('.') : -1;
            if (punto > 0) _caja.Select(0, punto); else _caja.SelectAll();
        };
    }

    void Aceptar()
    {
        var err = _validar?.Invoke(_caja.Text);
        if (!string.IsNullOrEmpty(err)) { _error.Text = err; return; }
        DialogResult = true;
    }

    public static string? Pedir(Window dueno, string titulo, string mensaje, string valor, bool soloNombre = false)
    {
        var v = new VentanaTexto(dueno, titulo, mensaje, valor, t => OperacionesArchivo.ValidarNombre(t.Trim()), soloNombre);
        return v.ShowDialog() == true ? v._caja.Text.Trim() : null;
    }
}

/// <summary>Vista previa grande (barra espaciadora). Flechas = archivo anterior/siguiente.</summary>
sealed class VentanaPrevia : Window
{
    public VistaPrevia Vista { get; } = new();
    public event Action<int>? Navegar;
    readonly Button _btnModo;
    bool _completa;

    public VentanaPrevia(Window dueno)
    {
        Owner = dueno; Title = "Vista previa — Explorador JAT";
        Width = Math.Min(1100, SystemParameters.WorkArea.Width * 0.8);
        Height = Math.Min(800, SystemParameters.WorkArea.Height * 0.85);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontSize = dueno.FontSize; ShowInTaskbar = false; Background = Brushes.White;
        var dp = new DockPanel();

        var barra = new DockPanel { Background = (Brush)Application.Current.FindResource("Fondo") };
        var cerrar = new Button { Content = "✖ Cerrar (Esc)" };
        cerrar.Click += (_, _) => Close();
        DockPanel.SetDock(cerrar, Dock.Right);
        _btnModo = new Button();
        _btnModo.Click += (_, _) => PantallaCompleta(!_completa);
        DockPanel.SetDock(_btnModo, Dock.Right);
        barra.Children.Add(cerrar); barra.Children.Add(_btnModo);
        barra.Children.Add(new TextBlock
        {
            Text = "Espacio/Esc = cerrar  ·  ↑ ↓ = anterior / siguiente  ·  Enter = abrir  ·  C = 📸 captura para WhatsApp  ·  F11 = pantalla completa",
            Foreground = Brushes.DimGray, Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        });
        DockPanel.SetDock(barra, Dock.Top);
        dp.Children.Add(barra);
        Vista.MostrarBotonGrande = false;
        dp.Children.Add(Vista);
        Content = dp;
        Vista.MouseDoubleClick += (_, _) => PantallaCompleta(!_completa);
        PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.FocusedElement is TextBox && e.Key is not (Key.Escape or Key.F11)) return; // dentro del texto las flechas mueven el texto
            switch (e.Key)
            {
                case Key.Space: case Key.Escape: Close(); e.Handled = true; break;
                case Key.Down: case Key.Right: Navegar?.Invoke(1); e.Handled = true; break;
                case Key.Up: case Key.Left: Navegar?.Invoke(-1); e.Handled = true; break;
                case Key.Enter: Navegar?.Invoke(0); e.Handled = true; break;
                case Key.F11: PantallaCompleta(!_completa); e.Handled = true; break;
                case Key.C when (Keyboard.Modifiers & ModifierKeys.Control) == 0: Vista.CapturarYEnviar(); e.Handled = true; break;
            }
        };
        Closed += (_, _) => Vista.Detener();
        PantallaCompleta(true); // se abre ocupando toda la pantalla
    }

    /// <summary>Pantalla completa (sin bordes, toda la pantalla) o ventana normal.</summary>
    public void PantallaCompleta(bool si)
    {
        _completa = si;
        if (si)
        {
            WindowState = WindowState.Normal; // para que el cambio de estilo se aplique bien
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
            _btnModo.Content = "🗗 Ventana (F11)";
        }
        else
        {
            WindowStyle = WindowStyle.SingleBorderWindow; ResizeMode = ResizeMode.CanResize;
            WindowState = WindowState.Normal;
            _btnModo.Content = "⛶ Pantalla completa (F11)";
        }
    }
}

/// <summary>Acerca de + atajos de teclado (F1).</summary>
sealed class VentanaAcerca : Window
{
    public VentanaAcerca(Window dueno, string configuracion)
    {
        Owner = dueno; Title = "Acerca de Explorador JAT";
        Width = 640; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        FontSize = dueno.FontSize; ShowInTaskbar = false;
        var verde = (Brush)Application.Current.FindResource("Verde");
        var sp = new StackPanel { Margin = new Thickness(20) };
        sp.Children.Add(new TextBlock { Text = "Explorador JAT", FontSize = FontSize * 1.8, FontWeight = FontWeights.Bold, Foreground = (Brush)Application.Current.FindResource("Azul") });
        sp.Children.Add(new TextBlock { Text = $"Versión {Actualizador.VersionActual.ToString(3)} · para Windows 10 y 11", Foreground = Brushes.Gray, Margin = new Thickness(0, 0, 0, 12) });

        sp.Children.Add(new TextBlock { Text = "Atajos de teclado", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) });
        var atajos = new (string, string)[]
        {
            ("Enter / doble clic", "Abrir (un ZIP se abre como carpeta)"),
            ("Retroceso · Alt+←  Alt+→", "Subir · Atrás · Adelante"),
            ("Barra espaciadora", "Vista previa en pantalla completa (F11 = ventana)"),
            ("🔤 Seleccionar texto", "En PDF y fotos: muestra el texto para copiarlo (Ctrl+C)"),
            ("C (en la vista grande)", "📸 Captura para WhatsApp: se copia y se abre WhatsApp, pega con Ctrl+V"),
            ("Tab", "Cambiar de panel (izquierdo / derecho)"),
            ("F5 · F6", "Copiar · Mover al otro panel"),
            ("Ctrl+C · Ctrl+X · Ctrl+V", "Copiar · Cortar · Pegar"),
            ("F2 · Ctrl+M", "Renombrar uno · Renombrar varios"),
            ("Ctrl+E", "📡 Enviar al celular u otra PC (JAT Drop)"),
            ("Ctrl+Shift+X", "✂ Recortar la pantalla con regla (líneas rectas y medidas)"),
            ("Supr", "Mandar a la Papelera"),
            ("Ctrl+Z", "Deshacer lo último"),
            ("Ctrl+Shift+N · F7", "Nueva carpeta"),
            ("Ctrl+T · Ctrl+W · Ctrl+Tab", "Nueva pestaña · Cerrar · Siguiente"),
            ("Ctrl+F (o F3) y Enter", "🔍 Buscar archivo en esta carpeta y sus subcarpetas"),
            ("Ctrl+L · Ctrl+R", "Escribir ruta · Actualizar"),
            ("Ctrl + rueda o Ctrl + / −", "Letra más grande o más pequeña"),
        };
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < atajos.Length; i++)
        {
            g.RowDefinitions.Add(new RowDefinition());
            var a = new TextBlock { Text = atajos[i].Item1, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 16, 2) };
            var b = new TextBlock { Text = atajos[i].Item2, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) };
            Grid.SetRow(a, i); Grid.SetRow(b, i); Grid.SetColumn(b, 1);
            g.Children.Add(a); g.Children.Add(b);
        }
        sp.Children.Add(g);
        sp.Children.Add(new TextBlock
        {
            Text = "Tu configuración se guarda también como respaldo en:\n" + configuracion,
            Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), FontSize = FontSize * 0.85,
        });

        // Firma JanOceans
        var firma = new StackPanel { Margin = new Thickness(0, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        firma.Children.Add(new TextBlock { Text = "〰〰〰", Foreground = verde, FontSize = FontSize * 1.4, HorizontalAlignment = HorizontalAlignment.Center });
        var marca = new TextBlock { FontSize = FontSize * 1.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center };
        marca.Inlines.Add(new Run("Jan") { Foreground = verde });
        marca.Inlines.Add(new Run("Oceans") { Foreground = (Brush)Application.Current.FindResource("Azul") });
        firma.Children.Add(marca);
        firma.Children.Add(new TextBlock { Text = "JAT – Jorge Andrés Toledo · Cuenca, Ecuador · diciembre 2026", Foreground = Brushes.Gray, HorizontalAlignment = HorizontalAlignment.Center });
        sp.Children.Add(firma);

        var cerrar = new Button { Content = "Cerrar", IsCancel = true, IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 100, Margin = new Thickness(0, 14, 0, 0) };
        sp.Children.Add(cerrar);
        Content = sp;
    }
}
