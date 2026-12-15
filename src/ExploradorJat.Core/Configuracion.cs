using System.Text.Json;

namespace ExploradorJat.Core;

/// <summary>Lo que el programa recuerda entre usos.</summary>
public sealed class Configuracion
{
    public int Version { get; set; } = 1;
    public List<string> Favoritos { get; set; } = new();
    public List<string> PestanasIzquierda { get; set; } = new();
    public List<string> PestanasDerecha { get; set; } = new();
    public bool DosPaneles { get; set; } = true;
    public bool VistaPrevia { get; set; } = true;
    public bool MostrarOcultos { get; set; } = false;
    public double TamanoLetra { get; set; } = 16;
    public double AnchoVentana { get; set; } = 1280;
    public double AltoVentana { get; set; } = 760;
    public bool Maximizada { get; set; } = true;
    public DateTime Guardado { get; set; }
}

/// <summary>
/// Guarda la configuración en dos lugares (regla fija de respaldo de los programas JAT):
/// 1) %AppData%\Explorador JAT\configuracion.json
/// 2) Documentos\Explorador JAT\respaldo_configuracion.json  (sobrevive si se desinstala o se borra AppData)
/// </summary>
public sealed class AlmacenConfiguracion
{
    public string RutaPrincipal { get; }
    public string RutaRespaldo { get; }
    static readonly JsonSerializerOptions Opciones = new() { WriteIndented = true };

    public AlmacenConfiguracion(string rutaPrincipal, string rutaRespaldo)
    { RutaPrincipal = rutaPrincipal; RutaRespaldo = rutaRespaldo; }

    public static AlmacenConfiguracion PorDefecto() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Explorador JAT", "configuracion.json"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Explorador JAT", "respaldo_configuracion.json"));

    /// <summary>Lee la principal; si falta o está dañada, usa el respaldo; si no hay ninguna, valores iniciales.</summary>
    public (Configuracion config, string origen) Cargar()
    {
        foreach (var (ruta, origen) in new[] { (RutaPrincipal, "principal"), (RutaRespaldo, "respaldo") })
        {
            try
            {
                if (!File.Exists(ruta)) continue;
                var c = JsonSerializer.Deserialize<Configuracion>(File.ReadAllText(ruta));
                if (c != null) return (Arreglar(c), origen);
            }
            catch { /* dañada: probar la siguiente */ }
        }
        return (new Configuracion(), "nueva");
    }

    static Configuracion Arreglar(Configuracion c)
    {
        c.Favoritos ??= new(); c.PestanasIzquierda ??= new(); c.PestanasDerecha ??= new();
        if (c.TamanoLetra < 10 || c.TamanoLetra > 40) c.TamanoLetra = 16;
        return c;
    }

    /// <summary>Guarda en los dos lugares. Escribe primero a un temporal para no dejar un archivo a medias.</summary>
    public List<string> Guardar(Configuracion c)
    {
        c.Guardado = DateTime.Now;
        string json = JsonSerializer.Serialize(c, Opciones);
        var errores = new List<string>();
        foreach (var ruta in new[] { RutaPrincipal, RutaRespaldo })
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
                string tmp = ruta + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, ruta, overwrite: true);
            }
            catch (Exception ex) { errores.Add($"{ruta}: {ex.Message}"); }
        }
        return errores;
    }
}
