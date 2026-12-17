import fs from 'node:fs/promises';
const [oldPath,newPath,rubricPath,out]=process.argv.slice(2);
if(!out)throw Error('Usage: original run, interrupted run, frozen rubric, new output file');
const [oldRun,newRun,rubric]=await Promise.all([oldPath,newPath,rubricPath].map(async p=>JSON.parse(await fs.readFile(p,'utf8'))));
if(oldRun.planId!==newRun.planId||oldRun.planId!==rubric.id)throw Error('Plan identity mismatch');
const norm=x=>String(x).normalize('NFC').trim().toLowerCase();
const gloss=x=>norm(x).replace(/^to /,'');
const sum=a=>a.reduce((n,x)=>n+x,0),money=a=>Math.round(sum(a)*1e8)/1e8;
const key=(t,s)=>[t.arm,t.scenario,t.caseId,t.repetition,s.occurrence].join('|');
const rows=run=>run.trials.flatMap(t=>t.samples.map(s=>({t,s,key:key(t,s),failure:s.failure??t.failure??(s.status==='failed'?'failed':null)})));
// Array order is irrelevant only for this supplementary content/multiplicity control.
const content=x=>Array.isArray(x)?x.map(content).sort((a,b)=>JSON.stringify(a).localeCompare(JSON.stringify(b))):x&&typeof x==='object'?Object.fromEntries(Object.keys(x).sort().map(k=>[k,content(x[k])])):x;
const oldRows=rows(oldRun),newRows=rows(newRun),oldByKey=new Map(oldRows.map(r=>[r.key,r]));
const baseline=newRows.filter(r=>r.t.arm==='db_only');
const control={checked:baseline.length,strictOrderMatches:0,contentAndMultiplicityMatches:0,contentDifferences:[]};
for(const r of baseline){const old=oldByKey.get(r.key);if(JSON.stringify(r.s.answer)===JSON.stringify(old?.s.answer))control.strictOrderMatches++;if(JSON.stringify(content(r.s.answer))===JSON.stringify(content(old?.s.answer)))control.contentAndMultiplicityMatches++;else control.contentDifferences.push(r.key);}
let completeRepetitions=0;
for(let r=1;r<=newRun.plan.repetitions;r++){const trials=newRun.trials.filter(t=>t.repetition===r);if(trials.length!==108||trials.some(t=>!t.state))break;completeRepetitions=r;}
function metrics(run,maxRep){return run.plan.arms.map(arm=>{
 const trials=run.trials.filter(t=>t.arm===arm&&t.repetition<=maxRep),selected=rows({...run,trials}),clean=selected.filter(r=>!r.failure),calls=trials.flatMap(t=>t.calls),gen=calls.filter(c=>c.kind==='generation');
 let covered=0,required=0;
 for(const r of selected){const rule=rubric.cases[r.t.caseId];if(!rule)throw Error('Missing fixed rubric');const owners=r.s.answer.owners.filter(o=>norm(o.lemma)+'|'+o.variant===rule.owner&&o.partOfSpeech==='verb');const words=new Set(owners.flatMap(o=>o.senses.flatMap(s=>s.translations.map(t=>gloss(t.text)))));required+=rule.requiredTranslationConcepts.length;covered+=rule.requiredTranslationConcepts.filter(c=>c.alternatives.some(a=>words.has(gloss(a)))).length;}
 const translations=selected.flatMap(r=>r.s.answer.owners.flatMap(o=>o.senses.flatMap(s=>s.translations)));
 return{arm,requests:selected.length,clean:clean.length,failed:selected.length-clean.length,conceptsCovered:covered,conceptsRequired:required,selectedConceptCoverage:required?covered/required:null,
 physicalCalls:calls.length,countCalls:calls.filter(c=>c.kind==='count').length,generationCalls:gen.length,knownUsd:money(gen.map(c=>c.actualUsd??0)),unknownGenerations:gen.filter(c=>c.actualUsd===null).length,
 translationOccurrences:translations.length,publishedDefinitions:translations.filter(t=>t.definition?.trim()).length,pendingDefinitions:translations.filter(t=>!t.definition?.trim()).length,
 scenarios:run.plan.scenarios.map(scenario=>{const rs=clean.filter(r=>r.t.scenario===scenario),all=selected.filter(r=>r.t.scenario===scenario);return{scenario,requests:all.length,clean:rs.length,failed:all.length-rs.length,cleanMeanMs:rs.length?sum(rs.map(r=>r.s.latencyMs))/rs.length:null,cacheHits:all.filter(r=>r.s.cacheHit).length};})};
 });}
const result={kind:'interruption_audit_with_exploratory_complete_repetitions',originalRunId:oldRun.runId,interruptedRunId:newRun.runId,
 acceptedFinalComparison:false,plannedTrials:newRun.trials.length,initializedTrials:newRun.trials.filter(t=>t.state).length,executedRequests:newRows.filter(r=>r.t.state).length,unstartedRequestSlots:newRows.filter(r=>!r.t.state).length,
 executionByArm:newRun.plan.arms.map(arm=>({arm,executed:newRows.filter(r=>r.t.arm===arm&&r.t.state).length,unstarted:newRows.filter(r=>r.t.arm===arm&&!r.t.state).length,observedFailures:newRows.filter(r=>r.t.arm===arm&&r.t.state&&r.failure).map(r=>({key:r.key,failure:r.failure}))})),
 dbOnlySupplementaryControl:control,
 completeRepetitions,exploratorySubset:{selection:'Post-hoc first chronological fully initialized repetitions; no output-based lexical selection; all failures retained; original three-repetition protocol remains incomplete',original:metrics(oldRun,completeRepetitions),current:metrics(newRun,completeRepetitions)},
 limitations:['No completion, superiority or causal claim from interrupted or post-hoc subset evidence','Original/new raw runs and reference are not rewritten or pooled','Array-order normalization applies only to supplementary DB-only answer-content control, preserving values and multiplicity','Known costs are usage-derived, not provider invoice; unknown generation remains withheld','Coverage is frozen selected-concept matching, not independently established linguistic accuracy']};
await fs.writeFile(out,JSON.stringify(result,null,2)+'\n',{flag:'wx'});
console.log(JSON.stringify({executed:result.executedRequests,unstarted:result.unstartedRequestSlots,completeRepetitions,dbOnly:control,current:result.exploratorySubset.current}));
