<#
Installer helper script to seed PharmaFlow API key using PharmaFlow.SetKey.exe in a non-interactive way.
Usage examples:

# From an installer that writes the API key to a temporary file (safer than passing on command-line):
$apiKeyFile = "C:\temp\pharmaflow_api.key"
$exe = "C:\Program Files\PharmaFlow\PharmaFlow.SetKey.exe"
if (-Not (Test-Path $exe)) { Write-Error "PharmaFlow.SetKey.exe not found at $exe"; exit 2 }
$secret = Get-Content -Raw -Path $apiKeyFile
# Pipe the secret into the seeder which reads stdin
$secret | & $exe --key GroqApiKey --stdin

# Or, when running as the target user from installer custom action, read from an environment variable:
if ($env:PHARMAFLOW_GROQ_KEY) {
    $env:PHARMAFLOW_GROQ_KEY | & $exe --key GroqApiKey --stdin
}

# Notes:
# - Prefer writing the API key to a temporary file with restrictive permissions and piping the file contents into the seeder.
# - Avoid placing the key as a literal argument on the command-line where it can be observed by other processes.
# - Run this script as the target user (or elevated if you intend to write global machine-wide credentials).
# - Adjust $exe path to match your installer output location.
# - This script assumes PharmaFlow.SetKey supports reading stdin (it does: use --stdin or pipe input).
#>

param(
    [string] $ExePath = "C:\Program Files\PharmaFlow\PharmaFlow.SetKey.exe",
    [string] $ApiKeyFile = "",
    [string] $EnvVarName = "PHARMAFLOW_GROQ_KEY",
    [string] $KeyName = "GroqApiKey",
    [string] $UserId = "" # optional
)

if (-Not (Test-Path $ExePath)) {
    Write-Error "Seeder executable not found at: $ExePath"
    exit 2
}

if ($ApiKeyFile -and (Test-Path $ApiKeyFile)) {
    $secret = Get-Content -Raw -Path $ApiKeyFile
    $secret | & $ExePath --key $KeyName --stdin @($([string]::IsNullOrEmpty($UserId) ? @() : @("--userid", $UserId)))
    exit $LASTEXITCODE
}

if ($env:$EnvVarName) {
    $env:$EnvVarName | & $ExePath --key $KeyName --stdin @($([string]::IsNullOrEmpty($UserId) ? @() : @("--userid", $UserId)))
    exit $LASTEXITCODE
}

Write-Error "No API key provided. Provide via --ApiKeyFile or set environment variable $EnvVarName." 
exit 1
