# Compare an Authenticode-signed release to the exact unsigned build.
param([Parameter(Mandatory)][string]$File, [string]$UnsignedHashFile = "$PSScriptRoot/build/SHA256SUMS")
$ErrorActionPreference = 'Stop'
$signature = Get-AuthenticodeSignature -LiteralPath $File
# Azure renews certificates but keeps this EKU for the lifetime of the BDX signing profile.
$profileOid = '1.3.6.1.4.1.311.97.458597460.808499205.961958832.858478009'
if ($signature.Status -ne 'Valid' -or
    $signature.SignerCertificate.Extensions['2.5.29.37'].EnhancedKeyUsages.Value -notcontains $profileOid) {
    throw 'Expected a valid signature from the BDX signing profile'
}
$bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $File).Path)
$optional = [BitConverter]::ToInt32($bytes, 60) + 24
if ([BitConverter]::ToUInt16($bytes, $optional) -ne 0x20b) { throw 'Expected PE32+' }
$directory = $optional + 112 + 4 * 8
$offset = [BitConverter]::ToUInt32($bytes, $directory)
$length = [BitConverter]::ToUInt32($bytes, $directory + 4)
if (!$length -or $offset + $length -ne $bytes.Length) { throw 'Unexpected certificate table' }
# Roslyn emits zero checksum and empty certificate directory before signing.
[Array]::Clear($bytes, $optional + 64, 4)
[Array]::Clear($bytes, $directory, 8)
$sha = [Security.Cryptography.SHA256]::Create()
try { $hash = [BitConverter]::ToString($sha.ComputeHash($bytes, 0, $offset)).Replace('-', '') }
finally { $sha.Dispose() }
if ($hash -ne ((Get-Content -LiteralPath $UnsignedHashFile -Raw) -split ' ')[0]) { throw 'Unsigned build mismatch' }
"Verified signed executable against unsigned SHA-256 $hash"
