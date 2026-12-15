namespace ExploradorJat.Recortes;

/// <summary>Cada programa (Explorador JAT o Recortes JAT) dice aquí dónde anota los errores.</summary>
public static class Registro
{
    public static Action<Exception>? Anotar;
}
