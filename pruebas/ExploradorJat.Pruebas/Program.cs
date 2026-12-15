// Pruebas duras del núcleo de Explorador JAT. Se ejecutan en GitHub antes de armar el .exe:
// si una falla, no se publica la versión.
using System.Diagnostics;
using System.IO.Compression;
using ExploradorJat.Core;

int ok = 0, mal = 0;
var raizPruebas = Path.Combine(Path.GetTempPath(), "pruebas_explorador_jat_" + Guid.NewGuid().ToString("N")[..6]);
char S = Path.DirectorySeparatorChar;

void Prueba(string nombre, Action accion)
{
    var carpeta = Path.Combine(raizPruebas, $"p{ok + mal:000}");
    Directory.CreateDirectory(carpeta);
    Environment.CurrentDirectory = carpeta;
    try { accion(); ok++; Console.WriteLine($"OK    {nombre}"); }
    catch (Exception ex) { mal++; Console.WriteLine($"FALLA {nombre}\n      {ex.GetType().Name}: {ex.Message}"); }
}
void Igual<T>(T esperado, T real, string que = "")
{ if (!EqualityComparer<T>.Default.Equals(esperado, real)) throw new Exception($"{que} esperaba «{esperado}» y salió «{real}»"); }
void Cierto(bool c, string que) { if (!c) throw new Exception(que); }
void Lanza<E>(Action a, string que) where E : Exception
{
    try { a(); } catch (E) { return; } catch (Exception ex) { throw new Exception($"{que}: lanzó {ex.GetType().Name} y no {typeof(E).Name}"); }
    throw new Exception($"{que}: no lanzó error");
}
string Aqui(string n) => Path.Combine(Environment.CurrentDirectory, n);
string Archivo(string n, string contenido = "hola")
{ var r = Aqui(n); Directory.CreateDirectory(Path.GetDirectoryName(r)!); File.WriteAllText(r, contenido); return r; }
string Carpeta(string n) { var r = Aqui(n); Directory.CreateDirectory(r); return r; }
string Leer(string r) => File.ReadAllText(r);

// Papelera de mentira: guarda en una carpeta y recuerda la ruta original
var papelera = new PapeleraPrueba(Path.Combine(raizPruebas, "_papelera"));

// ================= ORDEN NATURAL =================
Prueba("Orden natural: Foto 2 antes que Foto 10", () =>
{
    var l = new List<string> { "Foto 10", "Foto 2", "foto 1", "Foto 02b", "Abc" };
    l.Sort(OrdenNatural.Instancia);
    Igual("Abc|foto 1|Foto 2|Foto 02b|Foto 10", string.Join("|", l));
});
Prueba("Orden natural: números enormes no revientan", () =>
{
    var l = new List<string> { "a99999999999999999999999", "a100000000000000000000000", "a5" };
    l.Sort(OrdenNatural.Instancia);
    Igual("a5|a99999999999999999999999|a100000000000000000000000", string.Join("|", l));
});

// ================= LISTAR =================
Prueba("Listar: carpetas primero y en orden natural", () =>
{
    Archivo("x/b10.txt"); Archivo("x/b2.txt"); Carpeta("x/zeta"); Carpeta("x/alfa");
    var l = Listador.Listar(Aqui("x"));
    Igual("alfa|zeta|b2.txt|b10.txt", string.Join("|", l.Select(e => e.Nombre)));
    Cierto(l[0].EsCarpeta && !l[2].EsCarpeta, "tipos");
    Igual(4L, l[2].Tamano, "tamaño de 'hola'");
});
Prueba("Listar: carpeta que no existe da error claro", () =>
    Lanza<DirectoryNotFoundException>(() => Listador.Listar(Aqui("noexiste")), "no existe"));
Prueba("Listar: 20.000 archivos en menos de 3 segundos", () =>
{
    var c = Carpeta("muchos");
    for (int i = 0; i < 20000; i++) File.WriteAllBytes(Path.Combine(c, $"a{i}.dat"), Array.Empty<byte>());
    var sw = Stopwatch.StartNew();
    var l = Listador.Listar(c);
    sw.Stop();
    Igual(20000, l.Count);
    Igual("a0.dat", l[0].Nombre); Igual("a19999.dat", l[^1].Nombre);
    Cierto(sw.ElapsedMilliseconds < 3000, $"tardó {sw.ElapsedMilliseconds} ms");
    Console.WriteLine($"      (20.000 archivos listados en {sw.ElapsedMilliseconds} ms)");
});
Prueba("Listar: se puede cancelar", () =>
{
    var c = Carpeta("cancelar");
    for (int i = 0; i < 500; i++) File.WriteAllText(Path.Combine(c, $"{i}.txt"), "");
    var cts = new CancellationTokenSource(); cts.Cancel();
    Lanza<OperationCanceledException>(() => Listador.Listar(c, false, cts.Token), "cancelado");
});
Prueba("Carpeta padre: normal y en la raíz", () =>
{
    Igual(Aqui("x"), Listador.CarpetaPadre(Aqui("x" + S + "y")));
    var raiz = Path.GetPathRoot(Environment.CurrentDirectory)!;
    Igual(null, Listador.CarpetaPadre(raiz), "raíz");
});

