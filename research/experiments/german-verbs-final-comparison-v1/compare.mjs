import fs from 'node:fs/promises';
import path from 'node:path';
const [beforeFile,beforeAnalysisFile,afterFile,afterAnalysisFile,output]=process.argv.slice(2);
if(!output)throw new Error('Expected original run/analysis,final run/analysis,new output directory');
const read=async p=>JSON.parse(await fs.readFile(p,'utf8'));
const [before,beforeAnalysis,after,afterAnalysis]=await Promise.all([beforeFile,beforeAnalysisFile,afterFile,afterAnalysisFile].map(read));
const stable=x=>Array.isArray(x)?x.map(stable):x&&typeof x==='object'?Object.fromEntries(Object.keys(x).sort().map(k=>[k,stable(x[k])])):x;
const same=(a,b)=>JSON.stringify(stable(a))===JSON.stringify(stable(b));
const sum=a=>a.reduce((n,x)=>n+x,0),usd=a=>Math.round(sum(a)*1e8)/1e8;
const normalize=p=>{const n=structuredClone(p);for(const c of n.cases)c.expectedEmpty??=false;for(const s of n.snapshots)for(const o of s.initialData.owners)for(const f of o.forms)for(const k of ['mood','tense','person','number'])f[k]??=null;return n;};
if(before.mode!=='live'||after.mode!=='live'||before.referenceStatus!=='source_reviewed'||after.referenceStatus!=='source_reviewed'||!same(normalize(before.plan),normalize(after.plan)))throw new Error('Frozen design drift');
if(before.measurementBoundary!==after.measurementBoundary)throw new Error('Measurement boundary drift');
for(const key of ['mappingProfile','contentProfile','directProfile'])if(!same(JSON.parse(before.settings[key]),JSON.parse(after.settings[key])))throw new Error('Profile drift: '+key);
if(before.settings.directInstructions!==after.settings.directInstructions||!same(JSON.parse(before.settings.directSchema),JSON.parse(after.settings.directSchema)))throw new Error('Direct baseline prompt/schema drift');
if(JSON.parse(after.settings.optimization??'null')!==null)throw new Error('Research optimization unexpectedly selected');
if(beforeAnalysis.runId!==before.runId||afterAnalysis.runId!==after.runId||beforeAnalysis.analysisVersion!==2||afterAnalysis.analysisVersion!==2)throw new Error('Mismatched original analysis method');
const key=(t,s)=>[t.arm,t.scenario,t.caseId,t.repetition,s.occurrence].join('|');
const rows=run=>run.trials.flatMap(t=>t.samples.map(s=>({key:key(t,s),arm:t.arm,scenario:t.scenario,caseId:t.caseId,repetition:t.repetition,occurrence:s.occurrence,initialized:!!t.state,
 status:s.status,failure:s.failure??t.failure??(s.status==='failed'?'failed':null),latencyMs:s.latencyMs,firstUsableMs:s.firstUsableMs,cacheHit:s.cacheHit,answer:s.answer})));
