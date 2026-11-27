param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'artifacts'))

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The x64 .NET Framework C# compiler is required.'
}

$output = New-Item -ItemType Directory -Force -Path $OutputDirectory
$exe = Join-Path $output.FullName 'AptioFix.exe'
$sources = Get-ChildItem -Path (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File |
    Sort-Object Name | ForEach-Object FullName
& $compiler /nologo /target:exe /platform:x64 /optimize+ /warnaserror+ "/out:$exe" @sources
if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE)." }

$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath (Join-Path $output.FullName 'SHA256SUMS.txt') -Value "$hash  AptioFix.exe" -Encoding ascii
Write-Output $exe
