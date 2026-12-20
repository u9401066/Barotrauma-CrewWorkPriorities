param([string]$Version = "", [string]$Out = "")
# Draws the workshop preview image (PreviewImage.png, 1280x720) with Windows' System.Drawing: title, tagline in English
# and Chinese, the main features, requirements. Run with Windows PowerShell 5.1 (powershell.exe).
# 2.22.10 (K4, SPEC-2.22.10 §3.13): writes into the repository (CrewWorkPriorities\PreviewImage.png), never the game folder;
# install-to-game.ps1 copies it with the mod. The version comes from the repository's filelist.xml unless -Version is given.
# The hook's STEAM check keeps it a PNG of at most 1 MiB (the game's publish tab refuses more; Ref R140).
. "$PSScriptRoot\env.ps1"
if (-not $Out) { $Out = Join-Path $ModSource 'PreviewImage.png' }
if (-not $Version) { $Version = ([xml](Get-Content (Join-Path $ModSource 'filelist.xml') -Raw -Encoding UTF8)).contentpackage.modversion }
Add-Type -AssemblyName System.Drawing
$w = 1280; $h = 720
$bmp = New-Object System.Drawing.Bitmap $w, $h
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'
$g.TextRenderingHint = 'AntiAliasGridFit'

# Deep-water gradient and sonar rings.
$rect = New-Object System.Drawing.Rectangle 0, 0, $w, $h
$bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(255, 6, 16, 28)), ([System.Drawing.Color]::FromArgb(255, 14, 52, 74)), 35.0
$g.FillRectangle($bg, $rect)
$cx = 1010; $cy = 330
for ($r = 60; $r -le 520; $r += 70) {
    $alpha = [int](70 - $r / 10)
    if ($alpha -lt 12) { $alpha = 12 }
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb($alpha, 90, 220, 200)), 2
    $g.DrawEllipse($pen, $cx - $r, $cy - $r, 2 * $r, 2 * $r)
}
$sweep = New-Object System.Drawing.Drawing2D.GraphicsPath
$sweep.AddPie($cx - 520, $cy - 520, 1040, 1040, 200, 38)
$g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(28, 90, 220, 200))), $sweep)
# Crew blips.
$blips = @(@(940, 230), @(1080, 300), @(1020, 440), @(1140, 200), @(1190, 400), @(1070, 530))
foreach ($b in $blips) {
    $g.FillEllipse((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(70, 120, 255, 220))), $b[0] - 14, $b[1] - 14, 28, 28)
    $g.FillEllipse((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 150, 255, 225))), $b[0] - 6, $b[1] - 6, 12, 12)
}

$white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 240, 247, 250))
$soft = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 160, 205, 215))
$accent = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 110, 230, 200))
$title = New-Object System.Drawing.Font 'Segoe UI Semibold', 66, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
$sub = New-Object System.Drawing.Font 'Segoe UI', 30, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
$zh = New-Object System.Drawing.Font 'Microsoft JhengHei UI', 30, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
$chipFont = New-Object System.Drawing.Font 'Segoe UI Semibold', 21, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
$small = New-Object System.Drawing.Font 'Segoe UI', 20, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)

$g.FillRectangle($accent, 70, 112, 8, 168)
$g.DrawString('Crew Work Priorities', $title, $white, 96, 100)
$g.DrawString('A coordinated AI crew for Barotrauma', $sub, $soft, 100, 192)
$g.DrawString('會分工的 AI 船員：一個工作板，用人命計價', $zh, $accent, 100, 238)

# Feature chips, two rows.
$chips = @(
    @('One work board', 'Damage control', 'Medical care plans', 'Battle stations'),
    @('Escort outside', 'Departure recall', 'Stock ledger', 'Off = vanilla')
)
$y = 350
foreach ($row in $chips) {
    $x = 100
    foreach ($text in $row) {
        $size = $g.MeasureString($text, $chipFont)
        $cw = [int]$size.Width + 30
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $rad = 20
        $path.AddArc($x, $y, $rad * 2, $rad * 2, 180, 90)
        $path.AddArc($x + $cw - $rad * 2, $y, $rad * 2, $rad * 2, 270, 90)
        $path.AddArc($x + $cw - $rad * 2, $y + 44 - $rad * 2, $rad * 2, $rad * 2, 0, 90)
        $path.AddArc($x, $y + 44 - $rad * 2, $rad * 2, $rad * 2, 90, 90)
        $path.CloseFigure()
        $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(150, 10, 40, 58))), $path)
        $g.DrawPath((New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(200, 90, 220, 200)), 1.5), $path)
        $g.DrawString($text, $chipFont, $white, $x + 15, $y + 9)
        $x += $cw + 14
    }
    $y += 62
}
$g.DrawString("v$Version  ·  Requires LuaCs for Barotrauma (C# enabled)  ·  English / 繁中 / 简中", $small, $soft, 100, 640)

$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
"preview: $Out ($([int]((Get-Item $Out).Length / 1KB)) KB)"
