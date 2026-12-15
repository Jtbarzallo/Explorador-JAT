using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace ExploradorJat;

public partial class App : Application
{
    public static string CarpetaDocumentos => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Explorador JAT");

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += AlFallar;
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Anotar(a.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, a) => { Anotar(a.Exception); a.SetObserved(); };
        Recortes.Registro.Anotar = Anotar;
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        Actualizador.LimpiarRestos();
        // Modo oculto para sacar capturas de pantalla en GitHub: --capturas <carpeta demo> <carpeta salida>
        if (e.Args.Length >= 3 && e.Args[0] == "--capturas")
            ExploradorJat.MainWindow.ModoCapturas = (e.Args[1], e.Args[2]);
        base.OnStartup(e);
    }

    void AlFallar(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Anotar(e.Exception);
        MessageBox.Show("Algo salió mal, pero el programa sigue funcionando.\n\n" + e.Exception.Message +
                        "\n\nSe anotó el detalle en Documentos\\Explorador JAT\\errores.log",
                        "Explorador JAT", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }

    public static void Anotar(Exception? ex)
    {
        if (ex == null) return;
        try
        {
            Directory.CreateDirectory(CarpetaDocumentos);
            File.AppendAllText(Path.Combine(CarpetaDocumentos, "errores.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] v{Actualizador.VersionActual} {ex}\n\n");
        }
        catch { }
    }
}
