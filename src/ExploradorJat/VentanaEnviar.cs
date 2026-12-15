using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using JatDrop.Core;

namespace ExploradorJat;

/// <summary>
/// "📡 Enviar a…": manda lo elegido al celular u otra PC con JAT Drop (mismo WiFi).
/// Explorador JAT solo envía; para recibir se usa el programa JAT Drop.
/// </summary>
sealed class VentanaEnviar : Window
{
    readonly List<string> _rutas;
    readonly Descubridor _desc;
    readonly WrapPanel _equipos = new();
    readonly TextBlock _estado, _vacio;
    readonly ProgressBar _barra;
    readonly Button _cancelar;
    readonly DispatcherTimer _reloj;
    CancellationTokenSource? _envio;
    string _firma = "";

    public VentanaEnviar(Window dueno, List<string> rutas)
    {
        Owner = dueno; _rutas = rutas;
        Title = "Enviar con JAT Drop — Explorador JAT";
        Width = 760; Height = 520; MinWidth = 520; MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; FontSize = dueno.FontSize; ShowInTaskbar = false;
        Background = (Brush)Application.Current.FindResource("Fondo");

        var lista = Emisor.Preparar(rutas);
        var raiz = new DockPanel { Margin = new Thickness(16) };
        var cab = new TextBlock { FontSize = FontSize * 1.25, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
        cab.Text = $"📡 ¿A quién envías {(lista.Count == 1 ? "\"" + Path.GetFileName(lista[0].RutaLocal) + "\"" : lista.Count + " archivos")} ({JatDrop.Core.Formato.Tamano(lista.Sum(x => x.Tamano))})?";
        DockPanel.SetDock(cab, Dock.Top); raiz.Children.Add(cab);
        var sub = new TextBlock { Text = "Toca un equipo. Tiene que tener JAT Drop abierto y estar en el mismo WiFi.", Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(sub, Dock.Top); raiz.Children.Add(sub);

        var abajo = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        _barra = new ProgressBar { Height = 14, Visibility = Visibility.Collapsed, Foreground = (Brush)Application.Current.FindResource("Verde") };
        _estado = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        var botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        var buscar = new Button { Content = "🔍 Buscar" };
        buscar.Click += (_, _) => { _desc.Buscar(); _estado.Text = "🔍 Buscando…"; };
        var porIp = new Button { Content = "➕ Por IP" };
        porIp.Click += (_, _) => PorIp();
        _cancelar = new Button { Content = "✖ Cancelar envío", Visibility = Visibility.Collapsed };
        _cancelar.Click += (_, _) => _envio?.Cancel();
        var cerrar = new Button { Content = "Cerrar", IsCancel = true, MinWidth = 100 };
        botones.Children.Add(buscar); botones.Children.Add(porIp); botones.Children.Add(_cancelar); botones.Children.Add(cerrar);
        abajo.Children.Add(_barra); abajo.Children.Add(_estado); abajo.Children.Add(botones);
        DockPanel.SetDock(abajo, Dock.Bottom); raiz.Children.Add(abajo);

        var zona = new Grid();
        zona.Children.Add(new ScrollViewer { Content = _equipos, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _vacio = new TextBlock
        {
            Text = "🔍 Buscando equipos…\n\nAbre JAT Drop en el celular o en la otra PC.\n¿No tienes JAT Drop? Bájalo de github.com/Jtbarzallo/JAT-Drop",
            TextAlignment = TextAlignment.Center, Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        zona.Children.Add(_vacio);
        raiz.Children.Add(zona);
        Content = raiz;

        // Puerto propio: así funciona aunque JAT Drop esté abierto en esta misma PC
        _desc = new Descubridor(new Identidad("explorador-" + Environment.MachineName, "Explorador JAT", "pc", 0, false), anunciar: false, puertoPropio: true);
        _desc.Cambio += () => Dispatcher.BeginInvoke(Pintar);
        _desc.Iniciar();
        _reloj = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _reloj.Tick += (_, _) => Pintar();
        _reloj.Start();
        Closing += (_, e) =>
        {
            if (_envio != null && MessageBox.Show(this, "Hay un envío en curso. ¿Cancelarlo?", "JAT Drop", MessageBoxButton.YesNo) != MessageBoxResult.Yes) { e.Cancel = true; return; }
            _envio?.Cancel();
        };
        Closed += (_, _) => { _reloj.Stop(); _desc.Dispose(); };
        Pintar();
    }

    readonly List<Dispositivo> _manuales = new();

    void Pintar()
    {
        var lista = _desc.Dispositivos.Concat(_manuales.Where(m => _desc.Dispositivos.All(d => d.Ip != m.Ip))).ToList();
        string firma = string.Join("|", lista.Select(d => d.Id + d.Ip + d.Nombre));
        if (firma == _firma) return;
        _firma = firma;
        _equipos.Children.Clear();
        foreach (var d in lista) _equipos.Children.Add(Tarjeta(d));
        _vacio.Visibility = lista.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    UIElement Tarjeta(Dispositivo d)
    {
        var b = new Border
        {
            Width = 210, Margin = new Thickness(6), Padding = new Thickness(12), CornerRadius = new CornerRadius(12), Cursor = Cursors.Hand,
            Background = Brushes.White, BorderBrush = (Brush)Application.Current.FindResource("Borde"), BorderThickness = new Thickness(2),
        };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = d.Icono, FontSize = 40, HorizontalAlignment = HorizontalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = d.Nombre, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        sp.Children.Add(new TextBlock { Text = (d.Equipo == "celular" ? "Celular" : "Computadora") + " · " + d.Ip, Foreground = Brushes.DimGray, HorizontalAlignment = HorizontalAlignment.Center });
        b.Child = sp;
        b.MouseEnter += (_, _) => b.BorderBrush = (Brush)Application.Current.FindResource("Verde");
        b.MouseLeave += (_, _) => b.BorderBrush = (Brush)Application.Current.FindResource("Borde");
        b.MouseLeftButtonUp += async (_, _) => await Enviar(d);
        return b;
    }

    void PorIp()
    {
        var w = new Window { Owner = this, Title = "Equipo por IP", Width = 460, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, FontSize = FontSize, ShowInTaskbar = false };
        var sp = new StackPanel { Margin = new Thickness(14) };
        sp.Children.Add(new TextBlock { Text = "Escribe la IP que muestra JAT Drop en el otro equipo:", TextWrapping = TextWrapping.Wrap });
        var caja = new TextBox { Text = "192.168." };
        sp.Children.Add(caja);
        var ok = new Button { Content = "Agregar", IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 100, Margin = new Thickness(0, 10, 0, 0) };
        ok.Click += (_, _) => w.DialogResult = true;
        sp.Children.Add(ok);
        w.Content = sp;
        w.Loaded += (_, _) => { caja.Focus(); caja.CaretIndex = caja.Text.Length; };
        if (w.ShowDialog() != true) return;
        if (!System.Net.IPAddress.TryParse(caja.Text.Trim(), out var ip)) { _estado.Text = "⚠ Esa IP no es válida."; return; }
        _manuales.Add(new Dispositivo("manual-" + ip, "Equipo " + ip, "pc", ip.ToString(), Protocolo.PuertoEnvio, true, DateTime.UtcNow));
        _firma = ""; Pintar();
    }

    async Task Enviar(Dispositivo d)
    {
        if (_envio != null) return;
        var lista = await Task.Run(() => Emisor.Preparar(_rutas));
        if (lista.Count == 0) { _estado.Text = "⚠ No hay archivos para enviar (las carpetas vacías no se envían)."; return; }
        _envio = new CancellationTokenSource();
        _barra.Visibility = _cancelar.Visibility = Visibility.Visible; _barra.Value = 0;
        _estado.Text = $"Conectando con {d.Nombre}…";
        var prog = new Progress<Avance>(a =>
        {
            _barra.Value = a.Porcentaje;
            _estado.Text = $"Enviando a {d.Nombre}: {Math.Min(a.Indice + 1, a.Cantidad)} de {a.Cantidad} · {Path.GetFileName(a.Archivo)} · {JatDrop.Core.Formato.Velocidad(a.BytesPorSegundo)}";
        });
        var yo = new Identidad("explorador-" + Environment.MachineName, "Explorador JAT (" + Environment.MachineName + ")", "pc", 0, false);
        var r = await Emisor.Enviar(d.Ip, d.Puerto, yo, lista, prog, _envio.Token,
            () => Dispatcher.BeginInvoke(() => _estado.Text = $"⏳ Esperando que acepten en {d.Nombre}…"));
        _envio = null;
        _cancelar.Visibility = Visibility.Collapsed;
        _barra.Visibility = r.Ok ? Visibility.Visible : Visibility.Collapsed;
        _estado.Text = (r.Ok ? "✔ " : r.Cancelado ? "✖ " : "⚠ ") + r.Mensaje + (r.Ok ? $" a {d.Nombre} ({JatDrop.Core.Formato.Tamano(r.Bytes)} en {r.Duracion.TotalSeconds:0.#} s)" : "");
    }
}
