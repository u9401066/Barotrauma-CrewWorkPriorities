param([string[]]$Only = @(), [string]$Version = "")
# Draws the Workshop gallery cards: for each diagram rendered by tools\render-diagrams.ps1, a 1920x1080 PNG under
# docs\images\cards\<name>.png in the deep-water style of tools\make-preview.ps1, with the diagram's title and one-line
# caption in English and Traditional Chinese, a "Diagram / 示意圖" mark, the diagram scaled to fit, and the CWP version.
# Then it writes docs\images\cards\cards.tsv: name, the card key, bytes, size. The card key is the SHA-256 of the hex
# digests (each followed by LF) of the source, tools\diagrams\theme.json, tools\render-diagrams.ps1 and this script, so
# the pre-commit hook's DIAGRAMS check fails a card when any of them changed since (make the card again). The card's
# footer says the CWP version (filelist.xml): make the cards again at a version bump before uploading them.
#
# Legibility: a card says how large the diagram's 16 px theme text ends up on it (the PNG's Mermaid scale from
# diagrams.tsv times the card's own shrink) and warns below 12 px: split the diagram or lay it out wider.
#
#   powershell.exe -NoProfile -File tools\make-cards.ps1                    every rendered diagram with a card header
#   powershell.exe -NoProfile -File tools\make-cards.ps1 -Only a,b          only those
#   powershell.exe -NoProfile -File tools\make-cards.ps1 -Version 2.22.11   another version than filelist.xml's
#
# The texts come from the first line of docs\diagrams\<name>.mmd that reads
#   %% card: <EN title> | <ZH title> | <EN caption> | <ZH caption>
# A diagram without that line gets no card. Run render-diagrams.ps1 first: a diagram whose source changed after its
# PNG was rendered is refused. Windows PowerShell 5.1 (System.Drawing). Each card is a PNG of at most 1 MiB (Steam's
# and the game's limit for a preview; gallery images are kept to the same): when a card is larger, it is drawn again
# without the sonar rings, then on a flat background.
$ErrorActionPreference = 'Stop'
$Repo = Split-Path $PSScriptRoot
$Src = Join-Path $Repo 'docs\diagrams'
$Img = Join-Path $Repo 'docs\images'
$Cards = Join-Path $Img 'cards'
$Manifest = Join-Path $Img 'diagrams.tsv'
$CardManifest = Join-Path $Cards 'cards.tsv'
$MaxBytes = 1024 * 1024
$W = 1920; $H = 1080
if (-not $Version) {
    $Version = ([xml](Get-Content (Join-Path $Repo 'CrewWorkPriorities\filelist.xml') -Raw -Encoding UTF8)).contentpackage.modversion
}
Add-Type -AssemblyName System.Drawing

function Get-TextHash([string]$Path) {
    # The same hash as render-diagrams.ps1 and .githooks/doccheck.py: UTF-8 without a BOM, CRLF turned into LF.
    $bytes = [IO.File]::ReadAllBytes($Path)
    $text = (New-Object System.Text.UTF8Encoding $false).GetString($bytes)
    if ($text.Length -gt 0 -and $text[0] -eq [char]0xFEFF) { $text = $text.Substring(1) }
    $text = $text.Replace("`r`n", "`n")
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = $sha.ComputeHash((New-Object System.Text.UTF8Encoding $false).GetBytes($text)) } finally { $sha.Dispose() }
    return (($hash | ForEach-Object { $_.ToString('x2') }) -join '')
}

function Get-Key([string[]]$Paths) {
    # SHA-256 of the inputs' hex digests, each followed by LF (doccheck.render_key, doccheck.card_key).
    $lines = ($Paths | ForEach-Object { (Get-TextHash $_) + "`n" }) -join ''
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = $sha.ComputeHash([Text.Encoding]::ASCII.GetBytes($lines)) } finally { $sha.Dispose() }
    return (($hash | ForEach-Object { $_.ToString('x2') }) -join '')
}

function Read-Rows([string]$Path) {
    $rows = @{}
    if (Test-Path -LiteralPath $Path) {
        foreach ($line in [IO.File]::ReadAllLines($Path)) {
            if (-not $line.Trim() -or $line.TrimStart().StartsWith('#')) { continue }
            $cols = $line.Split("`t")
            $rows[$cols[0]] = $cols
        }
    }
    return $rows
}

