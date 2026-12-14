<#
.SYNOPSIS
    Builds Velopack installers and update packages for both apps, and optionally uploads them to GitHub Releases.

.EXAMPLE
    # Build only (output in .\releases), to try the installers locally:
    .\scripts\release.ps1 -Version 1.0.1

.EXAMPLE
    # Build and publish the GitHub release v1.0.1 (normally done by the Release workflow):
    .\scripts\release.ps1 -Version 1.0.1 -Token $env:GITHUB_TOKEN
#>
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $Token,
    # Where installers and update packages are written. Defaults to .\releases.
    [string] $OutputDir
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutputDir) { $OutputDir = Join-Path $root 'releases' }
$repoUrl = 'https://github.com/beaverDamDemo/chromatic-csharp-windows-apps'
# vpk targets .NET 10; let it run on newer runtimes too.
$env:DOTNET_ROLL_FORWARD = 'Major'

# Title names the installed shortcuts; it must match the title passed to ShortcutSetup.OfferChoice in each app.
$apps = @(
    @{ Id = 'ChromaticEditor'; Title = 'Chromatic Editor'; Channel = 'editor'; Icon = 'ChromaticEditor\Assets\ChromaticEditor.ico' },
    @{ Id = 'ChromaticTables'; Title = 'Chromatic Tables'; Channel = 'tables'; Icon = 'ChromaticTables\Assets\ChromaticTables.ico' }
)

function Invoke-Checked {
    & $args[0] $args[1..($args.Length - 1)]
    if ($LASTEXITCODE -ne 0) { throw "Command failed ($LASTEXITCODE): $($args -join ' ')" }
}

foreach ($app in $apps) {
    $publishDir = Join-Path $root "publish\velopack\$($app.Id)"
    $releaseDir = Join-Path $OutputDir $app.Channel
    if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }

    Write-Host "== $($app.Title) $Version" -ForegroundColor Cyan
    Invoke-Checked dotnet publish (Join-Path $root "$($app.Id)\$($app.Id).csproj") -c Release -r win-x64 --self-contained `
        "-p:Version=$Version" -o $publishDir

    if ($Token) {
        # Fetch the previous release so vpk can build a small delta update. Fails harmlessly on the first release.
        & vpk download github --repoUrl $repoUrl --channel $app.Channel --token $Token -o $releaseDir
    }

    $packArgs = @('pack', '--packId', $app.Id, '--packVersion', $Version, '--packDir', $publishDir,
        '--mainExe', "$($app.Id).exe", '--packTitle', $app.Title, '--channel', $app.Channel, '--runtime', 'win-x64', '-o', $releaseDir)
    if ($app.Icon) { $packArgs += @('--icon', (Join-Path $root $app.Icon)) }
    # Besides Setup.exe (per user, no admin rights), build an .msi that installs into Program Files for all users.
    $packArgs += @('--msi', '--instLocation', 'PerMachine')
    Invoke-Checked vpk @packArgs

    if ($Token) {
        # Both apps share one release (tag v<Version>); --merge adds the second app's files to it.
        Invoke-Checked vpk upload github --repoUrl $repoUrl --token $Token --channel $app.Channel -o $releaseDir `
            --tag "v$Version" --releaseName "Chromatic apps $Version" --publish --merge
    }
}

Write-Host "Done. Installers are in $OutputDir" -ForegroundColor Green
