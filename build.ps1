# Builds ToolRow.exe with the C# compiler that ships with Windows (.NET Framework 4.8) - no SDK needed.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fw 'csc.exe'
if (-not (Test-Path "$root\src\app.ico")) { & "$root\make-icon.ps1" -Out "$root\src\app.ico" }

# a running ToolRow locks the exe: ask it to quit cleanly (it then frees its reserved screen space)
$running = Get-Process ToolRow -ErrorAction SilentlyContinue
if ($running) {
    Start-Process "$root\ToolRow.exe" -ArgumentList '/exit' -Wait
    $running | Wait-Process -Timeout 8 -ErrorAction SilentlyContinue
    if (Get-Process ToolRow -ErrorAction SilentlyContinue) { throw "ToolRow läuft noch - bitte über das Tray-Menü beenden." }
}

$sources = Get-ChildItem "$root\src\*.cs" | ForEach-Object { $_.FullName }
$refs = 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Web.Extensions.dll',
        'Microsoft.CSharp.dll', 'System.Data.dll', 'System.Xml.dll', 'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll', 'Accessibility.dll',
        'System.Management.dll' |
        ForEach-Object { "/r:$(Join-Path $fw $_)" }

& $csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /warn:3 `
    "/out:$root\ToolRow.exe" "/win32icon:$root\src\app.ico" "/win32manifest:$root\src\app.manifest" `
    "/resource:$root\src\app.ico,ToolRow.app.ico" $refs $sources
if ($LASTEXITCODE -ne 0) { throw "Build fehlgeschlagen" }
Write-Output "OK: $root\ToolRow.exe"