function Get-CardText([string]$Path) {
    foreach ($line in [IO.File]::ReadAllLines($Path, [Text.Encoding]::UTF8)) {
        if ($line -match '^\s*%%\s*card:\s*(.+)$') {
            $parts = @($Matches[1].Split('|') | ForEach-Object { $_.Trim() })
            if ($parts.Count -eq 4 -and -not ($parts | Where-Object { -not $_ })) { return $parts }
            throw "make-cards: $(Split-Path $Path -Leaf): the card line needs four parts: EN title | ZH title | EN caption | ZH caption"
        }
    }
    return $null
}

function New-Brush([int]$a, [int]$r, [int]$g, [int]$b) { New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb($a, $r, $g, $b)) }
function New-Font([string]$family, [float]$px, [string]$style = 'Regular') {
    New-Object System.Drawing.Font $family, $px, ([System.Drawing.FontStyle]::$style), ([System.Drawing.GraphicsUnit]::Pixel)
}

function New-RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$rad) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x, $y, $rad * 2, $rad * 2, 180, 90)
    $p.AddArc($x + $w - $rad * 2, $y, $rad * 2, $rad * 2, 270, 90)
    $p.AddArc($x + $w - $rad * 2, $y + $h - $rad * 2, $rad * 2, $rad * 2, 0, 90)
    $p.AddArc($x, $y + $h - $rad * 2, $rad * 2, $rad * 2, 90, 90)
    $p.CloseFigure()
    return $p
}

