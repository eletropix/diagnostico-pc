# Gera app.ico com as cores EletroPix: fundo escuro, linha de pulso amarela e LED vermelho.
# Desenvolvido por eletropix.pt
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
function New-Frame([int]$s) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = 'AntiAlias'
    $k = $s / 256.0
    $r = 56 * $k; $m = 8 * $k; $w = $s - 2 * $m
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddArc($m, $m, $r, $r, 180, 90); $p.AddArc($m + $w - $r, $m, $r, $r, 270, 90)
    $p.AddArc($m + $w - $r, $m + $w - $r, $r, $r, 0, 90); $p.AddArc($m, $m + $w - $r, $r, $r, 90, 90); $p.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(11, 17, 23))), $p)
    $g.DrawPath((New-Object Drawing.Pen ([Drawing.Color]::FromArgb(44, 50, 56)), ([Math]::Max(1, 6 * $k))), $p)
    $pen = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(245, 192, 46)), ([Math]::Max(1.6, 20 * $k))
    $pen.LineJoin = 'Round'; $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $pts = @(@(46, 140), @(86, 140), @(112, 78), @(146, 196), @(172, 140), @(206, 140)) | ForEach-Object { New-Object Drawing.PointF ($_[0] * $k), ($_[1] * $k) }
    $g.DrawLines($pen, [Drawing.PointF[]]$pts)
    if ($s -ge 32) {
        $g.FillEllipse((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(80, 255, 36, 20))), 184 * $k, 40 * $k, 40 * $k, 40 * $k)
        $g.FillEllipse((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 36, 20))), 192 * $k, 48 * $k, 24 * $k, 24 * $k)
    }
    $g.Dispose()
    $ms = New-Object IO.MemoryStream; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
    return , $ms.ToArray()
}
$sizes = 16, 24, 32, 48, 64, 256
$frames = $sizes | ForEach-Object { , (New-Frame $_) }
$out = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $out
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $d = $frames[$i]
    $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$d.Length); $bw.Write([uint32]$off); $off += $d.Length
}
foreach ($d in $frames) { $bw.Write([byte[]]$d) }
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'app.ico'), $out.ToArray())
Write-Host 'OK: app.ico'
