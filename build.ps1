[CmdletBinding()]
param([switch] $Test, [switch] $Stage)

$ErrorActionPreference = 'Stop'
$framework = [IO.Path]::Combine($env:WINDIR, 'Microsoft.NET\Framework64\v4.0.30319')
$compiler = "$framework\csc.exe"
if (-not [IO.File]::Exists($compiler)) {
    throw 'The 64-bit .NET Framework compiler is required to build Glide.'
}

$src = "$PSScriptRoot\src"
$build = "$PSScriptRoot\build"
$sources = @([IO.Directory]::GetFiles($src, '*.cs') | Sort-Object)
$options = @(
    '/nologo', '/platform:x64', '/optimize+', '/codepage:65001'
    "/reference:$framework\WPF\PresentationCore.dll"
    "/reference:$framework\WPF\PresentationFramework.dll"
    "/reference:$framework\WPF\WindowsBase.dll"
    "/reference:$framework\System.Xaml.dll"
    "/reference:$framework\System.Security.dll"
    "/reference:$framework\System.Xml.dll"
    "/reference:$framework\System.Core.dll"
    "/reference:$framework\System.Management.dll"
    "/reference:$framework\System.Drawing.dll"
)

& "$build\MakeIcon.ps1"
$target = if ($Stage) { "$build\Glide.exe" } else { "$PSScriptRoot\Glide.exe" }
$appOptions = @(
    '/target:winexe', '/main:Glide.Program', "/win32manifest:$src\app.manifest"
    "/win32icon:$build\Glide.ico", "/out:$target"
)
& $compiler @options @appOptions @sources
if ($LASTEXITCODE -ne 0) { throw "Glide compilation failed with exit code $LASTEXITCODE." }
Write-Host "Built $target"

if ($Test) {
    $tests = [IO.Directory]::GetFiles("$PSScriptRoot\tests", '*Tests.cs') | Sort-Object
    if (-not $tests) { throw 'No tests found.' }
    Push-Location -LiteralPath $PSScriptRoot
    try {
        foreach ($file in $tests) {
            $name = [IO.Path]::GetFileNameWithoutExtension($file)
            $executable = "$build\$name.exe"
            $testOptions = @(
                '/target:exe', "/main:Glide.$name", "/out:$executable"
                "/reference:$framework\System.Windows.Forms.dll"
            )
            & $compiler @options @testOptions @sources $file
            if ($LASTEXITCODE -ne 0) { throw "$name compilation failed with exit code $LASTEXITCODE." }
            Write-Host "Running $name"
            & $executable
            if ($LASTEXITCODE -ne 0) { throw "$name failed with exit code $LASTEXITCODE." }
        }
    }
    finally { Pop-Location }
}
