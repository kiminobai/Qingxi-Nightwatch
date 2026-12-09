$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The .NET Framework 4.x C# compiler was not found.'
}

$sourceDir = Join-Path $PSScriptRoot 'src'
$gameName = -join ([char[]](0x9752, 0x6EAA, 0x5B88, 0x591C))
$output = Join-Path $PSScriptRoot ($gameName + '.exe')
$sources = (Get-ChildItem -File -LiteralPath $sourceDir -Filter '*.cs').FullName
$cover = Join-Path $sourceDir 'cover.png'
$icon = Join-Path $sourceDir 'icon.ico'

& $compiler /nologo /target:winexe /optimize+ /codepage:65001 /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Runtime.Serialization.dll "/out:$output" "/resource:$cover,Qingxi.Cover" "/win32icon:$icon" $sources
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }
Write-Output $output
