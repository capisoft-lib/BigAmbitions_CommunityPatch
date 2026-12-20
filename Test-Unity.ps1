#requires -Version 7.2
param([switch]$KeepProject)
$ErrorActionPreference = 'Stop'
$source = $PSScriptRoot
. (Join-Path $source 'BuildTools.ps1')
$managed = Get-BigAmbitionsManagedPath
$base = Join-Path ([IO.Path]::GetTempPath()) 'BigAmbitions/CommunityPatch'
$project = Join-Path $base 'UnityProbe'
$output = $BuildOutput
if (Test-Path -LiteralPath $project) {
    $existing = Get-Item -LiteralPath $project
    if ($existing.LinkType -or !(Test-Path -LiteralPath "$project/.community-patch-probe") -or
        (Test-Path -LiteralPath "$project/Temp/UnityLockfile")) { throw 'Refusing to overwrite an existing or locked project.' }
}
foreach ($child in 'Assets/Editor','Packages','ProjectSettings','ModsLocal') {
    [IO.Directory]::CreateDirectory((Join-Path $project $child)) | Out-Null
}
[IO.File]::WriteAllText("$project/.community-patch-probe","CommunityPatch Unity fixture")
[IO.File]::WriteAllText("$project/ProjectSettings/ProjectVersion.txt","m_EditorVersion: $ExpectedUnityVersion`nm_EditorVersionWithRevision: $ExpectedUnityVersion (7670c08855a9)`n")
Copy-Item -LiteralPath "$source/Tests/EditorProbe.cs" -Destination "$project/Assets/Editor"
if (!(Test-Path -LiteralPath "$project/Assets/TextMesh Pro/Resources/TMP Settings.asset")) {
    $pkg = if ($env:TMP_UNITYPACKAGE) { $env:TMP_UNITYPACKAGE } else {
        Join-Path $env:LOCALAPPDATA 'Unity/cache/packages/packages.unity.com/com.unity.textmeshpro@3.0.7/Package Resources/TMP Essential Resources.unitypackage'
    }
    if ((Get-FileHash -LiteralPath $pkg).Hash -ne 'B1B2848548E67592087FA906F90C4CA4102CCAD75D64942053C1762B2C07A754') {
        throw 'Set TMP_UNITYPACKAGE to the Unity TextMesh Pro 3.0.7 essentials package.'
    }
    python -B "$source/Tests/TmpResources.py" $pkg $project
    if ($LASTEXITCODE -ne 0) { throw 'TMP fixture import failed.' }
}
[IO.File]::WriteAllText("$project/Packages/manifest.json",'{"dependencies":{"com.unity.ugui":"1.0.0","com.unity.textmeshpro":"3.0.7","com.unity.modules.imgui":"1.0.0","com.unity.modules.physics":"1.0.0","com.unity.modules.audio":"1.0.0","com.unity.modules.animation":"1.0.0","com.unity.modules.imageconversion":"1.0.0"}}')
Copy-Item -LiteralPath "$output/CommunityPatchSetup" -Destination "$project/ModsLocal" -Recurse -Force
$log = Join-Path $base 'UnityProbe.log'
$info = (& unity --format json projects info $project | Out-String) | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or !$info.success -or $info.data.version -ne $ExpectedUnityVersion) { throw 'Unexpected Unity probe project.' }
$raw = & unity --format json run $project --editor-version $ExpectedUnityVersion --timeout 200 -- -executeMethod CommunityPatchProbe.Run -logFile $log -cpManaged $managed
$code = $LASTEXITCODE
if (Test-Path -LiteralPath $log) {
    Select-String -LiteralPath $log -Pattern 'CP-PROBE|error CS|Exception:|CommunityPatch\]' | Select-Object -Last 35 | ForEach-Object Line
}
$result = ($raw -join [Environment]::NewLine) | ConvertFrom-Json
if ($code -ne 0 -or !$result.success -or !(Select-String -LiteralPath $log -SimpleMatch 'CP-PROBE PASS' -Quiet)) {
    $result.errors | Format-List
    throw "Unity probe failed. See $log"
}
Write-Output ("PASS {0} Unity checks" -f (Select-String -LiteralPath $log -Pattern '^CP-PROBE OK ').Count)
if (!$KeepProject) {
    $dir = Get-Item -LiteralPath $project
    if ($dir.FullName -ne $project -or $dir.LinkType -or $dir.Name -ne 'UnityProbe' -or
        !(Test-Path -LiteralPath "$project/.community-patch-probe") -or (Test-Path -LiteralPath "$project/Temp/UnityLockfile")) {
        throw 'Probe cleanup requires the original, unlocked test directory.'
    }
    Remove-Item -LiteralPath $dir.FullName -Recurse -ErrorAction Stop
    if (Test-Path -LiteralPath $project) { throw 'Probe directory not cleaned.' }
}