// ================= ZIP COMO CARPETA =================
string HacerZip()
{
    var zip = Aqui("fotos.zip");
    using var z = ZipFile.Open(zip, ZipArchiveMode.Create);
    void E(string n, string t) { var e = z.CreateEntry(n); using var w = new StreamWriter(e.Open()); w.Write(t); }
    E("leeme.txt", "raiz");
    E("playa/sol.jpg", "SOL");
    E("playa/noche/luna.jpg", "LUNA");
    E("montaña/nieve.txt", "frío");
    z.CreateEntry("vacia/");
    return zip;
}
Prueba("ZIP: reconocer ruta dentro del ZIP", () =>
{
    var zip = HacerZip();
    Cierto(RutaZip.Dividir(zip + S + "playa" + S + "noche", out var z, out var i), "debía reconocer");
    Igual(zip, z); Igual("playa/noche", i);
    Cierto(RutaZip.Dividir(zip, out _, out var i2) && i2 == "", "el zip mismo");
    Cierto(!RutaZip.Dividir(Environment.CurrentDirectory, out _, out _), "carpeta normal no es zip");
    Cierto(!RutaZip.Dividir(Aqui("noexiste.zip") + S + "a", out _, out _), "zip que no existe");
});
Prueba("ZIP: listar raíz con carpetas implícitas y vacías", () =>
{
    var zip = HacerZip();
    var l = Listador.Listar(zip);
    Igual("montaña|playa|vacia|leeme.txt", string.Join("|", l.Select(e => e.Nombre)));
    Cierto(l.All(e => e.DentroDeZip), "todas marcadas dentro de zip");
});
Prueba("ZIP: entrar a subcarpeta y a sub-subcarpeta", () =>
{
    var zip = HacerZip();
    Igual("noche|sol.jpg", string.Join("|", Listador.Listar(zip + S + "playa").Select(e => e.Nombre)));
    Igual("luna.jpg", string.Join("|", Listador.Listar(zip + S + "playa" + S + "noche").Select(e => e.Nombre)));
    Igual("", string.Join("|", Listador.Listar(zip + S + "vacia").Select(e => e.Nombre)), "carpeta vacía");
    Lanza<DirectoryNotFoundException>(() => Listador.Listar(zip + S + "nada"), "carpeta inexistente en zip");
});
Prueba("ZIP: subir de carpeta dentro del ZIP hasta salir", () =>
{
    var zip = HacerZip();
    var p = Listador.CarpetaPadre(zip + S + "playa" + S + "noche");
    Igual(zip + S + "playa", p);
    Igual(zip, Listador.CarpetaPadre(p!));
    Igual(Environment.CurrentDirectory, Listador.CarpetaPadre(zip));
});
Prueba("ZIP: copiar archivo y carpeta desde el ZIP hacia afuera", () =>
{
    var zip = HacerZip(); var dest = Carpeta("salida");
    var op = OperacionesArchivo.Copiar(new[] { zip + S + "playa", zip + S + "leeme.txt" }, dest);
    Igual("SOL", Leer(Path.Combine(dest, "playa", "sol.jpg")));
    Igual("LUNA", Leer(Path.Combine(dest, "playa", "noche", "luna.jpg")));
    Igual("raiz", Leer(Path.Combine(dest, "leeme.txt")));
    Igual(2, op.Pasos.Count);
});
Prueba("ZIP: no se puede guardar, mover ni borrar dentro del ZIP", () =>
{
    var zip = HacerZip(); var a = Archivo("a.txt");
    Lanza<InvalidOperationException>(() => OperacionesArchivo.Copiar(new[] { a }, zip + S + "playa"), "copiar adentro");
    Lanza<OperacionIncompleta>(() => OperacionesArchivo.Mover(new[] { zip + S + "leeme.txt" }, Environment.CurrentDirectory), "mover desde zip");
    Lanza<OperacionIncompleta>(() => OperacionesArchivo.Eliminar(new[] { zip + S + "leeme.txt" }, papelera), "borrar en zip");
    Lanza<InvalidOperationException>(() => OperacionesArchivo.NuevaCarpeta(zip), "carpeta en zip");
});
Prueba("ZIP: Extraer aquí crea carpeta con el nombre del ZIP", () =>
{
    var zip = HacerZip();
    var (op, carpeta) = OperacionesArchivo.ExtraerAqui(zip);
    Igual(Aqui("fotos"), carpeta);
    Igual("frío", Leer(Path.Combine(carpeta, "montaña", "nieve.txt")), "acentos y ñ");
    Cierto(Directory.Exists(Path.Combine(carpeta, "vacia")), "carpeta vacía extraída");
    var (_, c2) = OperacionesArchivo.ExtraerAqui(zip);
    Igual(Aqui("fotos (2)"), c2, "segunda vez no pisa");
});
Prueba("ZIP: un ZIP malicioso (../) no escribe fuera de la carpeta", () =>
{
    var zip = Aqui("malo.zip");
    using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
    { var e = z.CreateEntry("../../escapado.txt"); using var w = new StreamWriter(e.Open()); w.Write("x"); }
    Lanza<InvalidOperationException>(() => OperacionesArchivo.ExtraerAqui(zip), "zip slip");
    Cierto(!File.Exists(Path.Combine(raizPruebas, "escapado.txt")) && !File.Exists(Aqui("../escapado.txt")), "no escribió afuera");
    Cierto(!Directory.Exists(Aqui("malo")), "no dejó carpeta a medias");
});
Prueba("ZIP: comprimir archivos y carpetas, y volver a leerlos", () =>
{
    Archivo("c/uno.txt", "1"); Archivo("c/sub/dos.txt", "2"); Carpeta("c/vacia");
    var (op, zip) = OperacionesArchivo.Comprimir(new[] { Aqui("c") }, Environment.CurrentDirectory);
    Igual(Aqui("c.zip"), zip);
    Igual("c", string.Join("|", Listador.Listar(zip).Select(e => e.Nombre)));
    Igual("sub|vacia|uno.txt", string.Join("|", Listador.Listar(zip + S + "c").Select(e => e.Nombre)));
});
Prueba("ZIP: abrir un archivo de adentro lo saca a temporal", () =>
{
    var zip = HacerZip();
    var t = OperacionesArchivo.ExtraerTemporal(zip + S + "playa" + S + "sol.jpg");
    Igual("SOL", Leer(t)); Igual("sol.jpg", Path.GetFileName(t));
});