const beforeRows=rows(before),afterRows=rows(after);
function summarize(run,analysis){
 const all=rows(run),ids=new Set();
 for(const c of run.trials.flatMap(t=>t.calls)){if(ids.has(c.id))throw new Error('Duplicate physical call ID');ids.add(c.id);}
 return run.plan.arms.map(arm=>{
  const selected=all.filter(r=>r.arm===arm),clean=selected.filter(r=>!r.failure),calls=run.trials.filter(t=>t.arm===arm).flatMap(t=>t.calls),gen=calls.filter(c=>c.kind==='generation');
  const groups=analysis.summaries.filter(s=>s.arm===arm),required=sum(groups.map(g=>g.requiredConcepts)),covered=sum(groups.map(g=>g.coveredConcepts));
  const translations=selected.flatMap(s=>s.answer.owners.flatMap(o=>o.senses.flatMap(s=>s.translations)));
  return {arm,requests:selected.length,initializedRequests:selected.filter(r=>r.initialized).length,unstartedRequests:selected.filter(r=>!r.initialized).length,executedFailures:selected.filter(r=>r.initialized&&r.failure).length,cleanExecutions:clean.length,failedRequests:selected.filter(r=>r.failure).length,
   cleanResolved:clean.filter(r=>r.status==='resolved').length,payloads:selected.filter(r=>r.answer.owners.length>0).length,
   failureReasons:Object.fromEntries([...new Set(selected.map(r=>r.failure).filter(Boolean))].map(reason=>[reason,selected.filter(r=>r.failure===reason).length])),
   selectedConceptCovered:covered,selectedConceptRequired:required,selectedConceptCoverage:required?covered/required:null,
   physicalCalls:calls.length,countCalls:calls.filter(c=>c.kind==='count').length,generationCalls:gen.length,unknownGenerations:gen.filter(c=>c.state!=='settled'||c.actualUsd===null).length,
   unsettledInputCounts:calls.filter(c=>c.kind==='count'&&c.state!=='settled').length,
   knownUsd:usd(gen.map(c=>c.actualUsd??0)),unknownReservedUsd:usd(gen.filter(c=>c.actualUsd===null).map(c=>c.reservedUsd)),
   inputTokens:sum(gen.map(c=>c.inputTokens??0)),outputTokens:sum(gen.map(c=>c.outputTokens??0)),reasoningTokens:sum(gen.map(c=>c.reasoningTokens??0)),
   translationOccurrences:translations.length,publishedDefinitionOccurrences:translations.filter(t=>t.definition?.trim()).length,pendingDefinitionOccurrences:translations.filter(t=>!t.definition?.trim()).length,
   scenarios:run.aggregates.filter(a=>a.arm===arm).map(a=>{const sample=selected.filter(r=>r.scenario===a.scenario);return {scenario:a.scenario,requests:a.requests,cleanExecutions:a.successful,failed:a.failed,
      cleanMeanMs:a.meanMs,cleanP50Ms:a.p50Ms,cleanP95Ms:a.p95Ms,allMeanMs:sample.length?sum(sample.map(s=>s.latencyMs))/sample.length:null,knownUsd:a.actualUsd,physicalCalls:a.physicalCalls,generationCalls:a.generationCalls,cacheHitRate:a.cacheHitRate};})};
 });
}
const oldArms=summarize(before,beforeAnalysis),newArms=summarize(after,afterAnalysis),oldHybrid=oldArms.find(a=>a.arm==='hybrid'),newHybrid=newArms.find(a=>a.arm==='hybrid');
const measures=['requests','cleanExecutions','failedRequests','selectedConceptCoverage','physicalCalls','generationCalls','knownUsd'];
const thesis=measures.map(metric=>({metric,initial:oldHybrid[metric],final:newHybrid[metric]}));
for(const scenario of before.plan.scenarios)thesis.push({metric:scenario+'_clean_mean_ms',initial:oldHybrid.scenarios.find(s=>s.scenario===scenario).cleanMeanMs,final:newHybrid.scenarios.find(s=>s.scenario===scenario).cleanMeanMs});
const baselineRows=afterRows.filter(r=>r.arm==='db_only');
const baselineMismatches=baselineRows.filter(a=>{const b=beforeRows.find(b=>b.key===a.key);return !b||!same(a.answer,b.answer);}).map(r=>r.key);
const pairing=before.plan.scenarios.map(scenario=>{
 const pairs=afterRows.filter(a=>a.arm==='hybrid'&&a.scenario===scenario).map(a=>({a,b:beforeRows.find(b=>b.key===a.key)})).filter(p=>p.b&&!p.a.failure&&!p.b.failure);
 return {scenario,bothCleanPairs:pairs.length,initialMeanMs:pairs.length?sum(pairs.map(p=>p.b.latencyMs))/pairs.length:null,finalMeanMs:pairs.length?sum(pairs.map(p=>p.a.latencyMs))/pairs.length:null,meanDifferenceMs:pairs.length?sum(pairs.map(p=>p.a.latencyMs-p.b.latencyMs))/pairs.length:null};
});
const result={kind:'final_three_arm_before_after_comparison',originalRunId:before.runId,finalRunId:after.runId,originalPlanUnchanged:true,originalProfilesUnchanged:true,originalDirectPromptSchemaUnchanged:true,
 acceptedFinalComparison:after.trials.length===324&&afterRows.length===756&&after.trials.every(t=>t.state)&&!after.cancelled&&!after.settings.continuationOfRunId&&newArms.every(a=>a.unknownGenerations===0),
 executionStatus:after.trials.length!==324||afterRows.length!==756||after.trials.some(t=>!t.state)?'interrupted_incomplete':'fully_executed_with_recorded_outcomes',
 executedRequests:afterRows.filter(r=>r.initialized).length,unstartedRequestSlots:afterRows.filter(r=>!r.initialized).length,
 comparisonWarning:'Full planned-denominator scores include unstarted slots after interruption; do not treat these as a completed final experiment or a cost/quality improvement.',
 measurementBoundary:after.measurementBoundary,currentHybridConfiguration:'Condition B: concise + context packing; Luna none mapping; Sol medium generation/verifier; prefix caching disabled',
 plannedTrials:324,recordedTrials:after.trials.length,initializedTrials:after.trials.filter(t=>t.state).length,plannedRequests:756,recordedRequests:afterRows.length,
 cancelled:after.cancelled,runFailure:after.failure,knownUsd:usd(newArms.map(a=>a.knownUsd)),unknownGenerations:sum(newArms.map(a=>a.unknownGenerations)),
 originalArms:oldArms,finalArms:newArms,thesisHybridComparison:thesis,pairedCleanHybrid:pairing,
 dbOnlyAnswerComparison:{checked:baselineRows.length,matches:baselineRows.length-baselineMismatches.length,mismatches:baselineMismatches},
 limitations:['Four convenience-selected previously observed lemmas; no population claim','Before/after combined fixes and cloud/model-alias drift; no individual-change causal attribution',
 'Repeated/concurrent samples are correlated','Source-reviewed selected-concept string coverage is not independent linguistic gold','Definitions and additional unlisted glosses remain unadjudicated',
 'A clean operation can retain pending definitions; report them separately','Raw full grammar-slot scores exceed the lazy core projection; preserve original denominator','Application-services boundary excludes real Google login,UI,other hosted enrichment workers and browser round-trip']};
