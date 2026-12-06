# Only the private test pipe is opened; neither Explorer nor the installed Host is used.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'artifacts\test\shell-open-pipe'
$project = Join-Path $root 'tests\TileStart.ShellHook.Tests\HostOpenPipeTests.vcxproj'
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find 'MSBuild\**\Bin\amd64\MSBuild.exe' | Select-Object -First 1
if (!$msbuild) { throw 'MSBuild with x64 C++ tools was not found.' }
& $msbuild $project /p:Configuration=Release /p:Platform=x64 "/p:OutDir=$out\bin/" "/p:IntDir=$out\obj/" /m:1 /nodeReuse:false /v:minimal /nologo
if ($LASTEXITCODE) { throw "Native IPC test build failed: $LASTEXITCODE" }
& "$out\bin\HostOpenPipeTests.exe"
if ($LASTEXITCODE) { throw "Native IPC tests failed: $LASTEXITCODE" }
