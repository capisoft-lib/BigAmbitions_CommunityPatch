#requires -Version 7.2
param([switch]$InitDevKey, [switch]$Test, [string]$HarmonyArchive = $env:HARMONY_ARCHIVE,
      [string]$DoorstopArchive = $env:DOORSTOP_ARCHIVE,
      [UInt64]$WorkshopItemId = 0,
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
$installer = Join-Path $setup 'Installer'
$work = Join-Path ([IO.Path]::GetTempPath()) 'BigAmbitions/CommunityPatch'
foreach ($folder in @($root,$setup,$signed,$bridge,"$setup/Locales",$installer,$work)) {
    [IO.Directory]::CreateDirectory($folder) | Out-Null
    if ((Get-Item -LiteralPath $folder).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected link at $folder"
    }
}

function Invoke-PatchCompile([string]$OutFile, [string[]]$Sources, [string[]]$Extra = @(), [string]$Kind = 'library') {
    $refs = @('mscorlib','netstandard','System','System.Core','System.Xml','System.Security','System.IO.Compression',
        'UnityEngine','UnityEngine.CoreModule','UnityEngine.UI','UnityEngine.UIModule',
        'UnityEngine.TextRenderingModule','Unity.TextMeshPro','BigAmbitions','BigAmbitions.ModAPI',
        'BigAmbitions.ModsInternal','HGPlugins','HGExtensions','JimmysUnityUtilities') |
        ForEach-Object { "/reference:$managed/$_.dll" }
    $refs += @($Extra | ForEach-Object { "/reference:$_" })
    & $Dotnet exec $Csc /noconfig /nostdlib /nologo /langversion:9 /deterministic /optimize+ /warnaserror+ "/target:$Kind" "/out:$OutFile" @refs @Sources
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed for $OutFile" }
}

$archiveName = 'doorstop_win_release_4.6.0.zip'
if (!$DoorstopArchive) {
    $DoorstopArchive = Join-Path $work $archiveName
    if (!(Test-Path -LiteralPath $DoorstopArchive)) {
        Invoke-WebRequest "https://github.com/capisoft-lib/BigAmbitions_CommunityPatch/releases/download/v0.1.0/$archiveName" -OutFile $DoorstopArchive
    }
}
$archiveHash = 'D423E73E4A92CB168565AC53031F04082DAA17133057E53C24343D580C260B25'
if (Test-Path -LiteralPath "$installer/$archiveName") { throw 'Use a fresh output directory for the unpacked installer.' }
# Only the x64 runtime is needed by the Workshop package. Check and extract the same bytes.
$stream = [IO.MemoryStream]::new([IO.File]::ReadAllBytes($DoorstopArchive),$false)
try {
    if ((Get-FileHash -InputStream $stream).Hash -ne $archiveHash) { throw 'Unexpected Doorstop archive.' }
    $stream.Position = 0
    $distribution = [IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Read)
    try {
        $files = [ordered]@{
            'x64/winhttp.dll' = 'winhttp.dll'
            'x64/doorstop_config.ini' = 'doorstop_config.ini'
            'x64/.doorstop_version' = 'doorstop_version.txt'
            'LICENSE' = 'UnityDoorstop-LICENSE.txt'
        }
        foreach ($path in $files.Keys) {
            [IO.Compression.ZipFileExtensions]::ExtractToFile($distribution.GetEntry($path),"$installer/$($files[$path])",$true)
        }
    } finally { $distribution.Dispose() }
} finally { $stream.Dispose() }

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
    $keySource = "namespace CommunityPatch { internal static class ReleaseKey { internal const string Modulus = ""$modulus"", Exponent = ""$exponent""; internal static readonly ulong WorkshopId = $($WorkshopItemId)UL; } }"
    [IO.File]::WriteAllText("$work/ReleaseKey.cs",$keySource)
    $shared = @("$source/Shared/Package.cs","$source/Shared/DoorstopSettings.cs","$work/ReleaseKey.cs")
    $entry = "$bridge/CommunityPatch.Bridge.dll"
    $mod = "$setup/CommunityPatchSetup.dll"
    $patch = "$signed/CommunityPatch.dll"
    Invoke-PatchCompile $entry ($shared + "$source/Doorstop/Entrypoint.cs")
    Copy-Item -LiteralPath $entry -Destination $installer
    $bridgeHash = (Get-FileHash -LiteralPath $entry).Hash
    $nativeHash = (Get-FileHash -LiteralPath "$installer/winhttp.dll").Hash
    $configHash = (Get-FileHash -LiteralPath "$installer/doorstop_config.ini").Hash
    $versionHash = (Get-FileHash -LiteralPath "$installer/doorstop_version.txt").Hash
    [IO.File]::WriteAllText("$work/InstallerPins.cs", @"
namespace CommunityPatch {
    internal static class InstallerPins {
        internal const string Bridge = "$bridgeHash";
        internal const string Native = "$nativeHash";
        internal const string Config = "$configHash";
        internal const string Version = "$versionHash";
    }
}
"@)
    $setupFiles = $shared + @("$work/InstallerPins.cs","$source/Setup/Installer.cs")
    Invoke-PatchCompile $mod ($setupFiles + "$source/Setup/SetupMod.cs")
    $progress = @("$source/Patch/Readiness.cs","$source/Patch/LoadProgress.cs","$source/Patch/WindowText.cs",
        "$source/Patch/DependencyAdvisor.cs","$source/Patch/SteamWorkshop.cs","$source/Patch/DependencyText.cs",
        "$source/Patch/ReloadPlan.cs")
    $localeIndex = Join-Path (Split-Path $managed) 'StreamingAssets/locale/locale.json'
    $languages = (Get-Content -LiteralPath $localeIndex -Raw | ConvertFrom-Json -AsHashtable).Keys
    $translations = [regex]::Matches([IO.File]::ReadAllText("$source/Patch/WindowText.cs"),'\["([a-z-]+)"\] = new WindowText') | ForEach-Object {$_.Groups[1].Value}
    if (Compare-Object @($languages) @($translations)) { throw 'Loading window language coverage differs from the game.' }
    Write-Output "Loading window matches all $($languages.Count) game locales."
    $steamworks = "$managed/Facepunch.Steamworks.Win64.dll"
    Invoke-PatchCompile $patch ($progress + @("$source/Patch/MenuStatus.cs","$source/Patch/GameGuard.cs")) @($harmony,$steamworks)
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
    Invoke-PatchCompile "$work/Tests.exe" ($setupFiles + $progress + "$source/Tests/Tests.cs") @($mod,$entry,$patch,$harmony,$steamworks) 'exe'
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
