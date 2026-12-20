#requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$Directory,
    [string]$Version = '0.1.0',
    [string]$KeySha256 = '27F27A62B7E04098E301269E8F8DC8F92361D38588776A48116B68344866CFCD'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$folder = (Resolve-Path -LiteralPath $Directory).Path
if ($Version -notmatch '^\d+\.\d+\.\d+$' -or $KeySha256 -notmatch '^[a-f0-9]{64}$') { throw 'Invalid version or key hash.' }
$public = [IO.File]::ReadAllBytes("$folder/release-public.der")
if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($public)) -ne $KeySha256) {
    throw 'Unexpected signer. Use a public key fingerprint from a trusted source.'
}
$data = [IO.File]::ReadAllBytes("$folder/release.json")
$sig = [IO.File]::ReadAllBytes("$folder/release.json.sig")
$rsa = [Security.Cryptography.RSA]::Create()
try {
    $count = 0
    $rsa.ImportSubjectPublicKeyInfo($public,[ref]$count)
    if ($rsa.KeySize -ne 3072 -or $count -ne $public.Length -or
        !$rsa.VerifyData($data,$sig,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)) {
        throw 'Invalid catalog signature.'
    }
} finally { $rsa.Dispose() }
$catalog = [Text.Encoding]::UTF8.GetString($data) | ConvertFrom-Json
$project = 'capisoft-lib/BigAmbitions_CommunityPatch'
if ($catalog.format -cne 'BA-CommunityPatch/1' -or $catalog.version -cne $Version -or
    $catalog.repository -cne $project -or $catalog.keySha256 -ne $KeySha256) { throw 'Unexpected release.' }
$expected = @("BigAmbitions-CommunityPatch-$Version.zip",'CommunityPatch.Bridge.dll',
              'doorstop_win_release_4.6.0.zip','UnityDoorstop-4.6.0-source.zip','UnityDoorstop-LICENSE.txt')
if (@($catalog.assets).Count -ne $expected.Count -or
    (Compare-Object -ReferenceObject $expected -DifferenceObject $catalog.assets.name -CaseSensitive)) {
    throw 'Incomplete or unexpected asset list.'
}
foreach ($asset in $catalog.assets) {
    if ($asset.url -cne "https://github.com/$project/releases/download/v$Version/$($asset.name)") {
        throw 'Unexpected asset URL.'
    }
    $item = Get-Item -LiteralPath (Join-Path $folder $asset.name)
    if ($item.Length -ne $asset.bytes -or (Get-FileHash -LiteralPath $item.FullName).Hash -ne $asset.sha256) {
        throw "Damaged file $($item.Name)"
    }
}
Write-Output "Verified signed catalog v$Version and all $($expected.Count) release assets."