// ================= COPIAR / MOVER =================
Prueba("Copiar: si ya existe crea 'nombre (2)' y no pisa", () =>
{
    var a = Archivo("a/foto.jpg", "original"); Archivo("b/foto.jpg", "no tocar");
    OperacionesArchivo.Copiar(new[] { a }, Aqui("b"));
    OperacionesArchivo.Copiar(new[] { a }, Aqui("b"));
    Igual("no tocar", Leer(Aqui("b/foto.jpg")));
    Igual("original", Leer(Aqui("b/foto (2).jpg")));
    Igual("original", Leer(Aqui("b/foto (3).jpg")));
});
Prueba("Copiar: en la misma carpeta crea copia (2)", () =>
{
    var a = Archivo("doc.txt");
    OperacionesArchivo.Copiar(new[] { a }, Environment.CurrentDirectory);
    Cierto(File.Exists(Aqui("doc (2).txt")), "copia");
});
Prueba("Copiar: carpeta dentro de sí misma se rechaza", () =>
{
    var c = Carpeta("yo"); Carpeta("yo/hijo");
    Lanza<OperacionIncompleta>(() => OperacionesArchivo.Copiar(new[] { c }, Aqui("yo/hijo")), "en sí misma");
    Lanza<OperacionIncompleta>(() => OperacionesArchivo.Mover(new[] { c }, Aqui("yo/hijo")), "mover en sí misma");
    Cierto(!Directory.Exists(Aqui("yo/hijo/yo")), "no hizo nada");
});
Prueba("Copiar: carpeta con 'yo2' al lado no se confunde con 'yo'", () =>
{
    var c = Carpeta("yo"); Archivo("yo/x.txt"); Carpeta("yo2");
    OperacionesArchivo.Copiar(new[] { c }, Aqui("yo2"));
    Cierto(File.Exists(Aqui("yo2/yo/x.txt")), "copió bien");
});
Prueba("Copiar: falla a la mitad y deja saber qué sí copió", () =>
{
    var a = Archivo("a1.txt"); var dest = Carpeta("d");
    try { OperacionesArchivo.Copiar(new[] { a, Aqui("fantasma.txt") }, dest); throw new Exception("no falló"); }
    catch (OperacionIncompleta oi) { Igual(1, oi.Hecho.Pasos.Count, "pasos hechos"); }
});
Prueba("Mover: mueve, y Deshacer lo devuelve", () =>
{
    var a = Archivo("m/a.txt", "A"); Archivo("m/sub/b.txt", "B"); var dest = Carpeta("dest");
    var h = new Historial(papelera);
    h.Registrar(OperacionesArchivo.Mover(new[] { a, Aqui("m/sub") }, dest));
    Cierto(!File.Exists(a) && File.Exists(Aqui("dest/a.txt")) && File.Exists(Aqui("dest/sub/b.txt")), "movido");
    var r = h.Deshacer()!;
    Cierto(r.TodoBien, string.Join(";", r.Problemas));
    Igual("A", Leer(a)); Igual("B", Leer(Aqui("m/sub/b.txt")));
    Cierto(!File.Exists(Aqui("dest/a.txt")), "destino vacío");
});
Prueba("Mover: a la misma carpeta no hace nada", () =>
{
    var a = Archivo("q.txt");
    var op = OperacionesArchivo.Mover(new[] { a }, Environment.CurrentDirectory);
    Igual(0, op.Pasos.Count); Cierto(File.Exists(a), "sigue");
});

