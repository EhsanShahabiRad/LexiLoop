param(
 [Parameter(Mandatory=$true)][string]$ApprovalPath,
 [Parameter(Mandatory=$true)][string]$CliPath,
 [Parameter(Mandatory=$true)][string]$SourceRunPath,
 [Parameter(Mandatory=$true)][string]$OutputPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$approval=Get-Content -Raw -LiteralPath $ApprovalPath | ConvertFrom-Json
$expiry=([datetime]$approval.expiresAtUtc).ToUniversalTime()
if ([decimal]$approval.maximumUsd -ne [decimal]6.7740782 -or $expiry -le [datetime]::UtcNow -or $expiry -gt [datetime]::UtcNow.AddHours(4) -or $approval.target.port -ne 55480) { throw 'Invalid current finite approval' }
if ($approval.plan.cases.Count -ne 12 -or $approval.plan.repetitions -ne 3 -or ($approval.plan.arms -join ',') -ne 'db_only,direct_llm,hybrid' -or ($approval.plan.scenarios -join ',') -ne 'cold,repeated,concurrent' -or $approval.plan.repeatedRequests -ne 3 -or $approval.plan.concurrentClients -ne 3 -or $approval.plan.requestTimeoutSeconds -ne 240 -or !$approval.plan.rotateArmOrder) { throw 'Unexpected fixed experiment scope' }
if ($approval.mapping.model -ne 'gpt-6-luna' -or $approval.mapping.reasoningEffort -ne 'none' -or $approval.content.model -ne 'gpt-6.2-sol' -or $approval.content.reasoningEffort -ne 'medium' -or $approval.direct.model -ne 'gpt-6.2-sol' -or $approval.direct.reasoningEffort -ne 'medium' -or $approval.PSObject.Properties.Name -contains 'optimization') { throw 'Unexpected model/optimization selection' }
$OutputPath=[IO.Path]::GetFullPath($OutputPath)
$CliPath=[IO.Path]::GetFullPath($CliPath)
if(Test-Path -LiteralPath $OutputPath){throw 'Output already exists'}
$pinned=@{}
foreach($name in @('LexiLoop.DictionaryEvaluation.dll','LexiLoop.Research.Evaluation.dll','LexiLoop.Infrastructure.dll','LexiLoop.Application.dll','LexiLoop.Domain.dll')){
 $binary=Join-Path ([IO.Path]::GetDirectoryName($CliPath)) $name
 $pinned[$binary]=[Convert]::ToBase64String([IO.File]::ReadAllBytes($binary))
}
$source=Get-Content -Raw -LiteralPath $SourceRunPath | ConvertFrom-Json
if($source.runId -ne 'f1f9ab91-6406-4db3-a252-97e16cfdf36a' -or $source.trials.Count -ne 324){throw 'Unexpected continuation source'}
$selected=@($source.trials | Where-Object {$null -eq $_.state})
if($selected.Count -ne 68 -or @($selected | ForEach-Object {$_.samples}).Count -ne 164){throw 'Unexpected unstarted scope'}
& dotnet $CliPath benchmark-run-unstarted $ApprovalPath $SourceRunPath $OutputPath
$nativeExit=$LASTEXITCODE
foreach($binary in $pinned.Keys){if([Convert]::ToBase64String([IO.File]::ReadAllBytes($binary)) -cne $pinned[$binary]){throw 'Compiled source changed during experiment'}}
$runs=@(Get-ChildItem -LiteralPath $OutputPath -Directory | Where-Object {$_.Name -match '^[a-f0-9]{32}$'})
if($runs.Count -ne 1){throw 'No unique measured export; preserve private ledger and do not replay'}
$run=Get-Content -Raw -LiteralPath (Join-Path $runs[0].FullName 'run.json') | ConvertFrom-Json
$calls=@($run.trials | ForEach-Object {$_.calls})
$generations=@($calls | Where-Object {$_.kind -eq 'generation'})
$unknown=@($generations | Where-Object {$_.state -ne 'settled' -or $null -eq $_.actualUsd})
$known=[decimal]0
foreach($call in $generations){if($null -ne $call.actualUsd){$known += [decimal]::Round([decimal]$call.actualUsd,8)}}
$journal=Join-Path (Join-Path $OutputPath ('journals-'+([guid]$approval.id).ToString('N'))) 'budget.jsonl'
$lastBudget=Get-Content -LiteralPath $journal -Tail 1 | ConvertFrom-Json
$accounted=[decimal]::Round([decimal]$lastBudget.accountedUsd,8)
$billingReconciled=$unknown.Count -eq 0 -and [Math]::Abs($accounted-$known) -lt [decimal]0.00000001
$summary=[ordered]@{
 runId=$run.runId; continuationOfRunId=$source.runId; withheldOriginalUnknownUsd=[decimal]0.0435; priorAccountedUsd=[decimal]3.2259218; nativeExitCode=$nativeExit; plannedTrials=68; trials=$run.trials.Count;
 initializedTrials=@($run.trials | Where-Object {$null -ne $_.state}).Count;
 plannedRequests=164; recordedRequests=@($run.trials | ForEach-Object {$_.samples}).Count;
 knownUsd=$known; accountedUsd=$accounted; maximumUsd=[decimal]6.7740782; expiresAtUtc=$expiry.ToString('o');
 unknownGenerations=$unknown.Count; billingReconciled=$billingReconciled; cancelled=$run.cancelled; failure=$run.failure;
 binariesUnchanged=$true; authorizesPaidRun=$false
}
$bytes=[Text.Encoding]::UTF8.GetBytes(($summary | ConvertTo-Json -Depth 100))
$stream=[IO.File]::Open((Join-Path $OutputPath 'execution-summary.json'),[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
try{$stream.Write($bytes,0,$bytes.Length);$stream.Flush($true)}finally{$stream.Dispose()}
if(!$billingReconciled -or $known -gt [decimal]6.7740782 -or $accounted -gt [decimal]6.7740782){exit 4}
exit $nativeExit
