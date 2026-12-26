<#
.SYNOPSIS
  Prepares a fresh clone: creates .env, stores the API's settings in user secrets, installs packages.
  Safe to run again; values already in .env are kept.
#>
. "$PSScriptRoot\common.ps1"

function New-Secret {
    $bytes = New-Object byte[] 32
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    $random.GetBytes($bytes)
    $random.Dispose()
    return $bytes
}

function New-SettingValue([string]$Name) {
    # The API expects its signing key as Base64. Hexadecimal is safe everywhere else, including connection strings.
    if ($Name -eq 'AUTH_SIGNING_KEY') { return [Convert]::ToBase64String((New-Secret)) }
    return [BitConverter]::ToString((New-Secret), 0, 24).Replace('-', '').ToLowerInvariant()
}

# Creates .env, or adds the settings that a newer version of NEXUS introduced. Existing values are never changed.
$existing = if (Test-Path $EnvFile) { Read-DotEnv } else { $null }
$lines = New-Object Collections.Generic.List[string]
foreach ($line in Get-Content (Join-Path $RepoRoot '.env.example')) {
    if ($line -match '^([A-Z_]+)=(.*)$') {
        $name = $Matches[1]
        if ($existing -and $existing.ContainsKey($name)) { continue }
        $value = $Matches[2]
        if ($value -eq '__GENERATED_BY_SETUP__') { $value = New-SettingValue $name }
        $lines.Add("$name=$value")
        if ($existing) { Write-Host "Added $name to .env." }
    }
    elseif (-not $existing) { $lines.Add($line) }
}
if (-not $existing) {
    [IO.File]::WriteAllLines($EnvFile, $lines)
    Write-Host 'Created .env with generated secrets.'
}
elseif ($lines.Count -gt 0) {
    [IO.File]::AppendAllText($EnvFile, "`n" + ($lines -join "`n") + "`n")
}

$settings = Read-DotEnv
$secrets = @{
    'ConnectionStrings:Database' = "Host=127.0.0.1;Port=$($settings.POSTGRES_PORT);Database=$($settings.POSTGRES_DB);Username=$($settings.POSTGRES_USER);Password=$($settings.POSTGRES_PASSWORD)"
    'ConnectionStrings:Redis'    = "127.0.0.1:$($settings.REDIS_PORT)"
    'Auth:SigningKey'            = $settings.AUTH_SIGNING_KEY
    'Seed:DemoPassword'          = $settings.DEMO_PASSWORD
}

Push-Location $RepoRoot
try {
    foreach ($key in $secrets.Keys) {
        & dotnet user-secrets set $key $secrets[$key] --project backend/src/Nexus.Api | Out-Null
        Assert-ExitCode "Storing $key"
    }
    Write-Host 'Stored connection strings, signing key and demo password in .NET user secrets.'

    & dotnet tool restore; Assert-ExitCode 'dotnet tool restore'
    & dotnet restore backend/Nexus.sln; Assert-ExitCode 'dotnet restore'
    & npm.cmd ci --prefix frontend; Assert-ExitCode 'npm ci (if the web app is running, stop it and try again)'
}
finally {
    Pop-Location
}

Write-Host ''
Write-Host 'Next: start the infrastructure, then apply migrations.'
Write-Host '  docker compose up -d      (or, without Docker: scripts\infra.ps1 start)'
Write-Host '  dotnet run --project backend/src/Nexus.Api -- --migrate --seed'
