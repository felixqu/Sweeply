$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $root 'src'
$distDir = Join-Path $root 'dist'
$outExe = Join-Path $distDir 'Sweeply.exe'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpfDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'

if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

New-Item -ItemType Directory -Force -Path $distDir | Out-Null

$sources = @(
    (Join-Path $srcDir 'Models.cs'),
    (Join-Path $srcDir 'AppSettings.cs'),
    (Join-Path $srcDir 'Theme.cs'),
    (Join-Path $srcDir 'UiFactory.cs'),
    (Join-Path $srcDir 'IconHelper.cs'),
    (Join-Path $srcDir 'RegistryScanner.cs'),
    (Join-Path $srcDir 'AppxScanner.cs'),
    (Join-Path $srcDir 'RemnantScanner.cs'),
    (Join-Path $srcDir 'StartupManager.cs'),
    (Join-Path $srcDir 'CleanupEngine.cs'),
    (Join-Path $srcDir 'AiAdvisor.cs'),
    (Join-Path $srcDir 'AiSettingsDialog.cs'),
    (Join-Path $srcDir 'AboutDialog.cs'),
    (Join-Path $srcDir 'RemnantDialog.cs'),
    (Join-Path $srcDir 'MainWindow.cs'),
    (Join-Path $srcDir 'Program.cs')
)

$manifest = Join-Path $root 'app.manifest'
$iconFile = Join-Path $root 'assets\Sweeply.ico'

$argsList = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    "/win32manifest:$manifest",
    "/win32icon:$iconFile",
    "/out:$outExe",
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Xml.dll',
    '/reference:System.Security.dll',
    '/reference:System.Web.Extensions.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Xaml.dll',
    '/reference:Microsoft.CSharp.dll',
    '/reference:Microsoft.VisualBasic.dll',
    "/reference:$wpfDir\WindowsBase.dll",
    "/reference:$wpfDir\PresentationCore.dll",
    "/reference:$wpfDir\PresentationFramework.dll"
) + $sources

Write-Host "Building $outExe ..."
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE"
}

$fi = Get-Item $outExe
Write-Host ("Build succeeded: {0} ({1:N1} KB)" -f $fi.FullName, ($fi.Length / 1KB))
