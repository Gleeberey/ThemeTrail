<#
.SYNOPSIS
  ThemeTrail API regression checks (stage 4.10). Read-only against a running API.
.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File .\Invoke-RegressionChecks.ps1
#>
param(
    [string]$BaseUrl = 'https://localhost:7025',
    [string]$HttpUrl = 'http://localhost:5198',
    [string]$AllowedOrigin = 'http://localhost:5173'
)

Add-Type -AssemblyName System.Net.Http
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$BaseUrl = $BaseUrl.TrimEnd('/')
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch {}

$handler = New-Object System.Net.Http.HttpClientHandler
$handler.AllowAutoRedirect = $false
$client = New-Object System.Net.Http.HttpClient($handler)
$client.Timeout = [TimeSpan]::FromSeconds(30)

$script:Results = New-Object System.Collections.ArrayList
$script:Seq = 0

function Invoke-Api {
    param([string]$Method = 'GET', [string]$Url, [string]$Body = $null, [hashtable]$Headers = @{})
    $req = New-Object System.Net.Http.HttpRequestMessage([System.Net.Http.HttpMethod]::new($Method), $Url)
    foreach ($k in $Headers.Keys) { [void]$req.Headers.TryAddWithoutValidation($k, [string]$Headers[$k]) }
    if (-not [string]::IsNullOrEmpty($Body)) {
        $req.Content = New-Object System.Net.Http.StringContent($Body, [Text.Encoding]::UTF8, 'application/json')
    }
    $o = [ordered]@{ Status = -1; ContentType = ''; Headers = @{}; Body = ''; Json = $null; Error = $null }
    try {
        $resp = $client.SendAsync($req).GetAwaiter().GetResult()
        $o.Status = [int]$resp.StatusCode
        foreach ($h in $resp.Headers) { $o.Headers[$h.Key.ToLowerInvariant()] = ($h.Value -join ',') }
        foreach ($h in $resp.Content.Headers) { $o.Headers[$h.Key.ToLowerInvariant()] = ($h.Value -join ',') }
        if ($o.Headers.ContainsKey('content-type')) { $o.ContentType = $o.Headers['content-type'] }
        $bytes = $resp.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
        $o.Body = [Text.Encoding]::UTF8.GetString($bytes)
        $t = $o.Body.Trim()
        if ($t -eq '[]') { $o.Json = @() }
        elseif ($t.StartsWith('{') -or $t.StartsWith('[')) {
            try { $o.Json = ConvertFrom-Json -InputObject $t } catch { $o.Error = 'json parse: ' + $_.Exception.Message }
        }
    } catch { $o.Error = $_.Exception.Message }
    return [pscustomobject]$o
}

function Get-Api { param([string]$Path, [hashtable]$Headers = @{}) Invoke-Api -Method GET -Url ($BaseUrl + $Path) -Headers $Headers }
function Post-Api { param([string]$Body) Invoke-Api -Method POST -Url ($BaseUrl + '/api/routes/recommendations') -Body $Body }

function Add-Check {
    param([string]$Area, [string]$Desc, [string]$Expected, [string]$Actual, [bool]$Pass)
    $script:Seq++
    $id = 'RC-{0:D2}' -f $script:Seq
    [void]$script:Results.Add([pscustomobject]@{
        Id = $id; Area = $Area; Description = $Desc; Expected = $Expected; Actual = $Actual
        Result = $(if ($Pass) { 'PASS' } else { 'FAIL' }) })
}

function Ids($arr) { (@($arr) | ForEach-Object { $_.id }) -join ',' }
function Cnt($j) { if ($null -eq $j) { -1 } else { @($j).Count } }

# status + problem+json check
function Assert-Problem {
    param([string]$Area, [string]$Desc, $r, [int]$Status)
    $isProblem = $r.ContentType -like 'application/problem+json*'
    $hasMsg = ($null -ne $r.Json) -and ($null -ne $r.Json.message) -and ("$($r.Json.message)".Length -gt 0)
    $pass = ($r.Status -eq $Status) -and $isProblem -and $hasMsg
    $actual = "status=$($r.Status); ct=$($r.ContentType); message=$(if ($hasMsg) {'present'} else {'missing'})"
    if ($r.Error) { $actual += "; err=$($r.Error)" }
    Add-Check $Area $Desc "$Status + application/problem+json + message" $actual $pass
}

