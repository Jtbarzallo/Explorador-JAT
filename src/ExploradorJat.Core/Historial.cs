namespace ExploradorJat.Core;

/// <summary>Manda archivos a la Papelera de reciclaje y los puede sacar de ahí.</summary>
public interface IPapelera
{
    void Enviar(string ruta);
    /// <summary>Devuelve true si el archivo volvió a su lugar.</summary>
    bool Restaurar(string rutaOriginal);
}

public enum TipoPaso { Movido, Copiado, Renombrado, Papelera, CarpetaCreada }

/// <summary>Una acción pequeña que se puede revertir.</summary>
public sealed record Paso(TipoPaso Tipo, string Origen, string Destino);

/// <summary>Lo que hizo el usuario de una sola vez (ej. copiar 30 archivos).</summary>
public sealed class Operacion
{
    public required string Descripcion { get; init; }
    public DateTime Fecha { get; init; } = DateTime.Now;
    public List<Paso> Pasos { get; } = new();
}

public sealed class ResultadoDeshacer
{
    public required string Descripcion { get; init; }
    public int Revertidos { get; set; }
    public List<string> Problemas { get; } = new();
    public bool TodoBien => Problemas.Count == 0;
}

/// <summary>Historial para Deshacer (Ctrl+Z).</summary>
public sealed class Historial
{
    readonly List<Operacion> _pila = new();
    readonly IPapelera _papelera;
    public const int Maximo = 100;

    public Historial(IPapelera papelera) => _papelera = papelera;

    public int Cantidad => _pila.Count;
    public Operacion? Ultima => _pila.Count > 0 ? _pila[^1] : null;
    public event Action? Cambio;

    public void Registrar(Operacion op)
    {
        if (op.Pasos.Count == 0) return;
        _pila.Add(op);
        if (_pila.Count > Maximo) _pila.RemoveAt(0);
        Cambio?.Invoke();
    }

    public ResultadoDeshacer? Deshacer()
    {
        if (_pila.Count == 0) return null;
        var op = _pila[^1];
        _pila.RemoveAt(_pila.Count - 1);
        var r = new ResultadoDeshacer { Descripcion = op.Descripcion };

        for (int i = op.Pasos.Count - 1; i >= 0; i--)
        {
            var p = op.Pasos[i];
            try
            {
                switch (p.Tipo)
                {
                    case TipoPaso.Movido:
                    case TipoPaso.Renombrado:
                        if (!Existe(p.Destino)) { r.Problemas.Add($"Ya no está: {p.Destino}"); continue; }
                        if (Existe(p.Origen)) { r.Problemas.Add($"Ya existe algo en: {p.Origen}"); continue; }
                        OperacionesArchivo.MoverUno(p.Destino, p.Origen);
                        break;
                    case TipoPaso.Copiado:
                        if (!Existe(p.Destino)) continue; // ya lo borraron, nada que hacer
                        _papelera.Enviar(p.Destino); // la copia va a la Papelera, no se pierde
                        break;
                    case TipoPaso.Papelera:
                        if (Existe(p.Origen)) { r.Problemas.Add($"Ya existe algo en: {p.Origen}"); continue; }
                        if (!_papelera.Restaurar(p.Origen)) { r.Problemas.Add($"No lo encontré en la Papelera: {p.Origen}"); continue; }
                        break;
                    case TipoPaso.CarpetaCreada:
                        if (Directory.Exists(p.Destino) && !Directory.EnumerateFileSystemEntries(p.Destino).Any())
                            Directory.Delete(p.Destino);
                        else if (Directory.Exists(p.Destino))
                        { r.Problemas.Add($"La carpeta ya tiene cosas, no la borré: {p.Destino}"); continue; }
                        break;
                }
                r.Revertidos++;
            }
            catch (Exception ex) { r.Problemas.Add($"{Path.GetFileName(p.Destino)}: {ex.Message}"); }
        }
        Cambio?.Invoke();
        return r;
    }

    static bool Existe(string ruta) => File.Exists(ruta) || Directory.Exists(ruta);
}
