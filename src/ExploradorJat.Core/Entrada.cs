namespace ExploradorJat.Core;

/// <summary>Un archivo o carpeta tal como se muestra en la lista.</summary>
public sealed class Entrada
{
    public required string Nombre { get; init; }
    /// <summary>Ruta completa. Dentro de un ZIP es una ruta virtual: C:\x\a.zip\carpeta\archivo.txt</summary>
    public required string Ruta { get; init; }
    public bool EsCarpeta { get; init; }
    public long Tamano { get; init; }
    public DateTime Modificado { get; init; }
    /// <summary>Es un archivo .zip que se puede abrir como carpeta.</summary>
    public bool EsZip { get; init; }
    /// <summary>La entrada vive dentro de un ZIP (solo lectura).</summary>
    public bool DentroDeZip { get; init; }
    public bool Oculto { get; init; }

    public string Extension => EsCarpeta ? "" : System.IO.Path.GetExtension(Nombre).ToLowerInvariant();

    public string TipoTexto => EsCarpeta ? "Carpeta"
        : EsZip ? "ZIP (se abre como carpeta)"
        : Extension.Length > 1 ? "Archivo " + Extension[1..].ToUpperInvariant() : "Archivo";

    public string TamanoTexto => EsCarpeta ? "" : Formato.Tamano(Tamano);
    public string ModificadoTexto => Modificado == default ? "" : Modificado.ToString("dd/MM/yyyy HH:mm");
}

public static class Formato
{
    public static string Tamano(long bytes)
    {
        string[] u = { "bytes", "KB", "MB", "GB", "TB" };
        double v = bytes; int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return i == 0 ? $"{bytes} bytes" : $"{v:0.#} {u[i]}";
    }
}
