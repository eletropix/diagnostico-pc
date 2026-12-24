# Compila "Diagnostico PC.exe" no Windows.
# Usa o compilador C# (Roslyn) que vem com o .NET SDK e as bibliotecas do .NET Framework 4.x do próprio Windows.
#   powershell -ExecutionPolicy Bypass -File build.ps1            -> out\Diagnostico PC.exe
#   powershell -ExecutionPolicy Bypass -File build.ps1 -Out x.exe -> compila para outro sítio
# O motor nativo (out\pixcore.dll) é compilado a partir de native\ (ver native\build.sh); fica guardado em out\.
# Desenvolvido por eletropix.pt
#   -Shot  compila sem pedido de administrador (só para gerar imagens de verificação com --shot)
param([string]$Out = 'out\Diagnostico PC.exe', [switch]$Shot)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $sdk = Get-ChildItem "$env:ProgramFiles\dotnet\sdk" -Directory | Sort-Object { [version]($_.Name -replace '-.*$', '') } -Descending |
        Where-Object { Test-Path (Join-Path $_.FullName 'Roslyn\bincore\csc.dll') } | Select-Object -First 1
    if (-not $sdk) { throw 'Falta o .NET SDK (https://dot.net): é dele que vem o compilador C#.' }
    $csc = Join-Path $sdk.FullName 'Roslyn\bincore\csc.dll'
    $fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    if (-not (Test-Path 'out\pixcore.dll')) { throw 'Falta out\pixcore.dll (motor nativo).' }
    if (-not (Test-Path 'app.ico')) { & .\icon.ps1 }

    $man = 'app.manifest'
    if ($Shot) { $man = Join-Path $env:TEMP 'hardtest-shot.manifest'; (Get-Content -Raw -Encoding UTF8 app.manifest) -replace 'requireAdministrator', 'asInvoker' | Set-Content -Encoding UTF8 $man }
    $refs = 'mscorlib', 'System', 'System.Core', 'System.Drawing', 'System.Windows.Forms', 'System.Management', 'System.Xml', 'System.Web.Extensions', 'System.Security', 'System.IO.Compression', 'System.IO.Compression.FileSystem' |
        ForEach-Object { "-r:$fw\$_.dll" }
    # vetores SIMD (modo Linpack)
    $refs += '-r:libs\System.Numerics.Vectors.dll', '-r:libs\System.Runtime.CompilerServices.Unsafe.dll'
    $res = @('-resource:out\pixcore.dll,pixcore.dll', '-resource:logo-eletropix.png,logo-eletropix.png', '-resource:tools\smartctl.exe,smartctl.exe')
    Get-ChildItem libs\*.dll | ForEach-Object { $res += "-resource:$($_.FullName),$($_.Name)" }
    $full = if ([IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path $PWD $Out }
    New-Item -ItemType Directory -Force (Split-Path -Parent $full) | Out-Null

    & dotnet $csc -nologo -noconfig -nostdlib -langversion:7.3 -unsafe -optimize+ -platform:x64 -target:winexe `
        -codepage:65001 "-win32manifest:$man" -win32icon:app.ico -nowarn:169,649,414,219,1701,1702 `
        $refs -r:libs\LibreHardwareMonitorLib.dll $res "-out:$Out" (Get-ChildItem src\*.cs | ForEach-Object FullName)
    if ($LASTEXITCODE -ne 0) { throw "Compilação falhou ($LASTEXITCODE)" }
    Write-Host "OK: $Out" -ForegroundColor Green
} finally { Pop-Location }

