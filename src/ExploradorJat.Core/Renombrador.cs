using System.Globalization;

namespace ExploradorJat.Core;

public enum CambioLetras { NoCambiar, Minusculas, Mayusculas, Titulo }

/// <summary>Reglas para renombrar muchos archivos a la vez. Se aplican en este orden.</summary>
public sealed class ReglasRenombrar
{
    /// <summary>Si tiene texto, reemplaza el nombre completo. Usa {n} para el número y {nombre} para el nombre anterior. Ej: "Vacaciones {n}"</summary>
    public string Plantilla { get; set; } = "";
    public string Buscar { get; set; } = "";
    public string ReemplazarCon { get; set; } = "";
    public string Prefijo { get; set; } = "";
    public string Sufijo { get; set; } = "";
    public CambioLetras Letras { get; set; } = CambioLetras.NoCambiar;
    public int NumeroInicial { get; set; } = 1;
    public int Digitos { get; set; } = 1;
    /// <summary>La extensión (.jpg) no se toca, salvo que se marque.</summary>
    public bool CambiarExtension { get; set; } = false;
}

public enum EstadoNombre { Listo, SinCambio, Repetido, YaExiste, Invalido }

public sealed class FilaRenombrar
{
    public required string RutaOriginal { get; init; }
    public required string NombreOriginal { get; init; }
    public required string NombreNuevo { get; init; }
    public EstadoNombre Estado { get; set; }
    public string Motivo { get; set; } = "";
    public string EstadoTexto => Estado switch
    {
        EstadoNombre.Listo => "✔ Listo",
        EstadoNombre.SinCambio => "= Igual",
        EstadoNombre.Repetido => "✖ Repetido",
        EstadoNombre.YaExiste => "✖ Ya existe",
        _ => "✖ " + Motivo,
    };
}

public static class Renombrador
{
    public static string NombreNuevo(string nombre, bool esCarpeta, int indice, ReglasRenombrar r)
    {
        string ext = esCarpeta || r.CambiarExtension ? "" : Path.GetExtension(nombre);
        string baseN = ext.Length > 0 ? nombre[..^ext.Length] : nombre;
        string numero = (r.NumeroInicial + indice).ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(1, r.Digitos), '0');

        string s = baseN;
        if (!string.IsNullOrEmpty(r.Plantilla))
            s = r.Plantilla.Replace("{nombre}", baseN, StringComparison.OrdinalIgnoreCase)
                           .Replace("{n}", numero, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(r.Buscar))
            s = s.Replace(r.Buscar, r.ReemplazarCon ?? "", StringComparison.OrdinalIgnoreCase);
        s = r.Prefijo.Replace("{n}", numero, StringComparison.OrdinalIgnoreCase) + s
          + r.Sufijo.Replace("{n}", numero, StringComparison.OrdinalIgnoreCase);
        s = r.Letras switch
        {
            CambioLetras.Minusculas => s.ToLower(CultureInfo.CurrentCulture),
            CambioLetras.Mayusculas => s.ToUpper(CultureInfo.CurrentCulture),
            CambioLetras.Titulo => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(s.ToLower(CultureInfo.CurrentCulture)),
            _ => s,
        };
        return s.Trim() + ext;
    }

    /// <summary>Calcula la vista previa: cómo quedará cada nombre y si hay problemas.</summary>
    public static List<FilaRenombrar> Vista(IReadOnlyList<string> rutas, ReglasRenombrar r)
    {
        var filas = new List<FilaRenombrar>();
        for (int i = 0; i < rutas.Count; i++)
        {
            string ruta = rutas[i];
            string nombre = Path.GetFileName(ruta.TrimEnd(Path.DirectorySeparatorChar));
            bool carpeta = Directory.Exists(ruta);
            filas.Add(new FilaRenombrar { RutaOriginal = ruta, NombreOriginal = nombre, NombreNuevo = NombreNuevo(nombre, carpeta, i, r) });
        }

        // Nombres que quedan ocupados al final (los que no se cambian siguen ocupando su nombre)
        var nuevosPorCarpeta = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in filas)
        {
            var clave = Path.Combine(Path.GetDirectoryName(f.RutaOriginal) ?? "", f.NombreNuevo);
            nuevosPorCarpeta[clave] = nuevosPorCarpeta.GetValueOrDefault(clave) + 1;
        }
        var originales = new HashSet<string>(rutas.Select(x => x.TrimEnd(Path.DirectorySeparatorChar)), StringComparer.OrdinalIgnoreCase);

        foreach (var f in filas)
        {
            var error = OperacionesArchivo.ValidarNombre(f.NombreNuevo);
            string destino = Path.Combine(Path.GetDirectoryName(f.RutaOriginal) ?? "", f.NombreNuevo);
            if (error != null) { f.Estado = EstadoNombre.Invalido; f.Motivo = error; }
            else if (nuevosPorCarpeta[destino] > 1) f.Estado = EstadoNombre.Repetido;
            else if (f.NombreNuevo == f.NombreOriginal) f.Estado = EstadoNombre.SinCambio;
            else if ((File.Exists(destino) || Directory.Exists(destino)) && !originales.Contains(destino)) f.Estado = EstadoNombre.YaExiste;
            else f.Estado = EstadoNombre.Listo;
        }
        return filas;
    }

    /// <summary>Aplica el cambio. Si una sola fila tiene problema no cambia nada.
    /// Usa nombres temporales para permitir intercambios (a→b y b→a).</summary>
    public static Operacion Aplicar(IReadOnlyList<FilaRenombrar> filas)
    {
        if (filas.Any(f => f.Estado is EstadoNombre.Repetido or EstadoNombre.YaExiste or EstadoNombre.Invalido))
            throw new InvalidOperationException("Hay nombres con problema (en rojo). Corrígelos antes de aplicar.");
        var listas = filas.Where(f => f.Estado == EstadoNombre.Listo).ToList();
        var op = new Operacion { Descripcion = $"Renombrar {listas.Count} elementos" };
        var temporales = new List<(string tmp, string destino, string original)>();
        string marca = ".jat_ren_" + Guid.NewGuid().ToString("N")[..6];
        try
        {
            // Paso 1: todos a un nombre temporal
            foreach (var f in listas)
            {
                string tmp = f.RutaOriginal.TrimEnd(Path.DirectorySeparatorChar) + marca;
                OperacionesArchivo.MoverUno(f.RutaOriginal, tmp);
                temporales.Add((tmp, Path.Combine(Path.GetDirectoryName(f.RutaOriginal)!, f.NombreNuevo), f.RutaOriginal));
            }
            // Paso 2: del temporal al nombre final
            for (int i = 0; i < temporales.Count; i++)
            {
                var (tmp, destino, original) = temporales[i];
                OperacionesArchivo.MoverUno(tmp, destino);
                op.Pasos.Add(new Paso(TipoPaso.Renombrado, original, destino));
                temporales[i] = ("", destino, original);
            }
        }
        catch (Exception ex)
        {
            // Devolver a su nombre original lo que quedó con nombre temporal
            foreach (var (tmp, _, original) in temporales)
                if (tmp.Length > 0 && (File.Exists(tmp) || Directory.Exists(tmp)))
                    try { OperacionesArchivo.MoverUno(tmp, original); } catch { }
            throw new OperacionIncompleta(op, ex);
        }
        return op;
    }
}
