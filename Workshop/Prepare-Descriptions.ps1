[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('\A[A-Za-z0-9_-]{11}\z')]
    [string] $VideoId,

    [Parameter(Mandatory)]
    [string] $Destination
)

$ErrorActionPreference = 'Stop'
$directory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if ($directory -eq $repo -or $directory.StartsWith($repo + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a destination outside the public source repository.'
}

$marker = '{{DEMO_VIDEO_URL}}'
$url = "https://www.youtube.com/watch?v=$VideoId"
$descriptions = @{}
foreach ($code in 'EN', 'FR') {
    $name = "Description-Steam-$code.txt"
    $template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $name))
    if ([regex]::Matches($template, [regex]::Escape($marker)).Count -ne 1) {
        throw "Expected one video placeholder in $name"
    }
    $descriptions[$name] = $template.Replace($marker, $url)
}

[void][IO.Directory]::CreateDirectory($directory)
foreach ($name in $descriptions.Keys) {
    [IO.File]::WriteAllText((Join-Path $directory $name), $descriptions[$name], [Text.UTF8Encoding]::new($false))
}
