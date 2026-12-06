param([string]$WixPath = 'wix')

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$distribution = Join-Path $project 'dist'
$app = & (Join-Path $project 'build.ps1') -OutputDirectory (Join-Path $distribution 'app')
$appVersion = [Reflection.AssemblyName]::GetAssemblyName($app.FullName).Version.ToString(3)
$package = Join-Path $distribution "FocusTimer-Setup-$appVersion.msi"
$icon = Join-Path $project 'FocusTimer.ico'
$source = Join-Path $PSScriptRoot 'Package.wxs'

& $WixPath build -arch x86 -culture zh-CN -d "AppVersion=$appVersion" -d "AppExe=$($app.FullName)" `
    -d "AppIcon=$icon" -intermediateFolder (Join-Path $distribution 'wix') -out $package $source
if ($LASTEXITCODE -ne 0) { throw 'FocusTimer MSI could not be built.' }

Get-Item -LiteralPath $package | Select-Object FullName, Length
