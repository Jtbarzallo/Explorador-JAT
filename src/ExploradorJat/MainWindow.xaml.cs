using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ExploradorJat.Core;

namespace ExploradorJat;

public sealed record Lugar(string Texto, string Ruta, bool EsTitulo = false, bool EsFavorito = false);

public partial class MainWindow : Window
{
    readonly AlmacenConfiguracion _almacen = AlmacenConfiguracion.PorDefecto();
    Configuracion _config;
    readonly PapeleraWindows _papelera = new();
    readonly Historial _historial;
    PanelArchivos _activo;
    CancellationTokenSource? _operacion;
    VentanaPrevia? _previaGrande;
    Actualizador.Nueva? _nueva;
    readonly DispatcherTimer _relojPrevia;
    DataObject? _miPortapapeles;
    List<string> _portapapelesInterno = new();
    bool _cortar;

    /// <summary>Solo para las capturas automáticas (carpeta de ejemplo, carpeta donde guardar las imágenes).</summary>
    public static (string demo, string salida)? ModoCapturas;

    PanelArchivos Otro => _activo == Izquierdo ? Derecho : Izquierdo;

    public MainWindow()
    {
        InitializeComponent();
        _relojPrevia = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _relojPrevia.Tick += (_, _) => { _relojPrevia.Stop(); ActualizarPrevia(); };
        _historial = new Historial(_papelera);
        _historial.Cambio += () => Dispatcher.Invoke(ActualizarDeshacer);
        (_config, var origen) = _almacen.Cargar();
        if (ModoCapturas is { } mc)
        {
            _config = new Configuracion { Maximizada = false, AnchoVentana = 1600, AltoVentana = 900, DosPaneles = true, VistaPrevia = true };
            _config.PestanasIzquierda.Add(Path.Combine(mc.demo, "Fotos"));
            _config.PestanasIzquierda.Add(Path.Combine(mc.demo, "Trabajo"));
            _config.PestanasDerecha.Add(Path.Combine(mc.demo, "Documentos"));
            _config.Favoritos.Add(Path.Combine(mc.demo, "Trabajo"));
            origen = "nueva";
        }
        _activo = Izquierdo;

        // Ventana
        Width = _config.AnchoVentana; Height = _config.AltoVentana;
        if (_config.Maximizada) WindowState = WindowState.Maximized;
        FontSize = _config.TamanoLetra;

        // Paneles
        string descargas = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        string documentos = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        foreach (var p in new[] { Izquierdo, Derecho })
        {
            p.MostrarOcultos = _config.MostrarOcultos;
            p.Activado += Panel_Activado;
            p.SeleccionCambio += Panel_SeleccionCambio;
            p.AbrirPedido += (panel, e) => Abrir(panel, e);
            p.ArchivosSoltados += Panel_ArchivosSoltados;
            p.MenuPedido += Panel_MenuPedido;
            p.PestanasCambiaron += _ => GuardarPronto();
        }
        Izquierdo.Iniciar(_config.PestanasIzquierda, Directory.Exists(descargas) ? descargas : PanelArchivos.EsteEquipo);
        Derecho.Iniciar(_config.PestanasDerecha, Directory.Exists(documentos) ? documentos : PanelArchivos.EsteEquipo);
        Izquierdo.Activo = true;

        TgDosPaneles.IsChecked = _config.DosPaneles;
        TgVista.IsChecked = _config.VistaPrevia;
        AplicarDistribucion();
        CargarLugares();

        Previa.PedirGrande += AbrirPreviaGrande;
        PreviewKeyDown += Ventana_PreviewKeyDown;
        PreviewMouseWheel += Ventana_PreviewMouseWheel;
        Closing += (_, _) => Guardar();
        Loaded += async (_, _) =>
        {
            Izquierdo.EnfocarLista();
            if (origen == "respaldo") Avisar("♻ Se recuperó tu configuración desde el respaldo en Documentos.");
            else Avisar("Listo. Presiona F1 para ver los atajos de teclado.");
            if (ModoCapturas is { } m) { await SacarCapturas(m.demo, m.salida); return; }
            await Task.Delay(4000);
            await BuscarActualizacion(silencioso: true);
        };
    }

    // ===================== CONFIGURACIÓN =====================
    DispatcherTimer? _relojGuardar;
    void GuardarPronto()
    {
        _relojGuardar ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _relojGuardar.Tick -= GuardarTick; _relojGuardar.Tick += GuardarTick;
        _relojGuardar.Stop(); _relojGuardar.Start();
    }
    void GuardarTick(object? s, EventArgs e) { _relojGuardar?.Stop(); Guardar(); }