// ================= DESHACER =================
Prueba("Deshacer copiar: la copia va a la Papelera (no se pierde)", () =>
{
    var a = Archivo("orig.txt"); var dest = Carpeta("dc");
    var h = new Historial(papelera);
    h.Registrar(OperacionesArchivo.Copiar(new[] { a }, dest));
    h.Deshacer();
    Cierto(!File.Exists(Path.Combine(dest, "orig.txt")), "copia quitada");
    Cierto(File.Exists(a), "original intacto");
    Cierto(papelera.Contiene(Path.Combine(dest, "orig.txt")), "en papelera");
});
Prueba("Deshacer eliminar: vuelve de la Papelera", () =>
{
    var a = Archivo("borrar.txt", "salvado"); Carpeta("borrar_c"); Archivo("borrar_c/x.txt");
    var h = new Historial(papelera);
    h.Registrar(OperacionesArchivo.Eliminar(new[] { a, Aqui("borrar_c") }, papelera));
    Cierto(!File.Exists(a) && !Directory.Exists(Aqui("borrar_c")), "borrados");
    Cierto(h.Deshacer()!.TodoBien, "deshacer sin problemas");
    Igual("salvado", Leer(a)); Cierto(File.Exists(Aqui("borrar_c/x.txt")), "carpeta vuelve");
});
Prueba("Deshacer: no pisa si alguien puso otro archivo en el lugar", () =>
{
    var a = Archivo("r.txt", "viejo");
    var h = new Historial(papelera);
    h.Registrar(OperacionesArchivo.Renombrar(a, "s.txt").op);
    Archivo("r.txt", "nuevo de otra persona");
    var r = h.Deshacer()!;
    Cierto(!r.TodoBien, "debía avisar problema");
    Igual("nuevo de otra persona", Leer(a)); Igual("viejo", Leer(Aqui("s.txt")));
});
Prueba("Deshacer: nueva carpeta vacía se quita; con cosas no se borra", () =>
{
    var h = new Historial(papelera);
    var (op1, c1) = OperacionesArchivo.NuevaCarpeta(Environment.CurrentDirectory);
    h.Registrar(op1); h.Deshacer();
    Cierto(!Directory.Exists(c1), "vacía quitada");
    var (op2, c2) = OperacionesArchivo.NuevaCarpeta(Environment.CurrentDirectory);
    h.Registrar(op2); File.WriteAllText(Path.Combine(c2, "importante.txt"), "x");
    Cierto(!h.Deshacer()!.TodoBien, "avisó");
    Cierto(File.Exists(Path.Combine(c2, "importante.txt")), "no borró nada importante");
});
Prueba("Deshacer: varias veces en orden inverso y con pila vacía", () =>
{
    var h = new Historial(papelera);
    var a = Archivo("v1.txt");
    h.Registrar(OperacionesArchivo.Renombrar(a, "v2.txt").op);
    h.Registrar(OperacionesArchivo.Renombrar(Aqui("v2.txt"), "v3.txt").op);
    h.Deshacer(); Cierto(File.Exists(Aqui("v2.txt")), "v2");
    h.Deshacer(); Cierto(File.Exists(Aqui("v1.txt")), "v1");
    Igual(null, h.Deshacer(), "pila vacía");
});
Prueba("Deshacer: guarda máximo 100 operaciones", () =>
{
    var h = new Historial(papelera);
    for (int i = 0; i < 150; i++) { var op = new Operacion { Descripcion = "x" }; op.Pasos.Add(new Paso(TipoPaso.Copiado, "a", Aqui("nada" + i))); h.Registrar(op); }
    Igual(Historial.Maximo, h.Cantidad);
});

// ================= NOMBRES =================
Prueba("Validar nombre: signos prohibidos y reservados de Windows", () =>
{
    Cierto(OperacionesArchivo.ValidarNombre("hola.txt") == null, "normal");
    foreach (var n in new[] { "", "  ", "a/b", "a\\b", "a:b", "a*b", "a?b", "a\"b", "a<b", "a>b", "a|b", "CON", "con.txt", "LPT1", "punto.", "espacio " })
        Cierto(OperacionesArchivo.ValidarNombre(n) != null, $"debía rechazar «{n}»");
    Cierto(OperacionesArchivo.ValidarNombre("Señor Año ñandú.txt") == null, "ñ y acentos");
});
Prueba("Renombrar: solo mayúsculas (foto → Foto)", () =>
{
    var a = Archivo("foto.jpg", "F");
    var (_, nueva) = OperacionesArchivo.Renombrar(a, "Foto.JPG");
    Cierto(Directory.GetFiles(Environment.CurrentDirectory).Any(f => Path.GetFileName(f) == "Foto.JPG"), "cambió");
    Igual("F", Leer(nueva));
});
Prueba("Renombrar: a un nombre que ya existe se rechaza", () =>
{
    var a = Archivo("x1.txt"); Archivo("x2.txt");
    Lanza<IOException>(() => OperacionesArchivo.Renombrar(a, "x2.txt"), "ya existe");
});
Prueba("Nueva carpeta: segunda vez se llama 'Nueva carpeta (2)'", () =>
{
    OperacionesArchivo.NuevaCarpeta(Environment.CurrentDirectory);
    var (_, r) = OperacionesArchivo.NuevaCarpeta(Environment.CurrentDirectory);
    Igual("Nueva carpeta (2)", Path.GetFileName(r));
});
Prueba("Ruta libre: 'foto (2)' existente sigue con (3)", () =>
{
    Archivo("foto (2).jpg");
    Igual("foto (3).jpg", Path.GetFileName(OperacionesArchivo.RutaLibre(Environment.CurrentDirectory, "foto (2).jpg")));
});

