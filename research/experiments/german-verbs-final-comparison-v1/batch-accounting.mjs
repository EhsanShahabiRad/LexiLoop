import fs from 'node:fs/promises';
const [sourceFile,batchFile,sourceSummaryFile,batchSummaryFile,out]=process.argv.slice(2);
if(!out)throw Error('Usage: interrupted run, separate batch, both execution summaries, new output file');
const [source,batch,sourceSummary,batchSummary]=await Promise.all([sourceFile,batchFile,sourceSummaryFile,batchSummaryFile].map(async p=>JSON.parse(await fs.readFile(p,'utf8'))));
const stable=x=>Array.isArray(x)?x.map(stable):x&&typeof x==='object'?Object.fromEntries(Object.keys(x).sort().map(k=>[k,stable(x[k])])):x;
const same=(a,b)=>JSON.stringify(stable(a))===JSON.stringify(stable(b));
const sum=a=>a.reduce((n,x)=>n+x,0),money=a=>Math.round(sum(a)*1e8)/1e8;
if(batch.runId===source.runId||batch.settings.continuationOfRunId!==source.runId||!same(source.plan,batch.plan))throw Error('Invalid separate-batch lineage/design');
for(const role of ['mappingProfile','contentProfile','directProfile'])if(!same(JSON.parse(source.settings[role]),JSON.parse(batch.settings[role])))throw Error('Profile drift');
if(source.settings.directInstructions!==batch.settings.directInstructions||!same(JSON.parse(source.settings.directSchema),JSON.parse(batch.settings.directSchema)))throw Error('Direct baseline drift');
const selected=source.trials.filter(t=>!t.state);
if(selected.some(t=>t.failure!=='benchmark_allocation_stopped'||t.calls.length!==0)||selected.length!==68||sum(selected.map(t=>t.samples.length))!==164)throw Error('Invalid unstarted inventory');
if(batch.trials.length!==selected.length||batch.trials.some((t,i)=>{const s=selected[i];return ['order','arm','scenario','caseId','query','queryLanguage','repetition'].some(k=>t[k]!==s[k])||t.samples.length!==s.samples.length;}))throw Error('Separate batch changed selected coordinates');
const oldIds=new Set(source.trials.flatMap(t=>t.calls.map(c=>c.id)));
if(batch.trials.some(t=>t.calls.some(c=>oldIds.has(c.id))))throw Error('Physical call reused across batches');
const summarize=run=>({runId:run.runId,trials:run.trials.length,initializedTrials:run.trials.filter(t=>t.state).length,executedRequests:sum(run.trials.filter(t=>t.state).map(t=>t.samples.length)),unstartedSlots:sum(run.trials.filter(t=>!t.state).map(t=>t.samples.length)),
 arms:run.plan.arms.map(arm=>{const trials=run.trials.filter(t=>t.arm===arm&&t.state),samples=trials.flatMap(t=>t.samples.map(s=>({s,failure:s.failure??t.failure??(s.status==='failed'?'failed':null)}))),calls=trials.flatMap(t=>t.calls),gen=calls.filter(c=>c.kind==='generation');return{arm,initializedTrials:trials.length,executedRequests:samples.length,clean:samples.filter(r=>!r.failure).length,failed:samples.filter(r=>r.failure).length,failureReasons:Object.fromEntries([...new Set(samples.map(r=>r.failure).filter(Boolean))].map(f=>[f,samples.filter(r=>r.failure===f).length])),physicalCalls:calls.length,countCalls:calls.filter(c=>c.kind==='count').length,generationCalls:gen.length,knownUsd:money(gen.map(c=>c.actualUsd??0)),unknownGenerations:gen.filter(c=>c.actualUsd===null).length,unknownReservedUsd:money(gen.filter(c=>c.actualUsd===null).map(c=>c.reservedUsd))};})});
const first=summarize(source),second=summarize(batch),unknown=source.trials.flatMap(t=>t.calls).filter(c=>c.kind==='generation'&&c.actualUsd===null);
const accounted=money([sourceSummary.accountedUsd,batchSummary.accountedUsd]);
if(accounted>10.00000001)throw Error('Aggregate envelope exceeded');
const result={kind:'separate_batch_operational_accounting_not_pooled_scientific_run',source:first,separateBatch:second,
 originalInterruptedEvidenceUnchanged:true,sourceUnknownCallsRetried:false,sourceUnknownReservationReleased:false,withheldOriginalUnknownUsd:money(unknown.map(c=>c.reservedUsd)),
 requestedUnstartedRequests:164,separateBatchAllRequestedSlotsInitialized:second.initializedTrials===68,uniqueExecutedScheduleSlots:first.executedRequests+second.executedRequests,
 knownUsd:money([...first.arms,...second.arms].map(a=>a.knownUsd)),conservativeAggregateAccountedUsd:accounted,originalAggregateCeilingUsd:10,
 originalUninterruptedProtocolComplete:false,pooledScientificRunCreated:false,
 interpretation:'Separate batches retain separate quality/latency/coverage panels. Schedule-slot accounting is not a pooled final statistical comparison. Do not retry the original unknown-billing call or label internal/frozen-concept scoring independent linguistic gold.'};
await fs.writeFile(out,JSON.stringify(result,null,2)+'\n',{flag:'wx'});
console.log(JSON.stringify({requested:164,initialized:second.initializedTrials,executed:second.executedRequests,unknownNew:sum(second.arms.map(a=>a.unknownGenerations)),knownUsd:result.knownUsd,accountedUsd:accounted}));
