namespace ExploradorJat.Core;

/// <summary>Un punto en la imagen (en píxeles).</summary>
public readonly record struct Punto(double X, double Y)
{
    public static Punto operator +(Punto a, Punto b) => new(a.X + b.X, a.Y + b.Y);
    public static Punto operator -(Punto a, Punto b) => new(a.X - b.X, a.Y - b.Y);
    public static Punto operator *(Punto a, double k) => new(a.X * k, a.Y * k);
    public double Largo => Math.Sqrt(X * X + Y * Y);
}

/// <summary>Cuentas de la herramienta de recortes: regla, líneas rectas, medidas y recuadros.</summary>
public static class Geometria
{
    public const double CmPorPulgada = 2.54;

    /// <summary>Distancia entre dos puntos, en píxeles.</summary>
    public static double Distancia(Punto a, Punto b) => (b - a).Largo;

    /// <summary>Píxeles → centímetros en la pantalla donde se capturó (96 ppp = 100 %; 144 ppp = 150 %…).</summary>
    public static double PixelesACm(double pixeles, double ppp = 96) => pixeles / ppp * CmPorPulgada;

    /// <summary>Texto de la medida: "378 px · 10,0 cm".</summary>
    public static string TextoMedida(double pixeles, double ppp = 96) =>
        $"{Math.Round(pixeles):0} px · {PixelesACm(pixeles, ppp).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("es-EC"))} cm";

    /// <summary>Ángulo en grados entre -180 y 180 (0 = horizontal hacia la derecha, positivo = hacia abajo).</summary>
    public static double Angulo(Punto a, Punto b) => Math.Atan2(b.Y - a.Y, b.X - a.X) * 180 / Math.PI;

    /// <summary>Lleva cualquier ángulo al rango (-180, 180].</summary>
    public static double NormalizarAngulo(double grados)
    {
        double g = grados % 360;
        if (g <= -180) g += 360;
        if (g > 180) g -= 360;
        return g;
    }

    /// <summary>Si el ángulo está a menos de <paramref name="tolerancia"/> grados de 0, 45, 90… se pega a ese valor (como una regla con imán).</summary>
    public static double ImanAngulo(double grados, double tolerancia = 2)
    {
        double g = NormalizarAngulo(grados);
        double cercano = Math.Round(g / 45) * 45;
        return Math.Abs(g - cercano) <= tolerancia ? NormalizarAngulo(cercano) : g;
    }

    /// <summary>Con Shift: la línea solo puede ir en pasos de <paramref name="paso"/> grados (15° por defecto).</summary>
    public static Punto AjustarAPasos(Punto inicio, Punto fin, double paso = 15)
    {
        double largo = Distancia(inicio, fin);
        if (largo < 0.0001) return fin;
        double ang = Math.Round(Angulo(inicio, fin) / paso) * paso * Math.PI / 180;
        return new Punto(inicio.X + Math.Cos(ang) * largo, inicio.Y + Math.Sin(ang) * largo);
    }

    /// <summary>Dirección (vector de largo 1) de una regla girada <paramref name="grados"/>.</summary>
    public static Punto Direccion(double grados) => new(Math.Cos(grados * Math.PI / 180), Math.Sin(grados * Math.PI / 180));

    /// <summary>El punto más cercano sobre la recta que pasa por <paramref name="origen"/> con ese ángulo.</summary>
    public static Punto ProyectarEnRecta(Punto p, Punto origen, double grados)
    {
        var d = Direccion(grados);
        double t = (p.X - origen.X) * d.X + (p.Y - origen.Y) * d.Y;
        return origen + d * t;
    }

    /// <summary>Distancia (sin signo) de un punto a la recta.</summary>
    public static double DistanciaARecta(Punto p, Punto origen, double grados) => Distancia(p, ProyectarEnRecta(p, origen, grados));

    /// <summary>
    /// La regla: si el trazo empieza cerca del borde de la regla, la pluma se "pega" a ese borde y sale una línea recta perfecta
    /// desde donde empezó hasta donde llegó (igual que dibujar con una regla de verdad). Devuelve null si el trazo no está cerca del borde.
    /// </summary>
    public static (Punto a, Punto b)? PegarARegla(IReadOnlyList<Punto> trazo, Punto bordeOrigen, double grados, double distanciaImán = 24)
    {
        if (trazo.Count < 2) return null;
        if (DistanciaARecta(trazo[0], bordeOrigen, grados) > distanciaImán) return null;
        var d = Direccion(grados);
        var a = ProyectarEnRecta(trazo[0], bordeOrigen, grados);
        double tMin = 0, tMax = 0;
        foreach (var p in trazo)
        {
            double t = (p.X - a.X) * d.X + (p.Y - a.Y) * d.Y;
            tMin = Math.Min(tMin, t); tMax = Math.Max(tMax, t);
        }
        // la línea llega hasta donde se movió el lápiz a lo largo de la regla (hacia los dos lados)
        return (a + d * tMin, a + d * tMax);
    }

    /// <summary>Recuadro arrastrando en cualquier dirección, sin salirse de la imagen. Null si es muy pequeño.</summary>
    public static (double x, double y, double ancho, double alto)? Recuadro(Punto a, Punto b, double anchoImagen, double altoImagen, double minimo = 4)
    {
        double x1 = Math.Clamp(Math.Min(a.X, b.X), 0, anchoImagen), y1 = Math.Clamp(Math.Min(a.Y, b.Y), 0, altoImagen);
        double x2 = Math.Clamp(Math.Max(a.X, b.X), 0, anchoImagen), y2 = Math.Clamp(Math.Max(a.Y, b.Y), 0, altoImagen);
        if (x2 - x1 < minimo || y2 - y1 < minimo) return null;
        return (Math.Round(x1), Math.Round(y1), Math.Round(x2 - x1), Math.Round(y2 - y1));
    }

    /// <summary>Puntas de una flecha que termina en <paramref name="fin"/>.</summary>
    public static (Punto izq, Punto der) PuntasFlecha(Punto inicio, Punto fin, double largoPunta)
    {
        double ang = Math.Atan2(fin.Y - inicio.Y, fin.X - inicio.X);
        double abre = 28 * Math.PI / 180;
        return (new Punto(fin.X - largoPunta * Math.Cos(ang - abre), fin.Y - largoPunta * Math.Sin(ang - abre)),
                new Punto(fin.X - largoPunta * Math.Cos(ang + abre), fin.Y - largoPunta * Math.Sin(ang + abre)));
    }
}

/// <summary>Deshacer / Rehacer para los dibujos del recorte (genérico para probarlo sin ventana).</summary>
public sealed class PilaDeshacer<T>
{
    readonly List<T> _hechos = new();
    readonly Stack<T> _deshechos = new();
    public IReadOnlyList<T> Elementos => _hechos;
    public bool PuedeDeshacer => _hechos.Count > 0;
    public bool PuedeRehacer => _deshechos.Count > 0;

    public void Agregar(T x) { _hechos.Add(x); _deshechos.Clear(); }

    public T? Deshacer()
    {
        if (_hechos.Count == 0) return default;
        var x = _hechos[^1]; _hechos.RemoveAt(_hechos.Count - 1); _deshechos.Push(x); return x;
    }

    public T? Rehacer()
    {
        if (_deshechos.Count == 0) return default;
        var x = _deshechos.Pop(); _hechos.Add(x); return x;
    }

    /// <summary>"Borrar todo" también se puede deshacer de a uno.</summary>
    public void Limpiar() { for (int i = _hechos.Count - 1; i >= 0; i--) _deshechos.Push(_hechos[i]); _hechos.Clear(); }
}
