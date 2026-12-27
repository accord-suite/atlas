$ErrorActionPreference = 'Stop'
if (-not $env:ConnectionStrings__Demo) {
    throw 'Set ConnectionStrings__Demo to a dedicated, initialized demo database.'
}

$repo = Split-Path $PSScriptRoot -Parent
$apiDirectory = Join-Path $repo 'src\Accord.Api'
$assembly = Join-Path $apiDirectory 'bin\Debug\net10.0\Accord.Api.dll'
if (-not (Test-Path $assembly)) {
    throw 'Build the solution before running the persistence test.'
}

$listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 5187)
try { $listener.Start() }
finally { $listener.Stop() }

function Start-DemoApi([string] $connectionString) {
    $startInfo = [System.Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = (Get-Command dotnet).Source
    $startInfo.Arguments = "`"$assembly`""
    $startInfo.WorkingDirectory = $apiDirectory
    $startInfo.UseShellExecute = $false
    $startInfo.EnvironmentVariables['ASPNETCORE_ENVIRONMENT'] = 'Development'
    $startInfo.EnvironmentVariables['ConnectionStrings__Demo'] = $connectionString
    $process = [System.Diagnostics.Process]::Start($startInfo)
    for ($i = 0; $i -lt 30; $i++) {
        if ($process.HasExited) { throw 'The demo API exited before becoming ready.' }
        try {
            $response = Invoke-WebRequest 'http://127.0.0.1:5187/api/demo/personas' -UseBasicParsing -TimeoutSec 2
            if ($response.StatusCode -eq 200) { return $process }
        }
        catch [System.Net.WebException] {
            Start-Sleep -Seconds 1
        }
    }
    Stop-Process -Id $process.Id
    throw 'The demo API did not become ready.'
}

function Stop-DemoApi($process) {
    if ($null -ne $process -and -not $process.HasExited) {
        Stop-Process -Id $process.Id
        $process.WaitForExit()
    }
}

$headers = @{ Origin = 'http://127.0.0.1:5187' }
$process = $null
try {
    $missingDatabase = 'accord_missing_' + [Guid]::NewGuid().ToString('N')
    $process = Start-DemoApi "$env:ConnectionStrings__Demo;Database=$missingDatabase;Timeout=2"
    Add-Type -AssemblyName System.Net.Http
    $healthClient = [System.Net.Http.HttpClient]::new()
    try {
        $live = $healthClient.GetAsync('http://127.0.0.1:5187/health/live').GetAwaiter().GetResult()
        $ready = $healthClient.GetAsync('http://127.0.0.1:5187/health/ready').GetAwaiter().GetResult()
        if ([int]$live.StatusCode -ne 200 -or [int]$ready.StatusCode -ne 503) {
            throw 'Health checks did not distinguish an unavailable database from a live process.'
        }
    }
    finally { $healthClient.Dispose() }
    Stop-DemoApi $process
    $process = Start-DemoApi $env:ConnectionStrings__Demo
    Invoke-RestMethod 'http://127.0.0.1:5187/api/demo/session' -Method Post -Headers $headers -ContentType 'application/json' -Body '{"personaId":"admin"}' -SessionVariable demo | Out-Null
    $name = 'Persistence test ' + [Guid]::NewGuid().ToString()
    $body = @{ name = $name; kind = 'UserApplication' } | ConvertTo-Json
    $status = Invoke-RestMethod 'http://127.0.0.1:5187/api/demo/services' -Method Post -Headers $headers -ContentType 'application/json' -Body $body -WebSession $demo
    $node = $status.services | Where-Object { $_.name -eq $name }
    $database = $status.services | Where-Object { $_.name -eq 'Demo database' }
    if ($null -eq $node -or $null -eq $database) { throw 'Expected demo services were not returned.' }
    $edge = @{ sourceId = $database.id; targetId = $node.id; severity = 'Soft' } | ConvertTo-Json
    Invoke-RestMethod 'http://127.0.0.1:5187/api/demo/dependencies' -Method Post -Headers $headers -ContentType 'application/json' -Body $edge -WebSession $demo | Out-Null
    Invoke-RestMethod 'http://127.0.0.1:5187/api/demo/outage' -Method Post -Headers $headers -WebSession $demo | Out-Null
    $incidentTitle = 'Persistence incident ' + [Guid]::NewGuid().ToString()
    $incidentBody = @{ nodeId = $node.id; title = $incidentTitle; severity = 'Degraded' } | ConvertTo-Json
    $status = Invoke-RestMethod 'http://127.0.0.1:5187/api/demo/incidents' -Method Post -Headers $headers -ContentType 'application/json' -Body $incidentBody -WebSession $demo
    $incident = $status.incidents | Where-Object { $_.title -eq $incidentTitle }
    if ($null -eq $incident) { throw 'Expected incident was not returned.' }
    $updateBody = @{ message = 'Persistence test update' } | ConvertTo-Json
    Invoke-RestMethod "http://127.0.0.1:5187/api/demo/incidents/$($incident.id)/updates" -Method Post -Headers $headers -ContentType 'application/json' -Body $updateBody -WebSession $demo | Out-Null

    Stop-DemoApi $process
    $process = Start-DemoApi $env:ConnectionStrings__Demo
    Invoke-RestMethod 'http://127.0.0.1:5187/api/demo/session' -Method Post -Headers $headers -ContentType 'application/json' -Body '{"personaId":"admin"}' -SessionVariable demo | Out-Null
    $status = Invoke-RestMethod 'http://127.0.0.1:5187/api/status/summary' -WebSession $demo
    $persistedNode = $status.services | Where-Object { $_.id -eq $node.id }
    $persistedEdge = $status.edges | Where-Object { $_.sourceId -eq $database.id -and $_.targetId -eq $node.id -and $_.severity -eq 'Soft' }
    $persistedIncident = $status.incidents | Where-Object { $_.id -eq $incident.id -and $null -eq $_.resolvedAt }
    if (-not $status.outageActive -or $persistedNode.directStatus -ne 'Degraded' -or $persistedNode.effectiveStatus -ne 'Degraded' -or
        $null -eq $persistedEdge -or $null -eq $persistedIncident) {
        throw 'The service, dependency, or active incidents did not survive the API restart.'
    }
    $updates = @(Invoke-RestMethod "http://127.0.0.1:5187/api/demo/incidents/$($incident.id)/updates" -WebSession $demo)
    if ($updates.Count -ne 1 -or $updates[0].message -ne 'Persistence test update') {
        throw 'The incident update did not survive the API restart.'
    }
    Invoke-RestMethod 'http://127.0.0.1:5187/api/demo/resolve' -Method Post -Headers $headers -WebSession $demo | Out-Null
    Invoke-RestMethod "http://127.0.0.1:5187/api/demo/incidents/$($incident.id)/resolve" -Method Post -Headers $headers -WebSession $demo | Out-Null
    Write-Host 'Persistence across API restart verified.'
}
finally {
    Stop-DemoApi $process
}