# Cyrillic built from code points (script is also saved as UTF-8 BOM)
$sobor = -join ([char[]](0x0441,0x043E,0x0431,0x043E,0x0440))            # sobor
$soborUp = -join ([char[]](0x0421,0x041E,0x0411,0x041E,0x0420))          # SOBOR
$synagogue = -join ([char[]](0x0441,0x0438,0x043D,0x0430,0x0433,0x043E,0x0433,0x0430))
$enc = { param($s) [Uri]::EscapeDataString($s) }

# ---------------- Cities / Themes ----------------
$r = Get-Api '/api/cities'
$ok = $r.Status -eq 200 -and $r.ContentType -like 'application/json*' -and (Cnt $r.Json) -eq 1 -and $r.Json[0].id -eq 1 -and $r.Json[0].name -eq 'Vilnius' -and $r.Json[0].countryCode -eq 'LT'
Add-Check 'Cities' 'GET /api/cities returns Vilnius' '200 json; 1 city id=1 Vilnius LT' "status=$($r.Status); count=$(Cnt $r.Json); first=$($r.Json[0].id)/$($r.Json[0].name)/$($r.Json[0].countryCode)" $ok

$r = Get-Api '/api/themes'
$slugs = (@($r.Json) | ForEach-Object { $_.slug }) -join ','
$ok = $r.Status -eq 200 -and (Cnt $r.Json) -eq 3 -and (Ids $r.Json) -eq '1,2,3'
Add-Check 'Themes' 'GET /api/themes returns 3 themes' '200; ids 1,2,3' "status=$($r.Status); ids=$(Ids $r.Json); slugs=$slugs" $ok

$r = Get-Api '/api/themes/history'
$ok = $r.Status -eq 200 -and $r.Json.id -eq 1 -and $r.Json.slug -eq 'history'
Add-Check 'Themes' 'GET /api/themes/history' '200; id=1 slug=history' "status=$($r.Status); id=$($r.Json.id); slug=$($r.Json.slug)" $ok

# ---------------- Routes ----------------
$r = Get-Api '/api/routes'
$allOk = $true; $orders = @()
foreach ($rt in @($r.Json)) { $o = (@($rt.places) | ForEach-Object { $_.visitOrder }) -join ''; $orders += $o; if ($o -ne '1234') { $allOk = $false } }
$ok = $r.Status -eq 200 -and (Cnt $r.Json) -eq 3 -and (Ids $r.Json) -eq '1,2,3' -and $allOk
Add-Check 'Routes' 'GET /api/routes: 3 routes, 4 places each ordered 1..4' '200; ids 1,2,3; visitOrder 1234 each' "status=$($r.Status); ids=$(Ids $r.Json); orders=$($orders -join '|')" $ok

$r = Get-Api '/api/routes/1'
$ok = $r.Status -eq 200 -and $r.Json.id -eq 1 -and $r.Json.themeId -eq 1 -and $r.Json.cityId -eq 1 -and (Cnt $r.Json.places) -eq 4 -and ((@($r.Json.places) | ForEach-Object { $_.visitOrder }) -join '') -eq '1234'
Add-Check 'Routes' 'GET /api/routes/1 detail' '200; id=1 theme=1 city=1; 4 places 1..4' "status=$($r.Status); id=$($r.Json.id); theme=$($r.Json.themeId); places=$(Cnt $r.Json.places); title=$($r.Json.title)" $ok

$r = Get-Api '/api/routes?cityId=1'
Add-Check 'Routes' 'Filter cityId=1' '200; ids 1,2,3' "status=$($r.Status); ids=$(Ids $r.Json)" ($r.Status -eq 200 -and (Ids $r.Json) -eq '1,2,3')

$r = Get-Api '/api/routes?cityId=99999'
Add-Check 'Routes' 'Filter unknown city' '200; []' "status=$($r.Status); count=$(Cnt $r.Json)" ($r.Status -eq 200 -and (Cnt $r.Json) -eq 0)

$r = Get-Api '/api/routes?themeId=2'
Add-Check 'Routes' 'Filter themeId=2' '200; only route 2' "status=$($r.Status); ids=$(Ids $r.Json)" ($r.Status -eq 200 -and (Ids $r.Json) -eq '2')

