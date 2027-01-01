# Render the bilingual Workshop reference table from the integration manifests.
# Windows PowerShell 5.1 or PowerShell 7 on Windows, System.Drawing.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot
$mod = Join-Path $root 'CrewWorkPriorities'
$version = ([xml](Get-Content "$mod/filelist.xml" -Encoding UTF8 -Raw)).contentpackage.modversion
$names = @{}
foreach ($file in Get-ChildItem "$mod/Integrations/*/integration.xml") {
    $row = ([xml](Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8)).DocumentElement
    if ($row.gives) { $names[$row.key] = $row.name }
}
$bmp = [Drawing.Bitmap]::new(1200, 1780)
$canvas = [Drawing.Graphics]::FromImage($bmp)
$canvas.SmoothingMode = 'AntiAlias'
$canvas.TextRenderingHint = 'AntiAliasGridFit'
$ink = '#F2F8FB'
$mint = '#68EAC9'
$soft = '#B6CEDD'
$amber = '#FFCE84'
function Get-Ink([string]$hex) { [Drawing.ColorTranslator]::FromHtml($hex) }
function Draw-Bar($x, $y, $width, $height, $color) {
    $brush = [Drawing.SolidBrush]::new((Get-Ink $color))
    try { $canvas.FillRectangle($brush,$x,$y,$width,$height) } finally { $brush.Dispose() }
}
function Draw-Text($x,$y,$label,$size,$color,$maxWidth,[bool]$bold=$false) {
    $family = if ($label -match '[\u3400-\u9fff]') { 'Microsoft JhengHei' } else { 'Segoe UI' }
    $style = if ($bold) { 'Bold' } else { 'Regular' }
    $brush = [Drawing.SolidBrush]::new((Get-Ink $color))
    $face = [Drawing.Font]::new($family,$size,$style,'Pixel')
    try {
        $width = $canvas.MeasureString($label,$face).Width
        if ($width -gt $maxWidth) { throw "Text exceeds column ($width px) $label" }
        $canvas.DrawString($label,$face,$brush,[single]$x,[single]$y)
    } finally { $face.Dispose(); $brush.Dispose() }
}
function Draw-Group($y,$num,$en,$zh) {
    Draw-Bar 42 $y 1116 60 '#143444'
    Draw-Bar 42 $y 6 60 $mint
    Draw-Text 65 ($y+9) $num 29 $mint 76 $true
    Draw-Text 146 ($y+8) $en 30 $ink 446 $true
    Draw-Text 608 ($y+7) $zh 30 $mint 520 $true
}
function Draw-Entry($y,$key,$en,$zh,$color=$ink) {
    if (-not $names.ContainsKey($key)) { throw "Missing integration $key" }
    $name = $names[$key]
    $names.Remove($key)
    if ($key -eq 'neurotrauma') { $name += ' CS' }
    if ($key -eq 'homeandharbor') { $name = 'Home & Harbor (DLC)' }
    if ($key -eq 'deepseawarfare') { $name = 'Deep Sea Warfare' }
    Draw-Text 61 ($y+22) $name 30 $ink 531 $true
    Draw-Text 608 ($y+4) $en 28 $color 550
    Draw-Text 608 ($y+40) $zh 27 $(if ($color -eq $ink) { $soft } else { $color }) 550
    Draw-Bar 54 ($y+84) 1092 1 '#234454'
}
try {
    $canvas.Clear((Get-Ink '#091B29'))
    $ring = [Drawing.Pen]::new((Get-Ink '#1C4655'),2)
    try {
        foreach ($r in 38,74,110,146,182) { $canvas.DrawEllipse($ring,(1050-$r),(79-$r),2*$r,2*$r) }
        $canvas.DrawLine($ring,850,79,1200,79)
        $canvas.DrawLine($ring,1050,0,1050,202)
        $ring.Color = Get-Ink $mint
        $ring.Width = 4
        $canvas.DrawLine($ring,1050,79,1147,17)
        $canvas.DrawEllipse($ring,1105,33,10,10)
    } finally { $ring.Dispose() }
    Draw-Bar 0 0 1200 6 $mint
    Draw-Text 51 30 "CREW WORK PRIORITIES     /     v$version" 25 $mint 840 $true
    Draw-Text 48 67 'Supported mods' 58 $ink 560 $true
    Draw-Text 575 79 '模組支援範圍' 43 $ink 340 $true
    Draw-Text 54 149 'Optional integrations' 28 $soft 355
    Draw-Text 366 149 '依啟用的模組套用下列功能' 27 $soft 570
    Draw-Group 212 '01' 'Medical care' '救治與手術'
    Draw-Entry 272 'neurotrauma' 'Surgery, blood types and organs' '手術流程、血型與器官判斷'
    Draw-Entry 358 'ntrecords' 'Blood typing with donor cards' '驗血時配合製作捐血卡'
    Draw-Entry 444 'ntmissions' 'Treat complications in transit' '運送任務途中處理併發症'
    Draw-Entry 530 'ntgenes' 'Recognize genetic traits' '避免把基因效果當成疾病'
    Draw-Group 630 '02' 'Treatment rules' '病症與用藥辨識'
    Draw-Entry 690 'ekmods' 'Skip hidden markers and laser care' '略過內部標記，不用雷射槍自動止血'
    Draw-Entry 776 'improvedhusks' 'Toxin and parasite warnings' '黑毒、寄生與變異提示'
    Draw-Entry 862 'barotraumatic' 'Parasites and temporary effects' '區分寄生蟲與短暫效果'
    Draw-Entry 948 'deepseawarfare' 'Filter unsuitable treatments' '排除不適合急救的物品'
    Draw-Entry 1034 'artifactsandruins' 'Keep crafting serums out of care' '辨識製作用血清，避免誤用'
    Draw-Group 1134 '03' 'Gear and sonar' '裝備與聲納'
    Draw-Entry 1194 'enhancedarmaments' 'Weapons, armor, ammo and care' '武器、護甲、彈藥與醫療判斷'
    Draw-Entry 1280 'haloweapons' 'Gear roles and self-use foam' '裝備用途辨識，止血泡沫限自用'
    Draw-Entry 1366 'realsonar' 'Distinguish pings from blasts' '辨識聲納脈衝，減少爆炸誤報'
    Draw-Group 1466 '04' 'Stations and crew' '母港與人員調度'
    Draw-Entry 1526 'homeandharbor' 'Station upkeep and supplies' '母港維護與物資調度'
    Draw-Entry 1612 'crewinitiative' 'Read reservations via API v1 only' '僅讀取人員預留，仍可能搶單' $amber
    if ($names.Count) { throw "Unlisted integrations $($names.Keys)" }
    Draw-Text 49 1716 'F3   /   cwp_mods' 30 $mint 352 $true
    Draw-Text 438 1717 'Review changes after updates' 27 $soft 430
    Draw-Text 879 1715 '查看更新影響' 28 $ink 268 $true
    $out = Join-Path $root 'workshop/mod-support.png'
    $bmp.Save($out,[Drawing.Imaging.ImageFormat]::Png)
    if ((Get-Item $out).Length -gt 1MB) { throw 'Image exceeds 1 MiB' }
    "Workshop integration table v$version, $((Get-Item $out).Length) bytes"
} finally { $canvas.Dispose(); $bmp.Dispose() }
