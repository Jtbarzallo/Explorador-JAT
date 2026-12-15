using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace ExploradorJat.Core;

/// <summary>Saca el texto de un PDF (para seleccionarlo y copiarlo), respetando las líneas.</summary>
public static class TextoPdf
{
    public static int Paginas(string ruta)
    {
        using var doc = Abrir(ruta);
        return doc.NumberOfPages;
    }

    /// <summary>Texto de una página (la primera es 1). Vacío si la página es una imagen escaneada.</summary>
    public static string TextoPagina(string ruta, int pagina)
    {
        using var doc = Abrir(ruta);
        if (pagina < 1 || pagina > doc.NumberOfPages) throw new ArgumentOutOfRangeException(nameof(pagina), "Esa página no existe.");
        return Ordenar(doc.GetPage(pagina));
    }

    /// <summary>Todo el texto del PDF, con una marca entre páginas. Máximo 500 páginas.</summary>
    public static string TextoTodo(string ruta, int maxPaginas = 500, CancellationToken ct = default)
    {
        using var doc = Abrir(ruta);
        var sb = new StringBuilder();
        int n = Math.Min(doc.NumberOfPages, maxPaginas);
        for (int i = 1; i <= n; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (n > 1) sb.Append(i == 1 ? "" : "\r\n\r\n").Append($"--- Página {i} ---\r\n");
            sb.Append(Ordenar(doc.GetPage(i)));
        }
        return sb.ToString();
    }

    static PdfDocument Abrir(string ruta)
    {
        try { return PdfDocument.Open(ruta); }
        catch (Exception ex) when (ex is not FileNotFoundException and not UnauthorizedAccessException)
        {
            if (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase) || ex.GetType().Name.Contains("Password"))
                throw new InvalidOperationException("Este PDF tiene contraseña: no se puede leer su texto.", ex);
            throw new InvalidDataException("No se pudo leer este PDF (puede estar dañado).", ex);
        }
    }

    /// <summary>Arma las líneas como se ven en la hoja: de arriba hacia abajo y de izquierda a derecha.</summary>
    static string Ordenar(Page pagina)
    {
        var palabras = pagina.GetWords().Where(w => !string.IsNullOrWhiteSpace(w.Text)).ToList();
        if (palabras.Count == 0) return "";
        var lineas = new List<List<Word>>();
        foreach (var w in palabras.OrderByDescending(w => w.BoundingBox.Bottom).ThenBy(w => w.BoundingBox.Left))
        {
            double alto = Math.Max(2, w.BoundingBox.Height);
            var linea = lineas.FirstOrDefault(l => Math.Abs(l[0].BoundingBox.Bottom - w.BoundingBox.Bottom) < alto * 0.5);
            if (linea == null) lineas.Add(linea = new List<Word>());
            linea.Add(w);
        }
        var sb = new StringBuilder();
        double? bajoAnterior = null, altoAnterior = null;
        foreach (var l in lineas.OrderByDescending(l => l[0].BoundingBox.Bottom))
        {
            var orden = l.OrderBy(w => w.BoundingBox.Left).ToList();
            // un espacio grande entre líneas = párrafo nuevo
            if (bajoAnterior is double b && altoAnterior is double h && b - orden[0].BoundingBox.Bottom > h * 2.8) sb.Append("\r\n");
            for (int i = 0; i < orden.Count; i++)
            {
                if (i > 0)
                {
                    double hueco = orden[i].BoundingBox.Left - orden[i - 1].BoundingBox.Right;
                    double anchoLetra = Math.Max(1, orden[i - 1].BoundingBox.Width / Math.Max(1, orden[i - 1].Text.Length));
                    sb.Append(hueco > anchoLetra * 4 ? "\t" : " "); // columnas (ej. tablas de facturas) quedan separadas con tabulador
                }
                sb.Append(orden[i].Text);
            }
            sb.Append("\r\n");
            bajoAnterior = orden[0].BoundingBox.Bottom; altoAnterior = Math.Max(2, orden[0].BoundingBox.Height);
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Crea un PDF sencillo con texto (para las pruebas y las capturas de ejemplo).</summary>
    public static void CrearEjemplo(string ruta, IReadOnlyList<IReadOnlyList<string>> paginas)
    {
        var b = new PdfDocumentBuilder();
        // Con la letra Arial de Windows se pueden escribir tildes y ñ; las letras básicas del PDF no las tienen
        string fuentes = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        string arial = Path.Combine(fuentes, "arial.ttf"), arialB = Path.Combine(fuentes, "arialbd.ttf");
        PdfDocumentBuilder.AddedFont letra, negrita;
        if (File.Exists(arial) && File.Exists(arialB))
        {
            letra = b.AddTrueTypeFont(File.ReadAllBytes(arial));
            negrita = b.AddTrueTypeFont(File.ReadAllBytes(arialB));
        }
        else
        {
            letra = b.AddStandard14Font(Standard14Font.Helvetica);
            negrita = b.AddStandard14Font(Standard14Font.HelveticaBold);
        }
        foreach (var lineas in paginas)
        {
            var p = b.AddPage(PageSize.A4);
            double y = 780;
            for (int i = 0; i < lineas.Count; i++)
            {
                if (lineas[i].Length > 0) p.AddText(lineas[i], i == 0 ? 18 : 12, new PdfPoint(60, y), i == 0 ? negrita : letra);
                y -= i == 0 ? 34 : 20;
            }
        }
        File.WriteAllBytes(ruta, b.Build());
    }
}
