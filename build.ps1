$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot

# Use the compiler and WinRT metadata installed with Windows; no external packages are needed.
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$meta = "$env:windir\System32\WinMetadata"
$refs = @(
    'System.Runtime',
    'System.Runtime.InteropServices.WindowsRuntime',
    'System.Runtime.WindowsRuntime',
    'System.Threading.Tasks',
    'System.Collections'
) | ForEach-Object { "/reference:$fx\$_.dll" }
$refs += @('Foundation', 'Media', 'Storage') | ForEach-Object { "/reference:$meta\Windows.$_.winmd" }

$flags = @('/nologo', '/langversion:5', '/optimize+', '/platform:x64', '/codepage:65001', '/warnaserror+') + $refs
$files = @(Get-ChildItem -File -Filter '*.cs' | ForEach-Object { $_.FullName })
New-Item -ItemType Directory -Force -Path bin | Out-Null

& "$fx\csc.exe" @flags /target:winexe /win32icon:EyeRest.ico /win32manifest:app.manifest /out:bin\EyeRest.exe @files
if ($LASTEXITCODE) { throw 'Build failed' }
Write-Host 'Built bin\EyeRest.exe'
