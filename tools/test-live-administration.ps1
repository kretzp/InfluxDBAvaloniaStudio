[CmdletBinding()]
param([ValidateSet('Debug', 'Release')][string]$Configuration = 'Release', [ValidateSet('All','V1','V2','V3')][string]$Profile = 'All')
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$images = @{
    V1 = 'influxdb@sha256:299ebda2c7e308dbef42e26ac9b8fd1d9b3bcb8a0aee80c6509aa0219c1d0290'
    V2 = 'influxdb@sha256:b8d940ca9376f85118260f5b6bd236b8a00b1749c3350c5578d4cde8e27f31f2'
    V3 = 'influxdb@sha256:624d69bca6bf6fb174aca5a974e1d96e5c5486994e6ae35bc9b4fe02b9520076'
}
$run = [Guid]::NewGuid().ToString('N')
$containers = [Collections.Generic.List[string]]::new()
$names = @('INFLUX_ADMIN_RUN','INFLUX_ADMIN_USER','INFLUX_ADMIN_PASSWORD','INFLUX_ADMIN_V1_URL','INFLUX_ADMIN_V2_URL','INFLUX_ADMIN_V2_TOKEN','INFLUX_ADMIN_V2_ORGID','INFLUX_ADMIN_V2_BUCKET','INFLUX_ADMIN_V3_URL','INFLUX_ADMIN_V3_TOKEN','INFLUXDB_ADMIN_USER','INFLUXDB_ADMIN_PASSWORD')
$saved = @{}; foreach ($key in $names) { $saved[$key] = [Environment]::GetEnvironmentVariable($key,'Process'); [Environment]::SetEnvironmentVariable($key,$null,'Process') }
$tokenFile = $null
$records = @()
Push-Location $repo
try {
    & dotnet restore --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Locked restore failed.' }
    $os = & docker info --format '{{.OSType}}'
    if ($LASTEXITCODE -ne 0 -or $os -ne 'linux') { throw 'A Linux Docker engine is required. Live checks are not silently skipped.' }
    $env:INFLUX_ADMIN_RUN = $run; $env:INFLUX_ADMIN_USER = 'studio_admin'; $env:INFLUX_ADMIN_PASSWORD = [Guid]::NewGuid().ToString('N')
    $env:INFLUXDB_ADMIN_USER = $env:INFLUX_ADMIN_USER; $env:INFLUXDB_ADMIN_PASSWORD = $env:INFLUX_ADMIN_PASSWORD
    $profiles = if ($Profile -eq 'All') { @('V1','V2','V3') } else { @($Profile) }
    foreach ($generation in $profiles) {
        $image = $images[$generation]
        & docker image inspect $image --format '{{.Id}}' *> $null
        if ($LASTEXITCODE -ne 0) { & docker pull $image; if ($LASTEXITCODE -ne 0) { throw 'Pinned test image unavailable.' } }
        $name = "influx-avalonia-admin-$run-$($generation.ToLowerInvariant())"
        $portInside = if ($generation -eq 'V3') { '8181' } else { '8086' }
        $arguments = @('create','--name',$name,'--label',"influx-avalonia.admin-run=$run",'-p',"127.0.0.1::${portInside}")
        if ($generation -eq 'V1') { $arguments += @('-e','INFLUXDB_HTTP_AUTH_ENABLED=true','-e','INFLUXDB_ADMIN_USER','-e','INFLUXDB_ADMIN_PASSWORD','-e','INFLUXDB_REPORTING_DISABLED=true') }
        $arguments += $image
        if ($generation -eq 'V3') {
            $env:INFLUX_ADMIN_V3_TOKEN = 'apiv3_' + [Guid]::NewGuid().ToString('N') + [Guid]::NewGuid().ToString('N')
            $tokenFile = [IO.Path]::GetTempFileName()
            [IO.File]::WriteAllText($tokenFile,(@{ token=$env:INFLUX_ADMIN_V3_TOKEN; name='_admin' } | ConvertTo-Json),[Text.UTF8Encoding]::new($false))
            $arguments += @('influxdb3','serve','--node-id=avalonia-admin-test','--object-store=memory','--admin-token-file=/tmp/admin-test.json','--disable-package-management')
        }
        $null = & docker @arguments
        if ($LASTEXITCODE -ne 0) { throw "Could not create $generation test container." }
        $containers.Add($name)
        if ($generation -eq 'V3') {
            & docker cp $tokenFile "${name}:/tmp/admin-test.json"
            if ($LASTEXITCODE -ne 0) { throw 'Could not provision disposable Core token.' }
            Remove-Item -LiteralPath $tokenFile; $tokenFile=$null
        }
        $null = & docker start $name
        if ($LASTEXITCODE -ne 0) { throw 'Could not start test container.' }
        $port = & docker inspect --format "{{(index (index .NetworkSettings.Ports `"${portInside}/tcp`") 0).HostPort}}" $name
        if ($LASTEXITCODE -ne 0 -or $port -notmatch '^\d+$') { throw 'Could not determine loopback test port.' }
        $url = "http://127.0.0.1:$port"
        [Environment]::SetEnvironmentVariable("INFLUX_ADMIN_${generation}_URL",$url,'Process')
        $deadline = [DateTime]::UtcNow.AddSeconds(90); $ready=$false
        while ([DateTime]::UtcNow -lt $deadline) {
            try {
                if ($generation -eq 'V3') { $null=Invoke-RestMethod "$url/api/v3/configure/database?format=json" -Headers @{Authorization="Bearer $env:INFLUX_ADMIN_V3_TOKEN"} -TimeoutSec 2 }
                elseif ($generation -eq 'V1') {
                    $auth = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("${env:INFLUX_ADMIN_USER}:${env:INFLUX_ADMIN_PASSWORD}"))
                    $response=Invoke-RestMethod "$url/query?q=SHOW%20USERS" -Headers @{Authorization="Basic $auth"} -TimeoutSec 2
                    if (!$response.results[0].series) { throw 'V1 bootstrap not complete.' }
                } else { $health=Invoke-RestMethod "$url/health" -TimeoutSec 2; if ($health.status -ne 'pass') { throw 'Not ready.' } }
                $ready=$true; break
            } catch { Start-Sleep -Milliseconds 500 }
        }
        if (!$ready) { throw "$generation did not become ready within 90 seconds." }
        if ($generation -eq 'V2') {
            $env:INFLUX_ADMIN_V2_TOKEN = [Guid]::NewGuid().ToString('N') + [Guid]::NewGuid().ToString('N')
            $env:INFLUX_ADMIN_V2_BUCKET = "baseline-$run"
            $body=@{username=$env:INFLUX_ADMIN_USER;password=$env:INFLUX_ADMIN_PASSWORD;org="admin-test-$run";bucket=$env:INFLUX_ADMIN_V2_BUCKET;token=$env:INFLUX_ADMIN_V2_TOKEN}|ConvertTo-Json
            $setup=Invoke-RestMethod "$url/api/v2/setup" -Method Post -ContentType 'application/json' -Body $body
            $env:INFLUX_ADMIN_V2_ORGID = $setup.org.id
        }
        $version = if ($generation -eq 'V3') { '3.12.0' } elseif ($generation -eq 'V2') { '2.7.12' } else { '1.8.10' }
        $records += @{profile=$generation;version=$version;image=$image;endpoint=$url}
        Write-Host "$generation $version ready on loopback port $port."
    }
    $reports="artifacts/live-administration/$run"; $null=New-Item -ItemType Directory -Force $reports
    $records | ConvertTo-Json -Depth 4 | Set-Content "$reports/servers.json"
    $filter = if ($Profile -eq 'All') { 'Suite=LiveAdministration' } else { "Suite=LiveAdministration&Profile=$Profile" }
    & dotnet test tests/InfluxDBAvaloniaStudio.Desktop.Tests --no-restore -c $Configuration --filter $filter --logger trx --results-directory $reports -warnaserror
    if ($LASTEXITCODE -ne 0) { throw "Live administration tests failed. Reports: $reports" }
    $report = Get-ChildItem -LiteralPath $reports -Filter '*.trx' | Select-Object -First 1
    if (!$report) { throw 'Live test result file missing.' }
    [xml]$result = Get-Content -LiteralPath $report.FullName -Raw
    $counts = $result.TestRun.ResultSummary.Counters
    $expected = switch ($Profile) { 'All' { 8 }; 'V1' { 4 }; 'V2' { 2 }; 'V3' { 2 } }
    if ([int]$counts.passed -ne $expected -or [int]$counts.total -ne $expected -or [int]$counts.notExecuted -ne 0) {
        throw 'Live tests were missing, skipped or unsuccessful.'
    }
    Write-Host "Live administration PASS ($expected/$expected, no skips). Reports: $reports"
} finally {
    foreach ($name in $containers) {
        $label = & docker inspect --format '{{index .Config.Labels "influx-avalonia.admin-run"}}' $name 2>$null
        if ($LASTEXITCODE -eq 0 -and $label -eq $run) { $null = & docker rm -f -v $name }
        else { Write-Warning "Could not verify ownership for cleanup: $name" }
    }
    if ($tokenFile -and (Test-Path -LiteralPath $tokenFile)) { Remove-Item -LiteralPath $tokenFile }
    foreach ($key in $names) { [Environment]::SetEnvironmentVariable($key,$saved[$key],'Process') }
    Pop-Location
}
