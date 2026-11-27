param([string]$Executable = (Join-Path $PSScriptRoot 'artifacts\AptioFix.exe'))

$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Executable).Path
function Assert-Command {
    param([int]$ExpectedExit, [string]$ExpectedText, [string[]]$Arguments)
    $ErrorActionPreference = 'Continue'
    $output = & $exe @Arguments 2>&1
    $actualExit = $LASTEXITCODE
    if ($actualExit -ne $ExpectedExit -or ($output | Out-String) -notmatch $ExpectedText) {
        throw "Unexpected result for $($Arguments[0]) (exit $actualExit): $output"
    }
    Write-Output "PASS $($Arguments[0]) (exit $actualExit)"
}

Assert-Command 0 'AptioFix 1\.0\.0' @('--version')
Assert-Command 0 'Developed in part by henkov1ch' @('help')
Assert-Command 0 '' @('exit')
Assert-Command 2 'Unknown command' @('write')
Assert-Command 2 'Invalid arguments' @('backup')
foreach ($command in 'compatibility', 'recover', 'restore', 'dry-run') {
    Assert-Command 4 'Firmware writes are blocked' @($command)
}

$fixture = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N') + '.afbackup')
$sha = [Security.Cryptography.SHA256]::Create()
try {
    [byte[]]$body = [Text.Encoding]::ASCII.GetBytes('APTIOBK1') + @(7,0,0,0,3,0,0,0,1,2,3)
    [byte[]]$archive = $body + $sha.ComputeHash($body)
    [IO.File]::WriteAllBytes($fixture, $archive)
    Assert-Command 0 'Valid AMI Setup backup: 3 bytes' @('verify-backup', $fixture)

    $archive[16] = 255
    [IO.File]::WriteAllBytes($fixture, $archive)
    Assert-Command 1 'SHA-256 verification failed' @('verify-backup', $fixture)

    [IO.File]::WriteAllBytes($fixture, [byte[]]($archive[0..($archive.Length - 2)]))
    Assert-Command 1 'Invalid backup payload length' @('verify-backup', $fixture)
}
finally {
    $sha.Dispose()
    [IO.File]::Delete($fixture)
}
