$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http

function New-Client {
    $handler = [System.Net.Http.HttpClientHandler]::new()
    $client = [System.Net.Http.HttpClient]::new($handler)
    $client.BaseAddress = [Uri]'http://127.0.0.1:5187'
    $client.DefaultRequestHeaders.Add('Origin', 'http://127.0.0.1:5187')
    return $client
}
function Assert-Status($response, $expected) {
    if ([int]$response.StatusCode -ne $expected) {
        $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        throw "Expected HTTP $expected, received $([int]$response.StatusCode): $body"
    }
}
function Post($client, $path, $value) {
    $json = $value | ConvertTo-Json -Compress
    $content = [System.Net.Http.StringContent]::new($json, [System.Text.Encoding]::UTF8, 'application/json')
    try { return $client.PostAsync($path, $content).GetAwaiter().GetResult() }
    finally { $content.Dispose() }
}
function Read-Json($response) { return $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json }

$admin = New-Client
$partner = New-Client
$desk = New-Client
$node = '40000000-0000-0000-0000-000000000001'
$org = '10000000-0000-0000-0000-000000000001'
$creatorGroup = '30000000-0000-0000-0000-000000000001'
$readerGroup = '30000000-0000-0000-0000-000000000002'
$partnerId = '20000000-0000-0000-0000-000000000004'
try {
    Assert-Status ($partner.GetAsync('/api/v1/nodes').GetAwaiter().GetResult()) 401
    Assert-Status (Post $admin '/api/demo/session' @{ personaId = 'admin' }) 200
    Assert-Status (Post $partner '/api/demo/session' @{ personaId = 'partner' }) 200
    Assert-Status (Post $desk '/api/demo/session' @{ personaId = 'desk' }) 200
    $details = $partner.GetAsync("/api/v1/nodes/$node").GetAwaiter().GetResult()
    Assert-Status $details 200
    if ((Read-Json $details).description -ne 'Private demo details') { throw 'Write grant did not include Read.' }
    Assert-Status (Post $partner "/api/v1/nodes/$node/name" @{ name = 'Renamed' }) 204
    Assert-Status (Post $partner "/api/v1/nodes/$node/visibility" @{ visibilityTier = 1 }) 403
    Assert-Status (Post $desk "/api/v1/nodes/$node/name" @{ name = 'Denied' }) 403
    Assert-Status ($desk.GetAsync("/api/v1/groups/$readerGroup/members").GetAwaiter().GetResult()) 403
    Assert-Status ($admin.PostAsync("/api/v1/groups/$readerGroup/members/$partnerId/remove", $null).GetAwaiter().GetResult()) 204
    $reference = $partner.GetAsync("/api/v1/nodes/$node").GetAwaiter().GetResult()
    Assert-Status $reference 200
    $stub = Read-Json $reference
    if (($stub.PSObject.Properties.Name | Sort-Object) -join ',' -ne 'effectiveStatus,id,name,nodeKind' -or
        $stub.effectiveStatus -ne 'Healthy') { throw 'Reference response was not a sanitized stub with current status.' }
    Assert-Status ($partner.GetAsync("/api/v1/nodes/$node/owner-options").GetAwaiter().GetResult()) 404
    Assert-Status (Post $partner "/api/v1/nodes/$node/profile" @{ rowVersion = 1; profile = @{ application = @{} } }) 403
    Assert-Status (Post $partner "/api/v1/nodes/$node/tags" @{ rowVersion = 1; optionIds = @() }) 403
    $vendorName = 'Sanitized vendor ' + [Guid]::NewGuid().ToString()
    $createdVendor = Post $admin '/api/v1/vendors' @{ name = $vendorName; contactName = 'Private'; notes = 'Private notes' }
    Assert-Status $createdVendor 201
    $vendorId = (Read-Json $createdVendor).id
    $vendors = Read-Json ($partner.GetAsync('/api/v1/vendors').GetAwaiter().GetResult())
    $vendor = $vendors | Where-Object { $_.name -eq $vendorName }
    if (($vendor.PSObject.Properties.Name | Sort-Object) -join ',' -ne 'id,name') {
        throw 'Vendor selection exposed private fields.'
    }
    Assert-Status ($partner.GetAsync("/api/v1/vendors/$vendorId/details").GetAwaiter().GetResult()) 404
    Assert-Status (Post $partner "/api/v1/vendors/$vendorId/edit" @{ rowVersion = 1; name = $vendorName }) 403
    $listed = Read-Json ($partner.GetAsync('/api/v1/nodes').GetAwaiter().GetResult())
    $listedStub = $listed | Where-Object { $_.id -eq $node }
    if (($listedStub.PSObject.Properties.Name | Sort-Object) -join ',' -ne 'effectiveStatus,id,name,nodeKind') {
        throw 'Reference list response exposed extra fields.'
    }
    Assert-Status (Post $partner "/api/v1/nodes/$node/name" @{ name = 'Denied' }) 403
    Assert-Status ($admin.PostAsync("/api/v1/nodes/$node/groups/$creatorGroup/remove", $null).GetAwaiter().GetResult()) 204
    Assert-Status ($partner.GetAsync("/api/v1/nodes/$node").GetAwaiter().GetResult()) 404
    Assert-Status (Post $admin "/api/v1/nodes/$node/groups/$readerGroup" @{ accessLevel = 2 }) 204
    Assert-Status ($partner.GetAsync("/api/v1/nodes/$node").GetAwaiter().GetResult()) 404
    Assert-Status ($admin.PostAsync("/api/v1/groups/$readerGroup/members/$partnerId", $null).GetAwaiter().GetResult()) 204
    Assert-Status ($partner.GetAsync("/api/v1/nodes/$node").GetAwaiter().GetResult()) 200
    Assert-Status (Post $partner "/api/v1/nodes/$node/groups/$creatorGroup" @{ accessLevel = 4 }) 403
    Assert-Status ($desk.GetAsync("/api/v1/nodes/$node").GetAwaiter().GetResult()) 200
    Assert-Status ($partner.GetAsync('/api/v1/nodes/40000000-0000-0000-0000-000000000002').GetAwaiter().GetResult()) 200
    Assert-Status ($partner.GetAsync('/api/v1/nodes/40000000-0000-0000-0000-000000000003').GetAwaiter().GetResult()) 200
    $request = @{ name = 'Partner created'; nodeKind = 2; orgUnitId = $org; environment = 1; lifecycleStage = 1; criticalityTier = 1; ownerGroupId = $creatorGroup }
    $businessRequest = $request.Clone()
    $businessRequest.nodeKind = 5
    Assert-Status (Post $partner '/api/v1/nodes' $businessRequest) 403
    $otherOrgRequest = $request.Clone()
    $otherOrgRequest.orgUnitId = '10000000-0000-0000-0000-000000000002'
    Assert-Status (Post $partner '/api/v1/nodes' $otherOrgRequest) 403
    $created = Post $partner '/api/v1/nodes' $request
    Assert-Status $created 201
    $createdId = (Read-Json $created).id
    $createdDetails = $partner.GetAsync("/api/v1/nodes/$createdId").GetAwaiter().GetResult()
    Assert-Status $createdDetails 200
    if ((Read-Json $createdDetails).visibilityTier -ne 'Restricted') { throw 'Created node was not restricted by default.' }
    Assert-Status (Post $partner "/api/v1/nodes/$createdId/visibility" @{ visibilityTier = 1 }) 204
    Assert-Status (Post $partner "/api/v1/nodes/$createdId/visibility" @{}) 400
    if ((Read-Json ($partner.GetAsync("/api/v1/nodes/$createdId").GetAwaiter().GetResult())).visibilityTier -ne 'Internal') {
        throw 'Missing visibility changed the node.'
    }
    Write-Output 'Inventory API authorization smoke tests passed.'
}
finally {
    $admin.Dispose()
    $partner.Dispose()
    $desk.Dispose()
}
