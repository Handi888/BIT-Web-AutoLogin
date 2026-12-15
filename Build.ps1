[CmdletBinding()]
param([switch]$Preview)

# Requires .NET Framework 4.8 on Windows. No secrets, external packages or elevated permissions.
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Windows x64 with .NET Framework 4.8 is required.' }
$opts = @('/nologo', '/langversion:5', '/codepage:65001', '/optimize+', '/platform:x64',
    '/warnaserror+', '/r:System.Security.dll', '/r:System.Web.Extensions.dll',
    '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:Microsoft.CSharp.dll',
    '/resource:assets\logo.png,bitweb.png','/win32icon:assets\app.ico','/win32manifest:src\app.manifest')
$sources = @('src\Agent.cs','src\AppControl.cs','src\CampusNetwork.cs','src\Portal.cs','src\Program.cs',
    'src\Settings.cs','src\Srun.cs','src\Startup.cs','src\Storage.cs')
Push-Location -LiteralPath $PSScriptRoot
try {
    foreach ($dir in @('out', 'dist')) {
        if (-not (Test-Path -LiteralPath $dir)) { [void](New-Item -Path $dir -ItemType Directory) }
    }
    & $compiler @opts /target:winexe /out:dist\BIT-Web-AutoLogin.exe @sources
    if ($LASTEXITCODE -ne 0) { throw 'Application build failed' }
    & $compiler @opts /target:exe /define:TESTING /main:BitWeb.Tests /out:out\Tests.exe @sources tests\Tests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }
    if ($Preview) { & .\out\Tests.exe --preview } else { & .\out\Tests.exe }
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
    $hash = (Get-FileHash -LiteralPath '.\dist\BIT-Web-AutoLogin.exe' -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $PSScriptRoot 'dist\SHA256SUMS.txt'), "$hash  BIT-Web-AutoLogin.exe" + [char]10, [Text.Encoding]::ASCII)
    Write-Output "dist\BIT-Web-AutoLogin.exe  $hash"
} finally {
    Pop-Location
}
