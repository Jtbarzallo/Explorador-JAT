# MEJORAS — Explorador JAT

Lista interna: revisarla antes de cada cambio y agregar aquí cada mejora nueva.

## Lluvia de ideas inicial (14 dic 2026)
**Lo que pidió Jorge:** algo como rustyfiles pero que funcione en Windows 10. Funciones: pestañas y dos paneles,
vista previa con Espacio, renombrar muchos a la vez, ZIP como carpeta y Deshacer. Tecnología: C# .NET. Nombre: Explorador JAT.

**Qué vuelve lento a un explorador (y cómo se evitó):**
- Leer la carpeta en la ventana principal → se lee en segundo plano; si tarda aparece "Leyendo la carpeta…" y se puede cambiar de carpeta sin esperar (se cancela la lectura anterior).
- Pedir el ícono de cada archivo al disco → los íconos se piden por extensión y se guardan en memoria.
- Dibujar 100.000 filas → lista virtualizada (solo dibuja lo que se ve).
- Cargar fotos gigantes completas en la vista previa → se decodifican al tamaño de la pantalla.
- Refrescar a cada cambio del disco → se espera 0,6 s y se refresca una sola vez.

**Pensado para usuarios sin experiencia:**
- Letra grande (16) y nombre del programa en negrita; Ctrl + rueda agranda la letra.
- Borrar siempre pregunta y va a la Papelera; en carpetas de red avisa que es para siempre.
- Todo se puede deshacer con Ctrl+Z, y el botón Deshacer dice qué va a deshacer.
- Renombrar varios muestra cómo quedará cada nombre y marca en rojo los repetidos o inválidos antes de tocar nada.
- Mensajes en español claro abajo; F1 muestra todos los atajos.
- Un solo .exe, sin instalar; se actualiza solo.

**Descartado por ahora:** borrar para siempre (Shift+Supr) — muy riesgoso para usuarios nuevos.

## Hecho en v1.0.0
- [x] Pestañas por panel (Ctrl+T, Ctrl+W, Ctrl+Tab), dos paneles, F5/F6 al otro lado
- [x] Vista previa: imágenes, texto (UTF-8 o Windows-1252), PDF por páginas, audio/video; ventana grande con Espacio
- [x] Renombrar varios con nombres temporales (permite intercambiar nombres) y vuelta atrás si falla a la mitad
- [x] ZIP como carpeta, copiar desde el ZIP, Comprimir, Extraer aquí, protección contra ZIP malicioso (../)
- [x] Deshacer de copiar, mover, renombrar, borrar (sacar de la Papelera de Windows) y nueva carpeta
- [x] Arrastrar y soltar (también desde/hacia el Explorador de Windows), Ctrl+C/X/V compatible con Windows
- [x] Favoritos, accesos rápidos, discos; "Este equipo"
- [x] Respaldo de configuración en Documentos (regla fija JAT)
- [x] Actualización automática desde GitHub Releases
- [x] Firma JanOceans (Ayuda y barra de abajo)
- [x] 46 pruebas duras del núcleo que corren antes de cada publicación

## Hecho en v1.0.1
- [x] Prueba de arranque automática en Windows con captura de pantalla
- [x] Ruta siempre visible (muestra el final en rutas largas, v1.0.2); filtro abajo; nombres de carpetas de Windows en español; "1 elemento"

## Hecho en v1.1.0
- [x] 📡 Enviar a… (botón, clic derecho y Ctrl+E): envía al celular u otra PC con JAT Drop por WiFi. Usa una copia del núcleo de JAT Drop (carpeta src/ExploradorJat/JatDrop: si cambia el núcleo en el repo JAT-Drop, copiarlo aquí). Busca con puerto propio para no chocar con JAT Drop abierto en la misma PC.

## Hecho en v1.2.0 (15 dic 2026)
Jorge no encontraba cómo buscar: el filtro estaba escondido abajo y solo servía para la carpeta abierta.
Lluvia de ideas → la caja de búsqueda tiene que estar arriba, a la vista y con borde verde; escribir filtra al instante (como antes); Enter busca en todas las subcarpetas.
Que no sea lento: busca en segundo plano, los resultados aparecen mientras busca, Esc la para, máximo 5000 resultados, no entra a accesos directos de carpeta (evita vueltas infinitas), se salta carpetas sin permiso.
Para usuarios sin experiencia: sin tildes ni mayúsculas ("cancion" encuentra "Canción"), varias palabras en cualquier orden, *.pdf, columna "Está en la carpeta", clic derecho → Abrir la carpeta donde está, Esc o ◀ vuelve a la carpeta, mensaje claro si no encuentra nada. Desde "Este equipo" busca en todos los discos.
- [x] Buscador en subcarpetas (núcleo Buscador.cs + 10 pruebas duras: 20.000 archivos en ~0,2 s)
- [x] Caja de búsqueda en su propia fila, de todo el ancho, con borde verde (v1.2.1); F3 y Ctrl+F la enfocan