# Draws one card; $Plain 0 = gradient and sonar rings, 1 = gradient only, 2 = a flat background (smallest file).
function Save-Card([string]$Out, [string[]]$T, [System.Drawing.Image]$Diagram, [System.Drawing.Color]$PanelColor, [int]$Plain) {
    $bmp = New-Object System.Drawing.Bitmap $W, $H
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = 'AntiAlias'
        $g.TextRenderingHint = 'AntiAliasGridFit'
        $g.InterpolationMode = 'HighQualityBicubic'
        $g.PixelOffsetMode = 'HighQuality'
        $rect = New-Object System.Drawing.Rectangle 0, 0, $W, $H
        if ($Plain -ge 2) {
            $g.Clear([System.Drawing.Color]::FromArgb(255, 9, 30, 46))
        } else {
            $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(255, 6, 16, 28)), ([System.Drawing.Color]::FromArgb(255, 14, 52, 74)), 35.0
            $g.FillRectangle($bg, $rect)
        }
        if ($Plain -eq 0) {
            $cx = 1700; $cy = 140
            for ($r = 80; $r -le 680; $r += 90) {
                $alpha = [int](60 - $r / 14)
                if ($alpha -lt 10) { $alpha = 10 }
                $g.DrawEllipse((New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb($alpha, 90, 220, 200)), 2), $cx - $r, $cy - $r, 2 * $r, 2 * $r)
            }
        }
        $white = New-Brush 255 240 247 250
        $soft = New-Brush 255 160 205 215
        $accent = New-Brush 255 110 230 200
        $wide = ($Diagram.Width / [double]$Diagram.Height) -ge 1.25
        $chipFont = New-Font 'Segoe UI Semibold' 22
        $chipZh = New-Font 'Microsoft JhengHei UI' 22 'Bold'
        $small = New-Font 'Segoe UI' 20
        $smallZh = New-Font 'Microsoft JhengHei UI' 20
        $fmt = New-Object System.Drawing.StringFormat
        $fmt.Trimming = 'EllipsisWord'
        if ($wide) {
            # A slim band across the top (both titles on one line, one line per caption), the diagram below as large as
            # the card allows: its text must stay readable in Steam's gallery.
            $title = New-Font 'Segoe UI Semibold' 46
            $zhTitle = New-Font 'Microsoft JhengHei UI' 34 'Bold'
            $cap = New-Font 'Segoe UI' 24
            $zhCap = New-Font 'Microsoft JhengHei UI' 24
            $g.FillRectangle($accent, 40, 24, 8, 126)
            $g.DrawString($T[0], $title, $white, (New-Object System.Drawing.RectangleF 60, 14, 1500, 62), $fmt)
            $tw = [Math]::Min(1100.0, [double]$g.MeasureString($T[0], $title).Width)
            $g.DrawString($T[1], $zhTitle, $accent, (New-Object System.Drawing.RectangleF (60 + $tw + 18), 24, (1560 - $tw), 50), $fmt)
            $g.DrawString($T[2], $cap, $soft, (New-Object System.Drawing.RectangleF 62, 84, 1800, 34), $fmt)
            $g.DrawString($T[3], $zhCap, $soft, (New-Object System.Drawing.RectangleF 62, 116, 1800, 36), $fmt)
            $panel = New-Object System.Drawing.RectangleF 40, 162, 1840, 870
            $chipX = 1880; $chipY = 22; $footY = 1042; $footX = 44; $footW = 1830
        } else {
            # Text in a column on the left, the diagram on the right.
            $title = New-Font 'Segoe UI Semibold' 50
            $zhTitle = New-Font 'Microsoft JhengHei UI' 36 'Bold'
            $cap = New-Font 'Segoe UI' 26
            $zhCap = New-Font 'Microsoft JhengHei UI' 26
            $colW = 600
            $y = 150
            $g.FillRectangle($accent, 64, $y + 8, 8, 120)
            foreach ($item in @(@($T[0], $title, $white, 4), @($T[1], $zhTitle, $accent, 28), @($T[2], $cap, $soft, 14), @($T[3], $zhCap, $soft, 0))) {
                $sz = $g.MeasureString($item[0], $item[1], $colW)
                $hgt = [Math]::Min([double]$sz.Height, 330)
                $g.DrawString($item[0], $item[1], $item[2], (New-Object System.Drawing.RectangleF 88, $y, $colW, $hgt), $fmt)
                $y += $hgt + $item[3]
            }
            $panel = New-Object System.Drawing.RectangleF 730, 48, 1134, 984
            $chipX = 88 + 330; $chipY = 64; $footY = 940; $footX = 88; $footW = 600
        }
        # The "Diagram" mark (Constitution Art. 24: a drawing of the code, never a screenshot).
        $label = 'DIAGRAM'; $labelZh = '示意圖'
        $lw = $g.MeasureString($label, $chipFont).Width; $zw = $g.MeasureString($labelZh, $chipZh).Width
        $cw = [int]($lw + $zw + 34)
        $cx0 = if ($wide) { $chipX - $cw } else { 88 }
        $chip = New-RoundRect $cx0 $chipY $cw 44 20
        $g.FillPath((New-Brush 150 10 40 58), $chip)
        $g.DrawPath((New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(200, 90, 220, 200)), 1.5), $chip)
        $g.DrawString($label, $chipFont, $white, $cx0 + 14, $chipY + 8)
        $g.DrawString($labelZh, $chipZh, $accent, $cx0 + 18 + $lw, $chipY + 8)
        # The diagram on its own light panel, scaled to fit, never enlarged.
        $pp = New-RoundRect $panel.X $panel.Y $panel.Width $panel.Height 18
        $g.FillPath((New-Object System.Drawing.SolidBrush $PanelColor), $pp)
        $pad = if ($wide) { 12 } else { 22 }
        $k = [Math]::Min(1.0, [Math]::Min(($panel.Width - 2 * $pad) / $Diagram.Width, ($panel.Height - 2 * $pad) / $Diagram.Height))
        $dw = $Diagram.Width * $k; $dh = $Diagram.Height * $k
        # TileFlipXY keeps the bicubic filter from blending the image's edge with transparency (a faint frame otherwise).
        $ia = New-Object System.Drawing.Imaging.ImageAttributes
        $ia.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
        $dest = New-Object System.Drawing.Rectangle ([int]($panel.X + ($panel.Width - $dw) / 2)), ([int]($panel.Y + ($panel.Height - $dh) / 2)), ([int]$dw), ([int]$dh)
        $g.DrawImage($Diagram, $dest, 0, 0, $Diagram.Width, $Diagram.Height, [System.Drawing.GraphicsUnit]::Pixel, $ia)
        $ia.Dispose()
        $foot = "Crew Work Priorities v$Version  ·  a diagram of the code, not a screenshot"
        $footZh = "依這一版程式碼繪製的示意圖，不是遊戲截圖"
        if ($wide) {
            $g.DrawString("$foot  ·  ", $small, $soft, $footX, $footY)
            $fw = $g.MeasureString("$foot  ·  ", $small).Width
            $g.DrawString($footZh, $smallZh, $soft, $footX + $fw, $footY)
        } else {
            $g.DrawString($foot, $small, $soft, (New-Object System.Drawing.RectangleF $footX, $footY, $footW, 60))
            $g.DrawString($footZh, $smallZh, $soft, (New-Object System.Drawing.RectangleF $footX, ($footY + 62), $footW, 60))
        }
        $bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
        return [double]$k
    } finally {
        $g.Dispose(); $bmp.Dispose()
    }
}

