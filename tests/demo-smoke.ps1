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
$partner = New-DemoClient
try {
    Assert-Status ($admin.GetAsync('/health/live').GetAwaiter().GetResult()) 200
    Assert-Status ($admin.GetAsync('/health/ready').GetAwaiter().GetResult()) 200
    Assert-Status ($admin.GetAsync('/api/status/summary').GetAwaiter().GetResult()) 401
    Assert-Status ($admin.GetAsync('/api/does-not-exist').GetAwaiter().GetResult()) 404
    $hostRequest = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Get, '/api/demo/personas')
    $hostRequest.Headers.Host = 'attacker.example:5187'
    Assert-Status ($admin.SendAsync($hostRequest).GetAwaiter().GetResult()) 403
    $hostRequest.Dispose()
    Assert-Status (Send-Json $admin '/api/demo/session' '{"personaId":"unknown"}') 400
    Assert-Status (Send-Json $admin '/api/demo/session' '{') 400
    Assert-Status (Send-Json $admin '/api/demo/session' 'null') 400
    Assert-Status (Send-Json $admin '/api/demo/session' '') 400
    $wrongContentType = [System.Net.Http.StringContent]::new('{}', [System.Text.Encoding]::UTF8, 'text/plain')
    try { Assert-Status ($admin.PostAsync('/api/demo/session', $wrongContentType).GetAwaiter().GetResult()) 415 }
    finally { $wrongContentType.Dispose() }
    Assert-Status (Send-Json $admin '/api/demo/session' '{"personaId":"admin"}') 200
    Assert-Status (Send-Json $desk '/api/demo/session' '{"personaId":"desk"}') 200
    Assert-Status (Send-Json $partner '/api/demo/session' '{"personaId":"partner"}') 200
    $partnerResponse = $partner.GetAsync('/api/status/summary').GetAwaiter().GetResult()
    Assert-Status $partnerResponse 200
    $partnerStatus = $partnerResponse.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    $reference = $partnerStatus.services | Where-Object { $_.name -eq 'Demo database' }
    $edgesWithReferenceConsumer = @($partnerStatus.edges | Where-Object {
        $edge = $_
        $consumer = $partnerStatus.services | Where-Object { $_.id -eq $edge.targetId }
        $null -eq $consumer.directStatus
    })
    if (($reference.PSObject.Properties.Name | Sort-Object) -join ',' -ne 'effectiveStatus,id,kind,name' -or
        $partnerStatus.PSObject.Properties.Name -contains 'outageActive' -or
        $edgesWithReferenceConsumer.Count -ne 0) {
        throw 'Reference-only response exposed fields or relationships beyond the permitted stub.'
    }
    $session = $desk.GetAsync('/api/demo/session').GetAwaiter().GetResult()
    Assert-Status $session 200
    if (($session.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json).role -ne 'ServiceDesk') {
        throw 'Session did not retain the selected role.'
    }
    Assert-Status ($desk.PostAsync('/api/demo/outage', $null).GetAwaiter().GetResult()) 403
    Assert-Status (Send-Json $desk '/api/demo/services' '{"name":"Denied","kind":"UserApplication"}') 403
    Assert-Status (Send-Json $partner '/api/demo/services' '{"name":"Denied","kind":"BusinessService"}') 400
    Assert-Status (Send-Json $admin '/api/demo/services' '{"name":" ","kind":"UserApplication"}') 400
    $response = $admin.PostAsync('/api/demo/outage', $null).GetAwaiter().GetResult()
    Assert-Status $response 200
    $status = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    if (-not $status.outageActive -or $status.services[1].effectiveStatus -ne 'Outage' -or
        $status.services[2].effectiveStatus -ne 'Degraded') {
        throw 'Outage example returned unexpected statuses.'
    }
    $suffix = [Guid]::NewGuid().ToString()
    $name1 = "Demo dependency test A $suffix"
    $name2 = "Demo dependency test B $suffix"
    Assert-Status (Send-Json $partner '/api/demo/services' (@{ name = $name1; kind = 'UserApplication' } | ConvertTo-Json)) 200
    $response = Send-Json $partner '/api/demo/services' (@{ name = $name2; kind = 'UserApplication' } | ConvertTo-Json)
    Assert-Status $response 200
    $graph = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    $catalogue = ($graph.services | Where-Object { $_.name -eq 'Course catalogue' }).id
    $portal = ($graph.services | Where-Object { $_.name -eq 'Student portal' }).id
    $business = ($graph.services | Where-Object { $_.name -eq 'Student services' }).id
    $node1 = ($graph.services | Where-Object { $_.name -eq $name1 }).id
    $node2 = ($graph.services | Where-Object { $_.name -eq $name2 }).id
    if (($graph.services | Where-Object { $_.id -eq $node1 }).accessLevel -ne 'Owner') {
        throw 'Partner-created service did not grant ownership.'
    }
    Assert-Status (Send-Json $partner "/api/demo/services/$catalogue/partner-access" '{"accessLevel":4}') 403
    Assert-Status (Send-Json $partner '/api/demo/dependencies' (@{ sourceId = $node1; targetId = $portal; severity = 'Hard' } | ConvertTo-Json)) 403
    $privateName = "Restricted service $suffix"
    $response = Send-Json $admin '/api/demo/services' (@{ name = $privateName; kind = 'UserApplication' } | ConvertTo-Json)
    Assert-Status $response 200
    $adminGraph = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    $privateId = ($adminGraph.services | Where-Object { $_.name -eq $privateName }).id
    $response = $partner.GetAsync('/api/status/summary').GetAwaiter().GetResult()
    $partnerGraph = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    if (@($partnerGraph.services | Where-Object { $_.id -eq $privateId }).Count -ne 0) {
        throw 'Restricted service leaked without a grant.'
    }
    Assert-Status (Send-Json $partner '/api/demo/dependencies' (@{ sourceId = $privateId; targetId = $node1; severity = 'Hard' } | ConvertTo-Json)) 403
    Assert-Status (Send-Json $admin "/api/demo/services/$privateId/partner-access" '{"accessLevel":2}') 200
    $response = $partner.GetAsync('/api/status/summary').GetAwaiter().GetResult()
    $partnerGraph = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    if (($partnerGraph.services | Where-Object { $_.id -eq $privateId }).accessLevel -ne 'Read') {
        throw 'Read grant did not expose the service.'
    }
    Assert-Status (Send-Json $partner "/api/demo/services/$privateId/partner-access" '{"accessLevel":4}') 403
    Assert-Status (Send-Json $admin "/api/demo/services/$privateId/partner-access" '{"accessLevel":0}') 200
    $response = $partner.GetAsync('/api/status/summary').GetAwaiter().GetResult()
    $partnerGraph = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    if (@($partnerGraph.services | Where-Object { $_.id -eq $privateId }).Count -ne 0) {
        throw 'Revoked access remained visible.'
    }
    Assert-Status (Send-Json $partner '/api/demo/dependencies' (@{ sourceId = $catalogue; targetId = $node1; severity = 'Hard' } | ConvertTo-Json)) 200
    $edge = @{ sourceId = $node1; targetId = $node2; severity = 'Hard' } | ConvertTo-Json
    $response = Send-Json $admin '/api/demo/dependencies' $edge
    Assert-Status $response 200
    $graph = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    if (($graph.services | Where-Object { $_.id -eq $node2 }).effectiveStatus -ne 'Degraded') {
        throw 'Soft degradation did not propagate through a hard dependency.'
    }
    Assert-Status (Send-Json $admin '/api/demo/dependencies' $edge) 400
    Assert-Status (Send-Json $admin '/api/demo/dependencies' (@{ sourceId = $node2; targetId = $node1; severity = 'Hard' } | ConvertTo-Json)) 400
    Assert-Status (Send-Json $admin '/api/demo/dependencies' (@{ sourceId = $business; targetId = $node1; severity = 'Hard' } | ConvertTo-Json)) 400
    $response = Send-Json $admin '/api/demo/dependencies' (@{ sourceId = $portal; targetId = $node2; severity = 'Hard' } | ConvertTo-Json)
    Assert-Status $response 200
    $graph = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    if (($graph.services | Where-Object { $_.id -eq $node2 }).effectiveStatus -ne 'Outage') {
        throw 'The worst impact from multiple paths was not retained.'
    }
    $response = $admin.PostAsync('/api/demo/resolve', $null).GetAwaiter().GetResult()
    Assert-Status $response 200
    $status = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    if ($status.outageActive -or @($status.services | Where-Object { $_.effectiveStatus -ne 'Healthy' }).Count -ne 0) {
        throw 'Resolved example returned unexpected statuses.'
    }
    $database = ($status.services | Where-Object { $_.name -eq 'Demo database' }).id
    $incidentTitle = "Overlapping incident $suffix"
    $degraded = @{ nodeId = $database; title = "$incidentTitle degraded"; severity = 'Degraded' } | ConvertTo-Json
    $outage = @{ nodeId = $portal; title = "$incidentTitle outage"; severity = 'Outage' } | ConvertTo-Json
    Assert-Status (Send-Json $desk '/api/demo/incidents' $degraded) 403
    Assert-Status (Send-Json $admin '/api/demo/incidents' (@{ nodeId = [Guid]::NewGuid(); title = 'Missing'; severity = 'Outage' } | ConvertTo-Json)) 400
    Assert-Status (Send-Json $admin '/api/demo/incidents' (@{ nodeId = $database; title = ' '; severity = 'Outage' } | ConvertTo-Json)) 400
    Assert-Status (Send-Json $admin '/api/demo/incidents' $degraded) 200
    $response = Send-Json $admin '/api/demo/incidents' $outage
    Assert-Status $response 200
    $status = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    $degradedIncident = $status.incidents | Where-Object { $_.title -eq "$incidentTitle degraded" }
    $outageIncident = $status.incidents | Where-Object { $_.title -eq "$incidentTitle outage" }
    if (($status.services | Where-Object { $_.id -eq $database }).directStatus -ne 'Degraded' -or
        ($status.services | Where-Object { $_.id -eq $portal }).directStatus -ne 'Outage' -or
        ($status.services | Where-Object { $_.id -eq $business }).effectiveStatus -ne 'Outage') {
        throw 'Overlapping incidents returned incorrect direct or effective statuses.'
    }
    if ($degradedIncident.createdBy -ne 'admin' -or $null -ne $outageIncident.resolvedAt) {
        throw 'Incident creation metadata is incorrect.'
    }
    $timelinePath = "/api/demo/incidents/$($degradedIncident.id)/updates"
    Assert-Status ($partner.GetAsync($timelinePath).GetAwaiter().GetResult()) 404
    Assert-Status (Send-Json $desk $timelinePath '{"message":"Not allowed"}') 403
    Assert-Status (Send-Json $admin $timelinePath '{"message":"  "}') 400
    Assert-Status (Send-Json $admin "/api/demo/incidents/$([Guid]::NewGuid())/updates" '{"message":"Unknown"}') 404
    Assert-Status (Send-Json $admin $timelinePath '{"message":" Investigating ","createdBy":"forged"}') 204
    $timelineResponse = $desk.GetAsync($timelinePath).GetAwaiter().GetResult()
    Assert-Status $timelineResponse 200
    $updates = @($timelineResponse.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json)
    if ($updates.Count -ne 1 -or $updates[0].message -ne 'Investigating' -or $updates[0].createdBy -ne 'admin') {
        throw 'Incident update content or author was incorrect.'
    }
    $response = $admin.PostAsync("/api/demo/incidents/$($outageIncident.id)/resolve", $null).GetAwaiter().GetResult()
    Assert-Status $response 200
    $status = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    if (($status.services | Where-Object { $_.id -eq $portal }).effectiveStatus -ne 'Degraded' -or
        ($status.services | Where-Object { $_.id -eq $business }).effectiveStatus -ne 'Degraded' -or
        ($status.incidents | Where-Object { $_.id -eq $outageIncident.id }).resolvedBy -ne 'admin') {
        throw 'Resolution did not preserve the remaining incident impact or resolution metadata.'
    }
    Assert-Status ($admin.PostAsync("/api/demo/incidents/$($outageIncident.id)/resolve", $null).GetAwaiter().GetResult()) 409
    Assert-Status ($admin.PostAsync("/api/demo/incidents/$([Guid]::NewGuid())/resolve", $null).GetAwaiter().GetResult()) 404
    Assert-Status ($desk.PostAsync("/api/demo/incidents/$($degradedIncident.id)/resolve", $null).GetAwaiter().GetResult()) 403
    $response = $admin.PostAsync("/api/demo/incidents/$($degradedIncident.id)/resolve", $null).GetAwaiter().GetResult()
    Assert-Status $response 200
    Assert-Status (Send-Json $admin $timelinePath '{"message":"Too late"}') 409
    $status = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    if (@($status.services | Where-Object { $_.effectiveStatus -ne 'Healthy' }).Count -ne 0) {
        throw 'Services did not recover after all incidents were resolved.'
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
    $partner.Dispose()
}
