param([string[]]$Only = @(), [string]$Mmdc = "", [string]$Browser = "")
# Renders the Workshop and README diagrams: every docs\diagrams\<name>.mmd (Mermaid) to docs\images\<name>.png with the
# one shared theme tools\diagrams\theme.json (a light background baked in, so a PNG reads the same on a white page and on
# Steam's dark one), then writes the manifest docs\images\diagrams.tsv: name, the render key, PNG bytes, PNG size, scale.
# The pre-commit hook's DIAGRAMS check compares that manifest with the sources and the PNGs; it never renders.
#
#   powershell.exe -NoProfile -File tools\render-diagrams.ps1                 every source
#   powershell.exe -NoProfile -File tools\render-diagrams.ps1 -Only a,b       only docs\diagrams\a.mmd and b.mmd
#
# Mermaid CLI (mmdc, v11): -Mmdc <path or command>, else $env:CWP_MMDC, else 'npx -y @mermaid-js/mermaid-cli@11'
# (needs Node.js and the network once). The browser: -Browser <exe>, else $env:CWP_BROWSER, else the installed Edge or
# Chrome found in the usual places; its path goes into a temporary copy of tools\diagrams\puppeteer.json, never into
# the repository. Windows PowerShell 5.1 or later. Each PNG is rendered about 1600-2400 px wide and at most 1 MiB.
#
# The render key covers everything the picture is made from: the SHA-256 of each input's text (UTF-8 without a BOM, CRLF
# turned into LF, so it is the same in a Windows checkout and in git's blob), in this order: the .mmd source,
# tools\diagrams\theme.json and this script; the key is the SHA-256 of those three hex digests, each followed by LF
# (.githooks/doccheck.py computes it the same way). A changed source, theme or renderer must be rendered again and its PNG
# and the manifest committed with it. The scale column is Mermaid's -s for the PNG: tools\make-cards.ps1 reads it to
# tell how large the diagram's text ends up on a card.
$ErrorActionPreference = 'Stop'
$Repo = Split-Path $PSScriptRoot
$Src = Join-Path $Repo 'docs\diagrams'
$Img = Join-Path $Repo 'docs\images'
$Manifest = Join-Path $Img 'diagrams.tsv'
$Theme = Join-Path $PSScriptRoot 'diagrams\theme.json'
$PpBase = Join-Path $PSScriptRoot 'diagrams\puppeteer.json'
$MaxBytes = 1024 * 1024
$MinWidth = 1600; $MaxWidth = 2400; $AimWidth = 2000

function Get-TextHash([string]$Path) {
    $bytes = [IO.File]::ReadAllBytes($Path)
    $text = (New-Object System.Text.UTF8Encoding $false).GetString($bytes)
    if ($text.Length -gt 0 -and $text[0] -eq [char]0xFEFF) { $text = $text.Substring(1) }
    $text = $text.Replace("`r`n", "`n")
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = $sha.ComputeHash((New-Object System.Text.UTF8Encoding $false).GetBytes($text)) } finally { $sha.Dispose() }
    return (($hash | ForEach-Object { $_.ToString('x2') }) -join '')
}

function Get-RenderKey([string]$Source) {
    # SHA-256 of the inputs' hex digests, each followed by LF: the source, the theme, this script (doccheck.render_key).
    $lines = (@($Source, $Theme, $PSCommandPath) | ForEach-Object { (Get-TextHash $_) + "`n" }) -join ''
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = $sha.ComputeHash([Text.Encoding]::ASCII.GetBytes($lines)) } finally { $sha.Dispose() }
    return (($hash | ForEach-Object { $_.ToString('x2') }) -join '')
}

function Get-PngSize([string]$Path) {
    # Width and height from the PNG's IHDR chunk (bytes 16-23, big-endian).
    $fs = [IO.File]::OpenRead($Path)
    try {
        $b = New-Object byte[] 24
        if ($fs.Read($b, 0, 24) -lt 24) { return $null }
    } finally { $fs.Dispose() }
    if ($b[0] -ne 0x89 -or $b[1] -ne 0x50 -or $b[2] -ne 0x4E -or $b[3] -ne 0x47) { return $null }
    $w = ([int]$b[16] -shl 24) -bor ([int]$b[17] -shl 16) -bor ([int]$b[18] -shl 8) -bor [int]$b[19]
    $h = ([int]$b[20] -shl 24) -bor ([int]$b[21] -shl 16) -bor ([int]$b[22] -shl 8) -bor [int]$b[23]
    return @($w, $h)
}