$diagrams = Read-Rows $Manifest
$wanted = @($Only | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() -replace '\.(mmd|png)$', '' } | Where-Object { $_ })
foreach ($n in $wanted) { if (-not $diagrams.ContainsKey($n)) { throw "make-cards: $n is not in docs/images/diagrams.tsv (run tools/render-diagrams.ps1 -Only $n)" } }
if ($wanted.Count -eq 0) { $wanted = @($diagrams.Keys | Sort-Object) }
New-Item -ItemType Directory -Force $Cards | Out-Null
$old = Read-Rows $CardManifest
$rows = @{}
foreach ($k in $old.Keys) {
    if ((Test-Path -LiteralPath (Join-Path $Cards "$k.png")) -and $diagrams.ContainsKey($k)) { $rows[$k] = ($old[$k] -join "`t") }
}
$ThemePath = Join-Path $PSScriptRoot 'diagrams\theme.json'
$Renderer = Join-Path $PSScriptRoot 'render-diagrams.ps1'
$theme = Get-Content -LiteralPath $ThemePath -Raw -Encoding UTF8 | ConvertFrom-Json
$panelColor = [System.Drawing.ColorTranslator]::FromHtml($theme.themeVariables.background)
$fontPx = [double](($theme.themeVariables.fontSize) -replace '[^0-9.]', '')
if (-not $fontPx) { $fontPx = 16.0 }
$MinTextPx = 12
$made = 0; $skipped = 0; $failed = 0
foreach ($name in $wanted) {
    $mmd = Join-Path $Src "$name.mmd"
    $png = Join-Path $Img "$name.png"
    if (-not (Test-Path -LiteralPath $mmd) -or -not (Test-Path -LiteralPath $png)) { "card: $name skipped: docs/diagrams/$name.mmd or docs/images/$name.png is missing"; $skipped++; continue }
    if ($diagrams[$name][1] -ne (Get-Key @($mmd, $ThemePath, $Renderer))) { "card: $name skipped: the source, the theme or the renderer changed since its PNG was rendered (run tools/render-diagrams.ps1 -Only $name)"; $skipped++; continue }
    $sha = Get-Key @($mmd, $ThemePath, $Renderer, $PSCommandPath)
    $scale = 0.0
    if ($diagrams[$name].Count -ge 5) { [void][double]::TryParse($diagrams[$name][4], [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$scale) }
    $text = Get-CardText $mmd
    if (-not $text) { "card: $name skipped: no '%% card: EN title | ZH title | EN caption | ZH caption' line in its source"; $skipped++; continue }
    $out = Join-Path $Cards "$name.png"
    $diagram = [System.Drawing.Image]::FromFile($png)
    try {
        $plain = 0
        $k = Save-Card $out $text $diagram $panelColor $plain
        while ((Get-Item -LiteralPath $out).Length -gt $MaxBytes -and $plain -lt 2) {
            $plain++
            $k = Save-Card $out $text $diagram $panelColor $plain
        }
    } finally { $diagram.Dispose() }
    $bytes = (Get-Item -LiteralPath $out).Length
    $note = @('', ' (no sonar rings, to stay under 1 MiB)', ' (flat background, to stay under 1 MiB)')[$plain]
    if ($scale -gt 0) {
        # The theme's text size times the PNG's Mermaid scale times the card's shrink: the text's height on the card.
        $textPx = $fontPx * $scale * $k
        $note += " text $($textPx.ToString('0.0', [Globalization.CultureInfo]::InvariantCulture)) px"
        if ($textPx -lt $MinTextPx) { $note += " (below $MinTextPx px: too small to read in Steam's gallery; split the diagram or lay it out wider)" }
    } elseif ($k -lt 0.35) { $note += " (the diagram is shown at $([int]($k * 100))%: its text may be too small to read; split it or use flowchart LR)" }
    if ($bytes -gt $MaxBytes) { $note += ' OVER 1 MiB'; $failed++ }
    $rows[$name] = "$name`t$sha`t$bytes`t${W}x${H}"
    "card: docs/images/cards/$name.png $([int]($bytes / 1KB)) KB$note"
    $made++
}
$lines = @('# docs/images/cards/cards.tsv: written by tools/make-cards.ps1, checked by the pre-commit hook (DIAGRAMS).',
    '# name<TAB>card key (sha256 over the hashes of the source, theme.json, render-diagrams.ps1, make-cards.ps1)',
    '#   <TAB>bytes of docs/images/cards/<name>.png<TAB>width x height')
$lines += @($rows.Keys | Sort-Object | ForEach-Object { $rows[$_] })
[IO.File]::WriteAllText($CardManifest, (($lines -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding $false))
"cards: made=$made skipped=$skipped over1MiB=$failed version=$Version manifest=docs/images/cards/cards.tsv rows=$($rows.Count)"
if ($failed) { exit 1 }
