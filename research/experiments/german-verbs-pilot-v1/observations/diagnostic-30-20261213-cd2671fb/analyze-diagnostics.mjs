import fs from 'node:fs/promises';
const [oldPath,canaryPath,comparisonPath,rubricPath,outPath]=process.argv.slice(2);
if(!outPath)throw new Error('Expected old run, canary run, comparison run, rubric and output paths');
const [old,canary,comparison,rubric]=await Promise.all([oldPath,canaryPath,comparisonPath,rubricPath].map(async p=>JSON.parse(await fs.readFile(p,'utf8'))));
const stable=x=>Array.isArray(x)?x.map(stable):x&&typeof x==='object'?Object.fromEntries(Object.keys(x).sort().map(k=>[k,stable(x[k])])):x;
const same=(a,b)=>JSON.stringify(stable(a))===JSON.stringify(stable(b));
for(const run of [canary,comparison]){
  if(run.mode!=='live'||run.referenceStatus!=='source_reviewed')throw new Error('Measured live source-reviewed data required');
  for(const test of run.plan.cases)if(!same(test,old.plan.cases.find(c=>c.id===test.id)))throw new Error('Reference case drift');
  for(const snapshot of run.plan.snapshots)if(!same(snapshot,old.plan.snapshots.find(s=>s.id===snapshot.id)))throw new Error('Snapshot drift');
  for(const key of ['mappingProfile','contentProfile','directProfile'])if(!same(JSON.parse(run.settings[key]),JSON.parse(old.settings[key])))throw new Error('Model profile drift');
}
const norm=s=>s.normalize('NFC').trim().toLowerCase().replace(/^to\s+/,'');
const median=a=>{const b=[...a].sort((a,b)=>a-b);return b.length?b.length%2?b[(b.length-1)/2]:(b[b.length/2-1]+b[b.length/2])/2:null;};
const round=x=>x===null?null:Math.round((x+Number.EPSILON)*1e8)/1e8;
function analyze(run,ids,scenario){
  const trials=run.trials.filter(t=>ids.includes(t.caseId)&&t.scenario===scenario);
  const rows=trials.flatMap(t=>t.samples.map(s=>{
    const ref=rubric.cases[t.caseId];if(!ref)throw new Error('Missing concept reference');
    const [lemma,variant]=ref.owner.split('|');
    const owner=s.answer.owners.find(o=>norm(o.lemma)===norm(lemma)&&o.variant===variant);
    const glosses=owner?.senses.flatMap(s=>s.translations.map(t=>norm(t.text)))??[];
    return {arm:t.arm,caseId:t.caseId,query:t.query,repetition:t.repetition,occurrence:s.occurrence,status:s.status,failure:s.failure,
      hasPayload:s.answer.owners.length>0,clean:!s.failure,usable:!s.failure&&s.answer.owners.length>0,ownerCorrect:!!owner,
      surfaceLinked:!!owner&&(norm(t.query)===norm(lemma)||owner.forms.some(f=>norm(f.text)===norm(t.query))),
      cacheHit:s.cacheHit,latencyMs:s.latencyMs,
      covered:ref.requiredTranslationConcepts.filter(c=>c.alternatives.some(a=>glosses.includes(norm(a)))).length,
      required:ref.requiredTranslationConcepts.length,glosses};
  }));
  const arms=Object.fromEntries([...new Set(trials.map(t=>t.arm))].map(arm=>{
    const samples=rows.filter(s=>s.arm===arm),calls=trials.filter(t=>t.arm===arm).flatMap(t=>t.calls);
    const cost=calls.reduce((sum,c)=>sum+(c.actualUsd??0),0),usable=samples.filter(s=>s.usable).length;
    const passed=samples.filter(s=>s.clean);
    const covered=samples.reduce((sum,s)=>sum+s.covered,0),required=samples.reduce((sum,s)=>sum+s.required,0);
    const max=(values)=>values.length?Math.max(...values):null;
    const coreCounts=calls.filter(c=>c.kind==='count'&&c.role==='verification'&&c.schema==='lexiloop-ai-verb-core-v3').map(c=>c.countedInputTokens);
    return [arm,{recordedRequests:samples.length,cleanExecutions:passed.length,payloads:samples.filter(s=>s.hasPayload).length,
      usablePayloads:usable,failedRequests:samples.filter(s=>s.failure).length,
      failureReasons:[...new Set(samples.map(s=>s.failure).filter(Boolean))],cacheHits:samples.filter(s=>s.cacheHit).length,
      selectedConceptCovered:covered,selectedConceptRequired:required,selectedConceptCoverage:required?round(covered/required):null,
      ownerMatches:samples.filter(s=>s.ownerCorrect).length,surfaceLinks:samples.filter(s=>s.surfaceLinked).length,
      knownUsd:round(cost),usdPerRecordedRequest:samples.length?round(cost/samples.length):null,usdPerUsablePayload:usable?round(cost/usable):null,
      physicalCalls:calls.length,countCalls:calls.filter(c=>c.kind==='count').length,generations:calls.filter(c=>c.kind==='generation').length,
      unknownGenerations:calls.filter(c=>c.kind==='generation'&&c.actualUsd===null).length,
      inputTokens:calls.filter(c=>c.kind==='generation').reduce((sum,c)=>sum+(c.inputTokens??0),0),
      outputTokens:calls.filter(c=>c.kind==='generation').reduce((sum,c)=>sum+(c.outputTokens??0),0),
      maxCoreVerifierCount:max(coreCounts),coreVerifierCounts:coreCounts,
      cleanMedianMs:median(passed.map(s=>s.latencyMs)),usableMedianMs:median(samples.filter(s=>s.usable).map(s=>s.latencyMs))}];
  }));
  return {runId:run.runId,scenario,repetitions:run.plan.repetitions,caseIds:ids,rows,arms};
}
const idsA=canary.plan.cases.map(c=>c.id),idsB=comparison.plan.cases.map(c=>c.id);
const result={kind:'small_diagnostic_before_after_not_full_second_run',referenceUnchanged:true,profilesUnchanged:true,
  beforeCanary:analyze(old,idsA,'repeated'),afterCanary:analyze(canary,idsA,'repeated'),
  beforeComparison:analyze(old,idsB,'cold'),afterComparison:analyze(comparison,idsB,'cold'),
  totalRecordedRequests:canary.trials.reduce((n,t)=>n+t.samples.length,0)+comparison.trials.reduce((n,t)=>n+t.samples.length,0),
  totalKnownUsd:round([...canary.trials,...comparison.trials].flatMap(t=>t.calls).reduce((sum,c)=>sum+(c.actualUsd??0),0)),
  limitations:['Diagnostic cases were observed in the first run, not held out','Small unequal repetition counts; descriptive comparison only',
    'Selected-concept string coverage is not semantic gold or linguistic precision','Definitions and extra glosses remain unadjudicated',
    'Clean/usable latency is conditioned on success; preserve failure counts','More successful verification can increase cost compared with an early failure',
    'Canary repeated requests are correlated; do not pool with cold comparison','No concurrent scenario or full original plan was executed']};
await fs.writeFile(outPath,JSON.stringify(result,null,2)+'\n',{flag:'wx'});
console.log(JSON.stringify({totalRequests:result.totalRecordedRequests,totalKnownUsd:result.totalKnownUsd,
  canary:result.afterCanary.arms,oldCold:result.beforeComparison.arms,newCold:result.afterComparison.arms},null,2));