# ---- the Mermaid CLI ----
if (-not $Mmdc) { $Mmdc = $env:CWP_MMDC }
if (-not $Mmdc) { $Mmdc = 'npx -y @mermaid-js/mermaid-cli@11' }
$MmdcExe = $null; $MmdcPre = @()
if (Test-Path -LiteralPath $Mmdc -PathType Leaf) {
    $MmdcExe = (Resolve-Path -LiteralPath $Mmdc).Path
    # node_modules\.bin\mmdc is a sh shim; Windows runs its mmdc.cmd sibling.
    if (-not [IO.Path]::GetExtension($MmdcExe) -and (Test-Path -LiteralPath "$MmdcExe.cmd")) { $MmdcExe = "$MmdcExe.cmd" }
} else {
    $parts = @($Mmdc -split '\s+' | Where-Object { $_ })
    $MmdcExe = $parts[0]
    if ($parts.Count -gt 1) { $MmdcPre = $parts[1..($parts.Count - 1)] }
    if (-not (Get-Command $MmdcExe -ErrorAction SilentlyContinue)) {
        throw "render-diagrams: '$MmdcExe' not found: install Node.js, or pass -Mmdc <path to mmdc> (or set CWP_MMDC)"
    }
    # npx installs mermaid-cli with puppeteer; the browser below is the installed one, so puppeteer's download is skipped.
    if ($MmdcExe -match '^npx(\.cmd)?$') { $env:PUPPETEER_SKIP_DOWNLOAD = 'true' }
}

# ---- the browser ----
if (-not $Browser) { $Browser = $env:CWP_BROWSER }
if (-not $Browser) {
    $pf86 = [Environment]::GetEnvironmentVariable('ProgramFiles(x86)')
    $candidates = @(
        (Join-Path "$pf86" 'Microsoft\Edge\Application\msedge.exe'),
        (Join-Path "$env:ProgramFiles" 'Microsoft\Edge\Application\msedge.exe'),
        (Join-Path "$env:ProgramFiles" 'Google\Chrome\Application\chrome.exe'),
        (Join-Path "$pf86" 'Google\Chrome\Application\chrome.exe'),
        (Join-Path "$env:LOCALAPPDATA" 'Google\Chrome\Application\chrome.exe')
    )
    $Browser = $candidates | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) } | Select-Object -First 1
}
$pp = Get-Content -LiteralPath $PpBase -Raw -Encoding UTF8 | ConvertFrom-Json
if ($Browser) {
    $pp | Add-Member -NotePropertyName executablePath -NotePropertyValue ($Browser -replace '\\', '/') -Force
} else {
    Write-Warning 'render-diagrams: no Edge or Chrome found (set -Browser or CWP_BROWSER); puppeteer uses its own browser if it has one'
}
$PpFile = Join-Path ([IO.Path]::GetTempPath()) ("cwp-puppeteer-" + [Guid]::NewGuid().ToString('N') + '.json')
[IO.File]::WriteAllText($PpFile, ($pp | ConvertTo-Json -Depth 5), (New-Object System.Text.UTF8Encoding $false))

$Background = (Get-Content -LiteralPath $Theme -Raw -Encoding UTF8 | ConvertFrom-Json).themeVariables.background
if (-not $Background) { $Background = 'white' }

function Invoke-Mmdc([string]$In, [string]$Out, [double]$Scale) {
    $s = $Scale.ToString('0.###', [Globalization.CultureInfo]::InvariantCulture)
    $mmArgs = @($MmdcPre) + @('-p', $PpFile, '-c', $Theme, '-i', $In, '-o', $Out, '-s', $s, '-b', $Background, '-q')
    # Windows PowerShell 5.1 turns a native command's stderr into errors; the exit code decides here, not stderr.
    $ErrorActionPreference = 'Continue'
    $said = & $MmdcExe @mmArgs 2>&1
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $Out)) {
        throw "render-diagrams: mmdc failed on $(Split-Path $In -Leaf) (exit $LASTEXITCODE): $(($said | Out-String).Trim())"
    }
}

