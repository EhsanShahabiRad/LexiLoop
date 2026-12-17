import fs from 'node:fs/promises';
const [beforePath,afterPath,rubricPath,outPath]=process.argv.slice(2);
if(!outPath)throw Error('Expected baseline run, new run, frozen rubric, new output path');
const [before,after,rubric]=await Promise.all([beforePath,afterPath,rubricPath].map(async p=>JSON.parse(await fs.readFile(p,'utf8'))));
const stable=x=>Array.isArray(x)?x.map(stable):x&&typeof x==='object'?Object.fromEntries(Object.keys(x).sort().map(k=>[k,stable(x[k])])):x;
const same=(a,b)=>JSON.stringify(stable(a))===JSON.stringify(stable(b));
for(const r of [before,after])if(r.mode!=='live'||r.referenceStatus!=='source_reviewed')throw Error('Measured reviewed-source runs required');
if(after.plan.arms.length!==1||after.plan.arms[0]!=='hybrid'||after.plan.repetitions!==2||after.plan.scenarios.join()!=='cold')throw Error('Unexpected diagnostic protocol');
for(const c of after.plan.cases)if(!same(c,before.plan.cases.find(x=>x.id===c.id)))throw Error('Reference/case drift');
if(!same(after.plan.snapshots,before.plan.snapshots))throw Error('Initial snapshot drift');
for(const k of ['mappingProfile','contentProfile','directProfile'])if(!same(JSON.parse(before.settings[k]),JSON.parse(after.settings[k])))throw Error('Model/reasoning/profile drift');
for(const k of ['runtime','rate','hybridMonetaryPolicy','target'])if(before.settings[k]!==after.settings[k])throw Error('Runtime or target drift: '+k);
const norm=s=>s.normalize('NFC').trim().toLowerCase().replace(/^to\s+/,'');
const round=x=>x===null?null:Math.round((x+Number.EPSILON)*1e8)/1e8;
const med=a=>{const b=[...a].sort((a,b)=>a-b);return b.length?(b[Math.floor((b.length-1)/2)]+b[Math.ceil((b.length-1)/2)])/2:null;};
const cases=after.plan.cases.map(c=>c.id);
function summarize(run){
 const trials=run.trials.filter(t=>t.arm==='hybrid'&&t.scenario==='cold'&&cases.includes(t.caseId));
 const rows=trials.flatMap(t=>t.samples.map(s=>{
  const ref=rubric.cases[t.caseId];if(!ref)throw Error('Missing frozen concept rubric');
  const [lemma,variant]=ref.owner.split('|');
  const owner=s.answer.owners.find(o=>norm(o.lemma)===norm(lemma)&&o.variant===variant);
  const units=s.answer.owners.flatMap(o=>o.senses.map((sense,index)=>({lemma:o.lemma,variant:o.variant,senseIndex:index,translations:sense.translations})));
  const translations=units.flatMap(u=>u.translations),glosses=owner?.senses.flatMap(s=>s.translations.map(t=>norm(t.text)))??[];
  return {caseId:t.caseId,query:t.query,repetition:t.repetition,status:s.status,failure:s.failure,clean:!s.failure,hasPayload:s.answer.owners.length>0,latencyMs:s.latencyMs,
   ownerCorrect:!!owner,surfaceLinked:!!owner&&(norm(t.query)===norm(lemma)||owner.forms.some(f=>norm(f.text)===norm(t.query))),
   selectedConceptCovered:ref.requiredTranslationConcepts.filter(c=>c.alternatives.some(a=>glosses.includes(norm(a)))).length,selectedConceptRequired:ref.requiredTranslationConcepts.length,
   senses:units.length,translations:translations.length,definitions:translations.filter(t=>typeof t.definition==='string'&&t.definition.trim()).length,
   definitionWords:translations.reduce((n,t)=>n+(t.definition?.trim().split(/\s+/).length??0),0),definitionCharacters:translations.reduce((n,t)=>n+(t.definition?.length??0),0),glosses,units};
 }));
 const calls=trials.flatMap(t=>t.calls),gen=calls.filter(c=>c.kind==='generation'),clean=rows.filter(s=>s.clean),payloads=rows.filter(s=>s.hasPayload),cleanPayloads=rows.filter(s=>s.clean&&s.hasPayload);
 const groups={};for(const c of calls){const key=[c.kind,c.schema,c.role].join(' / ');const g=groups[key]??={calls:0,durationMs:0,knownUsd:0,inputTokens:0,outputTokens:0,reasoningTokens:0};g.calls++;g.durationMs+=c.durationMs??0;g.knownUsd+=c.actualUsd??0;g.inputTokens+=c.inputTokens??0;g.outputTokens+=c.outputTokens??0;g.reasoningTokens+=c.reasoningTokens??0;}
 for(const g of Object.values(groups)){g.knownUsd=round(g.knownUsd);g.meanDurationMs=g.durationMs/g.calls;}
 const cost=gen.reduce((n,c)=>n+(c.actualUsd??0),0),covered=rows.reduce((n,s)=>n+s.selectedConceptCovered,0),required=rows.reduce((n,s)=>n+s.selectedConceptRequired,0);
 const sum=k=>rows.reduce((n,r)=>n+r[k],0);
 return {runId:run.runId,exportedFailure:run.failure,cancelled:run.cancelled,rows,groups,summary:{requests:rows.length,clean:clean.length,payloads:payloads.length,cleanPayloads:cleanPayloads.length,
 failures:rows.filter(r=>r.failure).map(r=>({caseId:r.caseId,repetition:r.repetition,failure:r.failure})),knownUsd:round(cost),usdPerRequest:round(cost/rows.length),usdPerCleanPayload:cleanPayloads.length?round(cost/cleanPayloads.length):null,
 allMedianMs:med(rows.map(s=>s.latencyMs)),cleanMedianMs:med(clean.map(s=>s.latencyMs)),selectedConceptCovered:covered,selectedConceptRequired:required,selectedConceptCoverage:covered/required,
 ownerMatches:rows.filter(s=>s.ownerCorrect).length,surfaceLinks:rows.filter(s=>s.surfaceLinked).length,senses:sum('senses'),translations:sum('translations'),definitions:sum('definitions'),missingDefinitions:sum('translations')-sum('definitions'),
 completeDefinitionResponses:rows.filter(r=>r.hasPayload&&r.translations===r.definitions).length,definitionCoverage:sum('translations')?sum('definitions')/sum('translations'):null,
 definitionWords:sum('definitionWords'),meanDefinitionWords:sum('definitions')?sum('definitionWords')/sum('definitions'):null,definitionCharacters:sum('definitionCharacters'),
 physicalCalls:calls.length,countCalls:calls.filter(c=>c.kind==='count').length,generations:gen.length,unknownGenerations:gen.filter(c=>c.actualUsd===null).length,
 inputTokens:gen.reduce((n,c)=>n+(c.inputTokens??0),0),outputTokens:gen.reduce((n,c)=>n+(c.outputTokens??0),0),reasoningTokens:gen.reduce((n,c)=>n+(c.reasoningTokens??0),0)}};
}
const b=summarize(before),a=summarize(after);
if(b.summary.requests!==8||a.summary.requests!==8)throw Error('Expected eight matched requests per run');
const paired=a.rows.map(r=>{const old=b.rows.find(s=>s.caseId===r.caseId&&s.repetition===r.repetition);if(!old)throw Error('Missing matched trial');return {caseId:r.caseId,repetition:r.repetition,beforeSenses:old.senses,afterSenses:r.senses,beforeTranslations:old.translations,afterTranslations:r.translations,beforeDefinitions:old.definitions,afterDefinitions:r.definitions,
 addedGlossSpellings:[...new Set(r.glosses)].filter(g=>!old.glosses.includes(g)),missingGlossSpellings:[...new Set(old.glosses)].filter(g=>!r.glosses.includes(g)),note:'Literal gloss changes are diagnostic differences, not semantic verdicts or reference edits'};});
