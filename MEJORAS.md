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

## Pendientes / ideas
- [ ] Recibir archivos de JAT Drop directamente en Explorador JAT
- [ ] Probar en la PC de Jorge con Windows 10 (pendiente de su prueba)
- [ ] Miniaturas de fotos en la lista (vista de íconos grandes)
- [ ] Buscar en subcarpetas (búsqueda profunda), no solo filtrar la carpeta actual
- [ ] Calcular el tamaño de las carpetas
- [ ] Modo oscuro
- [ ] Abrir otros comprimidos (.rar, .7z) como carpeta
- [ ] Atajo para abrir una terminal en la carpeta
- [x] Agregado a "Mis Programas JAT" (v1.0.3)
- [x] Capturas automáticas con archivos de ejemplo en cada versión (v1.0.3)