    void Guardar()
    {
        if (ModoCapturas != null) return; // las capturas no tocan tu configuración
        _config.PestanasIzquierda = Izquierdo.RutasPestanas.ToList();
        _config.PestanasDerecha = Derecho.RutasPestanas.ToList();
        _config.DosPaneles = TgDosPaneles.IsChecked == true;
        _config.VistaPrevia = TgVista.IsChecked == true;
        _config.TamanoLetra = FontSize;
        _config.Maximizada = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal) { _config.AnchoVentana = Width; _config.AltoVentana = Height; }
        var errores = _almacen.Guardar(_config);
        if (errores.Count > 0) App.Anotar(new IOException(string.Join("\n", errores)));
    }

    // ===================== DISTRIBUCIÓN =====================
    void AplicarDistribucion()
    {
        bool dos = TgDosPaneles.IsChecked == true;
        ColDerecho.Width = dos ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        ColSepPaneles.Width = dos ? new GridLength(6) : new GridLength(0);
        Derecho.Visibility = SepPaneles.Visibility = dos ? Visibility.Visible : Visibility.Collapsed;
        BtnCopiarOtro.Visibility = BtnMoverOtro.Visibility = dos ? Visibility.Visible : Visibility.Collapsed;
        if (!dos && _activo == Derecho) Panel_Activado(Izquierdo);

        bool vista = TgVista.IsChecked == true;
        ColPrevia.Width = vista ? new GridLength(340) : new GridLength(0);
        ColSepPrevia.Width = vista ? new GridLength(5) : new GridLength(0);
        MarcoPrevia.Visibility = SepPrevia.Visibility = vista ? Visibility.Visible : Visibility.Collapsed;
        if (vista) ActualizarPrevia(); else Previa.Limpiar();
    }

    void DosPaneles_Click(object s, RoutedEventArgs e) { AplicarDistribucion(); GuardarPronto(); }
    void VistaPrevia_Click(object s, RoutedEventArgs e) { AplicarDistribucion(); GuardarPronto(); }

    // ===================== LUGARES (izquierda) =====================
    void CargarLugares()
    {
        var l = new List<Lugar> { new("ACCESO RÁPIDO", "", true) };
        string perfil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        void Agregar(string texto, string ruta) { if (Directory.Exists(ruta)) l.Add(new Lugar(texto, ruta)); }
        Agregar("🖥 Escritorio", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        Agregar("⬇ Descargas", Path.Combine(perfil, "Downloads"));
        Agregar("📄 Documentos", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        Agregar("🖼 Imágenes", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
        Agregar("🎵 Música", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));
        Agregar("🎬 Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
        var onedrive = Environment.GetEnvironmentVariable("OneDrive");
        if (!string.IsNullOrEmpty(onedrive)) Agregar("☁ OneDrive", onedrive);

        l.Add(new Lugar("★ FAVORITOS", "", true));
        if (_config.Favoritos.Count == 0) l.Add(new Lugar("(todavía no hay)", "", true));
        foreach (var f in _config.Favoritos) l.Add(new Lugar("★ " + PanelArchivos.TituloDe(f), f, false, true));

        l.Add(new Lugar("💻 ESTE EQUIPO", "", true));
        l.Add(new Lugar("💻 Este equipo", PanelArchivos.EsteEquipo));
        foreach (var d in DriveInfo.GetDrives())
        {
            string nombre = d.Name.TrimEnd('\\');
            try { if (d.IsReady && d.VolumeLabel.Length > 0) nombre = $"{d.VolumeLabel} ({nombre})"; } catch { }
            string icono = d.DriveType switch { DriveType.Removable => "🔌", DriveType.Network => "🌐", DriveType.CDRom => "💿", _ => "💽" };
            l.Add(new Lugar($"{icono} {nombre}", d.Name));
        }
        Lugares.ItemsSource = l;
    }

    void Lugares_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (Lugares.SelectedItem is not Lugar { EsTitulo: false } lugar || lugar.Ruta.Length == 0) return;
        _activo.Navegar(lugar.Ruta);
        Lugares.SelectedItem = null;
        _activo.EnfocarLista();
    }

    void Lugares_ContextMenuOpening(object s, ContextMenuEventArgs e)
    {
        var menu = Lugares.ContextMenu!;
        menu.Items.Clear(); menu.FontSize = FontSize;
        var item = (e.OriginalSource as FrameworkElement)?.DataContext as Lugar;
        if (item is { EsFavorito: true })
        {
            menu.Items.Add(Opcion("Quitar de favoritos", () =>
            {
                _config.Favoritos.RemoveAll(f => string.Equals(f, item.Ruta, StringComparison.OrdinalIgnoreCase));
                CargarLugares(); GuardarPronto();
            }));
            menu.Items.Add(Opcion("Abrir en pestaña nueva", () => _activo.NuevaPestana(item.Ruta)));
        }
        else if (item is { EsTitulo: false } && item.Ruta.Length > 0)
            menu.Items.Add(Opcion("Abrir en pestaña nueva", () => _activo.NuevaPestana(item.Ruta)));
        if (menu.Items.Count == 0) e.Handled = true;
    }

    void AgregarFavorito(string ruta)
    {
        if (_config.Favoritos.Any(f => string.Equals(f, ruta, StringComparison.OrdinalIgnoreCase))) { Avisar("Ya estaba en favoritos."); return; }
        _config.Favoritos.Add(ruta);
        CargarLugares(); GuardarPronto();
        Avisar("★ Agregado a favoritos: " + PanelArchivos.TituloDe(ruta));
    }

    // ===================== PANELES =====================
    void Panel_Activado(PanelArchivos p)
    {
        if (p == Derecho && TgDosPaneles.IsChecked != true) return;
        if (_activo == p && p.Activo) return;
        _activo.Activo = false;
        _activo = p;
        p.Activo = true;
        ProgramarPrevia();
    }

    void Panel_SeleccionCambio(PanelArchivos p) { if (p == _activo) ProgramarPrevia(); }

    void ProgramarPrevia()
    {
        _relojPrevia.Stop(); _relojPrevia.Start();
    }

    void ActualizarPrevia()
    {
        var e = _activo.Actual;
        if (TgVista.IsChecked == true) _ = Previa.Mostrar(e);
        if (_previaGrande != null) _ = _previaGrande.Vista.Mostrar(e);
    }

    async void Abrir(PanelArchivos p, Entrada e)
    {
        try
        {
            if (e.EsCarpeta || e.EsZip) { p.Navegar(e.Ruta); return; }
            string ruta = e.DentroDeZip ? await Task.Run(() => OperacionesArchivo.ExtraerTemporal(e.Ruta)) : e.Ruta;
            Nativo.Abrir(ruta);
            if (e.DentroDeZip) Avisar("Abierto desde el ZIP (es una copia; si lo cambias, guárdalo en otra carpeta).");
        }
        catch (Exception ex) { Error("No se pudo abrir", ex); }
    }

    // ===================== TECLADO =====================
    void Ventana_PreviewKeyDown(object s, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        bool ctrl = (mods & ModifierKeys.Control) != 0, shift = (mods & ModifierKeys.Shift) != 0, alt = (mods & ModifierKeys.Alt) != 0;
        Key k = e.Key == Key.System ? e.SystemKey : e.Key;
        bool enTexto = Keyboard.FocusedElement is TextBox;

        // Siempre activos
        if (k == Key.F1) { Acerca_Click(this, e); e.Handled = true; return; }
        if (ctrl && k == Key.T) { _activo.NuevaPestana(); e.Handled = true; return; }
        if (ctrl && k == Key.W) { _activo.CerrarPestana(); e.Handled = true; return; }
        if (ctrl && k == Key.Tab) { _activo.SiguientePestana(shift ? -1 : 1); e.Handled = true; return; }
        if (ctrl && k == Key.L || k == Key.F4 && !alt) { _activo.EnfocarDireccion(); e.Handled = true; return; }
        if (ctrl && k == Key.F || k == Key.F3) { _activo.EnfocarFiltro(); e.Handled = true; return; }
        if (ctrl && k == Key.R) { _activo.Refrescar(); e.Handled = true; return; }
        if (ctrl && k is Key.OemPlus or Key.Add) { CambiarLetra(+1); e.Handled = true; return; }
        if (ctrl && k is Key.OemMinus or Key.Subtract) { CambiarLetra(-1); e.Handled = true; return; }
        if (ctrl && k is Key.D0 or Key.NumPad0) { FontSize = 16; GuardarPronto(); e.Handled = true; return; }
        if (alt && k == Key.Left) { _activo.Atras(); e.Handled = true; return; }
        if (alt && k == Key.Right) { _activo.Adelante(); e.Handled = true; return; }
        if (alt && k == Key.Up) { _activo.Arriba(); e.Handled = true; return; }
        if (enTexto) return; // dentro de una caja de texto las teclas escriben

        switch (k)
        {
            case Key.Enter when !alt:
                if (_activo.Actual is { } a) Abrir(_activo, a); e.Handled = true; break;
            case Key.Enter when alt:
                if (_activo.Actual is { DentroDeZip: false } p) Nativo.Propiedades(p.Ruta); e.Handled = true; break;
            case Key.Back: _activo.Arriba(); e.Handled = true; break;
            case Key.Space when !ctrl: AbrirPreviaGrande(); e.Handled = true; break;
            case Key.Tab when !ctrl:
                if (TgDosPaneles.IsChecked == true) { Panel_Activado(Otro); _activo.EnfocarLista(); }
                e.Handled = true; break;
            case Key.F2: RenombrarUno(); e.Handled = true; break;
            case Key.F5: if (TgDosPaneles.IsChecked == true) CopiarOtro_Click(this, e); else _activo.Refrescar(); e.Handled = true; break;
            case Key.F6: if (TgDosPaneles.IsChecked == true) MoverOtro_Click(this, e); e.Handled = true; break;
            case Key.F7: NuevaCarpeta_Click(this, e); e.Handled = true; break;
            case Key.N when ctrl && shift: NuevaCarpeta_Click(this, e); e.Handled = true; break;
            case Key.Delete: Eliminar(); e.Handled = true; break;
            case Key.Z when ctrl: Deshacer_Click(this, e); e.Handled = true; break;
            case Key.C when ctrl && shift: CopiarRuta(); e.Handled = true; break;
            case Key.C when ctrl: Portapapeles(false); e.Handled = true; break;
            case Key.X when ctrl && shift: Recortar_Click(this, e); e.Handled = true; break;
            case Key.X when ctrl: Portapapeles(true); e.Handled = true; break;
            case Key.V when ctrl: Pegar(); e.Handled = true; break;
            case Key.A when ctrl: _activo.SeleccionarTodo(); e.Handled = true; break;
            case Key.M when ctrl: RenombrarVarios_Click(this, e); e.Handled = true; break;
            case Key.E when ctrl: EnviarJatDrop_Click(this, e); e.Handled = true; break;
        }
    }

    void Ventana_PreviewMouseWheel(object s, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        CambiarLetra(e.Delta > 0 ? 1 : -1);
        e.Handled = true;
    }

    void CambiarLetra(int delta)
    {
        FontSize = Math.Clamp(FontSize + delta, 11, 32);
        Avisar($"Tamaño de letra: {FontSize}");
        GuardarPronto();
    }

    // ===================== VISTA PREVIA GRANDE =====================
    void AbrirPreviaGrande()
    {
        if (_activo.Actual == null) return;
        if (_previaGrande != null) { _previaGrande.Close(); return; }
        _previaGrande = new VentanaPrevia(this);
        _previaGrande.Navegar += d =>
        {
            if (d == 0) { if (_activo.Actual is { } a) Abrir(_activo, a); return; }
            _activo.MoverSeleccion(d);
            _ = _previaGrande?.Vista.Mostrar(_activo.Actual);
        };
        _previaGrande.Closed += (_, _) => { _previaGrande = null; _activo.EnfocarLista(); };
        _ = _previaGrande.Vista.Mostrar(_activo.Actual);
        _previaGrande.Show();
    }

    // ===================== OPERACIONES =====================
    List<string> RutasElegidas(PanelArchivos p) =>
        p.Seleccionados.Where(x => x.Ruta.Length > 3).Select(x => x.Ruta).ToList();

    bool PuedeEscribir(PanelArchivos p)
    {
        if (p.RutaActual == PanelArchivos.EsteEquipo) { Avisar("⚠ Primero entra a una carpeta."); return false; }
        if (RutaZip.Dividir(p.RutaActual, out _, out _)) { Avisar("⚠ Dentro de un ZIP solo se puede mirar y copiar hacia afuera."); return false; }
        return true;
    }

    /// <summary>Copiar/mover en segundo plano con barra de avance y botón Cancelar. Todo queda para Deshacer.</summary>
    async Task Ejecutar(string titulo, Func<IProgress<Progreso>, CancellationToken, Operacion> trabajo, string? marcarEn = null)
    {
        if (_operacion != null) { Avisar("⏳ Espera que termine la operación anterior (o cancélala)."); return; }
        var cts = new CancellationTokenSource();
        _operacion = cts;
        BarraAvance.Visibility = BtnCancelar.Visibility = Visibility.Visible;
        BarraAvance.Value = 0;
        Avisar(titulo + "…");
        var avance = new Progress<Progreso>(p =>
        {
            BarraAvance.Value = p.Total == 0 ? 0 : p.Hechos * 100.0 / p.Total;
            if (p.Actual.Length > 0) Avisar($"{titulo}: {p.Hechos + 1} de {p.Total} · {p.Actual}");
        });
        try
        {
            var op = await Task.Run(() => trabajo(avance, cts.Token));
            _historial.Registrar(op);
            Avisar($"✔ {op.Descripcion}" + (op.Pasos.Count > 0 ? "  (Ctrl+Z para deshacer)" : ""));
            if (marcarEn != null && op.Pasos.Count > 0) { /* el panel destino se refresca solo */ }
        }
        catch (OperacionIncompleta oi)
        {
            _historial.Registrar(oi.Hecho);
            bool cancelado = oi.InnerException is OperationCanceledException;
            string hecho = oi.Hecho.Pasos.Count > 0 ? $" Se alcanzaron a hacer {oi.Hecho.Pasos.Count}; Ctrl+Z los deshace." : "";
            if (cancelado) Avisar("✖ Cancelado." + hecho);
            else Error(titulo + " no terminó", oi.InnerException ?? oi, hecho);
        }
        catch (OperationCanceledException) { Avisar("✖ Cancelado."); }
        catch (Exception ex) { Error(titulo + " no terminó", ex); }
        finally
        {
            _operacion = null;
            BarraAvance.Visibility = BtnCancelar.Visibility = Visibility.Collapsed;
            Izquierdo.Refrescar(); Derecho.Refrescar();
        }
    }

    void Cancelar_Click(object s, RoutedEventArgs e) => _operacion?.Cancel();

    async void CopiarOtro_Click(object s, RoutedEventArgs e)
    {
        var rutas = RutasElegidas(_activo);
        if (rutas.Count == 0) { Avisar("⚠ Elige primero qué copiar."); return; }
        if (!PuedeEscribir(Otro)) return;
        string destino = Otro.RutaActual;
        await Ejecutar("Copiando", (p, ct) => OperacionesArchivo.Copiar(rutas, destino, p, ct));
    }

    async void MoverOtro_Click(object s, RoutedEventArgs e)
    {
        var rutas = RutasElegidas(_activo);
        if (rutas.Count == 0) { Avisar("⚠ Elige primero qué mover."); return; }
        if (!PuedeEscribir(Otro)) return;
        string destino = Otro.RutaActual;
        await Ejecutar("Moviendo", (p, ct) => OperacionesArchivo.Mover(rutas, destino, p, ct));
    }

    async void Panel_ArchivosSoltados(PanelArchivos p, string[] rutas, string destino, bool mover)
    {
        if (RutaZip.Dividir(destino, out _, out _)) { Avisar("⚠ No se puede soltar dentro de un ZIP."); return; }
        var lista = rutas.ToList();
        if (mover) await Ejecutar("Moviendo", (pr, ct) => OperacionesArchivo.Mover(lista, destino, pr, ct));
        else await Ejecutar("Copiando", (pr, ct) => OperacionesArchivo.Copiar(lista, destino, pr, ct));
    }

    void Portapapeles(bool cortar)
    {
        var rutas = RutasElegidas(_activo);
        if (rutas.Count == 0) return;
        _portapapelesInterno = rutas; _cortar = cortar;
        // Para que también se pueda pegar en el Explorador de Windows (solo archivos reales, no de ZIP)
        var reales = rutas.Where(r => !RutaZip.Dividir(r, out _, out _)).ToArray();
        try
        {
            var datos = new DataObject();
            if (reales.Length > 0)
            {
                var col = new StringCollection(); col.AddRange(reales);
                datos.SetFileDropList(col);
                datos.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cortar ? 2 : 5)));
            }
            datos.SetText(string.Join(Environment.NewLine, rutas));
            Clipboard.SetDataObject(datos, true);
            _miPortapapeles = datos;
        }
        catch { _miPortapapeles = null; }
        Avisar((cortar ? "✂ Cortado: " : "📋 Copiado: ") + (rutas.Count == 1 ? Path.GetFileName(rutas[0]) : $"{rutas.Count} elementos") + ". Ve a otra carpeta y presiona Ctrl+V.");
    }

    async void Pegar()
    {
        if (!PuedeEscribir(_activo)) return;
        List<string> rutas; bool mover;
        bool esMio = false;
        try { esMio = _miPortapapeles != null && Clipboard.IsCurrent(_miPortapapeles); } catch { }
        if (esMio || (_portapapelesInterno.Count > 0 && !TienePortapapelesExterno()))
        { rutas = _portapapelesInterno; mover = _cortar; }
        else
        {
            try
            {
                if (!Clipboard.ContainsFileDropList()) { Avisar("No hay archivos copiados."); return; }
                rutas = Clipboard.GetFileDropList().Cast<string>().ToList();
                mover = false;
                if (Clipboard.GetData("Preferred DropEffect") is MemoryStream ms && ms.Length >= 4)
                { var b = new byte[4]; ms.Position = 0; ms.Read(b, 0, 4); mover = (BitConverter.ToInt32(b, 0) & 2) != 0; }
            }
            catch (Exception ex) { Error("No se pudo leer el portapapeles", ex); return; }
        }
        if (rutas.Count == 0) return;
        string destino = _activo.RutaActual;
        if (mover)
        {
            await Ejecutar("Moviendo", (p, ct) => OperacionesArchivo.Mover(rutas, destino, p, ct));
            _portapapelesInterno = new(); _miPortapapeles = null; // lo cortado se pega una sola vez
            try { Clipboard.Clear(); } catch { }
        }
        else await Ejecutar("Copiando", (p, ct) => OperacionesArchivo.Copiar(rutas, destino, p, ct));
    }

    static bool TienePortapapelesExterno()
    {
        try { return Clipboard.ContainsFileDropList(); } catch { return false; }
    }

    void CopiarRuta()
    {
        var rutas = _activo.Seleccionados.Select(x => x.Ruta).ToList();
        if (rutas.Count == 0) rutas.Add(_activo.RutaActual);
        try { Clipboard.SetText(string.Join(Environment.NewLine, rutas)); Avisar("📋 Ruta copiada."); } catch { }
    }

    void Eliminar()
    {
        var rutas = RutasElegidas(_activo);
        if (rutas.Count == 0) return;
        if (RutaZip.Dividir(_activo.RutaActual, out _, out _)) { Avisar("⚠ Dentro de un ZIP no se puede borrar (solo lectura)."); return; }
        string que = rutas.Count == 1 ? $"\"{Path.GetFileName(rutas[0])}\"" : $"{rutas.Count} elementos";
        bool red = Nativo.EsDeRed(rutas[0]);
        string msg = red
            ? $"⚠ {que} está en una carpeta de RED.\nAhí Windows no tiene Papelera: se borrará PARA SIEMPRE.\n\n¿Borrar de todas formas?"
            : $"¿Mandar {que} a la Papelera de reciclaje?\n\nSi te equivocas, Ctrl+Z lo devuelve.";
        if (MessageBox.Show(this, msg, "Eliminar", MessageBoxButton.YesNo, red ? MessageBoxImage.Warning : MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        int indice = _activo.Visibles.FindIndex(x => x.Ruta == rutas[0]);
        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            var op = OperacionesArchivo.Eliminar(rutas, _papelera);
            if (!red) _historial.Registrar(op);
            Avisar("🗑 " + op.Descripcion + (red ? "" : "  (Ctrl+Z para deshacer)"));
        }
        catch (OperacionIncompleta oi) { if (!red) _historial.Registrar(oi.Hecho); Error("No se pudo eliminar todo", oi.InnerException ?? oi); }
        catch (Exception ex) { Error("No se pudo eliminar", ex); }
        finally { Mouse.OverrideCursor = null; }
        _activo.Refrescar();
        // dejar elegido el que quedó en el lugar del borrado, para seguir con el teclado
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            var vis = _activo.Visibles;
            if (vis.Count > 0 && indice >= 0) _activo.Marcar(vis[Math.Min(indice, vis.Count - 1)].Ruta);
        });
    }

    void RenombrarUno()
    {
        var e = _activo.Actual;
        if (e == null || e.Ruta.Length <= 3) return;
        if (e.DentroDeZip) { Avisar("⚠ Dentro de un ZIP no se puede renombrar."); return; }
        var nuevo = VentanaTexto.Pedir(this, "Renombrar", "Nombre nuevo:", e.Nombre, soloNombre: !e.EsCarpeta);
        if (nuevo == null || nuevo == e.Nombre) return;
        try
        {
            var (op, ruta) = OperacionesArchivo.Renombrar(e.Ruta, nuevo);
            _historial.Registrar(op);
            if (_activo.EnBusqueda) _activo.Refrescar(); // en resultados de búsqueda: volver a buscar
            else _activo.Navegar(_activo.RutaActual, false, ruta);
            Avisar("✏ " + op.Descripcion);
        }
        catch (Exception ex) { Error("No se pudo renombrar", ex); }
    }

    void RenombrarVarios_Click(object s, RoutedEventArgs e)
    {
        if (!PuedeEscribir(_activo)) return;
        var rutas = RutasElegidas(_activo);
        if (rutas.Count < 2)
        {
            var todos = _activo.Visibles.Where(x => !x.EsCarpeta).Select(x => x.Ruta).ToList();
            if (todos.Count == 0) { Avisar("⚠ Elige los archivos que quieres renombrar (Ctrl + clic o Shift + clic)."); return; }
            if (MessageBox.Show(this, $"No elegiste varios archivos.\n¿Renombrar los {todos.Count} archivos de esta carpeta?", "Renombrar varios",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            rutas = todos;
        }
        var v = new VentanaRenombrar(this, rutas);
        if (v.ShowDialog() == true && v.Resultado != null)
        {
            _historial.Registrar(v.Resultado);
            Avisar("✏ " + v.Resultado.Descripcion + "  (Ctrl+Z para deshacer)");
        }
        _activo.Refrescar();
    }

    void NuevaCarpeta_Click(object s, RoutedEventArgs e)
    {
        if (!PuedeEscribir(_activo)) return;
        var nombre = VentanaTexto.Pedir(this, "Nueva carpeta", "Nombre de la carpeta nueva:", "Nueva carpeta");
        if (nombre == null) return;
        try
        {
            var (op, ruta) = OperacionesArchivo.NuevaCarpeta(_activo.RutaActual, nombre);
            _historial.Registrar(op);
            _activo.Navegar(_activo.RutaActual, false, ruta);
            Avisar("📁 " + op.Descripcion);
        }
        catch (Exception ex) { Error("No se pudo crear la carpeta", ex); }
    }

    async void Comprimir_Click(object s, RoutedEventArgs e)
    {
        if (!PuedeEscribir(_activo)) return;
        var rutas = RutasElegidas(_activo);
        if (rutas.Count == 0) { Avisar("⚠ Elige qué quieres comprimir."); return; }
        string carpeta = _activo.RutaActual;
        await Ejecutar("Comprimiendo", (p, ct) => OperacionesArchivo.Comprimir(rutas, carpeta, null, ct).op);
    }

    async void Extraer_Click(object s, RoutedEventArgs e)
    {
        var zip = _activo.Actual;
        if (zip == null || !zip.EsZip) { Avisar("⚠ Elige un archivo .zip para extraer."); return; }
        string ruta = zip.Ruta;
        await Ejecutar("Extrayendo", (p, ct) => OperacionesArchivo.ExtraerAqui(ruta, ct).op);
    }

    /// <summary>📡 Enviar lo elegido al celular u otra PC con JAT Drop (por WiFi).</summary>
    async void Recortar_Click(object s, RoutedEventArgs e) => await Recortes.Recortador.RecortarPantalla(this);

    async void EnviarJatDrop_Click(object s, RoutedEventArgs e)
    {
        var elegidos = _activo.Seleccionados.Where(x => x.Ruta.Length > 3).ToList();
        if (elegidos.Count == 0) { Avisar("⚠ Elige primero qué quieres enviar."); return; }
        var rutas = new List<string>();
        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            foreach (var x in elegidos)
                rutas.Add(x.DentroDeZip ? await Task.Run(() => OperacionesArchivo.ExtraerTemporal(x.Ruta)) : x.Ruta);
        }
        catch (Exception ex) { Error("No se pudo preparar el envío", ex); return; }
        finally { Mouse.OverrideCursor = null; }
        new VentanaEnviar(this, rutas).ShowDialog();
    }

    void Deshacer_Click(object s, RoutedEventArgs e)
    {
        if (_operacion != null) { Avisar("⏳ Espera que termine la operación actual."); return; }
        var ultima = _historial.Ultima;
        if (ultima == null) { Avisar("No hay nada para deshacer."); return; }
        ResultadoDeshacer? r;
        try { Mouse.OverrideCursor = Cursors.Wait; r = _historial.Deshacer(); }
        finally { Mouse.OverrideCursor = null; }
        if (r == null) return;
        if (r.TodoBien) Avisar($"↶ Deshecho: {r.Descripcion}");
        else MessageBox.Show(this, $"Se deshizo en parte: {r.Descripcion}\n\n" + string.Join("\n", r.Problemas.Take(10)),
            "Deshacer", MessageBoxButton.OK, MessageBoxImage.Information);
        Izquierdo.Refrescar(); Derecho.Refrescar();
    }

    void ActualizarDeshacer()
    {
        var u = _historial.Ultima;
        BtnDeshacer.IsEnabled = u != null;
        BtnDeshacer.ToolTip = u == null ? "No hay nada para deshacer" : $"Deshacer: {u.Descripcion} (Ctrl+Z)";
    }

    // ===================== MENÚ CLIC DERECHO =====================
    static MenuItem Opcion(string texto, Action accion, string? atajo = null, bool habilitado = true)
    {
        var m = new MenuItem { Header = texto, InputGestureText = atajo ?? "", IsEnabled = habilitado };
        m.Click += (_, _) => accion();
        return m;
    }

    void Panel_MenuPedido(PanelArchivos p, ContextMenu menu)
    {
        Panel_Activado(p);
        var sel = p.Seleccionados;
        var uno = sel.Count == 1 ? sel[0] : null;
        bool enZip = RutaZip.Dividir(p.RutaActual, out _, out _);
        bool raiz = p.RutaActual == PanelArchivos.EsteEquipo;

        if (sel.Count > 0)
        {
            if (uno != null)
            {
                menu.Items.Add(Opcion(uno.EsZip ? "Abrir como carpeta" : "Abrir", () => Abrir(p, uno), "Enter"));
                if (uno.EsCarpeta || uno.EsZip) menu.Items.Add(Opcion("Abrir en pestaña nueva", () => p.NuevaPestana(uno.Ruta)));
                if (p.EnBusqueda)
                {
                    var carpeta = Path.GetDirectoryName(uno.Ruta);
                    if (carpeta != null) menu.Items.Add(Opcion("📂 Abrir la carpeta donde está", () => p.Navegar(carpeta, true, uno.Ruta)));
                }
                if (uno.EsZip) menu.Items.Add(Opcion("Abrir con Windows", () => Nativo.Abrir(uno.Ruta)));
                if (!uno.EsCarpeta) menu.Items.Add(Opcion("Ver en grande", AbrirPreviaGrande, "Espacio"));
                menu.Items.Add(new Separator());
            }
            menu.Items.Add(Opcion("Copiar", () => Portapapeles(false), "Ctrl+C"));
            if (!enZip && !raiz) menu.Items.Add(Opcion("Cortar", () => Portapapeles(true), "Ctrl+X"));
            if (!raiz) menu.Items.Add(Opcion("📡 Enviar con JAT Drop…", () => EnviarJatDrop_Click(this, new RoutedEventArgs()), "Ctrl+E"));
            if (TgDosPaneles.IsChecked == true)
            {
                menu.Items.Add(Opcion("Copiar al otro lado", () => CopiarOtro_Click(this, new RoutedEventArgs()), "F5"));
                if (!enZip) menu.Items.Add(Opcion("Mover al otro lado", () => MoverOtro_Click(this, new RoutedEventArgs()), "F6"));
            }
            if (!enZip && !raiz)
            {
                menu.Items.Add(new Separator());
                if (uno != null) menu.Items.Add(Opcion("Renombrar", RenombrarUno, "F2"));
                if (sel.Count > 1) menu.Items.Add(Opcion("Renombrar varios…", () => RenombrarVarios_Click(this, new RoutedEventArgs()), "Ctrl+M"));
                menu.Items.Add(Opcion("Eliminar (a la Papelera)", Eliminar, "Supr"));
                menu.Items.Add(new Separator());
                menu.Items.Add(Opcion("Comprimir en ZIP", () => Comprimir_Click(this, new RoutedEventArgs())));
                if (uno is { EsZip: true }) menu.Items.Add(Opcion("Extraer aquí", () => Extraer_Click(this, new RoutedEventArgs())));
            }
            menu.Items.Add(new Separator());
            if (uno is { EsCarpeta: true, DentroDeZip: false }) menu.Items.Add(Opcion("★ Agregar a favoritos", () => AgregarFavorito(uno.Ruta)));
            menu.Items.Add(Opcion("Copiar ruta", CopiarRuta, "Ctrl+Shift+C"));
            if (uno is { DentroDeZip: false })
            {
                menu.Items.Add(Opcion("Mostrar en Explorador de Windows", () => Nativo.AbrirEnExplorador(uno.Ruta)));
                menu.Items.Add(Opcion("Propiedades", () => Nativo.Propiedades(uno.Ruta), "Alt+Enter"));
            }
        }
        else if (!raiz)
        {
            if (!enZip)
            {
                menu.Items.Add(Opcion("Pegar", Pegar, "Ctrl+V", _portapapelesInterno.Count > 0 || TienePortapapelesExterno()));
                menu.Items.Add(Opcion("Nueva carpeta", () => NuevaCarpeta_Click(this, new RoutedEventArgs()), "F7"));
                menu.Items.Add(Opcion("Renombrar varios…", () => RenombrarVarios_Click(this, new RoutedEventArgs()), "Ctrl+M"));
                menu.Items.Add(new Separator());
                menu.Items.Add(Opcion("★ Agregar esta carpeta a favoritos", () => AgregarFavorito(p.RutaActual)));
            }
            menu.Items.Add(Opcion("Seleccionar todo", p.SeleccionarTodo, "Ctrl+A"));
            menu.Items.Add(Opcion("Actualizar", p.Refrescar, "Ctrl+R"));
            var ocultos = new MenuItem { Header = "Mostrar archivos ocultos", IsCheckable = true, IsChecked = _config.MostrarOcultos };
            ocultos.Click += (_, _) =>
            {
                _config.MostrarOcultos = ocultos.IsChecked;
                Izquierdo.MostrarOcultos = Derecho.MostrarOcultos = ocultos.IsChecked;
                Izquierdo.Refrescar(); Derecho.Refrescar(); GuardarPronto();
            };
            menu.Items.Add(ocultos);
            if (!enZip) menu.Items.Add(Opcion("Abrir en Explorador de Windows", () => Nativo.AbrirEnExplorador(p.RutaActual)));
        }
    }

    // ===================== MENSAJES =====================
    void Avisar(string texto) => Mensaje.Text = texto;

    void Error(string titulo, Exception ex, string extra = "")
    {
        App.Anotar(ex);
        string msg = ex switch
        {
            UnauthorizedAccessException => "Windows no da permiso para esto (puede estar protegido o abierto en otro programa).",
            PathTooLongException => "La ruta es demasiado larga.",
            _ => ex.Message,
        };
        Avisar("⚠ " + titulo + ": " + msg);
        MessageBox.Show(this, msg + (extra.Length > 0 ? "\n\n" + extra : ""), titulo, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    void Acerca_Click(object s, RoutedEventArgs e) =>
        new VentanaAcerca(this, _almacen.RutaRespaldo).ShowDialog();

    // ===================== ACTUALIZACIONES =====================
    async Task BuscarActualizacion(bool silencioso)
    {
        try
        {
            _nueva = await Actualizador.Buscar();
            if (_nueva != null)
            {
                BtnActualizar.Content = $"⬆ Versión {_nueva.Version.ToString(3)} disponible";
                BtnActualizar.Visibility = Visibility.Visible;
            }
            else if (!silencioso) Avisar("Tienes la última versión.");
        }
        catch (Exception ex) { if (!silencioso) Error("No se pudo buscar actualizaciones", ex); }
    }

    async void Actualizar_Click(object s, RoutedEventArgs e)
    {
        if (_nueva == null) return;
        string notas = _nueva.Notas.Length > 600 ? _nueva.Notas[..600] + "…" : _nueva.Notas;
        if (MessageBox.Show(this, $"Hay una versión nueva: {_nueva.Version.ToString(3)}\n\n{notas}\n\n¿Descargarla e instalarla ahora? El programa se cerrará y se volverá a abrir solo.",
                "Actualizar Explorador JAT", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            BtnActualizar.IsEnabled = false;
            BarraAvance.Visibility = Visibility.Visible;
            var avance = new Progress<int>(p => { BarraAvance.Value = p; Avisar($"Descargando actualización… {p}%"); });
            if (await Actualizador.Instalar(_nueva, avance)) { Guardar(); Application.Current.Shutdown(); }
            else
            {
                Avisar("No se pudo actualizar solo. Se abre la página para bajarlo a mano.");
                Nativo.Abrir(Actualizador.PaginaDescargas);
            }
        }
        catch (Exception ex) { Error("No se pudo actualizar", ex); }
        finally { BtnActualizar.IsEnabled = true; BarraAvance.Visibility = Visibility.Collapsed; }
    }

    // ===================== CAPTURAS AUTOMÁTICAS (solo en GitHub) =====================
    async Task SacarCapturas(string demo, string salida)
    {
        try
        {
            Directory.CreateDirectory(salida);
            string fotos = Path.Combine(demo, "Fotos");
            await Task.Delay(3000);

            // 1) Pantalla principal con una foto en la vista previa
            Panel_Activado(Izquierdo);
            Izquierdo.Marcar(Path.Combine(fotos, "Playa.jpg"));
            await Task.Delay(3000);
            Avisar("✔ Copiar 3 elementos  (Ctrl+Z para deshacer)");
            Capturar(this, Path.Combine(salida, "1_principal.png"));

            // 2) Dentro de un ZIP como si fuera carpeta
            Izquierdo.Navegar(Path.Combine(fotos, "Vacaciones 2025.zip"));
            await Task.Delay(2500);
            Izquierdo.Navegar(Path.Combine(fotos, "Vacaciones 2025.zip", "Galápagos"));
            await Task.Delay(2500);
            Izquierdo.MoverSeleccion(1);
            await Task.Delay(3000);
            Avisar("🗜 Estás dentro del ZIP: puedes mirar y copiar hacia afuera sin descomprimir.");
            Capturar(this, Path.Combine(salida, "2_zip.png"));

            // 3) Renombrar varios
            Izquierdo.Navegar(fotos);
            await Task.Delay(2500);
            var rutas = Directory.GetFiles(fotos, "*.jpg").OrderBy(x => x, OrdenNatural.Instancia).ToList();
            var ren = new VentanaRenombrar(this, rutas) { WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0 };
            ren.Show();
            ren.Plantilla.Text = "Vacaciones {n}";
            ren.Digitos.SelectedIndex = 2;
            await Task.Delay(2000);
            Capturar(ren, Path.Combine(salida, "3_renombrar.png"));
            ren.Close();

            // 4) Vista previa en grande (barra espaciadora)
            Izquierdo.Marcar(Path.Combine(fotos, "Montaña.jpg"));
            await Task.Delay(1500);
            AbrirPreviaGrande();
            await Task.Delay(3000);
            if (_previaGrande != null)
            {
                Capturas.NoAbrirWhatsApp = true;
                _previaGrande.Vista.CapturarYEnviar();   // prueba real: guarda la captura en Imágenes\Capturas Explorador JAT
                await Task.Delay(800);
                Capturar(_previaGrande, Path.Combine(salida, "4_vista_grande.png"));
                _previaGrande.Close();
            }

            // 6) Buscar en subcarpetas
            Izquierdo.Navegar(demo);
            await Task.Delay(2000);
            Izquierdo.BuscarEnSubcarpetas("jpg");
            await Task.Delay(3500);
            Izquierdo.MoverSeleccion(2);
            await Task.Delay(2500);
            Avisar("🔍 Resultados de la búsqueda: doble clic para abrir · clic derecho → Abrir la carpeta donde está");
            Capturar(this, Path.Combine(salida, "6_buscar.png"));
            Izquierdo.SalirBusqueda();
            await Task.Delay(1000);

            // 7) Seleccionar y copiar texto de un PDF
            string docs = Path.Combine(demo, "Documentos");
            string pdf = Path.Combine(docs, "Factura 001-001-000123.pdf");
            TextoPdf.CrearEjemplo(pdf, new[]
            {
                new[] { "Factura 001-001-000123", "Tecnodigi CIA Ltda  -  RUC 0190000000001", "Fecha: 15/12/2026", "",
                        "Cliente: Jorge Andrés Toledo", "Dirección: Cuenca, Ecuador", "",
                        "Cant.   Descripción                       Valor", "2       Parlante Bluetooth             $ 90,00",
                        "1       Guitarra acústica              $ 120,00", "", "Subtotal: $ 210,00", "IVA 15%: $ 31,50", "Total: $ 241,50" },
                new[] { "Condiciones de garantía", "La garantía cubre defectos de fábrica por 12 meses." },
            });
            Panel_Activado(Derecho);
            Derecho.Navegar(docs, true, pdf);
            await Task.Delay(3500);
            await Previa.AlternarTexto();
            await Task.Delay(1500);
            Previa.SeleccionarEjemplo("Cliente:", 28);
            await Task.Delay(800);
            Avisar("🔤 Texto del PDF: selecciona con el ratón y copia con Ctrl+C");
            Capturar(this, Path.Combine(salida, "7_pdf_texto.png"));
            await Previa.AlternarTexto();
            Panel_Activado(Izquierdo);

            // 8) Recortes con regla: abrir la foto en el editor y dibujar un ejemplo
            Izquierdo.Navegar(fotos);
            await Task.Delay(1500);
            Izquierdo.Marcar(Path.Combine(fotos, "Playa.jpg"));
            await Task.Delay(2500);
            var ed = Previa.AbrirEnRecortes();
            if (ed != null)
            {
                ed.WindowState = WindowState.Normal; ed.Left = 0; ed.Top = 0; ed.Width = 1366; ed.Height = 820;
                await Task.Delay(2000);
                ed.DibujarEjemplo();
                await Task.Delay(1500);
                Capturar(ed, Path.Combine(salida, "8_recortes.png"));
                var final = ed.Componer();   // prueba real: la imagen marcada sale sin la regla
                Capturas.Guardar(final, "prueba recorte", Capturas.CarpetaRecortes);
                ed.Close();
            }
            // 9) Elegir el pedazo de pantalla (pantalla congelada y oscurecida)
            var foto = Recortes.CapturaPantalla.Tomar();
            var sel = new Recortes.VentanaSeleccion(foto);
            sel.Show();
            await Task.Delay(1000);
            sel.MostrarEjemplo();
            await Task.Delay(800);
            Capturar(sel, Path.Combine(salida, "9_seleccion.png"));
            sel.Close();

            // 5) Ayuda con los atajos y la firma
            var ayuda = new VentanaAcerca(this, _almacen.RutaRespaldo) { WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0 };
            ayuda.Show();
            await Task.Delay(1500);
            Capturar(ayuda, Path.Combine(salida, "5_ayuda.png"));
            ayuda.Close();
        }
        catch (Exception ex) { App.Anotar(ex); }
        Application.Current.Shutdown();
    }

    /// <summary>Dibuja la ventana completa a un PNG (aunque no quepa en la pantalla).</summary>
    static void Capturar(Window w, string ruta)
    {
        w.UpdateLayout();
        var el = (FrameworkElement)w.Content;
        int ancho = (int)Math.Ceiling(el.ActualWidth), alto = (int)Math.Ceiling(el.ActualHeight);
        if (ancho < 10 || alto < 10) return;
        var dv = new System.Windows.Media.DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(w.Background ?? System.Windows.Media.Brushes.White, null, new Rect(0, 0, ancho, alto));
            dc.DrawRectangle(new System.Windows.Media.VisualBrush(el), null, new Rect(0, 0, ancho, alto));
        }
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(ancho, alto, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        rtb.Render(dv);
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using var fs = File.Create(ruta);
        png.Save(fs);
    }
}
