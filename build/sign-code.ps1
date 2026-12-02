#requires -Version 5.1

<#
.SYNOPSIS
    Code-signs the CS Little Helper executable using signtool.exe.

.DESCRIPTION
    Signs the published self-contained EXE with a Scania code-signing certificate.
    Requires the Windows SDK (signtool.exe) and a valid PFX certificate.

.PARAMETER ExePath
    Path to the executable to sign. Defaults to the publish output folder.

.PARAMETER PfxPath
    Path to the code-signing PFX certificate file.

.PARAMETER PfxPassword
    Password for the PFX certificate. If omitted, you will be prompted.

.PARAMETER TimeStampServer
    RFC 3161 timestamp server URL. Defaults to Microsoft's timestamp server.

.PARAMETER SignToolPath
    Path to signtool.exe. If omitted, the script searches common Windows SDK locations.

.PARAMETER Description
    Description embedded in the signature.

.PARAMETER DescriptionUrl
    URL with more information about the signed executable.

.EXAMPLE
    .\sign-code.ps1 -ExePath .\publish\CS Little Helper.exe -PfxPath .\cert\scania-codesign.pfx

.EXAMPLE
    .\sign-code.ps1 -ExePath .\publish\CS Little Helper.exe -PfxPath .\cert\scania-codesign.pfx -PfxPassword (Read-Host "Enter PFX password" -AsSecureString)
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [string]$ExePath = "bin\Release\net10.0-windows\win-x64\publish\CS Little Helper.exe",

    [Parameter(Mandatory = $true)]
    [string]$PfxPath,

    [Parameter(Mandatory = $false)]
    [securestring]$PfxPassword,

    [Parameter(Mandatory = $false)]
    [string]$TimeStampServer = "http://timestamp.digicert.com",

    [Parameter(Mandatory = $false)]
    [string]$SignToolPath,

    [Parameter(Mandatory = $false)]
    [string]$Description = "CS Little Helper - Scania IT Support Tool",

    [Parameter(Mandatory = $false)]
    [string]$DescriptionUrl = "https://gitlab.scania.com/MBU4QP/CSlittlehelperV2"
)

# --- Resolve the executable path --------------------------------------------
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Definition
$projectRoot = Split-Path -Parent $scriptDir
$resolvedExePath = Resolve-Path -Path $ExePath -ErrorAction Stop

if (-not (Test-Path -Path $resolvedExePath -PathType Leaf)) {
    throw "Executable not found: $resolvedExePath"
}

# --- Resolve the PFX certificate path ---------------------------------------
$resolvedPfxPath = Resolve-Path -Path $PfxPath -ErrorAction Stop

# --- Locate signtool.exe ----------------------------------------------------
if (-not $SignToolPath) {
    $candidatePaths = @(
        "C:\Program Files (x86)\Windows Kits\10\bin\10.0.*.0\x64\signtool.exe",
        "C:\Program Files (x86)\Windows Kits\10\bin\x64\signtool.exe",
        "C:\Program Files (x86)\Windows Kits\8.1\bin\x64\signtool.exe",
        "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe"
    )

    foreach ($pattern in $candidatePaths) {
        $matches = @(Get-ChildItem -Path $pattern -ErrorAction SilentlyContinue)
        if ($matches.Count -gt 0) {
            # Sort by version descending and pick the newest
            $SignToolPath = ($matches | Sort-Object -Property Version -Descending | Select-Object -First 1).FullName
            break
        }
    }
}

if (-not $SignToolPath -or -not (Test-Path -Path $SignToolPath -PathType Leaf)) {
    throw "signtool.exe not found. Install the Windows SDK or specify -SignToolPath."
}

Write-Host "Using signtool: $SignToolPath" -ForegroundColor Cyan

# --- Convert SecureString password to plain text ----------------------------
$passwordText = ""
if ($PfxPassword) {
    $ptr = [System.Runtime.InteropServices.Marshal]::SecureStringToCoTaskMemUnicode($PfxPassword)
    try {
        $passwordText = [System.Runtime.InteropServices.Marshal]::PtrToStringUni($ptr)
    }
    finally {
        [System.Runtime.InteropServices.Marshal]::ZeroFreeCoTaskMemUnicode($ptr)
    }
}

# --- Build signtool command -------------------------------------------------
$signArgs = @(
    "sign",
    "/a",                                               # Auto-select best certificate from store
    "/f", $resolvedPfxPath,                             # PFX file path
    "/t", $TimeStampServer,                             # RFC 3161 timestamp server
    "/fd", "SHA256",                                    # File digest algorithm
    "/td", "SHA256",                                    # Timestamp digest algorithm
    "/tr", $TimeStampServer,                            # RFC 3161 timestamp server (repeated for /tr)
    "/d", $Description,                                 # Description
    "/du", $DescriptionUrl,                             # Description URL
    $resolvedExePath                                    # File to sign
)

if ($passwordText) {
    $signArgs = @("/p", $passwordText) + $signArgs
}

# --- Execute signtool -------------------------------------------------------
Write-Host "Signing: $resolvedExePath" -ForegroundColor Cyan
Write-Host "Certificate: $resolvedPfxPath" -ForegroundColor Cyan

$process = Start-Process -FilePath $SignToolPath -ArgumentList ($signArgs -join " ") -Wait -NoNewWindow -PassThru

if ($process.ExitCode -ne 0) {
    throw "signtool.exe failed with exit code $($process.ExitCode)."
}

Write-Host "Code signing completed successfully." -ForegroundColor Green

# --- Verify the signature ---------------------------------------------------
Write-Host "Verifying signature..." -ForegroundColor Cyan
$verifyProcess = Start-Process -FilePath $SignToolPath -ArgumentList @("verify", "/pa", "/v", $resolvedExePath) -Wait -NoNewWindow -PassThru

if ($verifyProcess.ExitCode -ne 0) {
    Write-Warning "Signature verification returned exit code $($verifyProcess.ExitCode). The signature may still be valid but verification warnings were reported."
} else {
    Write-Host "Signature verified successfully." -ForegroundColor Green
}
