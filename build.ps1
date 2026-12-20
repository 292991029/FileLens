param([switch]$Test, [switch]$Preview, [switch]$Stress)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $name = 'FileLens'
    $fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $compiler = $env:ROSLYN_CSC
    if (!$compiler) {
        $roots = @("${env:ProgramFiles(x86)}\Microsoft Visual Studio", "$env:ProgramFiles\Microsoft Visual Studio")
        $compiler = Get-ChildItem ($roots | ForEach-Object { "$_\*\*\MSBuild\Current\Bin\Roslyn\csc.exe" }) -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
    }
    if (!$compiler) { throw "Visual Studio Build Tools 2022+ (C#) required. Or set ROSLYN_CSC." }
    $refs = @('mscorlib','System','System.Core','System.Xml','System.Drawing','System.Windows.Forms','System.Xaml','System.IO.Compression','System.IO.Compression.FileSystem','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework') | ForEach-Object { "/reference:$fx\$_.dll" }
    $options = @('/nologo','/noconfig','/nostdlib+','/langversion:latest','/codepage:65001','/optimize+','/warnaserror+','/deterministic+','/platform:anycpu') + $refs
    New-Item -ItemType Directory -Path work -Force | Out-Null
    & $compiler @options /target:exe /out:work\Icon.exe tools\Icon.cs
    if ($LASTEXITCODE) { throw 'Icon compilation failed' }
    & .\work\Icon.exe
    if ($LASTEXITCODE) { throw 'Icon generation failed' }
    $sources = Get-ChildItem src\*.cs | Select-Object -ExpandProperty FullName
    $common = $options + $sources + @('/resource:LICENSE,LICENSE','/resource:src\Shell.xaml,Shell.xaml','/resource:src\Theme.xaml,Theme.xaml',"/resource:work\app.ico,app.ico",'/win32icon:work\app.ico','/win32manifest:src\app.manifest')
    & $compiler @common /target:winexe "/out:$name.exe"
    if ($LASTEXITCODE) { throw 'App compilation failed' }
    Write-Host "Built $name.exe"
    if ($Test -or $Preview -or $Stress) {
        & $compiler @common /target:exe /main:Tests /out:work\Tests.exe tests\Tests.cs tests\Checks.cs tests\Stress.cs
        if ($LASTEXITCODE) { throw 'Test compilation failed' }
        if ($Stress) { & .\work\Tests.exe stress } elseif ($Preview) { & .\work\Tests.exe preview } else { & .\work\Tests.exe }
        if ($LASTEXITCODE) { throw 'Tests failed' }
    }
} finally { Pop-Location }

