using System.Windows;
using ExploradorJat.Core;

namespace ExploradorJat;

public partial class VentanaRenombrar : Window
{
    readonly IReadOnlyList<string> _rutas;
    List<FilaRenombrar> _filas = new();
    bool _listo;
    public Operacion? Resultado { get; private set; }

    public VentanaRenombrar(Window dueno, IReadOnlyList<string> rutas)
    {
        InitializeComponent();
        Owner = dueno; FontSize = dueno.FontSize;
        _rutas = rutas;
        _listo = true;
        Calcular();
        Loaded += (_, _) => Plantilla.Focus();
    }

    void Cambio(object s, RoutedEventArgs e) { if (_listo) Calcular(); }

    ReglasRenombrar Reglas() => new()
    {
        Plantilla = Plantilla.Text,
        Buscar = Buscar.Text,
        ReemplazarCon = Reemplazar.Text,
        Prefijo = Prefijo.Text,
        Sufijo = Sufijo.Text,
        NumeroInicial = int.TryParse(Inicio.Text.Trim(), out var n) ? n : 1,
        Digitos = Digitos.SelectedIndex + 1,
        Letras = (CambioLetras)Math.Max(0, Letras.SelectedIndex),
        CambiarExtension = CambiarExtension.IsChecked == true,
    };

    void Calcular()
    {
        _filas = Renombrador.Vista(_rutas, Reglas());
        Vista.ItemsSource = _filas;
        int listos = _filas.Count(f => f.Estado == EstadoNombre.Listo);
        int malos = _filas.Count(f => f.Estado is EstadoNombre.Repetido or EstadoNombre.YaExiste or EstadoNombre.Invalido);
        Resumen.Text = malos > 0
            ? $"⚠ {malos} nombres con problema (en rojo). Corrígelos para poder renombrar."
            : $"{_filas.Count} elegidos · {listos} cambiarán de nombre";
        Resumen.Foreground = malos > 0 ? (System.Windows.Media.Brush)FindResource("Rojo") : System.Windows.Media.Brushes.Black;
        Aplicar.IsEnabled = malos == 0 && listos > 0;
    }

    void Aplicar_Click(object s, RoutedEventArgs e)
    {
        try
        {
            Calcular(); // volver a revisar justo antes, por si algo cambió en la carpeta
            if (!Aplicar.IsEnabled) return;
            Resultado = Renombrador.Aplicar(_filas);
            DialogResult = true;
        }
        catch (OperacionIncompleta oi)
        {
            Resultado = oi.Hecho;
            MessageBox.Show(this, "No se pudo terminar: " + oi.Message + "\nLo que quedó a medias volvió a su nombre.", "Renombrar varios",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Renombrar varios", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
