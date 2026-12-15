using System.Globalization;
using System.IO.Enumeration;
using System.Text;

namespace ExploradorJat.Core;

/// <summary>
/// Busca archivos y carpetas por nombre dentro de una carpeta y TODAS sus subcarpetas.
/// - No le importan mayúsculas ni tildes: "cancion" encuentra "Canción.mp3".
/// - Varias palabras: tienen que estar todas ("factura enero" encuentra "Enero - Factura 12.pdf").
/// - Comodines: "*.pdf" encuentra todos los PDF; "foto??.jpg" también funciona.
/// </summary>
public static class Buscador
{
    public const int MaximoResultados = 5000;

    public sealed record Criterio(string[] Palabras, string? Patron);

    public static Criterio Preparar(string texto)
    {
        texto = (texto ?? "").Trim();
        if (texto.IndexOfAny(new[] { '*', '?' }) >= 0)
            return new Criterio(Array.Empty<string>(), SinTildes(texto));
        var palabras = SinTildes(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return new Criterio(palabras, null);
    }

    public static bool Coincide(string nombre, Criterio c)
    {
        var n = SinTildes(nombre);
        if (c.Patron != null) return FileSystemName.MatchesSimpleExpression(c.Patron, n, ignoreCase: true);
        if (c.Palabras.Length == 0) return false;
        foreach (var p in c.Palabras)
            if (n.IndexOf(p, StringComparison.OrdinalIgnoreCase) < 0) return false;
        return true;
    }

    /// <summary>"Canción Ñandú" → "cancion nandu" (para comparar sin tildes).</summary>
    public static string SinTildes(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var ch in d)
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    /// <summary>
    /// Recorre la carpeta y sus subcarpetas. Llama a <paramref name="alEncontrar"/> por cada resultado
    /// (en el hilo de la búsqueda) y a <paramref name="avance"/> con la carpeta que está revisando.
    /// Se salta carpetas sin permiso, ocultas y de sistema (salvo que se pida verlas). Devuelve cuántos encontró.
    /// </summary>
    public static int Buscar(string raiz, string texto, Action<Entrada> alEncontrar, Action<string, int>? avance = null,
        bool incluirOcultos = false, CancellationToken ct = default)
    {
        var c = Preparar(texto);
        if (c.Patron == null && c.Palabras.Length == 0) return 0;
        if (!Directory.Exists(raiz)) throw new DirectoryNotFoundException($"No existe la carpeta: {raiz}");

        var omitir = incluirOcultos ? (FileAttributes)0 : (FileAttributes.Hidden | FileAttributes.System);
        var opciones = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = false, AttributesToSkip = omitir, ReturnSpecialDirectories = false };
        int encontrados = 0, revisadas = 0;
        var pendientes = new Stack<string>();
        pendientes.Push(raiz);
        while (pendientes.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var carpeta = pendientes.Pop();
            revisadas++;
            if (revisadas % 25 == 1) avance?.Invoke(carpeta, encontrados);
            IEnumerable<FileSystemInfo> hijos;
            try { hijos = new DirectoryInfo(carpeta).EnumerateFileSystemInfos("*", opciones); }
            catch { continue; }
            var subcarpetas = new List<string>();
            try
            {
                foreach (var info in hijos)
                {
                    ct.ThrowIfCancellationRequested();
                    bool esCarpeta = (info.Attributes & FileAttributes.Directory) != 0;
                    // no entrar a accesos directos de carpeta (evita vueltas infinitas)
                    if (esCarpeta && (info.Attributes & FileAttributes.ReparsePoint) == 0) subcarpetas.Add(info.FullName);
                    if (!Coincide(info.Name, c)) continue;
                    long tam = 0;
                    try { if (!esCarpeta) tam = ((FileInfo)info).Length; } catch { }
                    alEncontrar(new Entrada
                    {
                        Nombre = info.Name, Ruta = info.FullName, EsCarpeta = esCarpeta, Tamano = tam,
                        Modificado = info.LastWriteTime, EsZip = !esCarpeta && RutaZip.EsArchivoZip(info.Name),
                        Oculto = (info.Attributes & FileAttributes.Hidden) != 0,
                    });
                    if (++encontrados >= MaximoResultados) return encontrados;
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            // en orden alfabético, para que los resultados salgan ordenados por carpeta
            subcarpetas.Sort(OrdenNatural.Instancia);
            for (int i = subcarpetas.Count - 1; i >= 0; i--) pendientes.Push(subcarpetas[i]);
        }
        avance?.Invoke("", encontrados);
        return encontrados;
    }
}