// ================= RENOMBRAR EN LOTE =================
Prueba("Lote: plantilla con números 001, 002… y conserva extensión", () =>
{
    var rutas = new[] { Archivo("IMG_1.jpg"), Archivo("IMG_2.png"), Archivo("IMG_10.jpg") };
    var f = Renombrador.Vista(rutas, new ReglasRenombrar { Plantilla = "Vacaciones {n}", Digitos = 3 });
    Igual("Vacaciones 001.jpg|Vacaciones 002.png|Vacaciones 003.jpg", string.Join("|", f.Select(x => x.NombreNuevo)));
    Cierto(f.All(x => x.Estado == EstadoNombre.Listo), "todos listos");
    Renombrador.Aplicar(f);
    Cierto(File.Exists(Aqui("Vacaciones 002.png")) && !File.Exists(Aqui("IMG_1.jpg")), "aplicado");
});
Prueba("Lote: buscar/reemplazar, prefijo, sufijo, mayúsculas", () =>
{
    var r = new ReglasRenombrar { Buscar = "img_", ReemplazarCon = "", Prefijo = "[{n}] ", Sufijo = " final", Letras = CambioLetras.Mayusculas, NumeroInicial = 7 };
    Igual("[7] FOTO FINAL.jpg", Renombrador.NombreNuevo("IMG_foto.jpg", false, 0, r));
});
Prueba("Lote: detecta nombres repetidos y no cambia nada", () =>
{
    var rutas = new[] { Archivo("a.txt", "A"), Archivo("b.txt", "B") };
    var f = Renombrador.Vista(rutas, new ReglasRenombrar { Plantilla = "igual" });
    Cierto(f.All(x => x.Estado == EstadoNombre.Repetido), "repetidos");
    Lanza<InvalidOperationException>(() => Renombrador.Aplicar(f), "no aplica");
    Igual("A", Leer(Aqui("a.txt")));
});
Prueba("Lote: detecta choque con archivo que no está elegido", () =>
{
    Archivo("Nuevo 1.txt", "no tocar");
    var f = Renombrador.Vista(new[] { Archivo("x.txt") }, new ReglasRenombrar { Plantilla = "Nuevo {n}" });
    Igual(EstadoNombre.YaExiste, f[0].Estado);
});
Prueba("Lote: intercambio a↔b funciona con nombres temporales", () =>
{
    var rutas = new[] { Archivo("1.txt", "uno"), Archivo("2.txt", "dos") };
    // al revés: el 1 se llamará 2 y el 2 se llamará 1
    var r = new ReglasRenombrar { Plantilla = "{n}", NumeroInicial = 2 };
    var f = Renombrador.Vista(rutas, r);
    Igual("2.txt|3.txt", string.Join("|", f.Select(x => x.NombreNuevo)));
    Renombrador.Aplicar(f);
    Igual("uno", Leer(Aqui("2.txt"))); Igual("dos", Leer(Aqui("3.txt")));
    Cierto(!Directory.GetFiles(Environment.CurrentDirectory).Any(x => x.Contains(".jat_ren_")), "sin temporales sobrantes");
});
Prueba("Lote: nombre inválido se marca en rojo", () =>
{
    var f = Renombrador.Vista(new[] { Archivo("ok.txt") }, new ReglasRenombrar { Plantilla = "a:b" });
    Igual(EstadoNombre.Invalido, f[0].Estado);
});
Prueba("Lote: Deshacer devuelve los 50 nombres originales", () =>
{
    var rutas = Enumerable.Range(1, 50).Select(i => Archivo($"orig{i}.txt", i.ToString())).ToArray();
    var h = new Historial(papelera);
    h.Registrar(Renombrador.Aplicar(Renombrador.Vista(rutas, new ReglasRenombrar { Plantilla = "N{n}", Digitos = 2 })));
    Cierto(File.Exists(Aqui("N50.txt")), "renombrados");
    Cierto(h.Deshacer()!.TodoBien, "deshacer");
    Cierto(rutas.All(File.Exists), "todos vuelven"); Igual("37", Leer(Aqui("orig37.txt")));
});
Prueba("Lote: carpetas no reciben extensión inventada", () =>
{
    var c = Carpeta("mi.carpeta");
    var f = Renombrador.Vista(new[] { c }, new ReglasRenombrar { Sufijo = "_2026" });
    Igual("mi.carpeta_2026", f[0].NombreNuevo);
});

