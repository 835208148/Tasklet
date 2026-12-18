param([string]$OutputDirectory = (Join-Path $PSScriptRoot '..\dist'))
$ErrorActionPreference = 'Stop'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$target = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$ico = Join-Path $PSScriptRoot '..\one-piece.ico'
$mascot = Join-Path $PSScriptRoot '..\zoro.png'
$refs = @('System','System.Core','System.Drawing','System.Windows.Forms','System.Web.Extensions','System.Xaml','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework') | ForEach-Object { "/r:$fx\$_.dll" }
$sources = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | ForEach-Object FullName
$exe = Join-Path $target 'Tasklet.exe'
& "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$exe" "/win32icon:$ico" "/resource:$mascot,zoro.png" "/resource:$PSScriptRoot\Main.xaml,Main.xaml" @refs @sources
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Get-Item -LiteralPath $exe | Select-Object FullName,Length
