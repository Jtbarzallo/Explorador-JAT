using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ExploradorJat.Core;

namespace ExploradorJat;

/// <summary>Una fila de la lista.</summary>
public sealed class ItemVista
{
    public ItemVista(Entrada e) => E = e;
    public Entrada E { get; }
    public string Nombre => E.Nombre;
    public string Modificado => E.ModificadoTexto;
    public string Tipo => E.TipoTexto;
    public string Tamano => E.TamanoTexto;
    /// <summary>Carpeta donde está (se ve en los resultados de búsqueda).</summary>
    public string Carpeta => Path.GetDirectoryName(E.Ruta) ?? "";
    public bool Oculto => E.Oculto;
    public ImageSource? Icono => Iconos.Para(E);
    public override string ToString() => E.Nombre;
}

public sealed class Pestana : INotifyPropertyChanged
{
    string _ruta = "";
    public string Ruta { get => _ruta; set { _ruta = value; Avisar(); Avisar(nameof(Titulo)); } }
    public string Titulo => _busqueda != null ? "🔍 " + _busqueda : PanelArchivos.TituloDe(_ruta);
    string? _busqueda;
    /// <summary>Texto buscado (si la pestaña muestra resultados de búsqueda).</summary>
    public string? Busqueda { get => _busqueda; set { _busqueda = value; Avisar(nameof(Titulo)); } }
    public Stack<string> Atras { get; } = new();
    public Stack<string> Adelante { get; } = new();
    public HashSet<string> SeleccionGuardada { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public event PropertyChangedEventHandler? PropertyChanged;
    void Avisar([CallerMemberName] string? p = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
}

public partial class PanelArchivos : UserControl
{
    public const string EsteEquipo = "Este equipo";

    readonly ObservableCollection<Pestana> _pestanas = new();
    List<ItemVista> _todos = new();
    CancellationTokenSource? _carga;
    FileSystemWatcher? _vigilante;
    readonly DispatcherTimer _refrescoDiferido;
    string _orden = "Nombre"; bool _ordenAsc = true;
    Point _inicioArrastre; bool _puedeArrastrar;
    bool _cambiandoPestana;
    // Búsqueda en subcarpetas
    CancellationTokenSource? _ctsBusqueda;
    bool _buscando;
    string _progresoBusqueda = "";
    public bool EnBusqueda => PestanaActual?.Busqueda != null;

    public bool MostrarOcultos { get; set; }
    public string RutaActual => PestanaActual?.Ruta ?? EsteEquipo;
    public Pestana? PestanaActual => ListaPestanas.SelectedItem as Pestana;
    public IEnumerable<string> RutasPestanas => _pestanas.Select(p => p.Ruta);

    public event Action<PanelArchivos>? Activado;
    public event Action<PanelArchivos>? SeleccionCambio;
    public event Action<PanelArchivos, Entrada>? AbrirPedido;
    public event Action<PanelArchivos, string[], string, bool>? ArchivosSoltados; // rutas, destino, mover
    public event Action<PanelArchivos, ContextMenu>? MenuPedido;
    public event Action<PanelArchivos>? PestanasCambiaron;

    public PanelArchivos()
    {
        InitializeComponent();
        ListaPestanas.ItemsSource = _pestanas;
        Lista.AddHandler(GridViewColumnHeader.ClickEvent, new RoutedEventHandler(Encabezado_Click));
        _refrescoDiferido = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _refrescoDiferido.Tick += (_, _) => { _refrescoDiferido.Stop(); if (!EnBusqueda) _ = Cargar(conservarSeleccion: true); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            if (_buscando) { DetenerBusqueda(); e.Handled = true; }
            else if (EnBusqueda && Keyboard.FocusedElement is not TextBox) { SalirBusqueda(); e.Handled = true; }
        };
        PreviewMouseDown += (_, _) => Activado?.Invoke(this);
    }

    public static string TituloDe(string ruta)
    {
        if (ruta == EsteEquipo || ruta.Length == 0) return "💻 " + EsteEquipo;
        if (RutaZip.Dividir(ruta, out var zip, out var interior))
            return "🗜 " + (interior.Length == 0 ? Path.GetFileName(zip) : interior[(interior.LastIndexOf('/') + 1)..]);
        if (Conocidas.Value.TryGetValue(ruta.TrimEnd('\\'), out var conocida)) return conocida;
        var n = Path.GetFileName(ruta.TrimEnd('\\', '/'));
        return string.IsNullOrEmpty(n) ? ruta : n;
    }

    /// <summary>Carpetas de Windows con su nombre en español (en disco se llaman Downloads, Documents…).</summary>
    static readonly Lazy<Dictionary<string, string>> Conocidas = new(() =>
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void A(string ruta, string nombre) { if (!string.IsNullOrEmpty(ruta)) d[ruta.TrimEnd('\\')] = nombre; }
        string perfil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        A(Path.Combine(perfil, "Downloads"), "Descargas");
        A(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Documentos");
        A(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Escritorio");
        A(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Imágenes");
        A(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Música");
        A(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Videos");
        return d;
    });

    bool _activo;
    public bool Activo
    {
        get => _activo;
        set { _activo = value; Marco.BorderBrush = value ? (Brush)FindResource("Verde") : Brushes.Transparent; }
    }

    // ===================== PESTAÑAS =====================
    public void Iniciar(IEnumerable<string> rutas, string porDefecto)
    {
        foreach (var r in rutas.Where(r => !string.IsNullOrWhiteSpace(r)).Take(20))
            _pestanas.Add(new Pestana { Ruta = r });
        if (_pestanas.Count == 0) _pestanas.Add(new Pestana { Ruta = porDefecto });
        ListaPestanas.SelectedIndex = 0;
    }

    public void NuevaPestana(string? ruta = null)
    {
        var p = new Pestana { Ruta = ruta ?? RutaActual };
        _pestanas.Insert(ListaPestanas.SelectedIndex + 1, p);
        ListaPestanas.SelectedItem = p;
        PestanasCambiaron?.Invoke(this);
    }

    public void CerrarPestana(Pestana? p = null)
    {
        p ??= PestanaActual;
        if (p == null) return;
        if (_pestanas.Count == 1) { Navegar(EsteEquipo); return; } // la última no se cierra, vuelve al inicio
        int i = _pestanas.IndexOf(p);
        bool eraActual = p == PestanaActual;
        _pestanas.Remove(p);
        if (eraActual) ListaPestanas.SelectedIndex = Math.Min(i, _pestanas.Count - 1);
        PestanasCambiaron?.Invoke(this);
    }

    public void SiguientePestana(int delta)
    {
        if (_pestanas.Count < 2) return;
        ListaPestanas.SelectedIndex = (ListaPestanas.SelectedIndex + delta + _pestanas.Count) % _pestanas.Count;
    }

    void NuevaPestana_Click(object s, RoutedEventArgs e) => NuevaPestana();
    void CerrarPestana_Click(object s, RoutedEventArgs e)
    {
        if (s is FrameworkElement f && f.Tag is Pestana p) CerrarPestana(p);
        e.Handled = true;
    }

    void ListaPestanas_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        foreach (Pestana vieja in e.RemovedItems.OfType<Pestana>())
            vieja.SeleccionGuardada = Seleccionados.Select(x => x.Ruta).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (PestanaActual == null) return;
        DetenerBusqueda();
        foreach (var x in _pestanas) x.Busqueda = null;
        ColCarpeta.Width = 0;
        _cambiandoPestana = true;
        Filtro.Text = "";
        _cambiandoPestana = false;
        _ = Cargar(conservarSeleccion: false, seleccionar: PestanaActual.SeleccionGuardada);
        Activado?.Invoke(this);
    }

    // ===================== NAVEGAR =====================
    public void Navegar(string ruta, bool guardarHistorial = true, string? seleccionar = null)
    {
        var p = PestanaActual;
        if (p == null) return;
        ruta = Normalizar(ruta);
        bool veniaDeBusqueda = QuitarModoBusqueda();
        if (string.Equals(ruta, p.Ruta, StringComparison.OrdinalIgnoreCase) && seleccionar == null) { _ = Cargar(!veniaDeBusqueda); return; }
        if (guardarHistorial) { p.Atras.Push(p.Ruta); p.Adelante.Clear(); }
        p.Ruta = ruta;
        Filtro.Text = "";
        _ = Cargar(false, seleccionar != null ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) { seleccionar } : null);
        PestanasCambiaron?.Invoke(this);
    }

    static string Normalizar(string ruta)
    {
        ruta = Environment.ExpandEnvironmentVariables(ruta.Trim().Trim('"'));
        if (ruta.Length == 0 || string.Equals(ruta, EsteEquipo, StringComparison.OrdinalIgnoreCase)) return EsteEquipo;
        if (ruta.Length == 2 && ruta[1] == ':') ruta += "\\";
        try { if (!ruta.StartsWith(@"\\")) ruta = Path.GetFullPath(ruta); } catch { }
        if (ruta.Length > 3) ruta = ruta.TrimEnd('\\', '/');
        return ruta;
    }

    public void Atras()
    {
        if (EnBusqueda) { SalirBusqueda(); return; } // Atrás desde los resultados vuelve a la carpeta
        var p = PestanaActual; if (p == null || p.Atras.Count == 0) return;
        string actual = p.Ruta;
        p.Adelante.Push(actual);
        Navegar(p.Atras.Pop(), false, actual);
    }

    public void Adelante()
    {
        var p = PestanaActual; if (p == null || p.Adelante.Count == 0) return;
        p.Atras.Push(p.Ruta);
        Navegar(p.Adelante.Pop(), false);
    }

    public void Arriba()
    {
        if (EnBusqueda) { SalirBusqueda(); return; }
        if (RutaActual == EsteEquipo) return;
        var padre = Listador.CarpetaPadre(RutaActual);
        Navegar(padre ?? EsteEquipo, true, RutaActual);
    }

    public void Refrescar()
    {
        if (EnBusqueda) BuscarEnSubcarpetas(PestanaActual!.Busqueda!);
        else _ = Cargar(conservarSeleccion: true);
    }

    // ===================== BUSCAR EN SUBCARPETAS =====================
    /// <summary>Busca por nombre en la carpeta actual y todas sus subcarpetas. Los resultados van apareciendo mientras busca.</summary>
    public async void BuscarEnSubcarpetas(string texto)
    {
        texto = texto.Trim();
        var p = PestanaActual;
        if (p == null || texto.Length == 0) return;
        string raiz = p.Ruta;
        if (RutaZip.Dividir(raiz, out _, out _)) { MostrarAviso("⚠ Dentro de un ZIP no se puede buscar en subcarpetas. Usa el filtro (escribe sin presionar Enter)."); return; }
        var raices = raiz == EsteEquipo
            ? DriveInfo.GetDrives().Where(d => { try { return d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable; } catch { return false; } }).Select(d => d.Name).ToList()
            : new List<string> { raiz };

        DetenerBusqueda();
        _carga?.Cancel();
        Vigilar(null);
        var cts = new CancellationTokenSource();
        _ctsBusqueda = cts;
        _buscando = true;
        p.Busqueda = texto;
        if (Filtro.Text != texto) { _cambiandoPestana = true; Filtro.Text = texto; _cambiandoPestana = false; }
        ColCarpeta.Width = 300;
        _todos = new();
        Lista.ItemsSource = null;
        string lugar = raiz == EsteEquipo ? "todos los discos" : TituloDe(raiz);
        MostrarAviso($"⏳ Buscando \"{texto}\" en {lugar}…");
        _progresoBusqueda = "⏳ Buscando…   ·   Esc = parar";
        ActualizarEstado();

        var cola = new ConcurrentQueue<Entrada>();
        string revisando = ""; int total = 0;
        void Volcar()
        {
            if (cts != _ctsBusqueda) return;
            bool hubo = false;
            while (cola.TryDequeue(out var en)) { _todos.Add(new ItemVista(en)); hubo = true; }
            if (hubo)
            {
                var sel = Seleccionados.Select(x => x.Ruta).ToHashSet(StringComparer.OrdinalIgnoreCase);
                Mostrar();
                foreach (var i in Lista.Items.OfType<ItemVista>().Where(i => sel.Contains(i.E.Ruta))) Lista.SelectedItems.Add(i);
                MostrarAviso(null);
            }
            if (_buscando)
            {
                _progresoBusqueda = $"⏳ Buscando… {_todos.Count} encontrados · revisando {TituloDe(revisando)}   ·   Esc = parar";
                ActualizarEstado();
            }
        }
        var reloj = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        reloj.Tick += (_, _) => Volcar();
        reloj.Start();
        bool ocultos = MostrarOcultos, detenido = false;
        string? error = null;
        try
        {
            await Task.Run(() =>
            {
                foreach (var r in raices)
                {
                    cts.Token.ThrowIfCancellationRequested();
                    try { total += Buscador.Buscar(r, texto, cola.Enqueue, (c, _) => { if (c.Length > 0) revisando = c; }, ocultos, cts.Token); }
                    catch (DirectoryNotFoundException) { }
                    if (total >= Buscador.MaximoResultados) break;
                }
            }, cts.Token);
        }
        catch (OperationCanceledException) { detenido = true; }
        catch (Exception ex) { error = ex.Message; }
        reloj.Stop();
        if (cts != _ctsBusqueda) return; // empezó otra búsqueda o se salió
        _buscando = false;
        Volcar();
        if (_todos.Count == 0)
            MostrarAviso(error != null ? "⚠ " + error :
                $"No se encontró nada con \"{texto}\" en {lugar}.\n\nPrueba con una parte del nombre, sin tildes,\no con *.pdf para ver todos los PDF.");
        _progresoBusqueda = (detenido ? "⏹ Búsqueda detenida · " : "✔ ") +
            $"{_todos.Count} encontrados en {lugar} y sus subcarpetas" +
            (_todos.Count >= Buscador.MaximoResultados ? $" (se muestran los primeros {Buscador.MaximoResultados})" : "") +
            "   ·   Esc o ◀ = volver a la carpeta";
        ActualizarEstado();
        if (Lista.Items.Count > 0 && Lista.SelectedItem == null) Lista.SelectedIndex = 0;
    }

    /// <summary>Para la búsqueda (deja lo que ya encontró).</summary>
    public void DetenerBusqueda()
    {
        _ctsBusqueda?.Cancel();
        if (_buscando)
        {
            _buscando = false;
            _progresoBusqueda = $"⏹ Búsqueda detenida · {_todos.Count} encontrados   ·   Esc o ◀ = volver a la carpeta";
            ActualizarEstado();
        }
    }

    /// <summary>Quita el modo búsqueda sin recargar. Devuelve true si estaba buscando.</summary>
    bool QuitarModoBusqueda()
    {
        var p = PestanaActual;
        if (p?.Busqueda == null) return false;
        _ctsBusqueda?.Cancel(); _ctsBusqueda = null; _buscando = false;
        p.Busqueda = null;
        ColCarpeta.Width = 0;
        _cambiandoPestana = true; Filtro.Text = ""; _cambiandoPestana = false;
        return true;
    }

    /// <summary>Sale de los resultados y vuelve a mostrar la carpeta.</summary>
    public void SalirBusqueda()
    {
        if (QuitarModoBusqueda()) _ = Cargar(conservarSeleccion: false);
    }

    /// <summary>Lee la carpeta en segundo plano: la ventana nunca se congela aunque la carpeta sea lenta o de red.</summary>
    async Task Cargar(bool conservarSeleccion, HashSet<string>? seleccionar = null)
    {
        _carga?.Cancel();
        var cts = new CancellationTokenSource();
        _carga = cts;
        string ruta = RutaActual;
        if (conservarSeleccion) seleccionar = Seleccionados.Select(x => x.Ruta).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string? foco = (Lista.SelectedItem as ItemVista)?.E.Ruta;
        Direccion.Text = ruta;
        // en rutas largas mostrar el final (la carpeta donde estás), no el comienzo
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { if (!Direccion.IsKeyboardFocused) Direccion.ScrollToHorizontalOffset(double.MaxValue); });
        BtnAtras.IsEnabled = PestanaActual?.Atras.Count > 0;
        BtnAdelante.IsEnabled = PestanaActual?.Adelante.Count > 0;

        var reloj = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        reloj.Tick += (_, _) => { reloj.Stop(); if (!cts.IsCancellationRequested) MostrarAviso("⏳ Leyendo la carpeta…"); };
        reloj.Start();
        bool ocultos = MostrarOcultos;
        List<Entrada> entradas;
        try
        {
            entradas = await Task.Run(() => ruta == EsteEquipo ? Discos() : Listador.Listar(ruta, ocultos, cts.Token), cts.Token);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            reloj.Stop();
            if (cts.IsCancellationRequested) return;
            _todos = new(); Lista.ItemsSource = null;
            MostrarAviso("⚠ No se pudo abrir esta carpeta.\n" + ex.Message);
            Estado.Text = "";
            Vigilar(null);
            return;
        }
        finally { reloj.Stop(); }
        if (cts.IsCancellationRequested) return;

        _todos = entradas.Select(e => new ItemVista(e)).ToList();
        Mostrar();
        MostrarAviso(_todos.Count == 0 ? "Esta carpeta está vacía." : null);

        // volver a marcar lo que estaba elegido
        if (seleccionar != null && seleccionar.Count > 0)
        {
            var items = Lista.Items.OfType<ItemVista>().Where(i => seleccionar.Contains(i.E.Ruta)).ToList();
            foreach (var i in items) Lista.SelectedItems.Add(i);
            var enfocar = items.FirstOrDefault(i => string.Equals(i.E.Ruta, foco, StringComparison.OrdinalIgnoreCase)) ?? items.FirstOrDefault();
            if (enfocar != null) { Lista.ScrollIntoView(enfocar); EnfocarItem(enfocar); }
        }
        else if (Lista.Items.Count > 0 && !conservarSeleccion)
        {
            Lista.SelectedIndex = 0; Lista.ScrollIntoView(Lista.Items[0]);
            if (Activo) EnfocarItem((ItemVista)Lista.Items[0]);
        }
        Vigilar(ruta == EsteEquipo || RutaZip.Dividir(ruta, out _, out _) ? null : ruta);
        ActualizarEstado();
    }

    static List<Entrada> Discos()
    {
        var l = new List<Entrada>();
        foreach (var d in DriveInfo.GetDrives())
        {
            string etiqueta = "";
            long libre = 0;
            try { if (d.IsReady) { etiqueta = d.VolumeLabel; libre = d.AvailableFreeSpace; } } catch { }
            string tipo = d.DriveType switch
            {
                DriveType.Removable => "USB", DriveType.Network => "Red", DriveType.CDRom => "CD/DVD", _ => "Disco local",
            };
            if (etiqueta.Length == 0) etiqueta = tipo;
            l.Add(new Entrada
            {
                Nombre = $"{etiqueta} ({d.Name.TrimEnd('\\')})",
                Ruta = d.Name,
                EsCarpeta = true,
                Tamano = libre,
            });
        }
        return l;
    }

    void MostrarAviso(string? texto)
    {
        Aviso.Text = texto ?? "";
        Aviso.Visibility = string.IsNullOrEmpty(texto) ? Visibility.Collapsed : Visibility.Visible;
    }

    void EnfocarItem(ItemVista item)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (Lista.ItemContainerGenerator.ContainerFromItem(item) is ListViewItem c && Activo) c.Focus();
        });
    }

