param(
    [Parameter(Mandatory)][string]$Archive,
    [Parameter(Mandatory)][string]$Destination
)
$ErrorActionPreference = 'Stop'
$key = [Security.Cryptography.CngKey]::Open('StApZzZ.CallRecorder.Release.v1')
$signer = [Security.Cryptography.ECDsaCng]::new($key)
try {
    $bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Archive).Path)
    $signature = $signer.SignData($bytes, [Security.Cryptography.HashAlgorithmName]::SHA256)
    $dir = (New-Item -ItemType Directory -Force -Path $Destination).FullName
    [IO.File]::WriteAllBytes((Join-Path $dir 'package.zip'), $bytes)
    [IO.File]::WriteAllBytes((Join-Path $dir 'package.sig'), $signature)
} finally {
    $signer.Dispose()
    $key.Dispose()
}
