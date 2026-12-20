param(
    [string]$UnityEditor,
    [string]$Filter = "",
    [switch]$WriteGolden
)

$ErrorActionPreference = "Stop"
$repository = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$package = Join-Path $repository "Unity"
$output = Join-Path $PSScriptRoot "bin"

function Find-UnityEditor {
    $hub = "C:\Program Files\Unity\Hub\Editor"
    Get-ChildItem $hub -Directory |
        Where-Object { $_.Name -match '^6\d{3}\.' } |
        Sort-Object { [version]($_.Name -replace '[a-z].*$', '') } -Descending |
        Select-Object -First 1 |
        ForEach-Object { Join-Path $_.FullName "Editor" }
}

function Invoke-Compiler([string]$ResponseFile) {
    & $dotnet $csc -nologo "@$ResponseFile"
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($ResponseFile)." }
}

function Write-ResponseFile([string]$Path, [string[]]$Lines) {
    [System.IO.File]::WriteAllLines($Path, $Lines)
}

function Quote([string]$Path) { '"' + $Path + '"' }

if (-not $UnityEditor) { $UnityEditor = Find-UnityEditor }
$data = Join-Path $UnityEditor "Data"
if (Test-Path (Join-Path $data "DotNetSdkRoslyn\csc.dll")) {
    $csc = Join-Path $data "DotNetSdkRoslyn\csc.dll"
    $runtimeRoot = Join-Path $data "NetCoreRuntime"
} else {
    $csc = (Get-ChildItem (Join-Path $data "DotNetSdk\sdk\*\Roslyn\bincore\csc.dll") | Select-Object -First 1).FullName
    $runtimeRoot = Join-Path $data "DotNetSdk"
}
$dotnet = Join-Path $runtimeRoot "dotnet.exe"
$runtime = Get-ChildItem (Join-Path $runtimeRoot "shared\Microsoft.NETCore.App") -Directory | Sort-Object Name -Descending | Select-Object -First 1
$nunit = Get-ChildItem (Join-Path $data "Resources\PackageManager\BuiltInPackages\com.unity.ext.nunit") -Recurse -Filter "nunit.framework.dll" | Select-Object -First 1
$protobuf = Join-Path $package "Runtime\Plugins\Google.Protobuf.3.33.4\lib\Google.Protobuf.dll"
$netstandard = Join-Path $data "NetStandard\ref\2.1.0\netstandard.dll"
$netstandardShims = Get-ChildItem (Join-Path $data "NetStandard\compat\2.1.0\shims\netstandard\*.dll")

Write-Host "Unity editor: $UnityEditor"
Write-Host ".NET runtime: $($runtime.Name)"
New-Item -ItemType Directory -Force $output | Out-Null

$sessionDll = Join-Path $output "MKA.GymVecEnv.Session.dll"
$sessionSources = Get-ChildItem (Join-Path $package "Runtime\Scripts\VecEnv\Session") -Recurse -Filter "*.cs"
$sessionResponse = Join-Path $output "session.rsp"
Write-ResponseFile $sessionResponse (@(
    "-target:library", "-langversion:9.0", "-nostdlib", "-deterministic", "-debug:portable", "-nowarn:1701,1702",
    "-r:$(Quote $netstandard)", "-r:$(Quote $protobuf)", "-out:$(Quote $sessionDll)"
) + ($netstandardShims | ForEach-Object { "-r:$(Quote $_.FullName)" }) + ($sessionSources | ForEach-Object { Quote $_.FullName }))
Invoke-Compiler $sessionResponse

$testsDll = Join-Path $output "GymVecEnvTests.dll"
$runtimeReferences = Get-ChildItem (Join-Path $runtime.FullName "*.dll") |
    Where-Object { $_.Name -match '^(System|Microsoft|netstandard|mscorlib)' -and $_.Name -notmatch 'Native' }
$testSources = @(Get-ChildItem (Join-Path $package "Tests\Editor") -Recurse -Filter "*.cs") + @(Get-Item (Join-Path $PSScriptRoot "TestRunner.cs"))
$testsResponse = Join-Path $output "tests.rsp"
Write-ResponseFile $testsResponse (@(
    "-target:exe", "-langversion:9.0", "-nostdlib", "-deterministic", "-debug:portable", "-nowarn:1701,1702",
    "-r:$(Quote $sessionDll)", "-r:$(Quote $nunit.FullName)", "-r:$(Quote $protobuf)", "-out:$(Quote $testsDll)"
) + ($runtimeReferences | ForEach-Object { "-r:$(Quote $_.FullName)" }) + ($testSources | ForEach-Object { Quote $_.FullName }))
Invoke-Compiler $testsResponse

Copy-Item $nunit.FullName, $protobuf $output -Force
$runtimeConfig = '{ "runtimeOptions": { "tfm": "net' + ($runtime.Name -replace '^(\d+\.\d+).*', '$1') + '", "framework": { "name": "Microsoft.NETCore.App", "version": "' + $runtime.Name + '" } } }'
[System.IO.File]::WriteAllText((Join-Path $output "GymVecEnvTests.runtimeconfig.json"), $runtimeConfig)

$env:GYMVECENV_GOLDEN_DIR = Join-Path $repository "Protobuf\golden"
$env:GYMVECENV_WRITE_GOLDEN = if ($WriteGolden) { "1" } else { "" }
& $dotnet exec $testsDll $Filter
exit $LASTEXITCODE
