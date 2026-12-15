# Crea una carpeta de ejemplo con fotos, documentos y un ZIP para las capturas automáticas.
param([string]$Destino)
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = "Stop"
$fotos = Join-Path $Destino "Fotos"; $docs = Join-Path $Destino "Documentos"; $trab = Join-Path $Destino "Trabajo"
New-Item -ItemType Directory -Force -Path $fotos, $docs, $trab, (Join-Path $fotos "Familia"), (Join-Path $fotos "Viajes"), (Join-Path $docs "Universidad"), (Join-Path $docs "Facturas") | Out-Null

function Paisaje($ruta, $cielo1, $cielo2, $suelo, $sol, $montanas) {
  $w = 1600; $h = 1067
  $bmp = New-Object System.Drawing.Bitmap $w, $h
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = "AntiAlias"
  $rc = New-Object System.Drawing.Rectangle 0, 0, $w, $h
  $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rc, $cielo1, $cielo2, 90
  $g.FillRectangle($br, $rc)
  $g.FillEllipse((New-Object System.Drawing.SolidBrush $sol), 1050, 160, 220, 220)
  if ($montanas) {
    $pts = [System.Drawing.Point[]]@((New-Object System.Drawing.Point 0,750),(New-Object System.Drawing.Point 350,330),(New-Object System.Drawing.Point 620,620),(New-Object System.Drawing.Point 900,250),(New-Object System.Drawing.Point 1300,700),(New-Object System.Drawing.Point 1600,450),(New-Object System.Drawing.Point 1600,1067),(New-Object System.Drawing.Point 0,1067))
    $g.FillPolygon((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255,70,90,110))), $pts)
    $nieve = [System.Drawing.Point[]]@((New-Object System.Drawing.Point 900,250),(New-Object System.Drawing.Point 980,360),(New-Object System.Drawing.Point 820,360))
    $g.FillPolygon([System.Drawing.Brushes]::White, $nieve)
  }
  $g.FillRectangle((New-Object System.Drawing.SolidBrush $suelo), 0, 800, $w, 267)
  $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(120,255,255,255)), 6
  for ($i = 0; $i -lt 6; $i++) { $g.DrawArc($pen, 100 + $i*240, 840 + ($i%2)*40, 200, 60, 200, 140) }
  $g.Dispose()
  $bmp.Save($ruta, [System.Drawing.Imaging.ImageFormat]::Jpeg); $bmp.Dispose()
}
$C = [System.Drawing.Color]
Paisaje (Join-Path $fotos "Playa.jpg") $C::FromArgb(255,90,170,235) $C::FromArgb(255,200,235,255) $C::FromArgb(255,30,130,190) $C::FromArgb(255,255,214,90) $false
Paisaje (Join-Path $fotos "Montaña.jpg") $C::FromArgb(255,120,160,220) $C::FromArgb(255,230,240,250) $C::FromArgb(255,60,140,80) $C::FromArgb(255,255,240,180) $true
Paisaje (Join-Path $fotos "Atardecer en Cuenca.jpg") $C::FromArgb(255,250,120,60) $C::FromArgb(255,255,210,120) $C::FromArgb(255,90,60,80) $C::FromArgb(255,255,90,50) $true
Paisaje (Join-Path $fotos "IMG_2041.jpg") $C::FromArgb(255,40,60,120) $C::FromArgb(255,120,140,200) $C::FromArgb(255,20,40,60) $C::FromArgb(255,240,240,255) $false
Paisaje (Join-Path $fotos "IMG_2042.jpg") $C::FromArgb(255,100,200,200) $C::FromArgb(255,220,250,240) $C::FromArgb(255,210,190,140) $C::FromArgb(255,255,230,120) $false
Paisaje (Join-Path $fotos "IMG_2050.jpg") $C::FromArgb(255,150,120,200) $C::FromArgb(255,240,200,230) $C::FromArgb(255,80,120,60) $C::FromArgb(255,255,180,200) $true

$tmpZip = Join-Path $env:TEMP "demozip"
if (Test-Path $tmpZip) { Remove-Item $tmpZip -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Join-Path $tmpZip "Galápagos"), (Join-Path $tmpZip "Montañita") | Out-Null
Copy-Item (Join-Path $fotos "Playa.jpg") (Join-Path $tmpZip "Galápagos\Tortugas.jpg")
Copy-Item (Join-Path $fotos "IMG_2042.jpg") (Join-Path $tmpZip "Galápagos\Lobos marinos.jpg")
Copy-Item (Join-Path $fotos "Atardecer en Cuenca.jpg") (Join-Path $tmpZip "Galápagos\Atardecer.jpg")
Copy-Item (Join-Path $fotos "IMG_2041.jpg") (Join-Path $tmpZip "Montañita\Noche.jpg")
Set-Content (Join-Path $tmpZip "Itinerario.txt") "Día 1: Santa Cruz`nDía 2: Isabela`nDía 3: San Cristóbal" -Encoding UTF8
Compress-Archive -Path (Join-Path $tmpZip "*") -DestinationPath (Join-Path $fotos "Vacaciones 2025.zip") -Force

Set-Content (Join-Path $docs "Lista de compras.txt") "Arroz`nLeche`nPan`nHuevos`nCafé de Loja" -Encoding UTF8
Set-Content (Join-Path $docs "Presupuesto diciembre.csv") "Concepto;Valor`nArriendo;350`nLuz;28`nInternet;30`nComida;220" -Encoding UTF8
Set-Content (Join-Path $docs "Notas de clase.md") "# Fisiología`n- Ciclo cardíaco`n- Presión arterial" -Encoding UTF8
Set-Content (Join-Path $docs "Universidad\Horario 6to ciclo.txt") "Lunes: Fisiopatología" -Encoding UTF8
Set-Content (Join-Path $docs "Facturas\Factura 001-001-000123.txt") "Factura de ejemplo" -Encoding UTF8
Set-Content (Join-Path $trab "Egresos semana 50.csv") "Egreso;Local`n25091;CCI QUITO" -Encoding UTF8
Set-Content (Join-Path $trab "Reporte bodega.txt") "Reporte de ejemplo" -Encoding UTF8
$i = 0; Get-ChildItem $Destino -Recurse -File | ForEach-Object { $_.LastWriteTime = (Get-Date).AddDays(-3 * $i).AddHours(-$i); $i++ }
Write-Host "Carpeta de ejemplo lista en $Destino"
