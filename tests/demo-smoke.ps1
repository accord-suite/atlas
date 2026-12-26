$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http

function New-DemoClient {
    $handler = [System.Net.Http.HttpClientHandler]::new()
    $handler.UseCookies = $true
    $client = [System.Net.Http.HttpClient]::new($handler)
    $client.BaseAddress = [Uri]'http://127.0.0.1:5187'
    $client.DefaultRequestHeaders.Add('Origin', 'http://127.0.0.1:5187')
    return $client
}

function Assert-Status($response, $expected) {
    if ([int]$response.StatusCode -ne $expected) {
        throw "Expected HTTP $expected, received $([int]$response.StatusCode)."
    }
}

function Send-Json($client, $path, $json) {
    $content = [System.Net.Http.StringContent]::new($json, [System.Text.Encoding]::UTF8, 'application/json')
    try { return $client.PostAsync($path, $content).GetAwaiter().GetResult() }
    finally { $content.Dispose() }
}

$admin = New-DemoClient
$desk = New-DemoClient
try {
    Assert-Status ($admin.GetAsync('/api/status/summary').GetAwaiter().GetResult()) 401
    Assert-Status ($admin.GetAsync('/api/does-not-exist').GetAwaiter().GetResult()) 404
    $hostRequest = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Get, '/api/demo/personas')
    $hostRequest.Headers.Host = 'attacker.example:5187'
    Assert-Status ($admin.SendAsync($hostRequest).GetAwaiter().GetResult()) 403
    $hostRequest.Dispose()
    Assert-Status (Send-Json $admin '/api/demo/session' '{"personaId":"unknown"}') 400
    Assert-Status (Send-Json $admin '/api/demo/session' '{"personaId":"admin"}') 200
    Assert-Status (Send-Json $desk '/api/demo/session' '{"personaId":"desk"}') 200
    $session = $desk.GetAsync('/api/demo/session').GetAwaiter().GetResult()
    Assert-Status $session 200
    if (($session.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json).role -ne 'ServiceDesk') {
        throw 'Session did not retain the selected role.'
    }
    Assert-Status ($desk.PostAsync('/api/demo/outage', $null).GetAwaiter().GetResult()) 403
    $response = $admin.PostAsync('/api/demo/outage', $null).GetAwaiter().GetResult()
    Assert-Status $response 200
    $status = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    if (-not $status.outageActive -or $status.services[1].effectiveStatus -ne 'Outage' -or
        $status.services[2].effectiveStatus -ne 'Degraded') {
        throw 'Outage example returned unexpected statuses.'
    }
    $response = $admin.PostAsync('/api/demo/resolve', $null).GetAwaiter().GetResult()
    Assert-Status $response 200
    $status = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    if ($status.outageActive -or @($status.services | Where-Object { $_.effectiveStatus -ne 'Healthy' }).Count -ne 0) {
        throw 'Resolved example returned unexpected statuses.'
    }
    Assert-Status ($admin.PostAsync('/api/demo/sign-out', $null).GetAwaiter().GetResult()) 204
    Assert-Status ($admin.GetAsync('/api/status/summary').GetAwaiter().GetResult()) 401
    $desk.DefaultRequestHeaders.Remove('Origin') | Out-Null
    Assert-Status ($desk.PostAsync('/api/demo/sign-out', $null).GetAwaiter().GetResult()) 403
    $desk.DefaultRequestHeaders.Add('Origin', 'http://attacker.example')
    Assert-Status (Send-Json $desk '/api/demo/session' '{"personaId":"admin"}') 403
    Write-Host 'Demo smoke checks passed.'
}
finally {
    $admin.Dispose()
    $desk.Dispose()
}