// ================= BUSCAR EN SUBCARPETAS =================
List<Entrada> Buscar(string raiz, string texto, bool ocultos = false)
{ var l = new List<Entrada>(); Buscador.Buscar(raiz, texto, l.Add, null, ocultos); return l; }
Prueba("Buscar: encuentra en subcarpetas profundas", () =>
{
    Archivo("b/Factura enero.pdf"); Archivo("b/2025/marzo/Factura marzo.pdf"); Archivo("b/2025/marzo/foto.jpg"); Carpeta("b/Facturas viejas");
    var r = Buscar(Aqui("b"), "factura");
    Igual("Factura enero.pdf|Facturas viejas|Factura marzo.pdf", string.Join("|", r.Select(e => e.Nombre)));
    Cierto(r.Single(e => e.Nombre == "Facturas viejas").EsCarpeta, "también encuentra carpetas");
});
Prueba("Buscar: sin importar tildes ni mayúsculas", () =>
{
    Archivo("t/Canción de Año Nuevo.mp3"); Archivo("t/CANCION.txt"); Archivo("t/otra.mp3");
    Igual(2, Buscar(Aqui("t"), "cancion").Count, "sin tilde");
    Igual(2, Buscar(Aqui("t"), "CANCIÓN").Count, "con tilde y mayúsculas");
    Igual(1, Buscar(Aqui("t"), "ano nuevo").Count, "ñ sin tilde");
});
Prueba("Buscar: varias palabras en cualquier orden", () =>
{
    Archivo("p/Enero - Factura 12.pdf"); Archivo("p/Factura febrero.pdf");
    Igual("Enero - Factura 12.pdf", Buscar(Aqui("p"), "factura enero").Single().Nombre);
});
Prueba("Buscar: comodines *.pdf y ?", () =>
{
    Archivo("w/a.pdf"); Archivo("w/sub/b.PDF"); Archivo("w/c.pdf.txt"); Archivo("w/foto01.jpg"); Archivo("w/foto1.jpg");
    Igual(2, Buscar(Aqui("w"), "*.pdf").Count, "*.pdf");
    Igual("foto01.jpg", Buscar(Aqui("w"), "foto??.jpg").Single().Nombre, "??");
});
Prueba("Buscar: texto vacío no busca nada", () =>
{
    Archivo("v/x.txt");
    Igual(0, Buscar(Aqui("v"), "   ").Count);
});
Prueba("Buscar: salta ocultos salvo que se pida", () =>
{
    var o = Archivo("h/secreto informe.txt");
    if (OperatingSystem.IsWindows()) File.SetAttributes(o, FileAttributes.Hidden);
    else { File.Move(o, Aqui("h/.oculto informe.txt")); File.SetAttributes(Aqui("h/.oculto informe.txt"), FileAttributes.Hidden); }
    Archivo("h/informe visible.txt");
    Igual(1, Buscar(Aqui("h"), "informe").Count, "sin ocultos");
    Igual(2, Buscar(Aqui("h"), "informe", ocultos: true).Count, "con ocultos");
});
Prueba("Buscar: se puede detener (Esc) y no se congela", () =>
{
    for (int i = 0; i < 300; i++) Archivo($"c/sub{i}/archivo{i}.txt");
    var cts = new CancellationTokenSource();
    int vistos = 0;
    Lanza<OperationCanceledException>(() => Buscador.Buscar(Aqui("c"), "archivo", _ => { if (++vistos == 10) cts.Cancel(); }, null, false, cts.Token), "cancelar");
    Cierto(vistos < 300, "paró antes de terminar");
});
Prueba("Buscar: 20.000 archivos en 200 carpetas en menos de 4 segundos", () =>
{
    for (int d = 0; d < 200; d++)
    {
        var c = Carpeta($"g/carpeta{d}/interna");
        for (int i = 0; i < 100; i++) File.WriteAllBytes(Path.Combine(c, $"doc{d}_{i}.dat"), Array.Empty<byte>());
    }
    File.WriteAllText(Aqui("g/carpeta150/interna/Contrato firmado.pdf"), "x");
    var sw = Stopwatch.StartNew();
    var r = Buscar(Aqui("g"), "contrato");
    sw.Stop();
    Igual(1, r.Count); Igual("Contrato firmado.pdf", r[0].Nombre);
    Cierto(sw.ElapsedMilliseconds < 4000, $"tardó {sw.ElapsedMilliseconds} ms");
    Console.WriteLine($"      (buscó en 20.000 archivos en {sw.ElapsedMilliseconds} ms)");
});
Prueba("Buscar: tope de 5000 resultados (no llena la memoria)", () =>
{
    var c = Carpeta("m");
    for (int i = 0; i < 5200; i++) File.WriteAllBytes(Path.Combine(c, $"x{i}.dat"), Array.Empty<byte>());
    Igual(Buscador.MaximoResultados, Buscar(c, "x").Count);
});
Prueba("Buscar: carpeta que no existe da error claro", () =>
    Lanza<DirectoryNotFoundException>(() => Buscar(Aqui("no-existe"), "x"), "no existe"));

