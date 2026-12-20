#requires -Version 7.2
param([switch]$InitDevKey, [switch]$Test, [string]$HarmonyArchive = $env:HARMONY_ARCHIVE,
      [string]$SigningKeyName = 'Capisoft.BigAmbitions.CommunityPatch.Development.1')
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$source = $PSScriptRoot
. (Join-Path $source 'BuildTools.ps1')
$managed = Get-BigAmbitionsManagedPath
$mono = Join-Path $unityRoot 'Editor/Data/MonoBleedingEdge/bin/mono.exe'
$root = $BuildOutput
$setup = Join-Path $root 'CommunityPatchSetup'
$signed = Join-Path $setup 'Signed'
$bridge = Join-Path $root 'Doorstop'
$work = Join-Path ([IO.Path]::GetTempPath()) 'BigAmbitions/CommunityPatch'
foreach ($folder in @($root,$setup,$signed,$bridge,"$setup/Locales",$work)) {
    [IO.Directory]::CreateDirectory($folder) | Out-Null
    if ((Get-Item -LiteralPath $folder).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected link at $folder"
    }
}

function Invoke-PatchCompile([string]$OutFile, [string[]]$Sources, [string[]]$Extra = @(), [string]$Kind = 'library') {
    $refs = @('mscorlib','netstandard','System','System.Core','System.Xml','System.Security',
        'UnityEngine','UnityEngine.CoreModule','UnityEngine.UI','UnityEngine.UIModule',
        'UnityEngine.TextRenderingModule','Unity.TextMeshPro','BigAmbitions','BigAmbitions.ModAPI',
        'BigAmbitions.ModsInternal','HGPlugins','HGExtensions','JimmysUnityUtilities') |
        ForEach-Object { "/reference:$managed/$_.dll" }
    $refs += @($Extra | ForEach-Object { "/reference:$_" })
    & $Dotnet exec $Csc /noconfig /nostdlib /nologo /langversion:9 /deterministic /optimize+ /warnaserror+ "/target:$Kind" "/out:$OutFile" @refs @Sources
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed for $OutFile" }
}

if (!$HarmonyArchive) {
    $HarmonyArchive = "$work/Harmony-Fat.2.4.2.0.zip"
    if (!(Test-Path -LiteralPath $HarmonyArchive)) {
        Invoke-WebRequest 'https://github.com/pardeike/Harmony/releases/download/v2.4.2.0/Harmony-Fat.2.4.2.0.zip' -OutFile $HarmonyArchive
    }
}
$harmony = "$signed/CommunityPatch.Harmony.dll"
New-CommunityHarmony (Resolve-Path -LiteralPath $HarmonyArchive).Path $harmony $managed
Copy-Item -LiteralPath "$source/Harmony.LICENSE" -Destination $signed

# Development signing only. No private material in the repository, SDK, package or command line.
$name = $SigningKeyName
if ([Security.Cryptography.CngKey]::Exists($name)) {
    $key = [Security.Cryptography.CngKey]::Open($name)
} elseif ($InitDevKey) {
    $creation = [Security.Cryptography.CngKeyCreationParameters]::new()
    $creation.KeyUsage = [Security.Cryptography.CngKeyUsages]::Signing
    $creation.ExportPolicy = [Security.Cryptography.CngExportPolicies]::None
    $creation.Parameters.Add([Security.Cryptography.CngProperty]::new('Length',[BitConverter]::GetBytes([int]3072),0))
    $key = [Security.Cryptography.CngKey]::Create([Security.Cryptography.CngAlgorithm]::Rsa,$name,$creation)
} else { throw 'Development key missing. Use -InitDevKey once for a new local trust root.' }

$signer = [Security.Cryptography.RSACng]::new($key)
try {
    $pub = $signer.ExportParameters($false)
    $modulus = [Convert]::ToBase64String($pub.Modulus)
    $exponent = [Convert]::ToBase64String($pub.Exponent)
    $keySource = "namespace CommunityPatch { internal static class ReleaseKey { internal const string Modulus = ""$modulus"", Exponent = ""$exponent""; } }"
    [IO.File]::WriteAllText("$work/ReleaseKey.cs",$keySource)
    $shared = @("$source/Shared/Package.cs","$work/ReleaseKey.cs")
    $entry = "$bridge/CommunityPatch.Bridge.dll"
    $mod = "$setup/CommunityPatchSetup.dll"
    $patch = "$signed/CommunityPatch.dll"
    Invoke-PatchCompile $entry ($shared + "$source/Doorstop/Entrypoint.cs")
    Invoke-PatchCompile $mod ($shared + "$source/Setup/SetupMod.cs")
    Invoke-PatchCompile $patch @("$source/Patch/Readiness.cs","$source/Patch/MenuStatus.cs","$source/Patch/GameGuard.cs") @($harmony)
    foreach ($lang in @('en','fr')) {
        Copy-Item -LiteralPath "$source/Setup/Locales/$lang.json" -Destination "$setup/Locales"
    }
    $sha = [Security.Cryptography.HashAlgorithmName]::SHA256
    $pad = [Security.Cryptography.RSASignaturePadding]::Pkcs1
    $hashes = @($mod,$patch,$harmony) | ForEach-Object { (Get-FileHash -LiteralPath $_).Hash }
    $release = [Text.Encoding]::UTF8.GetBytes("BA-CommunityPatch/1`n" + ($hashes -join "`n") + "`n")
    $sig = $signer.SignData($release,$sha,$pad)
    if (!$signer.VerifyData($release,$sig,$sha,$pad)) { throw 'Manifest signing failure.' }
    [IO.File]::WriteAllBytes("$signed/release.txt",$release)
    [IO.File]::WriteAllBytes("$signed/release.sig",$sig)
    $publicKey = $signer.ExportSubjectPublicKeyInfo()
    [IO.File]::WriteAllBytes("$root/release-public.der",$publicKey)
    Copy-Item -LiteralPath "$source/README.md" -Destination $root
    $fingerprint = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($publicKey))
    Write-Output "Signing key fingerprint SHA-256 $fingerprint"
} finally {
    $signer.Dispose()
    $key.Dispose()
}
foreach ($component in @($entry,$mod,$patch,$harmony)) {
    Write-Output "$([IO.Path]::GetFileName($component)) $((Get-Item -LiteralPath $component).Length) B $((Get-FileHash -LiteralPath $component).Hash)"
}
if ($Test) {
    Invoke-PatchCompile "$work/Tests.exe" ($shared + @("$source/Tests/Tests.cs","$source/Patch/Readiness.cs")) @($mod,$entry,$patch,$harmony) 'exe'
    $oldPath = $env:MONO_PATH
    $fixture = Join-Path $work ('fixture-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($fixture) | Out-Null
    Push-Location $work
    try {
        $env:MONO_PATH = "$managed;$bridge;$setup;$signed"
        & $mono "$work/Tests.exe" $setup $fixture
        if ($LASTEXITCODE -ne 0) { throw "Community Patch tests failed ($LASTEXITCODE)." }
    } finally {
        $env:MONO_PATH = $oldPath
        Pop-Location
        $dir = Get-Item -LiteralPath $fixture
        if ($dir.Parent.FullName -eq $work -and $dir.Name -match '^fixture-[0-9a-f]{32}$' -and !$dir.LinkType) {
            Remove-Item -LiteralPath $dir.FullName -Recurse -ErrorAction Stop
        }
    }
}
