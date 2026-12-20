#requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$SigningKeyName,
    [Parameter(Mandatory)][string]$DoorstopFiles,
    [string]$Version = '0.1.0',
    [string]$Destination = (Join-Path $PSScriptRoot 'dist/release')
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. "$PSScriptRoot/BuildTools.ps1"
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version.' }
$repo = 'capisoft-lib/BigAmbitions_CommunityPatch'
if ((Test-Path -LiteralPath $Destination) -and (Get-ChildItem -LiteralPath $Destination -Force)) {
    throw 'Use an empty destination to avoid publishing unrelated files.'
}
$dir = [IO.Directory]::CreateDirectory($Destination).FullName
$upstream = [ordered]@{
    'doorstop_win_release_4.6.0.zip' = 'D423E73E4A92CB168565AC53031F04082DAA17133057E53C24343D580C260B25'
    'UnityDoorstop-4.6.0-source.zip' = '95A3D62F5CB2FC792F1DFC61E6B09F78E685E0966401E6F9E6FA58540249E0EA'
    'UnityDoorstop-LICENSE.txt' = '20C17D8B8C48A600800DFD14F95D5CB9FF47066A9641DDEAB48DC54AEC96E331'
}
foreach ($name in $upstream.Keys) {
    $path = Join-Path $DoorstopFiles $name
    if ((Get-FileHash -LiteralPath $path).Hash -ne $upstream[$name]) { throw "Unexpected upstream file $name" }
    Copy-Item -LiteralPath $path -Destination $dir
}
$archive = "BigAmbitions-CommunityPatch-$Version.zip"
$zip = [IO.Compression.ZipFile]::Open("$dir/$archive",[IO.Compression.ZipArchiveMode]::Create)
try {
    $include = @('README.md','release-public.der','Doorstop/CommunityPatch.Bridge.dll',
        'CommunityPatchSetup/CommunityPatchSetup.dll','CommunityPatchSetup/Locales/en.json',
        'CommunityPatchSetup/Installer/winhttp.dll',
        'CommunityPatchSetup/Installer/doorstop_config.ini',
        'CommunityPatchSetup/Installer/doorstop_version.txt',
        'CommunityPatchSetup/Installer/UnityDoorstop-LICENSE.txt',
        'CommunityPatchSetup/Installer/CommunityPatch.Bridge.dll',
        'CommunityPatchSetup/Locales/fr.json','CommunityPatchSetup/Signed/CommunityPatch.dll',
        'CommunityPatchSetup/Signed/CommunityPatch.Harmony.dll','CommunityPatchSetup/Signed/Harmony.LICENSE',
        'CommunityPatchSetup/Signed/release.txt','CommunityPatchSetup/Signed/release.sig')
    foreach ($name in $include) {
        $entry = $zip.CreateEntry($name)
        $entry.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
        $file = [IO.File]::OpenRead("$BuildOutput/$name")
        try {
            $stream = $entry.Open()
            try { $file.CopyTo($stream) } finally { $stream.Dispose() }
        } finally { $file.Dispose() }
    }
} finally { $zip.Dispose() }
Copy-Item -LiteralPath "$BuildOutput/Doorstop/CommunityPatch.Bridge.dll","$BuildOutput/release-public.der" -Destination $dir
$pub = (Get-FileHash -LiteralPath "$dir/release-public.der").Hash
$assets = foreach ($name in (@($archive,'CommunityPatch.Bridge.dll') + @($upstream.Keys))) {
    $item = Get-Item -LiteralPath "$dir/$name"
    [ordered]@{name=$name;bytes=$item.Length;sha256=(Get-FileHash -LiteralPath $item.FullName).Hash.ToLowerInvariant()
        url="https://github.com/$repo/releases/download/v$Version/$name"}
}
$index = [ordered]@{format='BA-CommunityPatch/1';repository=$repo;version=$Version;gameBuild=3682
    platform='win-x64-mono';keySha256=$pub.ToLowerInvariant();assets=$assets}
$data = [Text.Encoding]::UTF8.GetBytes(($index | ConvertTo-Json -Depth 5).Replace("`r`n","`n") + "`n")
$key = [Security.Cryptography.CngKey]::Open($SigningKeyName)
$rsa = [Security.Cryptography.RSACng]::new($key)
try {
    if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($rsa.ExportSubjectPublicKeyInfo())) -ne $pub) {
        throw 'Use the same signing identity as Build.ps1.'
    }
    $sig = $rsa.SignData($data,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    [IO.File]::WriteAllBytes("$dir/release.json",$data)
    [IO.File]::WriteAllBytes("$dir/release.json.sig",$sig)
} finally { $rsa.Dispose(); $key.Dispose() }
$sums = Get-ChildItem -LiteralPath $dir -File | Sort-Object Name | ForEach-Object {
    (Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant() + '  ' + $_.Name
}
[IO.File]::WriteAllText("$dir/SHA256SUMS",($sums -join "`n") + "`n")
& "$PSScriptRoot/Verify-Release.ps1" -Directory $dir -Version $Version -KeySha256 $pub