    /// <summary>Si alguien agrega o borra archivos en la carpeta, la lista se actualiza sola.</summary>
    void Vigilar(string? ruta)
    {
        if (_vigilante != null) { _vigilante.EnableRaisingEvents = false; _vigilante.Dispose(); _vigilante = null; }
        if (ruta == null || !Directory.Exists(ruta)) return;
        try
        {
            _vigilante = new FileSystemWatcher(ruta)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite,
                IncludeSubdirectories = false,
                InternalBufferSize = 64 * 1024,
            };
            FileSystemEventHandler h = (_, _) => Dispatcher.BeginInvoke(() => { _refrescoDiferido.Stop(); _refrescoDiferido.Start(); });
            _vigilante.Created += h; _vigilante.Deleted += h; _vigilante.Changed += h;
            _vigilante.Renamed += (_, _) => Dispatcher.BeginInvoke(() => { _refrescoDiferido.Stop(); _refrescoDiferido.Start(); });
            _vigilante.Error += (_, _) => Dispatcher.BeginInvoke(() => { _refrescoDiferido.Stop(); _refrescoDiferido.Start(); });
            _vigilante.EnableRaisingEvents = true;
        }
        catch { _vigilante = null; }
    }

    // ===================== ORDEN Y FILTRO =====================
    void Mostrar()
    {
        IEnumerable<ItemVista> q = _todos;
        var f = Filtro.Text.Trim();
        // filtro rápido de la carpeta (sin tildes ni mayúsculas); en los resultados de búsqueda no se vuelve a filtrar
        if (f.Length > 0 && !EnBusqueda) { var cr = Buscador.Preparar(f); q = q.Where(i => Buscador.Coincide(i.Nombre, cr)); }
        Comparison<ItemVista> comp = _orden switch
        {
            "Fecha" => (a, b) => a.E.Modificado.CompareTo(b.E.Modificado),
            "Tipo" => (a, b) => { int c = string.Compare(a.Tipo, b.Tipo, StringComparison.CurrentCultureIgnoreCase); return c != 0 ? c : OrdenNatural.Instancia.Compare(a.Nombre, b.Nombre); },
            "Tamano" => (a, b) => a.E.Tamano.CompareTo(b.E.Tamano),
            "Carpeta" => (a, b) => { int c = OrdenNatural.Instancia.Compare(a.Carpeta, b.Carpeta); return c != 0 ? c : OrdenNatural.Instancia.Compare(a.Nombre, b.Nombre); },
            _ => (a, b) => OrdenNatural.Instancia.Compare(a.Nombre, b.Nombre),
        };
        var lista = q.ToList();
        lista.Sort((a, b) =>
        {
            if (a.E.EsCarpeta != b.E.EsCarpeta) return a.E.EsCarpeta ? -1 : 1; // carpetas siempre arriba
            int c = comp(a, b);
            return _ordenAsc ? c : -c;
        });
        Lista.ItemsSource = lista;
        FiltroGuia.Visibility = Filtro.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        BtnLimpiarBusqueda.Visibility = Filtro.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        ActualizarEstado();
    }

    void Encabezado_Click(object s, RoutedEventArgs e)
    {
        if (e.OriginalSource is not GridViewColumnHeader h || h.Tag is not string tag) return;
        if (_orden == tag) _ordenAsc = !_ordenAsc; else { _orden = tag; _ordenAsc = tag is "Nombre" or "Tipo"; }
        var sel = Seleccionados.Select(x => x.Ruta).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Mostrar();
        foreach (var i in Lista.Items.OfType<ItemVista>().Where(i => sel.Contains(i.E.Ruta))) Lista.SelectedItems.Add(i);
    }

    void Filtro_TextChanged(object s, TextChangedEventArgs e)
    {
        if (_cambiandoPestana) return;
        FiltroGuia.Visibility = Filtro.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        BtnLimpiarBusqueda.Visibility = Filtro.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (EnBusqueda) { if (Filtro.Text.Length == 0) SalirBusqueda(); return; } // en resultados: Enter vuelve a buscar
        Mostrar();
    }

    void Filtro_PreviewKeyDown(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_buscando) DetenerBusqueda();
            else if (EnBusqueda) SalirBusqueda();
            else { Filtro.Text = ""; EnfocarLista(); }
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            if (Filtro.Text.Trim().Length > 0) BuscarEnSubcarpetas(Filtro.Text);
            e.Handled = true;
        }
        else if (e.Key == Key.Down) { EnfocarLista(); e.Handled = true; }
    }

    void LimpiarBusqueda_Click(object s, RoutedEventArgs e)
    {
        if (EnBusqueda) SalirBusqueda(); else Filtro.Text = "";
        EnfocarLista();
    }

    public void EnfocarFiltro() { Filtro.Focus(); Filtro.SelectAll(); }
    public void EnfocarDireccion() { Direccion.Focus(); Direccion.SelectAll(); }
    public void EnfocarLista()
    {
        if (Lista.Items.Count == 0) { Lista.Focus(); return; }
        if (Lista.SelectedItem == null) Lista.SelectedIndex = 0;
        var it = (ItemVista)Lista.SelectedItem!;
        Lista.ScrollIntoView(it);
        if (Lista.ItemContainerGenerator.ContainerFromItem(it) is ListViewItem c) c.Focus(); else Lista.Focus();
    }

    // ===================== DIRECCIÓN =====================
    void Direccion_GotKeyboardFocus(object s, KeyboardFocusChangedEventArgs e) => Direccion.SelectAll();
    void Direccion_PreviewKeyDown(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            var texto = Direccion.Text;
            var r = Normalizar(texto);
            if (r != EsteEquipo && File.Exists(r) && !RutaZip.EsArchivoZip(r))
            {   // escribió la ruta de un archivo: ir a su carpeta y marcarlo
                Navegar(Path.GetDirectoryName(r)!, true, r);
            }
            else Navegar(texto);
            EnfocarLista();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape) { Direccion.Text = RutaActual; EnfocarLista(); e.Handled = true; }
    }

    void Atras_Click(object s, RoutedEventArgs e) => Atras();
    void Adelante_Click(object s, RoutedEventArgs e) => Adelante();
    void Arriba_Click(object s, RoutedEventArgs e) => Arriba();
    void Refrescar_Click(object s, RoutedEventArgs e) => Refrescar();

    // ===================== SELECCIÓN =====================
    public List<Entrada> Seleccionados => Lista.SelectedItems.OfType<ItemVista>().Select(i => i.E).ToList();
    public Entrada? Actual => (Lista.SelectedItem as ItemVista)?.E;
    public List<Entrada> Visibles => Lista.Items.OfType<ItemVista>().Select(i => i.E).ToList();

    public void SeleccionarTodo() => Lista.SelectAll();

    public void MoverSeleccion(int delta)
    {
        if (Lista.Items.Count == 0) return;
        int i = Math.Clamp(Lista.SelectedIndex + delta, 0, Lista.Items.Count - 1);
        Lista.SelectedItems.Clear();
        Lista.SelectedIndex = i;
        Lista.ScrollIntoView(Lista.Items[i]);
    }

    public void Marcar(string ruta)
    {
        var it = Lista.Items.OfType<ItemVista>().FirstOrDefault(i => string.Equals(i.E.Ruta, ruta, StringComparison.OrdinalIgnoreCase));
        if (it == null) { Navegar(RutaActual, false, ruta); return; }
        Lista.SelectedItems.Clear(); Lista.SelectedItem = it; Lista.ScrollIntoView(it); EnfocarItem(it);
    }

    void Lista_SelectionChanged(object s, SelectionChangedEventArgs e) { ActualizarEstado(); SeleccionCambio?.Invoke(this); }
    void Lista_GotKeyboardFocus(object s, KeyboardFocusChangedEventArgs e) => Activado?.Invoke(this);

    void ActualizarEstado()
    {
        int total = Lista.Items.Count;
        var sel = Seleccionados;
        string t;
        if (EnBusqueda) t = _progresoBusqueda;
        else
        {
            t = total == 1 ? "1 elemento" : $"{total} elementos";
            if (_todos.Count != total) t += $" (de {_todos.Count} en esta carpeta)   ·   Enter = buscar también en subcarpetas";
        }
        if (sel.Count > 0)
        {
            long bytes = sel.Where(x => !x.EsCarpeta).Sum(x => x.Tamano);
            t += "   ·   " + (sel.Count == 1 ? "1 elegido" : $"{sel.Count} elegidos") + (bytes > 0 ? $" ({Formato.Tamano(bytes)})" : "");
        }
        if (RutaZip.Dividir(RutaActual, out _, out _)) t += "   ·   🗜 dentro de ZIP (solo lectura)";
        Estado.Text = t;
    }

    void Lista_MouseDoubleClick(object s, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(Lista, d) is ListViewItem c && c.DataContext is ItemVista it)
            AbrirPedido?.Invoke(this, it.E);
    }

    // ===================== MENÚ =====================
    void Lista_ContextMenuOpening(object s, ContextMenuEventArgs e)
    {
        // clic derecho en espacio vacío: quitar selección (para menú de la carpeta)
        if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(Lista, d) is null)
            Lista.SelectedItems.Clear();
        var menu = Lista.ContextMenu!;
        menu.Items.Clear();
        menu.FontSize = FontSize;
        MenuPedido?.Invoke(this, menu);
        if (menu.Items.Count == 0) e.Handled = true;
    }

    // ===================== ARRASTRAR Y SOLTAR =====================
    void Lista_PreviewMouseLeftButtonDown(object s, MouseButtonEventArgs e)
    {
        _inicioArrastre = e.GetPosition(null);
        _puedeArrastrar = e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(Lista, d) is ListViewItem;
    }

    void Lista_PreviewMouseMove(object s, MouseEventArgs e)
    {
        if (!_puedeArrastrar || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(null);
        if (Math.Abs(p.X - _inicioArrastre.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(p.Y - _inicioArrastre.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _puedeArrastrar = false;
        var rutas = Seleccionados.Where(x => !x.DentroDeZip && x.Ruta.Length > 3).Select(x => x.Ruta).ToArray();
        if (rutas.Length == 0) return;
        var datos = new DataObject(DataFormats.FileDrop, rutas);
        DragDrop.DoDragDrop(Lista, datos, DragDropEffects.Copy | DragDropEffects.Move);
    }

    string DestinoDeSoltar(DragEventArgs e)
    {
        // soltar encima de una carpeta = dentro de esa carpeta
        if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(Lista, d) is ListViewItem c &&
            c.DataContext is ItemVista it && it.E.EsCarpeta && !it.E.DentroDeZip)
            return it.E.Ruta;
        return RutaActual;
    }

    void Lista_DragOver(object s, DragEventArgs e)
    {
        string destino = DestinoDeSoltar(e);
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) || destino == EsteEquipo || RutaZip.Dividir(destino, out _, out _))
        { e.Effects = DragDropEffects.None; e.Handled = true; return; }
        var rutas = (string[])e.Data.GetData(DataFormats.FileDrop);
        e.Effects = DecidirMover(e.KeyStates, rutas, destino) ? DragDropEffects.Move : DragDropEffects.Copy;
        e.Handled = true;
    }

    void Lista_Drop(object s, DragEventArgs e)
    {
        string destino = DestinoDeSoltar(e);
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) || destino == EsteEquipo) return;
        var rutas = (string[])e.Data.GetData(DataFormats.FileDrop);
        if (rutas.Length == 0) return;
        ArchivosSoltados?.Invoke(this, rutas, destino, DecidirMover(e.KeyStates, rutas, destino));
        e.Handled = true;
    }

    /// <summary>Como en Windows: mismo disco = mover; otro disco = copiar. Ctrl fuerza copiar, Shift fuerza mover.</summary>
    static bool DecidirMover(DragDropKeyStates k, string[] rutas, string destino)
    {
        if ((k & DragDropKeyStates.ControlKey) != 0) return false;
        if ((k & DragDropKeyStates.ShiftKey) != 0) return true;
        try
        {
            return string.Equals(Path.GetPathRoot(rutas[0]), Path.GetPathRoot(destino), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }
}