$r = Get-Api '/api/routes?cityId=1&themeId=3'
Add-Check 'Routes' 'Combined cityId=1&themeId=3' '200; only route 3' "status=$($r.Status); ids=$(Ids $r.Json)" ($r.Status -eq 200 -and (Ids $r.Json) -eq '3')

$r = Get-Api ('/api/routes?search=' + (& $enc $sobor))
Add-Check 'Search' 'search=sobor (Cyrillic)' '200; route 1' "status=$($r.Status); ids=$(Ids $r.Json)" ($r.Status -eq 200 -and (Ids $r.Json) -eq '1')

$r = Get-Api ('/api/routes?search=' + (& $enc $soborUp))
Add-Check 'Search' 'search uppercase is case-insensitive' '200; route 1' "status=$($r.Status); ids=$(Ids $r.Json)" ($r.Status -eq 200 -and (Ids $r.Json) -eq '1')

$r = Get-Api ('/api/routes?search=' + (& $enc $synagogue))
Add-Check 'Search' 'search=synagogue (Cyrillic)' '200; route 3' "status=$($r.Status); ids=$(Ids $r.Json)" ($r.Status -eq 200 -and (Ids $r.Json) -eq '3')

$r = Get-Api '/api/routes?search=%25'
Add-Check 'Search' 'search=% treated literally' '200; []' "status=$($r.Status); count=$(Cnt $r.Json)" ($r.Status -eq 200 -and (Cnt $r.Json) -eq 0)

$r = Get-Api '/api/routes?search=_'
Add-Check 'Search' 'search=_ treated literally' '200; []' "status=$($r.Status); count=$(Cnt $r.Json)" ($r.Status -eq 200 -and (Cnt $r.Json) -eq 0)

$r = Get-Api '/api/routes?search=xyz123'
Add-Check 'Search' 'search=xyz123 no match' '200; []' "status=$($r.Status); count=$(Cnt $r.Json)" ($r.Status -eq 200 -and (Cnt $r.Json) -eq 0)

$r = Get-Api '/api/routes?sort=id'
Add-Check 'Sort' 'sort=id' '200; 1,2,3' "status=$($r.Status); ids=$(Ids $r.Json)" ($r.Status -eq 200 -and (Ids $r.Json) -eq '1,2,3')
$r = Get-Api '/api/routes?sort=title'
Add-Check 'Sort' 'sort=title' '200; 2,3,1' "status=$($r.Status); ids=$(Ids $r.Json)" ($r.Status -eq 200 -and (Ids $r.Json) -eq '2,3,1')
$r = Get-Api '/api/routes?sort=title-desc'
Add-Check 'Sort' 'sort=title-desc' '200; 1,3,2' "status=$($r.Status); ids=$(Ids $r.Json)" ($r.Status -eq 200 -and (Ids $r.Json) -eq '1,3,2')

# ---------------- Places ----------------
$r = Get-Api '/api/places'
Add-Check 'Places' 'GET /api/places' '200; 12 places ids 1..12' "status=$($r.Status); count=$(Cnt $r.Json); ids=$(Ids $r.Json)" ($r.Status -eq 200 -and (Cnt $r.Json) -eq 12 -and (Ids $r.Json) -eq ((1..12) -join ','))
$r = Get-Api '/api/places/1'
Add-Check 'Places' 'GET /api/places/1' '200; id=1 cityId=1 cityName=Vilnius' "status=$($r.Status); id=$($r.Json.id); city=$($r.Json.cityId)/$($r.Json.cityName); name=$($r.Json.name)" ($r.Status -eq 200 -and $r.Json.id -eq 1 -and $r.Json.cityId -eq 1 -and $r.Json.cityName -eq 'Vilnius' -and "$($r.Json.name)".Length -gt 0)

# ---------------- Validation 400 ----------------
$v = @(
    @('/api/routes?cityId=0', 'cityId=0'),
    @('/api/routes?themeId=-1', 'themeId=-1'),
    @('/api/routes?sort=invalid', 'sort=invalid'),
    @(('/api/routes?search=' + ('a' * 201)), 'search of 201 chars'),
    @('/api/routes?cityId=abc', 'cityId=abc'),
    @('/api/routes/0', 'route id 0'),
    @('/api/places/-1', 'place id -1'),
    @(('/api/themes/' + ('a' * 101)), 'theme slug of 101 chars'),
    @('/api/routes?search=a%00b', 'search containing NUL')
)
foreach ($x in $v) { Assert-Problem 'Validation' ('400 for ' + $x[1]) (Get-Api $x[0]) 400 }

