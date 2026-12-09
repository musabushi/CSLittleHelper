#Requires -Version 5.1
<#
.SYNOPSIS
    Builds the self-contained CS Little Helper EXE and optionally publishes it
    as a GitLab release with the ZIP attached.

.DESCRIPTION
    Requires a GitLab personal access token with the `api` scope in the
    GITLAB_TOKEN environment variable (or passed with -Token). The token is
    never written to disk. The release is created from the current commit and
    the built ZIP is uploaded to the project.

.EXAMPLE
    $env:GITLAB_TOKEN = '<personal access token>'
    .\build\publish-gitlab.ps1 -Version 1.0.0

.EXAMPLE
    # Build only, no upload
    .\build\publish-gitlab.ps1 -Version 1.0.0 -SkipRelease
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$Version = (Get-Date -Format 'yyyy.MM.dd-HHmm'),
    [string]$GitLabBaseUrl = 'https://gitlab.scania.com',
    [string]$ProjectPath = 'MBU4QP/CSlittlehelperV2',
    [string]$Token = $env:GITLAB_TOKEN,
    [switch]$SkipBuild,
    [switch]$SkipRelease
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$artifacts = Join-Path $repoRoot 'artifacts'
$publishDir = Join-Path $artifacts 'publish'
$zipName = "CSLittleHelper-$Version-$Runtime.zip"
$zipPath = Join-Path $artifacts $zipName
$tag = "v$Version"

if (-not $SkipBuild) {
    Write-Host "Publishing $Configuration $Runtime to $publishDir" -ForegroundColor Cyan
    if (Test-Path -LiteralPath $publishDir) {
        Remove-Item -LiteralPath $publishDir -Recurse -Force
    }

    $publishArgs = @(
        'publish', (Join-Path $repoRoot 'CSLittleHelper.csproj'),
        '-c', $Configuration,
        '-r', $Runtime,
        '--self-contained', 'true',
        '-p:PublishSingleFile=true',
        '-p:IncludeNativeLibrariesForSelfExtract=true',
        '-p:DebugType=None',
        '-p:DebugSymbols=false',
        '-o', $publishDir
    )

    # Optional signing: set CODESIGN_PFX_BASE64 and CODESIGN_PASSWORD in the
    # environment (for example as masked GitLab CI variables).
    $pfxTemp = $null
    if ($env:CODESIGN_PFX_BASE64) {
        if (-not $env:CODESIGN_PASSWORD) {
            throw 'CODESIGN_PFX_BASE64 is set but CODESIGN_PASSWORD is missing.'
        }

        $pfxTemp = Join-Path ([System.IO.Path]::GetTempPath()) "cslh-$([guid]::NewGuid().ToString('N')).pfx"
        [System.IO.File]::WriteAllBytes($pfxTemp, [Convert]::FromBase64String($env:CODESIGN_PFX_BASE64))
        $publishArgs += @('-p:CodeSignEnabled=true', "-p:CodeSignCertificatePath=$pfxTemp")
        Write-Host 'Code signing is enabled for this publish.' -ForegroundColor Cyan
    }

    try {
        & dotnet @publishArgs
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet publish failed with exit code $LASTEXITCODE."
        }
    }
    finally {
        if ($pfxTemp -and (Test-Path -LiteralPath $pfxTemp)) {
            Remove-Item -LiteralPath $pfxTemp -Force
        }
    }
}

if (-not (Test-Path -LiteralPath $publishDir)) {
    throw "Publish folder not found: $publishDir. Run without -SkipBuild first."
}

Write-Host "Creating $zipPath" -ForegroundColor Cyan
if (Test-Path -LiteralPath $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}
Compress-Archive -Path (Join-Path $publishDir '*') -DestinationPath $zipPath -CompressionLevel Optimal

$exe = Join-Path $publishDir 'CS Little Helper.exe'
if (Test-Path -LiteralPath $exe) {
    $signature = Get-AuthenticodeSignature -LiteralPath $exe
    Write-Host "Executable signature: $($signature.Status)" -ForegroundColor $(if ($signature.Status -eq 'Valid') { 'Green' } else { 'Yellow' })
}

if ($SkipRelease) {
    Write-Host "Built $zipPath" -ForegroundColor Green
    return
}

if ([string]::IsNullOrWhiteSpace($Token)) {
    throw 'Set GITLAB_TOKEN to a GitLab personal access token with the api scope, or use -SkipRelease.'
}

$apiBase = "$GitLabBaseUrl/api/v4/projects/$([uri]::EscapeDataString($ProjectPath))"
$headers = @{ 'PRIVATE-TOKEN' = $Token }
$commit = (& git -C $repoRoot rev-parse HEAD).Trim()
$description = @"
Self-contained Windows x64 build of CS Little Helper.

- Version: $Version
- Commit: $commit
- Built: $(Get-Date -Format 'yyyy-MM-dd HH:mm')

Run ``CS Little Helper.exe``. The build does not require a separate .NET installation.
"@

Write-Host "Uploading $zipName to GitLab" -ForegroundColor Cyan
$uploadJson = & curl.exe --silent --show-error --fail -X POST `
    -H "PRIVATE-TOKEN: $Token" `
    -F "file=@$zipPath" `
    "$apiBase/uploads"
if ($LASTEXITCODE -ne 0) {
    throw "GitLab upload failed with exit code $LASTEXITCODE."
}

$upload = $uploadJson | ConvertFrom-Json
$assetPath = if ($upload.PSObject.Properties['full_path']) { $upload.full_path } else { $upload.url }
$assetUrl = "$GitLabBaseUrl$assetPath"

# Create the tag if it does not exist yet. A 400/409 means it already exists.
try {
    Invoke-RestMethod -Method Post -Uri "$apiBase/repository/tags" -Headers $headers `
        -ContentType 'application/json' `
        -Body (@{ tag_name = $tag; ref = $commit } | ConvertTo-Json) | Out-Null
    Write-Host "Created tag $tag" -ForegroundColor Cyan
}
catch {
    Write-Host "Tag $tag already exists (or could not be created); continuing." -ForegroundColor Yellow
}

try {
    Invoke-RestMethod -Method Post -Uri "$apiBase/releases" -Headers $headers `
        -ContentType 'application/json' `
        -Body (@{
            name = "CS Little Helper $Version"
            tag_name = $tag
            description = $description
        } | ConvertTo-Json) | Out-Null
    Write-Host "Created release $tag" -ForegroundColor Cyan
}
catch {
    Write-Host "Release $tag already exists; adding the asset link to it." -ForegroundColor Yellow
}

Invoke-RestMethod -Method Post -Uri "$apiBase/releases/$([uri]::EscapeDataString($tag))/assets/links" `
    -Headers $headers -ContentType 'application/json' `
    -Body (@{
        name = $zipName
        url = $assetUrl
        link_type = 'package'
    } | ConvertTo-Json) | Out-Null

Write-Host "Released $tag with $zipName" -ForegroundColor Green
Write-Host "$GitLabBaseUrl/$ProjectPath/-/releases/$tag"
