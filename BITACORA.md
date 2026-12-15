# Bitácora — Explorador JAT

## 14 dic 2026 — v1.0.0 (creación)
- Jorge preguntó si rustyfiles funciona en Windows 10 (su autor solo lo prueba en Windows 11) y pidió hacer algo similar.
- Eligió: C# .NET, las cuatro funciones (pestañas + dos paneles, vista previa con Espacio, renombrar varios, ZIP como carpeta + Deshacer), nombre "Explorador JAT".
- Jorge creó el repositorio vacío Jtbarzallo/Explorador-JAT.
- Estructura: `src/ExploradorJat.Core` (lógica, sin ventana, se prueba sola), `src/ExploradorJat` (ventana WPF), `pruebas/` (46 pruebas duras).
- Pruebas duras: 20.000 archivos listados en ~0,2 s; ZIP malicioso bloqueado; deshacer 50 renombres; intercambio de nombres a↔b; configuración dañada o borrada se recupera del respaldo.
- Regla de respaldo: configuración en AppData + copia en Documentos\Explorador JAT.
- GitHub Actions: pruebas → .exe de un solo archivo (no necesita instalar .NET) → Release.