# ---------------- Not found ----------------
$n = @(
    @('/api/routes/99999', 'route 99999'),
    @('/api/places/99999', 'place 99999'),
    @('/api/themes/no-such-theme', 'unknown theme slug'),
    @('/api/does-not-exist', 'unknown path'),
    @('/api/routes/abc', 'route id abc')
)
foreach ($x in $n) { Assert-Problem 'NotFound' ('404 for ' + $x[1]) (Get-Api $x[0]) 404 }

# ---------------- Recommendations ----------------
$r = Post-Api '{"cityId":1,"preferredThemeIds":[2,1]}'
$ranks = (@($r.Json) | ForEach-Object { $_.preferenceRank }) -join ','
$rids = (@($r.Json) | ForEach-Object { $_.route.id }) -join ','
Add-Check 'Recommend' 'themes [2,1] order and ranks' '200; routes 2,1; ranks 1,2' "status=$($r.Status); routes=$rids; ranks=$ranks" ($r.Status -eq 200 -and $rids -eq '2,1' -and $ranks -eq '1,2')

$r = Post-Api '{"cityId":1,"preferredThemeIds":[2,1],"limit":1}'
$rids = (@($r.Json) | ForEach-Object { $_.route.id }) -join ','
Add-Check 'Recommend' 'limit=1' '200; only route 2' "status=$($r.Status); routes=$rids" ($r.Status -eq 200 -and $rids -eq '2')

$r = Post-Api '{"cityId":1,"preferredThemeIds":[99999,2]}'
$rids = (@($r.Json) | ForEach-Object { $_.route.id }) -join ','
$ranks = (@($r.Json) | ForEach-Object { $_.preferenceRank }) -join ','
Add-Check 'Recommend' 'unknown theme + valid theme' '200; route 2 rank 2' "status=$($r.Status); routes=$rids; ranks=$ranks" ($r.Status -eq 200 -and $rids -eq '2' -and $ranks -eq '2')

$r = Post-Api '{"cityId":99999,"preferredThemeIds":[1]}'
Add-Check 'Recommend' 'unknown city' '200; []' "status=$($r.Status); count=$(Cnt $r.Json)" ($r.Status -eq 200 -and (Cnt $r.Json) -eq 0)

$bad = @(
    @('{"cityId":1,"preferredThemeIds":[]}', 'empty preferredThemeIds'),
    @('{"cityId":1,"preferredThemeIds":[1,1]}', 'duplicate theme ids'),
    @('{"cityId":1,"preferredThemeIds":[0,2]}', 'non-positive theme id'),
    @('{"cityId":1,"preferredThemeIds":[1],"limit":0}', 'limit=0'),
    @('{"cityId":1,"preferredThemeIds":[1],"limit":21}', 'limit=21'),
    @('{"cityId":1,"preferredThemeIds":[1,2,3,4,5,6,7,8,9,10,11]}', '11 theme ids'),
    @('{"cityId":1,"preferredThemeIds":[1', 'malformed JSON')
)
foreach ($x in $bad) { Assert-Problem 'Recommend' ('400 for ' + $x[1]) (Post-Api $x[0]) 400 }

# ---------------- Error format & correlation id ----------------
$r = Get-Api '/api/routes/99999'
$hasAll = ($null -ne $r.Json) -and $r.Json.message -and $r.Json.traceId -and $r.Json.correlationId
Add-Check 'ErrorFormat' 'Error body has message/traceId/correlationId' '404; problem+json; 3 fields non-empty' "status=$($r.Status); ct=$($r.ContentType); fields=$(if ($hasAll) {'all present'} else {'missing'})" ($r.Status -eq 404 -and $r.ContentType -like 'application/problem+json*' -and [bool]$hasAll)

$r = Get-Api '/api/cities' @{ 'X-Correlation-ID' = 'regr_Test-123' }
Add-Check 'Correlation' 'Valid id echoed in header (success)' 'header = regr_Test-123' "status=$($r.Status); header=$($r.Headers['x-correlation-id'])" ($r.Status -eq 200 -and $r.Headers['x-correlation-id'] -eq 'regr_Test-123')

