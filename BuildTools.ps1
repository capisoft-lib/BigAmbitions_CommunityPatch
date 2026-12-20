#requires -Version 7.2
$ExpectedUnityVersion = '2022.3.62f2'
$editor = if ($env:UNITY_EDITOR) { $env:UNITY_EDITOR } else {
    Join-Path $env:ProgramFiles "Unity/Hub/Editor/$ExpectedUnityVersion/Editor/Unity.exe"
}
$unityRoot = Split-Path (Split-Path $editor)
$Dotnet = Join-Path $unityRoot 'Editor/Data/NetCoreRuntime/dotnet.exe'
$Csc = Join-Path $unityRoot 'Editor/Data/DotNetSdkRoslyn/csc.dll'
$BuildOutput = if ($env:COMMUNITY_PATCH_OUTPUT) {
    [IO.Path]::GetFullPath($env:COMMUNITY_PATCH_OUTPUT)
} else { Join-Path $PSScriptRoot 'dist/CommunityPatch' }

function Get-BigAmbitionsManagedPath {
    $location = if ($env:BIG_AMBITIONS_DIR) { $env:BIG_AMBITIONS_DIR } else {
        $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam').SteamPath
        Join-Path $steam 'steamapps/common/Big Ambitions'
    }
    $path = Join-Path $location 'Big Ambitions_Data/Managed'
    foreach ($item in @($editor, "$location/UnityPlayer.dll")) {
        $product = (Get-Item -LiteralPath $item).VersionInfo.ProductVersion
        if (!$product.StartsWith($ExpectedUnityVersion)) { throw "Expected Unity $ExpectedUnityVersion, found $product." }
    }
    foreach ($item in @('mscorlib','BigAmbitions.ModAPI','BigAmbitions.ModsInternal','BigAmbitions')) {
        if (!(Test-Path -LiteralPath "$path/$item.dll")) { throw "Missing $item.dll. Set BIG_AMBITIONS_DIR to the game directory." }
    }
    Write-Output (Resolve-Path -LiteralPath $path).Path
}

function New-CommunityHarmony([string]$archive, [string]$destination, [string]$runtime) {
    $archiveHash = 'A5FC5F9D9640B927D786A0527FAA18BF7AA776788235140C59E9B73DE87A7774'
    if ((Get-FileHash -LiteralPath $archive).Hash -ne $archiveHash) {
        throw 'Unexpected Harmony-Fat archive. Use the official Harmony 2.4.2.0 release.'
    }
    if (!('Mono.Cecil.AssemblyDefinition' -as [type])) {
        Add-Type -Path "$unityRoot/Editor/Data/il2cpp/build/deploy/Mono.Cecil.dll"
    }
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    $buffer = [IO.MemoryStream]::new()
    try {
        $inputStream = $zip.GetEntry('net48/0Harmony.dll').Open()
        try { $inputStream.CopyTo($buffer) } finally { $inputStream.Dispose() }
    } finally { $zip.Dispose() }
    $buffer.Position = 0
    $lib = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($buffer)
    $core = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$runtime/mscorlib.dll")
    try {
        # Resolve the .NET Framework type forwarders to the actual Unity Mono types.
        $corlib = $lib.MainModule.AssemblyReferences | Where-Object Name -eq 'mscorlib'
        foreach ($type in $lib.MainModule.GetTypeReferences()) {
            if ($type.Scope -isnot [Mono.Cecil.AssemblyNameReference]) { continue }
            if ($type.Scope.Name -notin @('System','System.Core')) { continue }
            if ($lib.MainModule.GetType($type.FullName)) {
                $type.Scope = $lib.MainModule
            } elseif ($core.MainModule.GetType($type.FullName)) {
                $type.Scope = $corlib
            }
        }
        # Round-trip the Mono adapter before assigning its private identity.
        $adapter = [IO.MemoryStream]::new()
        try {
            $lib.Write($adapter)
            $adapter.Position = 0
            $copy = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($adapter)
            try {
                $copy.Name.Name = 'CommunityPatch.Harmony'
                $copy.MainModule.Name = 'CommunityPatch.Harmony.dll'
                $copy.MainModule.Mvid = [guid]'ac49ca46-c58c-493e-a909-fe2a06c37cac'
                $writer = [Mono.Cecil.WriterParameters]::new()
                $writer.Timestamp = [uint32]0
                $copy.Write($destination,$writer)
            } finally { $copy.Dispose() }
        } finally { $adapter.Dispose() }
    } finally {
        $lib.Dispose()
        $core.Dispose()
        $buffer.Dispose()
    }
}