const change={};for(const k of ['knownUsd','usdPerRequest','usdPerCleanPayload','allMedianMs','cleanMedianMs','inputTokens','outputTokens','meanDefinitionWords'])change[k]={before:b.summary[k],after:a.summary[k],percent:b.summary[k]?100*(a.summary[k]/b.summary[k]-1):null};
const output={kind:'matched_concise_output_diagnostic_not_full_run_two',profilesAndReferencesUnchanged:true,before:b,after:a,change,paired,
 semanticPreservation:'Requires review of inventories and per-equivalent definitions; selected-concept checks and counts alone cannot certify it',
 limitations:['Eight sequential before/after cold observations, two repetitions, previously observed cases','No randomization or identical generated payload; provider load and stochastic output may affect differences','Clean latency and cost per clean payload are conditioned on success; retain every failure','Generation output includes reasoning tokens; do not add reasoning again','Fewer senses/translations or incomplete definitions are not an efficiency improvement','Clean benchmark status does not mean every definition passed: report complete-definition responses and held definition counts separately','No current-price or independent provider-invoice reconciliation','No full second thesis experiment, reverse/concurrent/details or held-out evaluation']};
await fs.writeFile(outPath,JSON.stringify(output,null,2)+'\n',{flag:'wx'});
console.log(JSON.stringify({before:b.summary,after:a.summary,change,paired},null,2));
