<#
.SYNOPSIS
  Verifies receipt numbering for one k6 load-test run against PostgreSQL
  (via the dev Compose postgres service). Compares the run's payment rows
  (correlated by the k6-<RUN_ID>- idempotency-key prefix) with the k6
  successful-payment count and checks for duplicate/gapped serials.

.EXAMPLE
  .\loadtest\verify-receipts.ps1 -RunId r202612101200001234 -BranchId <guid> -ExpectedCount 12345
  .\loadtest\verify-receipts.ps1 -RunId r202612101200001234 -BranchId <guid> -SummaryJson .\loadtest\results\summary.json
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RunId,
    [Parameter(Mandatory = $true)][string]$BranchId,
    [int]$ExpectedCount = -1,
    [string]$SummaryJson = ''
)

$ErrorActionPreference = 'Stop'

if ($SummaryJson) {
    if (-not (Test-Path $SummaryJson)) { throw "Summary JSON not found: $SummaryJson" }
    $summary = Get-Content $SummaryJson -Raw | ConvertFrom-Json
    # k6 v2 summary-export flattens metric values; v1 nests them under .values.
    $metric = $summary.metrics.successful_payments
    $count = $null
    if ($null -ne $metric.count) { $count = $metric.count }
    elseif ($null -ne $metric.values.count) { $count = $metric.values.count }
    if ($null -eq $count) { throw 'successful_payments count not found in k6 summary JSON.' }
    $ExpectedCount = [int]$count
    Write-Host "Expected successes from k6 summary: $ExpectedCount"
}

$runPrefix = "k6-$RunId"
$sql = Get-Content (Join-Path $PSScriptRoot 'verify-receipts.sql') -Raw

$output = $sql | docker compose exec -T postgres psql -U ledger -d ledger `
    -v "run_prefix=$runPrefix" `
    -v "branch_id=$BranchId" `
    -v "expected_count=$ExpectedCount"
if ($LASTEXITCODE -ne 0) { throw "psql failed with exit code $LASTEXITCODE" }
$output | ForEach-Object { Write-Host $_ }

$outputText = $output -join "`n"
if ($outputText -match '\|\s*PASS\b' -and $outputText -notmatch '\|\s*FAIL\b') {
    Write-Host "RECEIPT-GAP CHECK: PASS"
    exit 0
}
Write-Host "RECEIPT-GAP CHECK: FAIL"
exit 1
