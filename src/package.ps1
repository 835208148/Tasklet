param(
    [string] $Executable,
    [string] $Wix = 'wix',
    [string] $UiExtension = 'WixToolset.UI.wixext'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$work = Join-Path $root 'build\tasklet-msi'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $work,$dist | Out-Null
if (!$Executable) {
    & "$PSScriptRoot\build.ps1" -OutputDirectory $work
    $Executable = Join-Path $work 'Tasklet.exe'
}
$app = Get-Item -LiteralPath $Executable
if ($app.Name -ne 'Tasklet.exe' -or $app.VersionInfo.ProductName -ne 'Tasklet') {
    throw 'Expected a Tasklet.exe release build.'
}
$version = ([version]$app.VersionInfo.FileVersion).ToString(3)
$output = Join-Path $dist "Tasklet-Setup-$version-x64.msi"
$icon = Join-Path $root 'one-piece.ico'
$arguments = @(
    'build', '-wx', '-arch', 'x64', '-culture', 'zh-CN', '-ext', $UiExtension,
    '-d', "Executable=$($app.FullName)", '-d', "Icon=$icon", '-d', "Version=$version",
    '-pdb', "$work\Tasklet.wixpdb", '-o', $output, "$PSScriptRoot\installer.wxs"
)
if ($Wix.EndsWith('.dll', [StringComparison]::OrdinalIgnoreCase)) {
    & dotnet $Wix @arguments
} else {
    & $Wix @arguments
}
if ($LASTEXITCODE -ne 0) { throw 'Tasklet installer build failed.' }
Get-Item -LiteralPath $output | Select-Object FullName,Length
