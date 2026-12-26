<#
.SYNOPSIS
  Runs PostgreSQL and a Redis-compatible cache on Windows without Docker.
.DESCRIPTION
  Uses the official portable PostgreSQL binaries and Microsoft Garnet, which speaks the Redis protocol.
  Everything lives in %LOCALAPPDATA%\nexus-dev: no administrator rights, no Windows services, and no
  database files inside a synchronised folder such as OneDrive.
  If you have Docker, use "docker compose up -d" instead.
#>
param(
    [Parameter(Mandatory)][ValidateSet('start', 'stop', 'status')][string]$Action
)

. "$PSScriptRoot\common.ps1"

$PgVersion = '17.7-2'
$DevHome = Join-Path $env:LOCALAPPDATA 'nexus-dev'
$PgHome = Join-Path $DevHome "postgresql-$PgVersion"
$PgBin = Join-Path $PgHome 'pgsql\bin'
$PgData = Join-Path $DevHome 'pgdata'
$PgLog = Join-Path $DevHome 'postgres.log'
$CachePidFile = Join-Path $DevHome 'garnet.pid'

function Install-Postgres {
    if (Test-Path (Join-Path $PgBin 'postgres.exe')) { return }

    $downloads = Join-Path $DevHome 'downloads'
    $archive = Join-Path $downloads "postgresql-$PgVersion.zip"
    New-Item -ItemType Directory -Force $downloads, $PgHome | Out-Null

    if (-not (Test-Path $archive)) {
        Write-Host "Downloading PostgreSQL $PgVersion (about 330 MB, once)..."
        & curl.exe -fL --retry 3 -o "$archive.part" "https://get.enterprisedb.com/postgresql/postgresql-$PgVersion-windows-x64-binaries.zip"
        Assert-ExitCode 'PostgreSQL download'
        Move-Item "$archive.part" $archive
    }

    Write-Host 'Extracting PostgreSQL...'
    & "$env:SystemRoot\System32\tar.exe" -xf $archive -C $PgHome pgsql/bin pgsql/lib pgsql/share
    Assert-ExitCode 'PostgreSQL extraction'
}

function Initialize-Cluster($settings) {
    if (Test-Path (Join-Path $PgData 'PG_VERSION')) { return }

    $passwordFile = Join-Path $DevHome 'initdb.pw'
    try {
        [IO.File]::WriteAllText($passwordFile, $settings.POSTGRES_PASSWORD)
        & "$PgBin\initdb.exe" -D $PgData -U $settings.POSTGRES_USER -A scram-sha-256 --pwfile=$passwordFile `
            --encoding=UTF8 --locale=C --locale-provider=icu --icu-locale=en-US | Out-Null
        Assert-ExitCode 'initdb'
    }
    finally {
        Remove-Item $passwordFile -Force -ErrorAction SilentlyContinue
    }
}

function Test-Postgres($settings) {
    & "$PgBin\pg_isready.exe" -q -h 127.0.0.1 -p $settings.POSTGRES_PORT
    return $LASTEXITCODE -eq 0
}

function Test-Port([int]$Port) {
    $client = New-Object Net.Sockets.TcpClient
    try { $client.Connect('127.0.0.1', $Port); return $true } catch { return $false } finally { $client.Dispose() }
}

function Test-PostgresRunning {
    if (-not (Test-Path (Join-Path $PgBin 'pg_ctl.exe'))) { return $false }
    & "$PgBin\pg_ctl.exe" -D $PgData status | Out-Null
    return $LASTEXITCODE -eq 0
}

function Get-CacheProcess {
    if (-not (Test-Path $CachePidFile)) { return $null }
    $process = Get-Process -Id ([int](Get-Content $CachePidFile)) -ErrorAction SilentlyContinue
    # Process ids are reused, so confirm this is still ours.
    if ($process -and $process.ProcessName -match 'dotnet|garnet') { return $process }
    return $null
}

function Start-Postgres($settings) {
    Install-Postgres
    Initialize-Cluster $settings

    if (-not (Test-PostgresRunning)) {
        if (Test-Port $settings.POSTGRES_PORT) {
            throw "Port $($settings.POSTGRES_PORT) is used by another program. Change POSTGRES_PORT in .env and run scripts/setup.ps1 again."
        }
        $serverOptions = "-p $($settings.POSTGRES_PORT) -c listen_addresses=127.0.0.1"
        $arguments = "start -w -t 60 -D `"$PgData`" -l `"$PgLog`" -o `"$serverOptions`""
        # Start-Process stops the server inheriting (and holding open) this console's handles.
        $starter = Start-Process "$PgBin\pg_ctl.exe" -ArgumentList $arguments -WindowStyle Hidden -PassThru
        $starter.WaitForExit()
        if (-not (Test-Postgres $settings)) { throw "PostgreSQL did not start. See $PgLog" }
    }

    $env:PGPASSWORD = $settings.POSTGRES_PASSWORD
    try {
        $connection = @('-h', '127.0.0.1', '-p', $settings.POSTGRES_PORT, '-U', $settings.POSTGRES_USER)
        $exists = & "$PgBin\psql.exe" @connection -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname = '$($settings.POSTGRES_DB)'"
        Assert-ExitCode 'Database lookup'
        if ($exists -ne '1') {
            & "$PgBin\createdb.exe" @connection $settings.POSTGRES_DB
            Assert-ExitCode 'createdb'
        }
    }
    finally {
        Remove-Item Env:\PGPASSWORD
    }
}

function Start-Cache($settings) {
    if (Get-CacheProcess) { return }
    if (Test-Port $settings.REDIS_PORT) {
        throw "Port $($settings.REDIS_PORT) is used by another program. Change REDIS_PORT in .env and run scripts/setup.ps1 again."
    }

    $arguments = "tool run garnet-server -- --bind 127.0.0.1 --port $($settings.REDIS_PORT) --memory 128m --index 16m"
    $process = Start-Process dotnet -ArgumentList $arguments -WorkingDirectory $RepoRoot -WindowStyle Hidden -PassThru
    Set-Content $CachePidFile $process.Id

    $deadline = (Get-Date).AddSeconds(30)
    while (-not (Test-Port $settings.REDIS_PORT)) {
        if ($process.HasExited -or (Get-Date) -gt $deadline) {
            throw 'The cache did not start. Run "dotnet tool restore", then "dotnet tool run garnet-server" to see the error.'
        }
        Start-Sleep -Milliseconds 200
    }
}

function Show-Status($settings) {
    $postgres = if (Test-PostgresRunning) { 'running' } else { 'stopped' }
    $cache = if (Get-CacheProcess) { 'running' } else { 'stopped' }
    Write-Host "PostgreSQL  127.0.0.1:$($settings.POSTGRES_PORT)  $postgres"
    Write-Host "Cache       127.0.0.1:$($settings.REDIS_PORT)  $cache"
}

$settings = Read-DotEnv
switch ($Action) {
    'start' {
        New-Item -ItemType Directory -Force $DevHome | Out-Null
        Start-Postgres $settings
        Start-Cache $settings
        Show-Status $settings
    }
    'stop' {
        if (Test-PostgresRunning) { & "$PgBin\pg_ctl.exe" -D $PgData stop -m fast | Out-Null }
        $process = Get-CacheProcess
        # /T also ends the server that "dotnet tool run" launched.
        if ($process) { & taskkill.exe /PID $process.Id /T /F | Out-Null }
        Remove-Item $CachePidFile -Force -ErrorAction SilentlyContinue
        Show-Status $settings
    }
    'status' { Show-Status $settings }
}
exit 0
