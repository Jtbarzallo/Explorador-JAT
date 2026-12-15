using System.IO.Compression;

namespace ExploradorJat.Core;

/// <summary>Lee el contenido de una carpeta real o de una carpeta dentro de un ZIP.</summary>
public static class Listador
{
    public static List<Entrada> Listar(string ruta, bool mostrarOcultos = false, CancellationToken ct = default)
    {
        if (RutaZip.Dividir(ruta, out var zip, out var interior))
            return ListarZip(zip, interior, ct);

        if (!Directory.Exists(ruta))
            throw new DirectoryNotFoundException($"No existe la carpeta: {ruta}");

        var opciones = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            AttributesToSkip = mostrarOcultos ? 0 : (FileAttributes.Hidden | FileAttributes.System),
            ReturnSpecialDirectories = false,
        };

        var lista = new List<Entrada>();
        foreach (var info in new DirectoryInfo(ruta).EnumerateFileSystemInfos("*", opciones))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                bool carpeta = (info.Attributes & FileAttributes.Directory) != 0;
                lista.Add(new Entrada
                {
                    Nombre = info.Name,
                    Ruta = info.FullName,
                    EsCarpeta = carpeta,
                    Tamano = carpeta ? 0 : ((FileInfo)info).Length,
                    Modificado = info.LastWriteTime,
                    EsZip = !carpeta && RutaZip.EsArchivoZip(info.Name),
                    Oculto = (info.Attributes & FileAttributes.Hidden) != 0,
                });
            }
            catch (IOException) { /* archivo que desapareció mientras se leía */ }
            catch (UnauthorizedAccessException) { }
        }
        Ordenar(lista);
        return lista;
    }

    public static void Ordenar(List<Entrada> lista) =>
        lista.Sort((a, b) => a.EsCarpeta != b.EsCarpeta ? (a.EsCarpeta ? -1 : 1) : OrdenNatural.Instancia.Compare(a.Nombre, b.Nombre));

    static List<Entrada> ListarZip(string zip, string interior, CancellationToken ct)
    {
        string prefijo = interior.Length == 0 ? "" : interior.TrimEnd('/') + "/";
        var carpetas = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        var lista = new List<Entrada>();
        bool existeInterior = interior.Length == 0;

        using var archivo = ZipFile.OpenRead(zip);
        foreach (var e in archivo.Entries)
        {
            ct.ThrowIfCancellationRequested();
            string nombreCompleto = e.FullName.Replace('\\', '/');
            if (!nombreCompleto.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase)) continue;
            existeInterior = true;
            string resto = nombreCompleto[prefijo.Length..];
            if (resto.Length == 0) continue;
            int barra = resto.IndexOf('/');
            if (barra >= 0)
            {
                string carpeta = resto[..barra];
                if (carpeta.Length > 0 && !carpetas.ContainsKey(carpeta))
                    carpetas[carpeta] = e.LastWriteTime.LocalDateTime;
            }
            else
            {
                lista.Add(new Entrada
                {
                    Nombre = resto,
                    Ruta = RutaZip.Unir(zip, prefijo + resto),
                    Tamano = e.Length,
                    Modificado = e.LastWriteTime.LocalDateTime,
                    DentroDeZip = true,
                    EsZip = false, // un ZIP dentro de otro ZIP no se abre como carpeta
                });
            }
        }
        if (!existeInterior)
            throw new DirectoryNotFoundException($"No existe esa carpeta dentro del ZIP: {interior}");

        foreach (var (nombre, fecha) in carpetas)
            lista.Add(new Entrada
            {
                Nombre = nombre,
                Ruta = RutaZip.Unir(zip, prefijo + nombre),
                EsCarpeta = true,
                Modificado = fecha,
                DentroDeZip = true,
            });
        Ordenar(lista);
        return lista;
    }

    /// <summary>Carpeta de arriba (sirve también dentro de ZIP). Devuelve null si ya está en la raíz.</summary>
    public static string? CarpetaPadre(string ruta)
    {
        if (RutaZip.Dividir(ruta, out var zip, out var interior))
        {
            if (interior.Length == 0) return Path.GetDirectoryName(zip);
            int barra = interior.LastIndexOf('/');
            return barra < 0 ? zip : RutaZip.Unir(zip, interior[..barra]);
        }
        var limpia = ruta.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (limpia.Length == 0) return null;
        return Path.GetDirectoryName(limpia) ?? null;
    }
}