await fs.mkdir(output,{recursive:false});
const escaped=v=>{const raw=String(v??'');return '"'+(/^[=+@-]/.test(raw)?"'":'')+raw.replaceAll('"','""')+'"';};
const csv=(keys,rows)=>[keys.map(escaped).join(','),...rows.map(r=>keys.map(k=>escaped(r[k])).join(','))].join('\r\n')+'\r\n';
await fs.writeFile(path.join(output,'comparison.json'),JSON.stringify(result,null,2)+'\n',{flag:'wx'});
await fs.writeFile(path.join(output,'thesis-hybrid-comparison.csv'),csv(['metric','initial','final','executionStatus','executedRequests','unstartedRequestSlots','acceptedFinalComparison'],thesis.map(row=>({...row,executionStatus:result.executionStatus,executedRequests:result.executedRequests,unstartedRequestSlots:result.unstartedRequestSlots,acceptedFinalComparison:result.acceptedFinalComparison}))),{flag:'wx'});
const keys=['arm','requests','initializedRequests','unstartedRequests','executedFailures','cleanExecutions','failedRequests','cleanResolved','payloads','selectedConceptCovered','selectedConceptRequired','selectedConceptCoverage','physicalCalls','countCalls','generationCalls','unknownGenerations','knownUsd','inputTokens','outputTokens','reasoningTokens','translationOccurrences','publishedDefinitionOccurrences','pendingDefinitionOccurrences'];
await fs.writeFile(path.join(output,'final-three-arm-summary.csv'),csv(keys,newArms),{flag:'wx'});
console.log(JSON.stringify({requests:result.recordedRequests,trials:result.initializedTrials,knownUsd:result.knownUsd,unknownGenerations:result.unknownGenerations,thesis:thesis,dbOnly:result.dbOnlyAnswerComparison},null,2));
