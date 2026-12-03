# Renders the README images in docs/ using the app's own IconRenderer.
# Usage (from repo root, Windows PowerShell 5.1):
#   dotnet build src\TempViewer\TempViewer.csproj -c Release -o src\TempViewer\bin\docs
#   powershell -ExecutionPolicy Bypass -File tools\render-docs.ps1
param(
  [string]$Exe = "$PSScriptRoot\..\src\TempViewer\bin\docs\TempViewer.exe",
  [string]$OutDir = "$PSScriptRoot\..\docs",
  [int]$Size = 20,
  [int]$Zoom = 8
)
Add-Type -AssemblyName System.Drawing
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path $Exe))
$t = $asm.GetType('TempViewer.IconRenderer')
$flags = [Reflection.BindingFlags]'Instance,NonPublic,Public'
$frame = $t.GetProperty('Frame', $flags)
$render = $t.GetMethod('Render')
New-Item -ItemType Directory -Force $OutDir | Out-Null

$ok = [Drawing.Color]::White
$warn = [Drawing.Color]::FromArgb(255, 200, 0)
$hot = [Drawing.Color]::FromArgb(255, 59, 48)
$lbl = [Drawing.Color]::FromArgb(190, 190, 190)
$bg = [Drawing.Color]::FromArgb(28, 28, 30)
$card = [Drawing.Color]::FromArgb(44, 44, 48)
$text = [Drawing.Color]::FromArgb(235, 235, 240)
$sub = [Drawing.Color]::FromArgb(150, 150, 160)

function New-Renderer { [Activator]::CreateInstance($t, $flags, $null, @([int]$Size, $null, $true), $null) }

function Save-Strip([string]$file, [object[]]$items) {
  $tile = $Size * $Zoom; $pad = 28; $gap = 24; $capH = 58
  $W = $pad * 2 + $items.Count * $tile + ($items.Count - 1) * $gap
  $H = $pad * 2 + $tile + $capH
  $bmp = New-Object Drawing.Bitmap $W, $H
  $g = [Drawing.Graphics]::FromImage($bmp)
  $g.Clear($bg)
  $g.TextRenderingHint = 'AntiAliasGridFit'
  $capFont = New-Object Drawing.Font 'Segoe UI Semibold', 15, ([Drawing.FontStyle]::Regular), ([Drawing.GraphicsUnit]::Pixel)
  $subFont = New-Object Drawing.Font 'Segoe UI', 13, ([Drawing.FontStyle]::Regular), ([Drawing.GraphicsUnit]::Pixel)
  $sf = New-Object Drawing.StringFormat; $sf.Alignment = 'Center'
  $r = New-Renderer
  for ($i = 0; $i -lt $items.Count; $i++) {
    $it = $items[$i]
    [void]$render.Invoke($r, @($it.Label, $it.Value, $lbl, $it.Color))
    $x = $pad + $i * ($tile + $gap); $y = $pad
    $g.FillRectangle((New-Object Drawing.SolidBrush $card), $x - 6, $y - 6, $tile + 12, $tile + 12)
    $g.InterpolationMode = 'NearestNeighbor'; $g.PixelOffsetMode = 'Half'
    $g.DrawImage($frame.GetValue($r), $x, $y, $tile, $tile)
    $g.PixelOffsetMode = 'Default'
    $rect = New-Object Drawing.RectangleF ($x - $gap / 2), ($y + $tile + 12), ($tile + $gap), 20
    $g.DrawString($it.Caption, $capFont, (New-Object Drawing.SolidBrush $text), $rect, $sf)
    $rect.Y += 21
    $g.DrawString($it.Sub, $subFont, (New-Object Drawing.SolidBrush $sub), $rect, $sf)
  }
  $r.Dispose()
  $bmp.Save($file, [Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
  "wrote $file"
}

function I($label, $value, $color, $caption, $sub) { @{ Label = $label; Value = $value; Color = $color; Caption = $caption; Sub = $sub } }

Save-Strip "$OutDir\cycle.png" @(
  (I 'CPU' '54' $ok 'CPU' 'package temp'),
  (I 'GPU' '61' $ok 'GPU' 'core temp'),
  (I 'SSD' '43' $ok 'SSD' 'NAND / composite'),
  (I 'HOT' '58' $warn 'HOT' 'controller hotspot'),
  (I 'RAM' '9.3' $ok 'RAM' 'used, GB')
)

Save-Strip "$OutDir\thresholds.png" @(
  (I 'CPU' '55' $ok 'below warn' 'colorOk'),
  (I 'CPU' '76' $warn 'warn' 'colorWarn'),
  (I 'CPU' '91' $hot 'hot' 'colorHot'),
  (I 'CPU' '--' $lbl 'no reading' 'sensor missing')
)
