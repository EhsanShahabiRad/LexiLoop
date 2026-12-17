param(
  [Parameter(Mandatory=$true)][string]$GrantPath,
  [Parameter(Mandatory=$true)][string]$CliPath,
  [Parameter(Mandatory=$true)][string]$OutputPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$grant = Get-Content -Raw -LiteralPath $GrantPath | ConvertFrom-Json
$plan = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'plan.json') | ConvertFrom-Json
$conditions = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'conditions.json') | ConvertFrom-Json).conditions
$expiry = ([datetime]$grant.expiresAtUtc).ToUniversalTime()
$approved = ([datetime]$grant.approvedAtUtc).ToUniversalTime()
if ([decimal]$grant.maximumUsd -ne 10 -or $expiry -le [datetime]::UtcNow -or $expiry -gt $approved.AddHours(4) -or [guid]$grant.id -eq [guid]::Empty) { throw 'Invalid current aggregate grant' }
if ($plan.cases.Count -ne 6 -or $plan.repetitions -ne 5 -or $conditions.Count -ne 5 -or ($conditions.id -join ',') -ne 'A_standard,B_concise,C_low_reasoning,D_luna_generation,E_prompt_cache') { throw 'Unexpected experiment scope' }
$OutputPath = [IO.Path]::GetFullPath($OutputPath)
$CliPath = [IO.Path]::GetFullPath($CliPath)
if (Test-Path -LiteralPath $OutputPath) { throw 'Sequence output already exists' }
$leaseRoot = Join-Path $env:TEMP 'lexiloop-optimization-approvals'
New-Item -ItemType Directory -Force -Path $leaseRoot | Out-Null
$lease = [IO.File]::Open((Join-Path $leaseRoot ($grant.id + '.json')),[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
try {
  $leaseBytes = [Text.Encoding]::UTF8.GetBytes(($grant | ConvertTo-Json -Depth 100))
  $lease.Write($leaseBytes,0,$leaseBytes.Length); $lease.Flush($true)
} finally { $lease.Dispose() }
New-Item -ItemType Directory -Path $OutputPath | Out-Null
$pinned = @{}
foreach ($name in @('LexiLoop.DictionaryEvaluation.dll','LexiLoop.Research.Evaluation.dll','LexiLoop.Infrastructure.dll','LexiLoop.Application.dll','LexiLoop.Domain.dll')) {
  $binary = Join-Path ([IO.Path]::GetDirectoryName($CliPath)) $name
  $pinned[$binary] = [Convert]::ToBase64String([IO.File]::ReadAllBytes($binary))
}
$spent = [decimal]0
$known = [decimal]0
$activeMaximum = [decimal]0
$completed = @()
$state = 'running'
$reason = $null
function Write-NewJson($path,$value) {
  $bytes = [Text.Encoding]::UTF8.GetBytes(($value | ConvertTo-Json -Depth 100))
  $stream = [IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
  try { $stream.Write($bytes,0,$bytes.Length); $stream.Flush($true) } finally { $stream.Dispose() }
}
function Append-Event($value) {
  $line = ($value | ConvertTo-Json -Depth 100 -Compress) + [Environment]::NewLine
  [IO.File]::AppendAllText((Join-Path $OutputPath 'sequence.jsonl'),$line,[Text.Encoding]::UTF8)
}
try {
  foreach ($condition in $conditions) {
    if ([datetime]::UtcNow -ge $expiry -or $spent -ge [decimal]$grant.maximumUsd) { throw 'Aggregate expiry or cost limit' }
    foreach ($binary in $pinned.Keys) {
      if ([Convert]::ToBase64String([IO.File]::ReadAllBytes($binary)) -cne $pinned[$binary]) { throw 'Compiled implementation changed during sequence' }
    }
    $remaining = [decimal]$grant.maximumUsd - $spent
    $approval = [ordered]@{
      id = [guid]::NewGuid().ToString()
      plan = $plan
      mapping = $condition.mapping
      content = $condition.content
      direct = $condition.verification
      maximumUsd = $remaining
      expiresAtUtc = $expiry.ToString('o')
      allowPaidProvider = $true
      allowDisposableDatabase = $true
      target = $grant.target
      optimization = [ordered]@{ condition=$condition.id; standardOutput=$condition.standardOutput; verification=$condition.verification; promptCaching=$condition.promptCaching }
    }
    $approvalPath = Join-Path $OutputPath ($condition.id + '.approval.json')
    Write-NewJson $approvalPath $approval
    Append-Event ([ordered]@{ event='started'; condition=$condition.id; atUtc=[datetime]::UtcNow.ToString('o'); remainingUsd=$remaining; accountedUsd=$spent })
    $conditionOutput = Join-Path $OutputPath $condition.id
    $activeMaximum = $remaining
    & dotnet $CliPath benchmark-run $approvalPath $conditionOutput
    $nativeExit = $LASTEXITCODE
    $runs = @(Get-ChildItem -LiteralPath $conditionOutput -Directory | Where-Object { $_.Name -match '^[a-f0-9]{32}$' })
    if ($runs.Count -ne 1) { throw 'Missing unique condition export' }
    $runPath = Join-Path $runs[0].FullName 'run.json'
    $run = Get-Content -Raw -LiteralPath $runPath | ConvertFrom-Json
    $journalPath = Join-Path (Join-Path $conditionOutput ('journals-' + ([guid]$approval.id).ToString('N'))) 'budget.jsonl'
    $lastBudget = Get-Content -LiteralPath $journalPath -Tail 1 | ConvertFrom-Json
    $calls = @($run.trials | ForEach-Object { $_.calls })
    $generations = @($calls | Where-Object { $_.kind -eq 'generation' })
    $unknown = @($generations | Where-Object { $_.state -ne 'settled' -or $null -eq $_.actualUsd })
    $conditionKnown = [decimal]0
    foreach ($call in $generations) { if ($null -ne $call.actualUsd) { $conditionKnown += [decimal]$call.actualUsd } }
    $accounted = [decimal]$lastBudget.accountedUsd
    if ($accounted -lt $conditionKnown) { $accounted = $conditionKnown }
    $known += $conditionKnown
    $spent += $accounted
    $activeMaximum = [decimal]0
    $completed += [ordered]@{ condition=$condition.id; runId=$run.runId; path=$runPath; exitCode=$nativeExit; requests=@($run.trials | ForEach-Object { $_.samples }).Count; knownUsd=$conditionKnown; accountedUsd=$accounted; failure=$run.failure }
    Append-Event ([ordered]@{ event='finished'; condition=$condition.id; atUtc=[datetime]::UtcNow.ToString('o'); knownUsd=$known; accountedUsd=$spent; conditionKnownUsd=$conditionKnown; conditionAccountedUsd=$accounted; exitCode=$nativeExit; failure=$run.failure })
    if ($spent -gt [decimal]$grant.maximumUsd -or $unknown.Count -gt 0 -or [Math]::Abs($accounted-$conditionKnown) -gt [decimal]0.000001) { throw 'Unreconciled or unknown billing stops the aggregate sequence' }
    if (@($run.trials | Where-Object { $_.failure -eq 'accounting_unavailable' }).Count -gt 0) { throw 'Unavailable accounting stops the aggregate sequence' }
    if ($run.trials.Count -ne 30 -or $run.cancelled) { throw 'Incomplete condition execution' }
  }
  $state = 'completed'
} catch {
  $state = 'stopped'
  $reason = $_.Exception.Message
  Write-Output ('Sequence stopped: ' + $reason)
} finally {
  Write-NewJson (Join-Path $OutputPath 'sequence-summary.json') ([ordered]@{
    state=$state; reason=$reason; grantId=$grant.id; maximumUsd=[decimal]$grant.maximumUsd; expiresAtUtc=$expiry.ToString('o');
    knownUsd=$known; accountedUsd=$spent; unreconciledMaximumUsd=$activeMaximum; maximumExposureUsd=($spent+$activeMaximum); completed=$completed; authorizesPaidRun=$false
  })
}
if ($state -ne 'completed') { exit 1 }