$r = Get-Api '/api/routes/99999' @{ 'X-Correlation-ID' = 'regr_Test-456' }
Add-Check 'Correlation' 'Valid id echoed in header and error body' 'header and body.correlationId = regr_Test-456' "status=$($r.Status); header=$($r.Headers['x-correlation-id']); body=$($r.Json.correlationId)" ($r.Status -eq 404 -and $r.Headers['x-correlation-id'] -eq 'regr_Test-456' -and $r.Json.correlationId -eq 'regr_Test-456')

$r = Get-Api '/api/cities' @{ 'X-Correlation-ID' = 'bad id!' }
$h = $r.Headers['x-correlation-id']
Add-Check 'Correlation' 'Invalid id replaced by 32-hex GUID' 'header matches ^[0-9a-f]{32}$' "status=$($r.Status); header=$h" ($r.Status -eq 200 -and $h -match '^[0-9a-f]{32}$')

$r = Get-Api '/api/cities'
$h = $r.Headers['x-correlation-id']
Add-Check 'Correlation' 'Missing id generates 32-hex GUID' 'header matches ^[0-9a-f]{32}$' "status=$($r.Status); header=$h" ($r.Status -eq 200 -and $h -match '^[0-9a-f]{32}$')

# ---------------- Health ----------------
$r = Get-Api '/health/live'
Add-Check 'Health' '/health/live' '200; status Healthy' "status=$($r.Status); body=$($r.Body.Trim())" ($r.Status -eq 200 -and $r.Json.status -eq 'Healthy')
$r = Get-Api '/health/ready'
Add-Check 'Health' '/health/ready' '200' "status=$($r.Status); body=$($r.Body.Trim())" ($r.Status -eq 200)

# ---------------- HTTPS redirect ----------------
$r = Invoke-Api -Method GET -Url ($HttpUrl + '/api/cities')
$loc = $r.Headers['location']
Add-Check 'Https' 'HTTP redirects to HTTPS' '307; Location starts with https://localhost:7025/api/cities' "status=$($r.Status); location=$loc" ($r.Status -eq 307 -and $loc -eq ($BaseUrl + '/api/cities'))

# ---------------- CORS ----------------
$r = Get-Api '/api/cities' @{ 'Origin' = $AllowedOrigin }
Add-Check 'Cors' 'Allowed origin gets ACAO' "200; Access-Control-Allow-Origin = $AllowedOrigin" "status=$($r.Status); acao=$($r.Headers['access-control-allow-origin'])" ($r.Status -eq 200 -and $r.Headers['access-control-allow-origin'] -eq $AllowedOrigin)

$r = Get-Api '/api/cities' @{ 'Origin' = 'http://evil.example' }
Add-Check 'Cors' 'Untrusted origin gets no ACAO' '200; no Access-Control-Allow-Origin' "status=$($r.Status); acao=$(if ($r.Headers.ContainsKey('access-control-allow-origin')) {$r.Headers['access-control-allow-origin']} else {'<none>'})" ($r.Status -eq 200 -and -not $r.Headers.ContainsKey('access-control-allow-origin'))

$r = Invoke-Api -Method OPTIONS -Url ($BaseUrl + '/api/routes/recommendations') -Headers @{ 'Origin' = $AllowedOrigin; 'Access-Control-Request-Method' = 'POST'; 'Access-Control-Request-Headers' = 'content-type' }
$am = $r.Headers['access-control-allow-methods']
Add-Check 'Cors' 'Preflight from allowed origin' '204; ACAO=origin; allow-methods contains POST' "status=$($r.Status); acao=$($r.Headers['access-control-allow-origin']); methods=$am" ($r.Status -eq 204 -and $r.Headers['access-control-allow-origin'] -eq $AllowedOrigin -and $am -match 'POST')

# ---------------- Report ----------------
$client.Dispose()
$script:Results | Format-Table Id, Area, Description, Expected, Actual, Result -AutoSize -Wrap | Out-String -Width 400 | Write-Host
$total = $script:Results.Count
$passed = @($script:Results | Where-Object { $_.Result -eq 'PASS' }).Count
Write-Host "Passed $passed/$total"
if ($passed -eq $total) { exit 0 } else { exit 1 }