# ---- what to render ----
$sources = @(Get-ChildItem -LiteralPath $Src -Filter '*.mmd' -File -ErrorAction SilentlyContinue | Sort-Object Name)
$names = @($sources | ForEach-Object { $_.BaseName })
$wanted = @($Only | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() -replace '\.mmd$', '' } | Where-Object { $_ })
foreach ($n in $wanted) { if ($names -notcontains $n) { throw "render-diagrams: docs\diagrams\$n.mmd does not exist" } }
if ($wanted.Count -eq 0) { $wanted = $names }

# Rows of the diagrams not rendered this time are kept as they were (their key still says what their PNG was made from).
$old = @{}
if (Test-Path -LiteralPath $Manifest) {
    foreach ($line in [IO.File]::ReadAllLines($Manifest)) {
        if (-not $line.Trim() -or $line.TrimStart().StartsWith('#')) { continue }
        $cols = $line.Split("`t")
        $old[$cols[0]] = $line
    }
}
New-Item -ItemType Directory -Force $Img | Out-Null

$rows = @{}
$failed = 0
try {
    foreach ($src in $sources) {
        $name = $src.BaseName
        if ($wanted -notcontains $name) {
            if ($old.ContainsKey($name)) { $rows[$name] = $old[$name] }
            else { Write-Warning "render-diagrams: $name has no manifest row; render it (-Only $name)" }
            continue
        }
        $png = Join-Path $Img "$name.png"
        $scale = 2.0
        Invoke-Mmdc $src.FullName $png $scale
        $size = Get-PngSize $png
        if ($size[0] -lt $MinWidth -or $size[0] -gt $MaxWidth) {
            # Mermaid's PNG width is the diagram's width times the scale: one more pass at the scale that gives ~2000 px.
            $scale = [Math]::Round([Math]::Max(0.5, [Math]::Min(8.0, $scale * $AimWidth / [double]$size[0])), 3)
            Invoke-Mmdc $src.FullName $png $scale
            $size = Get-PngSize $png
        }
        while ((Get-Item -LiteralPath $png).Length -gt $MaxBytes -and $scale -gt 0.6) {
            $scale = [Math]::Round($scale * 0.85, 3)
            Invoke-Mmdc $src.FullName $png $scale
            $size = Get-PngSize $png
        }
        $bytes = (Get-Item -LiteralPath $png).Length
        $note = ''
        if ($bytes -gt $MaxBytes) { $note = ' OVER 1 MiB: simplify the diagram'; $failed++ }
        elseif ($size[0] -lt $MinWidth -or $size[0] -gt $MaxWidth) { $note = ' (outside 1600-2400 px wide: a very small or very wide diagram)' }
        if ($size[1] -gt 2 * $size[0]) { $note += ' (more than twice as tall as wide: Steam shows it narrow; consider flowchart LR or a split)' }
        $rows[$name] = "$name`t$(Get-RenderKey $src.FullName)`t$bytes`t$($size[0])x$($size[1])`t$($scale.ToString('0.###', [Globalization.CultureInfo]::InvariantCulture))"
        "render: docs/images/$name.png $($size[0])x$($size[1]) $([int]($bytes / 1KB)) KB scale $scale$note"
    }
} finally {
    Remove-Item -LiteralPath $PpFile -ErrorAction SilentlyContinue
}

$lines = @('# docs/images/diagrams.tsv: written by tools/render-diagrams.ps1, checked by the pre-commit hook (DIAGRAMS).',
    '# name<TAB>render key (sha256 over the hashes of docs/diagrams/<name>.mmd, tools/diagrams/theme.json, tools/render-diagrams.ps1)',
    '#   <TAB>bytes of docs/images/<name>.png<TAB>width x height<TAB>Mermaid scale')
$lines += @($rows.Keys | Sort-Object | ForEach-Object { $rows[$_] })
[IO.File]::WriteAllText($Manifest, (($lines -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding $false))
foreach ($k in $old.Keys) { if ($names -notcontains $k) { "render: dropped the row of $k (docs/diagrams/$k.mmd is gone; delete docs/images/$k.png if nothing uses it)" } }
"render: diagrams=$($sources.Count) rendered=$(@($wanted).Count) manifest=docs/images/diagrams.tsv rows=$($rows.Count) over1MiB=$failed"
if ($failed) { exit 1 }
