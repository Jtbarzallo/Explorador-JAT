using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ExploradorJat;
using ExploradorJat.Recortes;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace RecortesJat;

/// <summary>
/// Recortes JAT: vive junto al reloj. Ctrl+Alt+X (o doble clic en el icono) = recortar cualquier parte de la pantalla
/// y marcarla con regla, líneas rectas, medidas, flechas y texto.
/// </summary>
public partial class App : Application
{
    const string NombreMutex = "RecortesJAT-JanOceans";
    const string NombreAviso = "RecortesJAT-JanOceans-recortar";
    const string ClaveInicio = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const int WM_HOTKEY = 0x0312, ID_TECLA = 0x4A41;

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

    public static string CarpetaDocumentos => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Recortes JAT");
    static string CarpetaDatos => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Recortes JAT");

    Mutex? _mutex;
    EventWaitHandle? _aviso;
    Forms.NotifyIcon? _icono;
    HwndSource? _ventanaOculta;
    bool _teclaLista;
    ActualizadorEstado? _nueva;

    sealed class ActualizadorEstado { public required Actualizador.Nueva Nueva { get; init; } }

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, a) =>
        {
            Anotar(a.Exception);
            MessageBox.Show("Algo salió mal, pero Recortes JAT sigue funcionando.\n\n" + a.Exception.Message +
                            "\n\nSe anotó el detalle en Documentos\\Recortes JAT\\errores.log", "Recortes JAT", MessageBoxButton.OK, MessageBoxImage.Warning);
            a.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Anotar(a.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, a) => { Anotar(a.Exception); a.SetObserved(); };
        Registro.Anotar = Anotar;
        Actualizador.NombreExe = "RecortesJAT";
        Actualizador.LimpiarRestos();
        base.OnStartup(e);

        // Modo oculto para sacar las imágenes en GitHub: --capturas <carpeta salida>
        if (e.Args.Length >= 2 && e.Args[0] == "--capturas") { _ = SacarCapturas(e.Args[1]); return; }

        bool oculto = e.Args.Contains("--oculto");
        // Si ya está abierto, solo le pide que recorte y se cierra
        _mutex = new Mutex(true, NombreMutex, out bool soyPrimero);
        if (!soyPrimero)
        {
            try { if (!oculto && EventWaitHandle.TryOpenExisting(NombreAviso, out var ya)) ya.Set(); } catch { }
            Shutdown();
            return;
        }
        _aviso = new EventWaitHandle(false, EventResetMode.AutoReset, NombreAviso);
        var hilo = new Thread(() =>
        {
            while (true)
            {
                try { _aviso.WaitOne(); } catch { return; }
                Dispatcher.BeginInvoke(() => _ = Recortador.RecortarPantalla());
            }
        }) { IsBackground = true, Name = "Aviso Recortes JAT" };
        hilo.Start();

        CrearIcono();
        RegistrarTecla();
        PrimeraVez();
        if (!oculto) Dispatcher.BeginInvoke(() => _ = Recortador.RecortarPantalla(), DispatcherPriority.ApplicationIdle);
        // buscar versión nueva sin molestar
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(25) };
        t.Tick += async (_, _) => { t.Stop(); await BuscarActualizacion(false); };
        t.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { if (_ventanaOculta != null) UnregisterHotKey(_ventanaOculta.Handle, ID_TECLA); } catch { }
        if (_icono != null) { _icono.Visible = false; _icono.Dispose(); }
        base.OnExit(e);
    }

    // ===================== ICONO JUNTO AL RELOJ =====================
    void CrearIcono()
    {
        System.Drawing.Icon ico;
        try { ico = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application; }
        catch { ico = System.Drawing.SystemIcons.Application; }
        _icono = new Forms.NotifyIcon { Icon = ico, Text = "Recortes JAT — Ctrl+Alt+X para recortar", Visible = true };
        var menu = new Forms.ContextMenuStrip { Font = new System.Drawing.Font("Segoe UI", 11f) };
        menu.Items.Add("✂ Recortar ahora   (Ctrl+Alt+X)", null, (_, _) => _ = Recortador.RecortarPantalla());
        menu.Items.Add("📂 Abrir la carpeta de recortes", null, (_, _) => AbrirCarpeta());
        var inicio = new Forms.ToolStripMenuItem("✔ Abrir junto con Windows") { Checked = IniciaConWindows(), CheckOnClick = true };
        inicio.CheckedChanged += (_, _) => IniciarConWindows(inicio.Checked);
        menu.Items.Add(inicio);
        menu.Items.Add("🔄 Buscar versión nueva", null, async (_, _) => await BuscarActualizacion(true));
        menu.Items.Add("ℹ Cómo se usa", null, (_, _) => new VentanaAyudaRecortes().Show());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("✖ Cerrar Recortes JAT", null, (_, _) => Shutdown());
        _icono.ContextMenuStrip = menu;
        _icono.MouseClick += (_, a) => { if (a.Button == Forms.MouseButtons.Left) _ = Recortador.RecortarPantalla(); };
        _icono.BalloonTipClicked += async (_, _) =>
        {
            if (_nueva != null) await Instalar(_nueva.Nueva);
        };
    }

    void Globo(string titulo, string texto)
    {
        if (_icono == null) return;
        _icono.BalloonTipTitle = titulo; _icono.BalloonTipText = texto;
        _icono.ShowBalloonTip(6000);
    }

    // ===================== TECLA CTRL+ALT+X =====================
    void RegistrarTecla()
    {
        _ventanaOculta = new HwndSource(new HwndSourceParameters("RecortesJAT-tecla") { Width = 0, Height = 0, WindowStyle = 0 });
        _ventanaOculta.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool manejado) =>
        {
            if (msg == WM_HOTKEY && w.ToInt32() == ID_TECLA) { _ = Recortador.RecortarPantalla(); manejado = true; }
            return IntPtr.Zero;
        });
        _teclaLista = RegisterHotKey(_ventanaOculta.Handle, ID_TECLA, 0x0001 | 0x0002 | 0x4000, 0x58); // Alt + Ctrl + X, sin repetir
    }

    // ===================== PRIMERA VEZ, INICIO CON WINDOWS =====================
    void PrimeraVez()
    {
        string marca = Path.Combine(CarpetaDatos, "ajustes.json");
        string respaldo = Path.Combine(CarpetaDocumentos, "respaldo_ajustes.json");
        if (File.Exists(marca) || File.Exists(respaldo)) return;
        try
        {
            IniciarConWindows(true); // para que Ctrl+Alt+X funcione siempre
            var json = JsonSerializer.Serialize(new { instalado = DateTime.Now, version = Actualizador.VersionActual.ToString(3) });
            Directory.CreateDirectory(CarpetaDatos); File.WriteAllText(marca, json);
            Directory.CreateDirectory(CarpetaDocumentos); File.WriteAllText(respaldo, json); // regla fija: siempre con respaldo
        }
        catch (Exception ex) { Anotar(ex); }
        Globo("Recortes JAT está aquí, junto al reloj ✂",
              _teclaLista ? "Presiona Ctrl+Alt+X en cualquier momento para recortar la pantalla." : "Haz clic en este icono para recortar la pantalla.");
    }

    static bool IniciaConWindows()
    {
        try { using var k = Registry.CurrentUser.OpenSubKey(ClaveInicio); return k?.GetValue("RecortesJAT") != null; }
        catch { return false; }
    }

    static void IniciarConWindows(bool si)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(ClaveInicio, true) ?? Registry.CurrentUser.CreateSubKey(ClaveInicio);
            if (si) k.SetValue("RecortesJAT", $"\"{Environment.ProcessPath}\" --oculto");
            else k.DeleteValue("RecortesJAT", false);
        }
        catch (Exception ex) { Anotar(ex); }
    }

    static void AbrirCarpeta()
    {
        Directory.CreateDirectory(Capturas.CarpetaRecortes);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Capturas.CarpetaRecortes}\"") { UseShellExecute = true });
    }

    // ===================== ACTUALIZACIONES =====================
    async Task BuscarActualizacion(bool avisarSiNoHay)
    {
        try
        {
            var n = await Actualizador.Buscar();
            if (n == null) { if (avisarSiNoHay) Globo("Recortes JAT", $"Ya tienes la última versión ({Actualizador.VersionActual.ToString(3)})."); return; }
            _nueva = new ActualizadorEstado { Nueva = n };
            if (avisarSiNoHay)
            {
                if (MessageBox.Show($"Hay una versión nueva: {n.Version.ToString(3)}\n\n¿Actualizar ahora? Tarda menos de un minuto.", "Recortes JAT",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) await Instalar(n);
            }
            else Globo("Recortes JAT: versión nueva " + n.Version.ToString(3), "Haz clic aquí para actualizar.");
        }
        catch (Exception ex) { if (avisarSiNoHay) Globo("Recortes JAT", "No se pudo revisar (¿sin internet?)."); Anotar(ex); }
    }

    async Task Instalar(Actualizador.Nueva n)
    {
        Globo("Recortes JAT", "Descargando la versión nueva…");
        if (await Actualizador.Instalar(n, null)) Shutdown();
        else MessageBox.Show("No se pudo actualizar. Puedes bajarlo de:\n" + Actualizador.PaginaDescargas, "Recortes JAT");
    }

    // ===================== ERRORES =====================
    public static void Anotar(Exception? ex)
    {
        if (ex == null) return;
        try
        {
            Directory.CreateDirectory(CarpetaDocumentos);
            File.AppendAllText(Path.Combine(CarpetaDocumentos, "errores.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] v{Actualizador.VersionActual} {ex}\n\n");
        }
        catch { }
    }

    // ===================== IMÁGENES AUTOMÁTICAS (solo en GitHub) =====================
    async Task SacarCapturas(string salida)
    {
        try
        {
            Directory.CreateDirectory(salida);
            Capturas.NoAbrirWhatsApp = true;
            var ejemplo = Ejemplo();
            var ed = Recortador.AbrirEditor(ejemplo, 96, "Recorte");
            ed.WindowState = WindowState.Normal; ed.Left = 0; ed.Top = 0; ed.Width = 1366; ed.Height = 820;
            await Task.Delay(2500);
            ed.DibujarEjemplo();
            await Task.Delay(1500);
            Recortador.GuardarVentana(ed, Path.Combine(salida, "r1_editor.png"));
            var final = ed.Componer();
            Capturas.Enviar(final, "prueba", Capturas.CarpetaRecortes); // prueba real: guarda y copia
            Recortador.GuardarPng(final, Path.Combine(salida, "r3_resultado.png"));
            ed.Close();

            var foto = CapturaPantalla.Tomar();
            var sel = new VentanaSeleccion(foto);
            sel.Show();
            await Task.Delay(1000);
            sel.MostrarEjemplo();
            await Task.Delay(800);
            Recortador.GuardarVentana(sel, Path.Combine(salida, "r2_seleccion.png"));
            sel.Close();

            var ay = new VentanaAyudaRecortes { WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0 };
            ay.Show();
            await Task.Delay(1200);
            Recortador.GuardarVentana(ay, Path.Combine(salida, "r4_ayuda.png"));
            ay.Close();
            File.WriteAllText(Path.Combine(salida, "listo.txt"), "OK");
        }
        catch (Exception ex) { Anotar(ex); }
        Shutdown();
    }

    /// <summary>Una "factura" dibujada para las imágenes de ejemplo.</summary>
    static BitmapSource Ejemplo()
    {
        var hoja = new Border { Width = 1000, Height = 620, Background = Brushes.White, Padding = new Thickness(40) };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Tecnodigi CIA Ltda", FontSize = 34, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(14, 42, 71)) });
        sp.Children.Add(new TextBlock { Text = "Plano de la bodega · medidas aproximadas", FontSize = 20, Foreground = Brushes.Gray, Margin = new Thickness(0, 0, 0, 20) });
        var g = new Grid { Height = 380 };
        for (int i = 0; i < 4; i++) g.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < 3; i++) g.RowDefinitions.Add(new RowDefinition());
        string[] cajas = { "Parlantes", "Guitarras rojas", "Guitarras negras", "Cables", "Micrófonos", "Pedestales", "Baterías", "Amplificadores", "Repuestos", "Devoluciones", "Garantías", "Pasillo" };
        for (int i = 0; i < 12; i++)
        {
            var b = new Border { Margin = new Thickness(6), Background = new SolidColorBrush(Color.FromRgb((byte)(220 + i % 3 * 10), 236, 247)), BorderBrush = Brushes.SteelBlue, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6),
                Child = new TextBlock { Text = cajas[i], FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            Grid.SetColumn(b, i % 4); Grid.SetRow(b, i / 4); g.Children.Add(b);
        }
        sp.Children.Add(g);
        hoja.Child = sp;
        hoja.Measure(new Size(1000, 620)); hoja.Arrange(new Rect(0, 0, 1000, 620)); hoja.UpdateLayout();
        var rtb = new RenderTargetBitmap(1000, 620, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(hoja); rtb.Freeze();
        return rtb;
    }
}

/// <summary>ℹ Cómo se usa Recortes JAT, con la firma JanOceans.</summary>
public sealed class VentanaAyudaRecortes : Window
{
    public VentanaAyudaRecortes()
    {
        Title = "Recortes JAT — cómo se usa"; Width = 640; SizeToContent = SizeToContent.Height; FontSize = 16;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; ResizeMode = ResizeMode.NoResize;
        Background = (Brush)Application.Current.FindResource("Fondo");
        var sp = new StackPanel { Margin = new Thickness(24) };
        sp.Children.Add(new TextBlock { Text = "✂ Recortes JAT", FontSize = 28, FontWeight = FontWeights.Bold, Foreground = (Brush)Application.Current.FindResource("Azul") });
        sp.Children.Add(new TextBlock { Text = $"Versión {Actualizador.VersionActual.ToString(3)}", Foreground = Brushes.Gray, Margin = new Thickness(0, 0, 0, 14) });
        string[] pasos =
        {
            "1.  Presiona Ctrl + Alt + X (o haz clic en el icono ✂ junto al reloj).",
            "2.  Arrastra el ratón sobre lo que quieres recortar.  Enter = toda la pantalla · Esc = cancelar.",
            "3.  📏 La regla: arrástrala para moverla y gira la rueda del ratón encima para girarla (Shift = de 15 en 15).",
            "4.  Traza pegado al borde de la regla y la línea sale perfectamente recta.",
            "5.  ／ Línea recta: muestra cuánto mide (px y cm) y su ángulo.  Shift = ángulos exactos.",
            "6.  📐 Medir: deja la medida dibujada en la imagen.",
            "7.  📸 Enviar por WhatsApp: se guarda, se copia y se abre WhatsApp.  Solo pega con Ctrl + V.",
            "Ctrl+Z deshacer · Ctrl+Y rehacer · Ctrl+C copiar · Ctrl+S guardar · R mostrar/ocultar regla",
            "Todos los recortes quedan guardados en Imágenes\\Recortes JAT.",
        };
        foreach (var p in pasos) sp.Children.Add(new TextBlock { Text = p, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4) });
        var firma = new TextBlock { FontSize = 22, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 20, 0, 0) };
        firma.Inlines.Add(new Run("〰〰 ") { Foreground = (Brush)Application.Current.FindResource("Verde") });
        firma.Inlines.Add(new Run("Jan") { Foreground = (Brush)Application.Current.FindResource("Verde") });
        firma.Inlines.Add(new Run("Oceans") { Foreground = (Brush)Application.Current.FindResource("Azul") });
        sp.Children.Add(firma);
        sp.Children.Add(new TextBlock { Text = "JAT – Jorge Andrés Toledo · Cuenca, Ecuador · diciembre 2026", Foreground = Brushes.Gray });
        Content = sp;
    }
}
