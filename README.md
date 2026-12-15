# Explorador JAT

Explorador de archivos para **Windows 10 y 11**, rápido y fácil de usar, hecho en C# .NET 8 (WPF).
Inspirado en rustyfiles (que solo funciona en Windows 11).

## Descargar
Ve a **Releases** → baja **ExploradorJAT.exe** → ábrelo. No necesita instalar nada.
La primera vez Windows puede mostrar "Windows protegió su PC": toca **Más información → Ejecutar de todas formas**
(pasa porque el programa no tiene firma comprada).

## Qué hace
- **Pestañas y dos paneles** lado a lado. F5 = copiar al otro lado, F6 = mover.
- **Vista previa** de fotos, textos, PDF, audio y video. Barra espaciadora = en grande.
- **Renombrar varios** a la vez: plantilla con números, buscar/cambiar, inicio/final, mayúsculas. Muestra en rojo los problemas antes de aplicar.
- **ZIP como carpeta**: entra al ZIP como a cualquier carpeta, copia lo de adentro hacia afuera. Comprimir y Extraer aquí.
- **Deshacer (Ctrl+Z)** de copiar, mover, renombrar, borrar (vuelve de la Papelera) y crear carpetas.
- La lista se actualiza sola si algo cambia en la carpeta. Nunca se congela, aunque la carpeta sea lenta o de red.
- Letra grande (Ctrl + rueda del ratón para agrandar). F1 = todos los atajos.

## Respaldo
La configuración (pestañas, favoritos, tamaño de letra) se guarda en `%AppData%\Explorador JAT` **y** como respaldo en
`Documentos\Explorador JAT\respaldo_configuracion.json`. Si se borra una, se recupera de la otra.
Los errores se anotan en `Documentos\Explorador JAT\errores.log`.

## Cómo se arma
GitHub Actions corre primero las **pruebas duras** del núcleo (`pruebas/`) y, si todas pasan, arma `ExploradorJAT.exe`
y lo publica en Releases con la versión del archivo `VERSION`.

---
〰 **Jan**Oceans · JAT – Jorge Andrés Toledo · Cuenca, Ecuador · diciembre 2026
