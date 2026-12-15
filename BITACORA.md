# Bitácora — Explorador JAT

## 14 dic 2026 — v1.0.0 (creación)
- Jorge preguntó si rustyfiles funciona en Windows 10 (su autor solo lo prueba en Windows 11) y pidió hacer algo similar.
- Eligió: C# .NET, las cuatro funciones (pestañas + dos paneles, vista previa con Espacio, renombrar varios, ZIP como carpeta + Deshacer), nombre "Explorador JAT".
- Jorge creó el repositorio vacío Jtbarzallo/Explorador-JAT.
- Estructura: `src/ExploradorJat.Core` (lógica, sin ventana, se prueba sola), `src/ExploradorJat` (ventana WPF), `pruebas/` (46 pruebas duras).
- Pruebas duras: 20.000 archivos listados en ~0,2 s; ZIP malicioso bloqueado; deshacer 50 renombres; intercambio de nombres a↔b; configuración dañada o borrada se recupera del respaldo.
- Regla de respaldo: configuración en AppData + copia en Documentos\Explorador JAT.
- GitHub Actions: pruebas → .exe de un solo archivo (no necesita instalar .NET) → Release.

## 14 dic 2026 — v1.0.1 (ajustes tras la prueba de arranque)
- Se agregó a GitHub Actions una prueba de arranque: abre el .exe en Windows, revisa que siga abierto 15 s, que no anote errores, que al cerrarse guarde el respaldo en Documentos, y saca una captura.
- La captura mostró: barra de ruta invisible en paneles angostos y filtro cortado → el filtro pasó abajo, junto al conteo; la ruta ocupa todo el ancho.
- "1 elementos" → "1 elemento"; ícono de disco que no se veía → 💽; carpetas de Windows con nombre en español (Descargas, Documentos…); aviso de favoritos más corto.

## 14 dic 2026 — v1.0.2
- La barra de ruta muestra el final de la ruta (la carpeta actual) cuando es larga. Filtro un poco más angosto para que se lea el conteo.

## 14 dic 2026 — v1.0.3
- Agregado a "Mis Programas JAT" (sección En tu computadora, enlace directo al .exe).
- Capturas automáticas: GitHub crea una carpeta de ejemplo (fotos, ZIP, documentos) y el programa se fotografía solo a 1600×900 (modo oculto `--capturas`, no toca la configuración del usuario).

## 14 dic 2026 — v1.1.0
- Nuevo botón "📡 Enviar a…" (también en el clic derecho y con Ctrl+E): manda lo elegido con JAT Drop (repo Jtbarzallo/JAT-Drop) al celular u otra PC del mismo WiFi. Lo que está dentro de un ZIP se saca primero a una carpeta temporal.
- El núcleo de JAT Drop se copió en src/ExploradorJat/JatDrop. El descubrimiento usa un puerto propio para no chocar con JAT Drop abierto en la misma PC (lo cubre una prueba nueva en el repo de JAT Drop).

## 15 dic 2026 — v1.2.0: buscador
- Jorge: "no me permite buscar archivo o no sé dónde y cómo se hace". El filtro estaba abajo y solo buscaba en la carpeta abierta.
- Nueva caja "🔍 Buscar archivo…" arriba a la derecha de cada panel (borde verde). Escribir filtra la carpeta; Enter busca en todas las subcarpetas, con resultados que aparecen mientras busca, columna "Está en la carpeta", Esc para detener o volver.
- Núcleo Buscador.cs: sin tildes/mayúsculas, varias palabras, comodines, tope 5000, se puede cancelar. 56 pruebas duras en total, todas bien.
- Captura automática nueva: 6_buscar.

## 15 dic 2026 — v1.2.1
- La captura mostró que en paneles angostos la caja de búsqueda tapaba la barra de la ruta. Ahora la búsqueda tiene su propia fila, de todo el ancho, debajo de la ruta, con la ayuda "escribe y presiona Enter para buscar también en subcarpetas".

## 15 dic 2026 — v1.3.0: pantalla completa y captura para WhatsApp
- Pedido: vista previa en una sola pantalla + botón de captura para enviar por WhatsApp.
- La vista grande (barra espaciadora o "⛶ Ver en grande") abre en pantalla completa; F11 o doble clic cambia a ventana.
- Botón "📸 Captura → WhatsApp" (y tecla C): captura de lo que se ve, guardada en Imágenes\Capturas Explorador JAT (respaldo), copiada (imagen + archivo) y abre WhatsApp de escritorio o WhatsApp Web; la persona solo pega con Ctrl+V.
- GitHub Actions revisa que la captura se guarde de verdad.

## 15 dic 2026 — v1.4.0: seleccionar y copiar texto de PDF
- Pedido: "editar PDF, más que nada seleccionar texto para copiar y pegar".
- Botón "🔤 Seleccionar texto" en la vista previa (PDF y fotos): muestra el texto de la página para seleccionarlo y copiarlo; "📋 Copiar texto" y "📋 Copiar todo el PDF".
- Texto con PdfPig (respeta líneas; columnas separadas con tabulador). PDF escaneados y fotos: OCR de Windows (sin internet), con aviso de revisar.
- Pruebas nuevas del núcleo (texto por página, tildes y ñ, todo el PDF, página escaneada, PDF dañado). Captura automática 7_pdf_texto.
- Pendiente anotado: edición completa de PDF (escribir, firmar, unir, girar).

## 15 dic 2026 — v1.5.0: ✂ Recortes con regla (Explorador JAT + Recortes JAT)
- Pedido de Jorge: herramienta de corte con regla para líneas rectas; recortar pantalla y fotos/PDF; regla que gira, mide y traza; dentro del Explorador y como programa aparte.
- Núcleo nuevo Geometria.cs con 9 pruebas duras (70 pruebas en total).
- Archivos compartidos en src/ExploradorJat/Recortes (CapturaPantalla, VentanaSeleccion, EditorRecorte, Recortador, Registro); el proyecto src/RecortesJat los enlaza (una sola herramienta, dos formas de abrirla).
- El actualizador ahora busca el .exe por su nombre exacto (ExploradorJAT.exe / RecortesJAT.exe), porque la versión publica los dos.
- Respaldo: recortes en Imágenes\Recortes JAT; ajustes de Recortes JAT en AppData + Documentos\Recortes JAT\respaldo_ajustes.json.
