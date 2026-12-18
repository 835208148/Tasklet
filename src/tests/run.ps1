param([string] $SampleFolder, [string] $Executable = "$PSScriptRoot\..\..\dist\Tasklet.exe")
$ErrorActionPreference='Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$dir=Join-Path $PSScriptRoot '..\..\build\tests'
New-Item -ItemType Directory -Force $dir | Out-Null
Copy-Item -LiteralPath $Executable -Destination "$dir\Tasklet.exe"
& "$fx\csc.exe" /nologo /target:exe /platform:x64 /codepage:65001 "/out:$dir\tests.exe" "/r:$dir\Tasklet.exe" "/r:$fx\WPF\WindowsBase.dll" "/r:$fx\WPF\PresentationCore.dll" "/r:$fx\WPF\PresentationFramework.dll" /r:System.Xaml.dll "$PSScriptRoot\Regression.cs"
if ($LASTEXITCODE -ne 0) {throw "Test build failed"}
& "$dir\tests.exe" $dir $SampleFolder
if ($LASTEXITCODE -ne 0) {throw "Test failed"}
