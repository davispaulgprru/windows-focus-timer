param([string]$OutputDirectory = $PSScriptRoot)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}

$sources = 'FocusData.cs', 'TimerWindow.cs', 'HistoryWindow.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
$output = New-Item -ItemType Directory -Path $OutputDirectory -Force
$executable = Join-Path $output.FullName 'FocusTimer.exe'
$manifest = Join-Path $PSScriptRoot 'FocusTimer.manifest'
$icon = Join-Path $PSScriptRoot 'FocusTimer.ico'

& $compiler /nologo /target:winexe /platform:anycpu /optimize+ /warnaserror+ /codepage:65001 `
    /reference:System.Windows.Forms.dll,System.Drawing.dll,System.Xml.Linq.dll `
    "/win32manifest:$manifest" "/win32icon:$icon" "/out:$executable" @sources
if ($LASTEXITCODE -ne 0) { throw 'FocusTimer could not be built.' }

Get-Item -LiteralPath $executable | Select-Object FullName, Length
