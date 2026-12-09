<#
.SYNOPSIS
  Prepares dedicated, clearly-identifiable test data for the k6 payment
  load test: one branch, one program with one large-fee course, and N
  students (default 100, one per VU), each admitted with a large
  outstanding payable so valid payments never exhaust a due balance.

  Uses only the normal public APIs (no business-rule bypass) and never
  deletes anything. Run it against the isolated TEST api/database only.

.EXAMPLE
  .\loadtest\prepare.ps1 -ApiBaseUrl http://localhost:8080/api
#>
[CmdletBinding()]
param(
    [string]$ApiBaseUrl = 'http://localhost:8080/api',
    [int]$StudentCount = 100,
    [long]$CourseFee = 100000000,
    [string]$BranchName = 'k6 Load Test Branch'
)

$ErrorActionPreference = 'Stop'
$ApiBaseUrl = $ApiBaseUrl.TrimEnd('/')
if ($ApiBaseUrl -match 'prod') { throw "Refusing production-looking API base URL: $ApiBaseUrl" }
if ($StudentCount -lt 1) { throw 'StudentCount must be >= 1' }

function Invoke-Api {
    param([string]$Method, [string]$Path, [hashtable]$Body)
    $uri = "$ApiBaseUrl$Path"
    if ($Body) {
        return Invoke-RestMethod -Method $Method -Uri $uri -Body ($Body | ConvertTo-Json -Depth 6) -ContentType 'application/json'
    }
    return Invoke-RestMethod -Method $Method -Uri $uri
}

function Get-StatusCode {
    param($ErrorRecord)
    if ($ErrorRecord.Exception.Response) { return [int]$ErrorRecord.Exception.Response.StatusCode }
    return 0
}

# 1) Branch with a fresh unique 3-digit code (retry on 409 collisions).
$branch = $null
for ($attempt = 0; $attempt -lt 25 -and -not $branch; $attempt++) {
    $code = '{0:D3}' -f (Get-Random -Minimum 0 -Maximum 1000)
    try {
        $branch = Invoke-Api -Method Post -Path '/branches' -Body @{ name = $BranchName; code = $code }
    } catch {
        if ((Get-StatusCode $_) -ne 409) { throw }
    }
}
if (-not $branch) { throw 'Could not create a branch with a unique 3-digit code after 25 attempts.' }
Write-Host "Branch: $($branch.id) ($BranchName, code $($branch.code))"

# 2) Program with a single large-fee course (atomic creation).
$program = Invoke-Api -Method Post -Path '/programs' -Body @{
    name   = 'k6 Load Test Program'
    courses = @(@{ name = 'k6 Load Course'; fee = $CourseFee })
}
$courseId = $program.courses[0].id
Write-Host "Program: $($program.id)  Course: $courseId  Fee: $CourseFee"

# 3) Admit N identifiable students (name prefix is the marker; nothing is deleted).
$studentIds = @()
for ($i = 1; $i -le $StudentCount; $i++) {
    $admission = Invoke-Api -Method Post -Path '/students' -Body @{
        branchId        = $branch.id
        programId       = $program.id
        name            = "k6load student $i"
        mobile          = '01700000001'
        courseIds       = @($courseId)
        discountPercent = 0
    }
    $studentIds += $admission.student.id
    if ($i % 25 -eq 0) { Write-Host "  admitted $i/$StudentCount" }
}

$runId = 'r' + (Get-Date -Format 'yyyyMMddHHmmss') + (Get-Random -Minimum 1000 -Maximum 9999)
$prepared = [ordered]@{
    apiBaseUrl  = $ApiBaseUrl
    branchId    = $branch.id
    programId   = $program.id
    courseId    = $courseId
    courseFee   = $CourseFee
    runId       = $runId
    studentIds  = $studentIds
}
$resultsDir = Join-Path $PSScriptRoot 'results'
New-Item -ItemType Directory -Force -Path $resultsDir | Out-Null
$outPath = Join-Path $resultsDir 'prepare.json'
$prepared | ConvertTo-Json -Depth 4 | Set-Content -Path $outPath -Encoding UTF8

Write-Host ''
Write-Host "Prepared $StudentCount students. Saved: $outPath"
Write-Host 'Set these environment variables, then run the k6 script:'
Write-Host "`$env:LOADTEST_API_BASE_URL = '$ApiBaseUrl'"
Write-Host "`$env:LOADTEST_BRANCH_ID = '$($branch.id)'"
Write-Host "`$env:LOADTEST_STUDENT_IDS = '$($studentIds -join ',')'"
Write-Host "`$env:LOADTEST_RUN_ID = '$runId'"
Write-Host "`$env:LOADTEST_CONFIRM_ISOLATED = 'true'"
