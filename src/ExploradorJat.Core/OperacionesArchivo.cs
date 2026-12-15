using System.IO.Compression;

namespace ExploradorJat.Core;

public sealed record Progreso(int Hechos, int Total, string Actual);

/// <summary>Copiar, mover, borrar, crear carpetas, ZIP. Todo devuelve una Operacion para poder Deshacer.</summary>
public static class OperacionesArchivo
{
    static readonly char[] Prohibidos = Path.GetInvalidFileNameChars()
        .Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' }).Distinct().ToArray();

    static readonly HashSet<string> Reservados = new(StringComparer.OrdinalIgnoreCase)
    { "CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9",
      "LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9" };

    /// <summary>Devuelve null si el nombre sirve, o el motivo si no sirve.</summary>
    public static string? ValidarNombre(string nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre)) return "El nombre está vacío.";
        if (nombre.IndexOfAny(Prohibidos) >= 0) return "No puede tener estos signos:  \\ / : * ? \" < > |";
        if (nombre.EndsWith(' ') || nombre.EndsWith('.')) return "No puede terminar en espacio ni en punto.";
        if (nombre.Length > 240) return "El nombre es demasiado largo.";
        var sinExt = Path.GetFileNameWithoutExtension(nombre);
        if (Reservados.Contains(sinExt)) return $"\"{sinExt}\" es un nombre reservado de Windows.";
        return null;
    }

    static bool Existe(string r) => File.Exists(r) || Directory.Exists(r);

    /// <summary>Si "foto.jpg" ya existe devuelve "foto (2).jpg", "foto (3).jpg"…</summary>
    public static string RutaLibre(string carpeta, string nombre)
    {
        string ruta = Path.Combine(carpeta, nombre);
        if (!Existe(ruta)) return ruta;
        bool esCarpeta = Directory.Exists(ruta) && !File.Exists(ruta);
        string baseN = esCarpeta ? nombre : Path.GetFileNameWithoutExtension(nombre);
        string ext = esCarpeta ? "" : Path.GetExtension(nombre);
        // si ya termina en " (n)" se sigue contando desde ahí
        var m = System.Text.RegularExpressions.Regex.Match(baseN, @"^(.*) \((\d+)\)$");
        int n = 2;
        if (m.Success) { baseN = m.Groups[1].Value; n = int.Parse(m.Groups[2].Value) + 1; }
        while (true)
        {
            ruta = Path.Combine(carpeta, $"{baseN} ({n}){ext}");
            if (!Existe(ruta)) return ruta;
            n++;
        }
    }

    static string Normal(string r) => Path.GetFullPath(r).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    static bool EsDentroDe(string hijo, string padre)
    {
        var h = Normal(hijo) + Path.DirectorySeparatorChar;
        var p = Normal(padre) + Path.DirectorySeparatorChar;
        return h.StartsWith(p, StringComparison.OrdinalIgnoreCase);
    }

    static void NoEnZip(string destino)
    {
        if (RutaZip.Dividir(destino, out _, out _))
            throw new InvalidOperationException("Dentro de un ZIP solo se puede mirar y sacar archivos, no guardar. Saca primero los archivos con \"Extraer aquí\".");
    }

    // ---------------- COPIAR ----------------
    public static Operacion Copiar(IReadOnlyList<string> fuentes, string carpetaDestino,
        IProgress<Progreso>? progreso = null, CancellationToken ct = default)
    {
        NoEnZip(carpetaDestino);
        if (!Directory.Exists(carpetaDestino)) throw new DirectoryNotFoundException($"No existe la carpeta destino: {carpetaDestino}");
        var op = new Operacion { Descripcion = fuentes.Count == 1 ? $"Copiar \"{Path.GetFileName(fuentes[0])}\"" : $"Copiar {fuentes.Count} elementos" };
        try
        {
            for (int i = 0; i < fuentes.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var f = fuentes[i];
                progreso?.Report(new Progreso(i, fuentes.Count, Path.GetFileName(f)));
                string nombre = Path.GetFileName(f.TrimEnd(Path.DirectorySeparatorChar));

                if (RutaZip.Dividir(f, out var zip, out var interior))
                {
                    string dz = RutaLibre(carpetaDestino, nombre);
                    ExtraerDeZip(zip, interior, dz, ct);
                    op.Pasos.Add(new Paso(TipoPaso.Copiado, f, dz));
                    continue;
                }
                if (Directory.Exists(f) && EsDentroDe(carpetaDestino, f))
                    throw new InvalidOperationException($"No se puede copiar la carpeta \"{nombre}\" dentro de sí misma.");
                if (!Existe(f)) throw new FileNotFoundException($"Ya no existe: {f}");

                string destino = RutaLibre(carpetaDestino, nombre);
                if (Directory.Exists(f)) CopiarCarpeta(f, destino, ct);
                else File.Copy(f, destino, overwrite: false);
                op.Pasos.Add(new Paso(TipoPaso.Copiado, f, destino));
            }
            progreso?.Report(new Progreso(fuentes.Count, fuentes.Count, ""));
        }
        catch (Exception ex) { throw new OperacionIncompleta(op, ex); }
        return op;
    }

    public static void CopiarCarpeta(string origen, string destino, CancellationToken ct = default)
    {
        Directory.CreateDirectory(destino);
        foreach (var archivo in Directory.EnumerateFiles(origen))
        {
            ct.ThrowIfCancellationRequested();
            File.Copy(archivo, Path.Combine(destino, Path.GetFileName(archivo)), overwrite: false);
        }
        foreach (var sub in Directory.EnumerateDirectories(origen))
            CopiarCarpeta(sub, Path.Combine(destino, Path.GetFileName(sub)), ct);
    }

    // ---------------- MOVER ----------------
    public static Operacion Mover(IReadOnlyList<string> fuentes, string carpetaDestino,
        IProgress<Progreso>? progreso = null, CancellationToken ct = default)
    {
        NoEnZip(carpetaDestino);
        if (!Directory.Exists(carpetaDestino)) throw new DirectoryNotFoundException($"No existe la carpeta destino: {carpetaDestino}");
        var op = new Operacion { Descripcion = fuentes.Count == 1 ? $"Mover \"{Path.GetFileName(fuentes[0])}\"" : $"Mover {fuentes.Count} elementos" };
        try
        {
            for (int i = 0; i < fuentes.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var f = fuentes[i];
                progreso?.Report(new Progreso(i, fuentes.Count, Path.GetFileName(f)));
                if (RutaZip.Dividir(f, out _, out _))
                    throw new InvalidOperationException("Lo que está dentro de un ZIP no se puede mover, solo copiar (extraer).");
                if (!Existe(f)) throw new FileNotFoundException($"Ya no existe: {f}");
                string nombre = Path.GetFileName(f.TrimEnd(Path.DirectorySeparatorChar));
                var padre = Path.GetDirectoryName(Normal(f));
                if (padre != null && string.Equals(Normal(padre), Normal(carpetaDestino), StringComparison.OrdinalIgnoreCase))
                    continue; // ya está en esa carpeta
                if (Directory.Exists(f) && EsDentroDe(carpetaDestino, f))
                    throw new InvalidOperationException($"No se puede mover la carpeta \"{nombre}\" dentro de sí misma.");
                string destino = RutaLibre(carpetaDestino, nombre);
                MoverUno(f, destino, ct);
                op.Pasos.Add(new Paso(TipoPaso.Movido, f, destino));
            }
            progreso?.Report(new Progreso(fuentes.Count, fuentes.Count, ""));
        }
        catch (Exception ex) { throw new OperacionIncompleta(op, ex); }
        return op;
    }

    /// <summary>Mueve un archivo o carpeta. Si es a otro disco copia y luego borra el original.</summary>
    public static void MoverUno(string origen, string destino, CancellationToken ct = default)
    {
        bool mismoDisco = string.Equals(Path.GetPathRoot(Path.GetFullPath(origen)), Path.GetPathRoot(Path.GetFullPath(destino)), StringComparison.OrdinalIgnoreCase);
        if (File.Exists(origen))
        {
            File.Move(origen, destino, overwrite: false); // File.Move ya sabe cruzar discos
            return;
        }
        if (mismoDisco)
        {
            // Cambiar solo mayúsculas/minúsculas ("foto" → "Foto") necesita un paso intermedio en Windows
            if (string.Equals(origen, destino, StringComparison.OrdinalIgnoreCase) && origen != destino)
            {
                string tmp = destino + ".jat_tmp_" + Guid.NewGuid().ToString("N")[..6];
                Directory.Move(origen, tmp);
                Directory.Move(tmp, destino);
            }
            else Directory.Move(origen, destino);
            return;
        }
        CopiarCarpeta(origen, destino, ct);
        Directory.Delete(origen, recursive: true);
    }

    // ---------------- BORRAR (a la Papelera) ----------------
    public static Operacion Eliminar(IReadOnlyList<string> fuentes, IPapelera papelera)
    {
        var op = new Operacion { Descripcion = fuentes.Count == 1 ? $"Eliminar \"{Path.GetFileName(fuentes[0])}\"" : $"Eliminar {fuentes.Count} elementos" };
        try
        {
            foreach (var f in fuentes)
            {
                if (RutaZip.Dividir(f, out _, out _))
                    throw new InvalidOperationException("No se puede borrar dentro de un ZIP (es solo lectura).");
                if (!Existe(f)) continue;
                papelera.Enviar(f);
                op.Pasos.Add(new Paso(TipoPaso.Papelera, f, f));
            }
        }
        catch (Exception ex) { throw new OperacionIncompleta(op, ex); }
        return op;
    }

    // ---------------- NUEVA CARPETA / RENOMBRAR ----------------
    public static (Operacion op, string ruta) NuevaCarpeta(string padre, string nombre = "Nueva carpeta")
    {
        NoEnZip(padre);
        var error = ValidarNombre(nombre);
        if (error != null) throw new ArgumentException(error);
        string ruta = RutaLibre(padre, nombre);
        Directory.CreateDirectory(ruta);
        var op = new Operacion { Descripcion = $"Crear carpeta \"{Path.GetFileName(ruta)}\"" };
        op.Pasos.Add(new Paso(TipoPaso.CarpetaCreada, ruta, ruta));
        return (op, ruta);
    }

    public static (Operacion op, string ruta) Renombrar(string ruta, string nuevoNombre)
    {
        NoEnZip(ruta);
        var error = ValidarNombre(nuevoNombre);
        if (error != null) throw new ArgumentException(error);
        string carpeta = Path.GetDirectoryName(Normal(ruta))!;
        string destino = Path.Combine(carpeta, nuevoNombre);
        bool soloMayus = string.Equals(Normal(ruta), destino, StringComparison.OrdinalIgnoreCase);
        if (!soloMayus && Existe(destino)) throw new IOException($"Ya existe \"{nuevoNombre}\" en esta carpeta.");
        var op = new Operacion { Descripcion = $"Renombrar \"{Path.GetFileName(ruta)}\" a \"{nuevoNombre}\"" };
        if (Normal(ruta) == destino) return (op, destino);
        if (soloMayus && File.Exists(ruta))
        {
            string tmp = destino + ".jat_tmp_" + Guid.NewGuid().ToString("N")[..6];
            File.Move(ruta, tmp); File.Move(tmp, destino);
        }
        else MoverUno(ruta, destino);
        op.Pasos.Add(new Paso(TipoPaso.Renombrado, Normal(ruta), destino));
        return (op, destino);
    }

    // ---------------- ZIP ----------------
    /// <summary>Saca un archivo o una carpeta de dentro de un ZIP hacia la ruta destino.</summary>
    public static void ExtraerDeZip(string zip, string interior, string destino, CancellationToken ct = default)
    {
        using var archivo = ZipFile.OpenRead(zip);
        interior = interior.Trim('/');
        var exacta = archivo.Entries.FirstOrDefault(e => !e.FullName.EndsWith('/') &&
            string.Equals(e.FullName.Replace('\\', '/').Trim('/'), interior, StringComparison.OrdinalIgnoreCase));
        if (exacta != null && interior.Length > 0)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destino))!);
            exacta.ExtractToFile(destino, overwrite: false);
            File.SetLastWriteTime(destino, exacta.LastWriteTime.LocalDateTime);
            return;
        }
        string prefijo = interior.Length == 0 ? "" : interior + "/";
        string raiz = Path.GetFullPath(destino) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(destino);
        bool alguno = false;
        foreach (var e in archivo.Entries)
        {
            ct.ThrowIfCancellationRequested();
            string n = e.FullName.Replace('\\', '/');
            if (!n.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase)) continue;
            string resto = n[prefijo.Length..];
            if (resto.Length == 0) continue;
            alguno = true;
            string salida = Path.GetFullPath(Path.Combine(destino, resto.Replace('/', Path.DirectorySeparatorChar)));
            // Protección: un ZIP malicioso no puede escribir fuera de la carpeta destino
            if (!salida.StartsWith(raiz, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"El ZIP intenta escribir fuera de la carpeta: {e.FullName}");
            if (n.EndsWith('/')) { Directory.CreateDirectory(salida); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(salida)!);
            e.ExtractToFile(salida, overwrite: false);
        }
        if (!alguno && interior.Length > 0)
            throw new FileNotFoundException($"No encontré \"{interior}\" dentro del ZIP.");
    }

    /// <summary>"Extraer aquí": crea una carpeta con el nombre del ZIP y saca todo.</summary>
    public static (Operacion op, string carpeta) ExtraerAqui(string zip, CancellationToken ct = default)
    {
        string padre = Path.GetDirectoryName(Path.GetFullPath(zip))!;
        string carpeta = RutaLibre(padre, Path.GetFileNameWithoutExtension(zip));
        var op = new Operacion { Descripcion = $"Extraer \"{Path.GetFileName(zip)}\"" };
        try { ExtraerDeZip(zip, "", carpeta, ct); }
        catch
        {
            if (Directory.Exists(carpeta)) Directory.Delete(carpeta, true); // no dejar a medias
            throw;
        }
        op.Pasos.Add(new Paso(TipoPaso.Copiado, zip, carpeta));
        return (op, carpeta);
    }

    /// <summary>Crea un ZIP con los elementos elegidos, en la misma carpeta.</summary>
    public static (Operacion op, string zip) Comprimir(IReadOnlyList<string> fuentes, string carpetaDestino, string? nombre = null, CancellationToken ct = default)
    {
        NoEnZip(carpetaDestino);
        if (fuentes.Count == 0) throw new ArgumentException("No hay nada elegido.");
        nombre ??= (fuentes.Count == 1 ? Path.GetFileNameWithoutExtension(fuentes[0].TrimEnd(Path.DirectorySeparatorChar)) : "Archivos") + ".zip";
        string ruta = RutaLibre(carpetaDestino, nombre);
        try
        {
            using var z = ZipFile.Open(ruta, ZipArchiveMode.Create);
            foreach (var f in fuentes)
            {
                ct.ThrowIfCancellationRequested();
                string baseN = Path.GetFileName(f.TrimEnd(Path.DirectorySeparatorChar));
                if (File.Exists(f)) z.CreateEntryFromFile(f, baseN, CompressionLevel.Optimal);
                else if (Directory.Exists(f))
                {
                    bool vacia = true;
                    foreach (var a in Directory.EnumerateFileSystemEntries(f, "*", SearchOption.AllDirectories))
                    {
                        ct.ThrowIfCancellationRequested();
                        vacia = false;
                        string rel = baseN + "/" + Path.GetRelativePath(f, a).Replace(Path.DirectorySeparatorChar, '/');
                        if (Directory.Exists(a)) z.CreateEntry(rel + "/");
                        else z.CreateEntryFromFile(a, rel, CompressionLevel.Optimal);
                    }
                    if (vacia) z.CreateEntry(baseN + "/");
                }
            }
        }
        catch { if (File.Exists(ruta)) File.Delete(ruta); throw; }
        var op = new Operacion { Descripcion = $"Comprimir en \"{Path.GetFileName(ruta)}\"" };
        op.Pasos.Add(new Paso(TipoPaso.Copiado, carpetaDestino, ruta));
        return (op, ruta);
    }

    /// <summary>Para ver o abrir un archivo que está dentro de un ZIP: lo saca a una carpeta temporal.</summary>
    public static string ExtraerTemporal(string rutaVirtual)
    {
        if (!RutaZip.Dividir(rutaVirtual, out var zip, out var interior))
            return rutaVirtual;
        string carpeta = Path.Combine(Path.GetTempPath(), "ExploradorJAT", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(carpeta);
        string destino = Path.Combine(carpeta, Path.GetFileName(interior));
        ExtraerDeZip(zip, interior, destino);
        return destino;
    }
}

/// <summary>Una operación que falló a la mitad. Trae lo que sí se alcanzó a hacer, para poder deshacerlo.</summary>
public sealed class OperacionIncompleta : Exception
{
    public Operacion Hecho { get; }
    public OperacionIncompleta(Operacion hecho, Exception causa) : base(causa.Message, causa) => Hecho = hecho;
}