## Hecho en v1.3.0 (15 dic 2026)
Jorge pidió que la vista previa se vea en una sola pantalla y un botón para tomar captura y enviarla por WhatsApp.
Lluvia de ideas: abrir directo en pantalla completa (sin bordes) con F11 o doble clic para volver a ventana; barra arriba con ayuda y botones grandes; la captura toma solo lo que se ve (foto/página/texto/video) a mínimo 1200 px de ancho para que se lea en el celular; se guarda en Imágenes\\Capturas Explorador JAT (respaldo: no se pierde), se copia como imagen Y como archivo (WhatsApp de escritorio y WhatsApp Web aceptan Ctrl+V) y se abre WhatsApp de escritorio (o WhatsApp Web si no está). Botón también en el panel de vista previa de la ventana principal, junto a "⛶ Ver en grande". Tecla C.
Descartado: mandar directo a un contacto (WhatsApp no deja que otros programas envíen imágenes sin que la persona elija el chat).
- [x] Vista grande en pantalla completa + F11/doble clic
- [x] 📸 Captura → WhatsApp (botón y tecla C), con prueba automática que revisa que se guarde el archivo

## Hecho en v1.4.0 (15 dic 2026)
Jorge pidió editar PDF, "más que nada poder seleccionar texto para copiar y pegar".
Lluvia de ideas: la vista del PDF es una imagen (Windows.Data.Pdf no da texto) → se agrega PdfPig (gratis, Apache 2.0) para sacar el texto con sus líneas y columnas (tabulador entre columnas, útil para pegar facturas en Excel). PDF escaneados no tienen texto → OCR de Windows 10/11 (sin internet), y de paso funciona con fotos de documentos. Botón "🔤 Seleccionar texto" ↔ "🖼 Ver la página"; "📋 Copiar texto" (lo seleccionado o toda la página) y "📋 Copiar todo el PDF"; aviso si el texto vino del OCR para revisarlo. Caché del texto por página para que pasar páginas sea rápido.
- [x] Seleccionar y copiar texto de PDF (núcleo TextoPdf.cs + 5 pruebas duras) y de fotos/PDF escaneados (OCR de Windows)

## Hecho en v1.5.0 (15 dic 2026) — ✂ Recortes con regla
Jorge pidió "una herramienta de corte que tenga regla y para hacer líneas rectas". Eligió: recortar cualquier parte de la pantalla y fotos/PDF del Explorador; regla que gira en cualquier ángulo, mide distancias y traza rectas; dentro de Explorador JAT y también como programa aparte (Recortes JAT).
Lluvia de ideas: regla como la de Windows Ink (se mueve arrastrando, gira con la rueda, imán en 0/45/90°, Shift = 15°, botones ↺ ↻ 0° 90° para quien no usa la rueda); la pluma "se pega" al borde de la regla si empieza cerca (línea perfecta); la línea recta muestra px, cm y ángulo mientras se dibuja; "📐 Medir" deja la medida dibujada; cm calculados con los ppp reales de la pantalla; la regla NO sale en la imagen final; pantalla congelada y oscurecida al elegir (lo que se elige se ve claro, con tamaño en px); recortar dentro del editor (deshacer incluido); respaldo automático en Imágenes\Recortes JAT; 📸 WhatsApp igual que la captura de la vista previa; Recortes JAT junto al reloj con Ctrl+Alt+X, una sola copia abierta, se abre con Windows, se actualiza solo. Para que no sea lento: la foto de la pantalla se toma una sola vez (BitBlt) y todo se dibuja encima sin volver a capturar.
Descartado por ahora: grabar video de la pantalla, recorte con forma libre, recorte con retraso de segundos (ideas para después).
- [x] Núcleo Geometria.cs (regla, imán, pasos de 15°, px→cm, recuadros, flechas, deshacer) + 9 pruebas duras
- [x] Editor con regla dentro de Explorador JAT (botón ✂ Recortar, Ctrl+Shift+X, y ✂ Recortar / marcar en la vista previa)
- [x] Programa aparte RecortesJAT.exe (junto al reloj, Ctrl+Alt+X, una sola copia, inicia con Windows, respaldo de ajustes)

## Pendientes / ideas
- [ ] Recortes: recorte con retraso (3 s / 5 s) para menús que se cierran
- [ ] Recortes: recorte con forma libre y desenfocar datos privados (pixelar)
- [ ] Recortes: escuadra / transportador (medir ángulos entre dos líneas)
- [ ] Editar PDF de verdad: escribir texto encima, firmar, unir/separar páginas, girar (Jorge dijo "editar PDF" pero priorizó copiar texto)
- [ ] Buscar también dentro del contenido de los archivos (texto de PDF, Word)
- [ ] Buscar dentro de los ZIP
- [ ] Recibir archivos de JAT Drop directamente en Explorador JAT
- [ ] Probar en la PC de Jorge con Windows 10 (pendiente de su prueba)
- [ ] Miniaturas de fotos en la lista (vista de íconos grandes)
- [ ] Calcular el tamaño de las carpetas
- [ ] Modo oscuro
- [ ] Abrir otros comprimidos (.rar, .7z) como carpeta
- [ ] Atajo para abrir una terminal en la carpeta
- [x] Agregado a "Mis Programas JAT" (v1.0.3)
- [x] Capturas automáticas con archivos de ejemplo en cada versión (v1.0.3)
