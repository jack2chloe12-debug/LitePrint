# PowerShell 7, Windows x64, .NET 10 SDK
param([string]$Source)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$project = 'src/LitePrint.App/LitePrint.App.csproj'
$version = ([xml](Get-Content -LiteralPath $project -Raw -Encoding utf8)).Project.PropertyGroup.Version
$restore = @()
if ($Source) { $restore = @('--source', $Source) }
$run = Join-Path 'dist' ($version + '-' + [guid]::NewGuid().ToString('N').Substring(0,8))
$out = (New-Item -ItemType Directory -Path $run).FullName
$hashes = foreach ($legacy in @($false, $true)) {
    $target = if ($legacy) { 'net6.0-windows' } else { 'net10.0-windows' }
    $platform = if ($legacy) { 'win7-x64' } else { 'win-x64' }
    $name = "LitePrint-$version-$platform"
    $raw = Join-Path $out "raw-$platform"
    dotnet publish $project -c Release -f $target -p:IncludeWin7=$legacy -r win-x64 --self-contained true -o $raw @restore -v q | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Publish failed: $platform" }
    $stage = Join-Path $out $name
    Copy-Item $raw $stage -Recurse -Exclude *.pdb
    Copy-Item LICENSE, THIRD-PARTY-NOTICES.txt, licenses, SECURITY.md, CHANGELOG.md -Destination $stage -Recurse
    Copy-Item 'docs/使用指南.md' -Destination $stage
    $zip = "$stage-green.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $(Split-Path $zip -Leaf)"
}
$hashes | Set-Content (Join-Path $out SHA256SUMS.txt) -Encoding utf8NoBOM
Write-Output $out
