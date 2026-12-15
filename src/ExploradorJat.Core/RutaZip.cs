namespace ExploradorJat.Core;

/// <summary>
/// Reconoce rutas que entran a un ZIP como si fuera carpeta:
/// C:\Descargas\fotos.zip\vacaciones\playa.jpg  →  zip = C:\Descargas\fotos.zip, interior = vacaciones/playa.jpg
/// </summary>
public static class RutaZip
{
    public static bool EsArchivoZip(string ruta) =>
        ruta.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    public static bool Dividir(string ruta, out string zip, out string interior)
    {
        zip = ""; interior = "";
        if (string.IsNullOrWhiteSpace(ruta)) return false;
        if (Directory.Exists(ruta)) return false;

        char sep = Path.DirectorySeparatorChar;
        string normal = ruta.Replace('/', sep).Replace('\\', sep).TrimEnd(sep);
        if (normal.Length == 0) return false;

        // Recorre de izquierda a derecha buscando el primer segmento que sea un .zip existente
        int pos = 0;
        while (pos <= normal.Length)
        {
            int sig = normal.IndexOf(sep, pos);
            string prefijo = sig < 0 ? normal : normal[..sig];
            if (prefijo.Length > 0 && EsArchivoZip(prefijo) && File.Exists(prefijo))
            {
                zip = prefijo;
                interior = sig < 0 ? "" : normal[(sig + 1)..].Replace(sep, '/').Trim('/');
                return true;
            }
            if (sig < 0) break;
            pos = sig + 1;
        }
        return false;
    }

    /// <summary>Arma la ruta virtual para mostrar.</summary>
    public static string Unir(string zip, string interior) =>
        interior.Length == 0 ? zip : zip + Path.DirectorySeparatorChar + interior.Replace('/', Path.DirectorySeparatorChar);
}