// ================= TEXTO DE PDF (seleccionar y copiar) =================
Prueba("PDF: saca el texto de cada página en orden", () =>
{
    var pdf = Aqui("factura.pdf");
    TextoPdf.CrearEjemplo(pdf, new[]
    {
        new[] { "Factura 001-001-000123", "Cliente: Tecnodigi CIA Ltda", "", "Total: $25,50" },
        new[] { "Segunda hoja", "Gracias por su compra" },
    });
    Igual(2, TextoPdf.Paginas(pdf));
    var p1 = TextoPdf.TextoPagina(pdf, 1);
    Cierto(p1.Contains("Factura 001-001-000123"), "título: " + p1);
    Cierto(p1.Contains("Total: $25,50"), "total: " + p1);
    Cierto(p1.IndexOf("Cliente") < p1.IndexOf("Total"), "orden de arriba hacia abajo: " + p1);
    Cierto(TextoPdf.TextoPagina(pdf, 2).Contains("Gracias por su compra"), "página 2");
});
Prueba("PDF: tildes y ñ se copian bien", () =>
{
    var pdf = Aqui("tildes.pdf");
    TextoPdf.CrearEjemplo(pdf, new[] { new[] { "Señor Año", "Canción de Cuenca" } });
    var t = TextoPdf.TextoPagina(pdf, 1);
    Cierto(t.Contains("Señor Año") && t.Contains("Canción"), t);
});
Prueba("PDF: copiar todo marca cada página", () =>
{
    var pdf = Aqui("todo.pdf");
    TextoPdf.CrearEjemplo(pdf, new[] { new[] { "Uno" }, new[] { "Dos" }, new[] { "Tres" } });
    var t = TextoPdf.TextoTodo(pdf);
    Cierto(t.Contains("--- Página 2 ---") && t.Contains("Tres"), t);
    Cierto(t.IndexOf("Uno") < t.IndexOf("Dos") && t.IndexOf("Dos") < t.IndexOf("Tres"), "orden de páginas");
});
Prueba("PDF: página sin texto (escaneada) devuelve vacío", () =>
{
    var pdf = Aqui("vacio.pdf");
    TextoPdf.CrearEjemplo(pdf, new[] { Array.Empty<string>() });
    Igual("", TextoPdf.TextoPagina(pdf, 1));
});
Prueba("PDF: archivo dañado da un mensaje claro", () =>
{
    var malo = Archivo("malo.pdf", "esto no es un pdf");
    Lanza<InvalidDataException>(() => TextoPdf.TextoPagina(malo, 1), "dañado");
    var pdf = Aqui("ok.pdf"); TextoPdf.CrearEjemplo(pdf, new[] { new[] { "x" } });
    Lanza<ArgumentOutOfRangeException>(() => TextoPdf.TextoPagina(pdf, 5), "página que no existe");
});

// ================= RECORTES: REGLA, LÍNEAS RECTAS Y MEDIDAS =================
bool Cerca(double a, double b, double tol = 0.01) => Math.Abs(a - b) <= tol;
Prueba("Regla: proyectar un punto sobre la regla en 0°, 30°, 90° y -45°", () =>
{
    var o = new Punto(100, 100);
    var p0 = Geometria.ProyectarEnRecta(new Punto(150, 130), o, 0);
    Cierto(Cerca(p0.X, 150) && Cerca(p0.Y, 100), $"0°: {p0}");
    var p90 = Geometria.ProyectarEnRecta(new Punto(130, 180), o, 90);
    Cierto(Cerca(p90.X, 100) && Cerca(p90.Y, 180), $"90°: {p90}");
    var p30 = Geometria.ProyectarEnRecta(o + Geometria.Direccion(30) * 50 + new Punto(-Math.Sin(Math.PI / 6), Math.Cos(Math.PI / 6)) * 20, o, 30);
    Cierto(Cerca(Geometria.Distancia(p30, o), 50, 0.001), $"30°: {p30}");
    Cierto(Cerca(Geometria.DistanciaARecta(new Punto(200, 0), o, -45), 0, 0.001), "-45° pasa por (200,0)");
});
Prueba("Regla: un trazo torcido cerca del borde sale como línea recta perfecta", () =>
{
    var trazo = new List<Punto>();
    var rnd = new Random(3);
    for (int i = 0; i <= 50; i++) trazo.Add(new Punto(200 + i * 6, 300 + i * 6 * Math.Tan(20 * Math.PI / 180) + rnd.NextDouble() * 10 - 5));
    var r = Geometria.PegarARegla(trazo, new Punto(200, 300), 20);
    Cierto(r != null, "debía pegarse");
    var (a, b) = r!.Value;
    Cierto(Cerca(Geometria.Angulo(a, b), 20, 0.0001), $"ángulo {Geometria.Angulo(a, b)}");
    Cierto(Geometria.DistanciaARecta(a, new Punto(200, 300), 20) < 0.0001 && Geometria.DistanciaARecta(b, new Punto(200, 300), 20) < 0.0001, "sobre la regla");
    Cierto(Cerca(Geometria.Distancia(a, b), 300 / Math.Cos(20 * Math.PI / 180), 6), "largo ≈ lo recorrido");
});
Prueba("Regla: un trazo lejos de la regla no se toca (dibujo libre)", () =>
{
    var trazo = new List<Punto> { new(0, 0), new(10, 50), new(20, 90) };
    Cierto(Geometria.PegarARegla(trazo, new Punto(0, 300), 0) == null, "no debía pegarse");
});
Prueba("Regla: girar da la vuelta bien e imán en 0°, 45°, 90°", () =>
{
    Igual(170.0, Geometria.NormalizarAngulo(-190)); Igual(180.0, Geometria.NormalizarAngulo(540)); Igual(-90.0, Geometria.NormalizarAngulo(270));
    Igual(45.0, Geometria.ImanAngulo(46.5)); Igual(90.0, Geometria.ImanAngulo(-271)); Igual(33.0, Geometria.ImanAngulo(33));
    Igual(0.0, Geometria.ImanAngulo(359));
});
Prueba("Línea recta con Shift: pasos de 15°", () =>
{
    var f = Geometria.AjustarAPasos(new Punto(0, 0), new Punto(100, 8)); // casi horizontal
    Cierto(Cerca(f.Y, 0, 0.001) && Cerca(f.X, Math.Sqrt(100 * 100 + 64), 0.001), $"horizontal: {f}");
    var g = Geometria.AjustarAPasos(new Punto(0, 0), new Punto(50, 52)); // casi 45°
    Cierto(Cerca(Geometria.Angulo(new Punto(0, 0), g), 45, 0.0001), "45°");
});
Prueba("Medir: píxeles a centímetros según la pantalla", () =>
{
    Cierto(Cerca(Geometria.PixelesACm(378), 10.0, 0.01), "96 ppp (100 %)");
    Cierto(Cerca(Geometria.PixelesACm(567, 144), 10.0, 0.01), "144 ppp (150 %)");
    Igual("378 px · 10,0 cm", Geometria.TextoMedida(378));
    Igual(500.0, Geometria.Distancia(new Punto(0, 0), new Punto(300, 400)));
});
Prueba("Recortar: recuadro en cualquier dirección y sin salirse de la imagen", () =>
{
    Igual((10.0, 20.0, 90.0, 60.0), Geometria.Recuadro(new Punto(100, 80), new Punto(10, 20), 500, 500)!.Value, "al revés");
    Igual((0.0, 0.0, 50.0, 40.0), Geometria.Recuadro(new Punto(-30, -10), new Punto(50, 40), 500, 500)!.Value, "afuera");
    Igual((400.0, 0.0, 100.0, 100.0), Geometria.Recuadro(new Punto(400, 0), new Punto(900, 100), 500, 500)!.Value, "pasa el borde");
    Cierto(Geometria.Recuadro(new Punto(5, 5), new Punto(7, 7), 500, 500) == null, "muy pequeño");
});
Prueba("Flecha: las puntas quedan simétricas", () =>
{
    var (i, d) = Geometria.PuntasFlecha(new Punto(0, 0), new Punto(100, 0), 20);
    Cierto(Cerca(i.X, d.X, 0.001) && Cerca(i.Y, -d.Y, 0.001) && i.X < 100, $"{i} {d}");
});
Prueba("Deshacer/Rehacer de dibujos, y Borrar todo se puede deshacer", () =>
{
    var pila = new PilaDeshacer<string>();
    pila.Agregar("línea"); pila.Agregar("flecha"); pila.Agregar("texto");
    Igual("texto", pila.Deshacer()); Igual(2, pila.Elementos.Count);
    Igual("texto", pila.Rehacer()); Igual(3, pila.Elementos.Count);
    pila.Deshacer(); pila.Agregar("cuadro");
    Cierto(!pila.PuedeRehacer, "dibujar algo nuevo borra lo de rehacer");
    pila.Limpiar(); Igual(0, pila.Elementos.Count);
    Igual("línea", pila.Rehacer()); Igual("flecha", pila.Rehacer()); Igual("cuadro", pila.Rehacer());
    Igual(null, pila.Rehacer());
});

