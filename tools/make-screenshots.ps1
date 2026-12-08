# Renders the README screenshots into docs\screenshots.
# Everything in them is drawn: own wallpaper, own demo icons, a Windows 11 style taskbar. ToolRow itself is
# rendered by its real drawing code. Nothing from this PC ends up in the pictures, and the real bar is not touched.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$tmp = Join-Path $env:TEMP 'ToolRow-Screenshots'
New-Item -ItemType Directory -Force $tmp | Out-Null
Set-Content -Path (Join-Path $tmp 'portable.txt') -Value ''   # the tool uses its own data folder next to it

$refs = 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Web.Extensions.dll',
        'Microsoft.CSharp.dll', 'System.Data.dll', 'System.Xml.dll', 'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll', 'Accessibility.dll',
        'System.Management.dll' |
        ForEach-Object { "/r:$(Join-Path $fw $_)" }
$sources = @(Get-ChildItem "$root\src\*.cs" | ForEach-Object { $_.FullName }) + "$PSScriptRoot\Screenshots.cs"

& "$fw\csc.exe" /nologo /target:exe /platform:anycpu /optimize+ /codepage:65001 /main:ToolRow.ScreenshotTool `
    "/out:$tmp\Screenshots.exe" "/win32manifest:$root\src\app.manifest" "/resource:$root\src\app.ico,ToolRow.app.ico" $refs $sources
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }

& "$tmp\Screenshots.exe" "$root\docs\screenshots"
if ($LASTEXITCODE -ne 0) { throw 'Screenshots failed' }