// ================= CONFIGURACIÓN CON RESPALDO =================
Prueba("Configuración: guarda en los dos lugares y lee", () =>
{
    var al = new AlmacenConfiguracion(Aqui("app/config.json"), Aqui("docs/respaldo.json"));
    var c = new Configuracion { TamanoLetra = 20 }; c.Favoritos.Add(@"C:\Trabajo");
    Igual(0, al.Guardar(c).Count, "sin errores");
    Cierto(File.Exists(al.RutaPrincipal) && File.Exists(al.RutaRespaldo), "dos archivos");
    var (l, origen) = al.Cargar();
    Igual("principal", origen); Igual(20.0, l.TamanoLetra); Igual(@"C:\Trabajo", l.Favoritos[0]);
});
Prueba("Configuración: si se borra la principal, recupera del respaldo", () =>
{
    var al = new AlmacenConfiguracion(Aqui("app/config.json"), Aqui("docs/respaldo.json"));
    var c = new Configuracion(); c.Favoritos.Add("X"); al.Guardar(c);
    File.Delete(al.RutaPrincipal);
    var (l, origen) = al.Cargar();
    Igual("respaldo", origen); Igual("X", l.Favoritos[0]);
});
Prueba("Configuración: archivo dañado no rompe el programa", () =>
{
    var al = new AlmacenConfiguracion(Aqui("app/config.json"), Aqui("docs/respaldo.json"));
    Archivo("app/config.json", "{{{ basura"); Archivo("docs/respaldo.json", "null");
    var (l, origen) = al.Cargar();
    Igual("nueva", origen); Igual(16.0, l.TamanoLetra);
});

Console.WriteLine($"\nResultado: {ok} bien, {mal} mal");
try { Directory.Delete(raizPruebas, true); } catch { }
return mal == 0 ? 0 : 1;

sealed class PapeleraPrueba : IPapelera
{
    readonly string _carpeta;
    readonly Dictionary<string, string> _guardados = new(StringComparer.OrdinalIgnoreCase);
    public PapeleraPrueba(string carpeta) { _carpeta = carpeta; Directory.CreateDirectory(carpeta); }
    public bool Contiene(string original) => _guardados.ContainsKey(original);
    public void Enviar(string ruta)
    {
        var dest = Path.Combine(_carpeta, Guid.NewGuid().ToString("N"));
        OperacionesArchivo.MoverUno(ruta, dest);
        _guardados[ruta] = dest;
    }
    public bool Restaurar(string original)
    {
        if (!_guardados.TryGetValue(original, out var dest)) return false;
        OperacionesArchivo.MoverUno(dest, original);
        _guardados.Remove(original);
        return true;
    }
}
