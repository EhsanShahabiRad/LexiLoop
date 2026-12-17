import fs from 'node:fs/promises';
import path from 'node:path';
const [archive, output] = process.argv.slice(2);
if (!archive || !output) throw new Error('Expected observation archive and new output directory');
const read = async p => JSON.parse((await fs.readFile(p, 'utf8')).replace(/^\uFEFF/, ''));
const matrix = await read(path.join(archive, 'conditions.json'));
const plan = await read(path.join(archive, 'plan.json'));
for (const test of plan.cases) test.expectedEmpty ??= false;
const rubric = await read(path.join(archive, 'reference-rubric.json'));
const norm = s => s.normalize('NFC').trim().toLowerCase().replace(/^to\s+/,'');
const postflight = await read(path.join(archive, 'postflight.json'));
const stable = x => Array.isArray(x) ? x.map(stable) : x && typeof x === 'object' ? Object.fromEntries(Object.keys(x).sort().map(k => [k, stable(x[k])])) : x;
const same = (a,b) => JSON.stringify(stable(a)) === JSON.stringify(stable(b));
const sum = a => a.reduce((n,x) => n+x, 0);
const quantile = (a,p) => { if (!a.length) return null; const b=[...a].sort((a,b)=>a-b), i=(b.length-1)*p, lo=Math.floor(i); return b[lo]+(b[Math.ceil(i)]-b[lo])*(i-lo); };
const metric = a => ({n:a.length, mean:a.length?sum(a)/a.length:null,p50:quantile(a,.5),p95:quantile(a,.95)});
const usd = a => Math.round(sum(a)*1e8)/1e8;
const definitions = a => a.owners.flatMap(o=>o.senses.flatMap(s=>s.translations));
const ids = new Set();
const reports = [];
for (const condition of matrix.conditions) {
  const run = await read(path.join(archive,condition.id,'run.json'));
  if(run.mode!=='live'||run.referenceStatus!=='source_reviewed'||!same(run.plan,plan))throw new Error('Reference/design drift: '+condition.id);
  const optimization=JSON.parse(run.settings.optimization);
  if(optimization.condition!==condition.id||optimization.standardOutput!==condition.standardOutput||optimization.promptCaching!==condition.promptCaching||!same(optimization.verification,condition.verification))throw new Error('Optimization drift');
  for(const [key,expected] of [['mappingProfile',condition.mapping],['contentProfile',condition.content],['directProfile',condition.verification]])if(!same(JSON.parse(run.settings[key]),expected))throw new Error('Model profile drift: '+key);
  const calls=run.trials.flatMap(t=>t.calls),gen=calls.filter(c=>c.kind==='generation');
  for(const call of calls) { if(ids.has(call.id))throw new Error('Duplicate physical call ID'); ids.add(call.id); }
  let cacheRead=0,cacheWrite=0,ordinary=0,ordinaryPriceCounterfactual=0;
  for(const c of gen) {
    const p=c.role==='verification'?condition.verification:c.schema==='lexiloop-ai-verb-resolution-v1'?condition.mapping:condition.content;
    if(c.model!==p.model)throw new Error('Physical model drift');
    if(c.state!=='settled'||c.actualUsd===null||c.inputTokens===null||c.outputTokens===null)continue;
    const cache=c.cacheUsage??{cachedInputTokens:0,cacheWrite30mTokens:0};
    const r=cache.cachedInputTokens,w=cache.cacheWrite30mTokens,o=c.inputTokens-r-w;
    if([r,w,o].some(n=>!Number.isInteger(n)||n<0)||(!condition.promptCaching&&(r||w)))throw new Error('Invalid input token partition');
    const charge=(o*p.inputUsdPerMillion+r*(p.cachedInputUsdPerMillion??0)+w*(p.cacheWrite30mUsdPerMillion??0)+c.outputTokens*p.outputUsdPerMillion)/1e6;
    const rounded=condition.promptCaching?Math.ceil((charge-1e-12)*1e8)/1e8:Math.round(charge*1e8)/1e8;
    if(Math.abs(c.actualUsd-rounded)>1e-8)throw new Error('Usage/price mismatch');
    cacheRead+=r; cacheWrite+=w; ordinary+=o;
    ordinaryPriceCounterfactual+=Math.round((c.inputTokens*p.inputUsdPerMillion+c.outputTokens*p.outputUsdPerMillion)/1e6*1e8)/1e8;
  }
  const rows=run.trials.flatMap(t=>t.samples.map(s=>{
    const translations=definitions(s.answer),failures=[t.failure,s.failure].filter(Boolean);
    const ref=rubric.cases[t.caseId]; if(!ref)throw new Error('Missing frozen concept rubric');
    const [lemma,variant]=ref.owner.split('|');
    const owner=s.answer.owners.find(o=>norm(o.lemma)===norm(lemma)&&o.variant===variant);
    const glosses=owner?.senses.flatMap(s=>s.translations.map(t=>norm(t.text)))??[];
    const selectedCovered=ref.requiredTranslationConcepts.filter(c=>c.alternatives.some(a=>glosses.includes(norm(a)))).length;
    const db=postflight.find(d=>d.condition===condition.id&&d.order===t.order);
    if(!db||db.database!==t.state?.storage)throw new Error('Missing matching database postflight');
    const clean=!failures.length&&s.status==='resolved'&&s.answer.owners.length>0;
    const missing=translations.filter(t=>!t.definition?.trim()).length;
    const quality=db.jobs.filter(j=>j.context?.qualityGate).map(j=>({schema:j.schema,state:j.context.qualityGate.state,candidate:j.context.qualityGate.candidate,verification:j.context.qualityGate.verification}));
    const core=quality.filter(q=>q.schema==='lexiloop-ai-verb-core-v3');
    const candidateTranslations=core.flatMap(q=>q.candidate.data?.candidates?.flatMap(c=>c.senses.flatMap(s=>s.translations))??[]);
    const candidateDefinitions=core.flatMap(q=>q.candidate.translationDefinitions??[]);
    return {condition:condition.id,order:t.order,caseId:t.caseId,query:t.query,repetition:t.repetition,status:s.status,
      failure:failures.join(';')||null,clean,ownerCorrect:!!owner,surfaceLinked:!!owner&&(norm(t.query)===norm(lemma)||owner.forms.some(f=>norm(f.text)===norm(t.query))),selectedCovered,selectedRequired:ref.requiredTranslationConcepts.length,latencyMs:s.latencyMs,firstUsableMs:s.firstUsableMs,cacheHit:s.cacheHit,
      ownerCount:s.answer.owners.length,senseCount:sum(s.answer.owners.map(o=>o.senses.length)),translations:translations.length,
      publishedDefinitions:translations.length-missing,missingDefinitions:missing,allReturnedTranslationsDefined:translations.length>0&&missing===0,
      sourceDefinitionCount:sum(s.answer.owners.flatMap(o=>o.senses.map(s=>s.sourceDefinition?1:0))),
      candidateTranslations:candidateTranslations.length,candidateDefinitions:candidateDefinitions.length,candidateAssessedDefinitions:candidateDefinitions.filter(d=>d.definition?.assessmentStatus==='assessed'&&d.definition?.text?.trim()).length,
      qualityParents:quality.map(q=>({schema:q.schema,state:q.state})),quality:s.quality,
      knownUsd:usd(t.calls.filter(c=>c.kind==='generation').map(c=>c.actualUsd??0)),database:t.state?.storage,
      inputTokens:sum(t.calls.filter(c=>c.kind==='generation').map(c=>c.inputTokens??0)),
      outputTokens:sum(t.calls.filter(c=>c.kind==='generation').map(c=>c.outputTokens??0)),
      reasoningTokens:sum(t.calls.filter(c=>c.kind==='generation').map(c=>c.reasoningTokens??0))};
  }));
  const clean=rows.filter(s=>s.clean);
  const categories=Object.fromEntries(['lemma','pos','translation','definition','form'].map(category=>{
    const scores=rows.map(s=>s.quality?.categories?.[category]).filter(Boolean);
    const total=Object.fromEntries(['correct','incorrect','required','covered','missing'].map(k=>[k,sum(scores.map(s=>s[k]))]));
    return [category,{...total,precision:total.correct+total.incorrect?total.correct/(total.correct+total.incorrect):null,coverage:total.required?total.covered/total.required:null}];
  }));
  const byRole=Object.fromEntries([...new Set(gen.map(c=>c.role+'|'+c.model))].map(k=>{const selected=gen.filter(c=>c.role+'|'+c.model===k);return[k,{calls:selected.length,knownUsd:usd(selected.map(c=>c.actualUsd??0)),inputTokens:sum(selected.map(c=>c.inputTokens??0)),outputTokens:sum(selected.map(c=>c.outputTokens??0)),reasoningTokens:sum(selected.map(c=>c.reasoningTokens??0)),durationMs:metric(selected.map(c=>c.durationMs))}];}));
  const total={condition:condition.id,requests:rows.length,cleanResolved:clean.length,failed:rows.filter(r=>r.failure).length,
    failureReasons:[...new Set(rows.map(r=>r.failure).filter(Boolean))],runFailure:run.failure,cancelled:run.cancelled,
    knownUsd:usd(gen.map(c=>c.actualUsd??0)),ordinaryPriceCounterfactualUsd:usd([ordinaryPriceCounterfactual]),cacheNetSavingsUsd:usd([ordinaryPriceCounterfactual,-usd(gen.map(c=>c.actualUsd??0))]),costPerRequest:rows.length?usd(gen.map(c=>c.actualUsd??0))/rows.length:null,
    physicalCalls:calls.length,countCalls:calls.filter(c=>c.kind==='count').length,unsettledInputCountCalls:calls.filter(c=>c.kind==='count'&&c.state!=='settled').length,generationCalls:gen.length,
    unknownGenerations:gen.filter(c=>c.state!=='settled'||c.actualUsd===null).length,
    inputTokens:sum(gen.map(c=>c.inputTokens??0)),outputTokens:sum(gen.map(c=>c.outputTokens??0)),reasoningTokens:sum(gen.map(c=>c.reasoningTokens??0)),
    ordinaryInputTokens:ordinary,cachedReadTokens:cacheRead,cacheWrite30mTokens:cacheWrite,
    cacheReadCalls:gen.filter(c=>(c.cacheUsage?.cachedInputTokens??0)>0).length,cacheWriteCalls:gen.filter(c=>(c.cacheUsage?.cacheWrite30mTokens??0)>0).length,
    allLatencyMs:metric(rows.map(s=>s.latencyMs)),cleanLatencyMs:metric(clean.map(s=>s.latencyMs)),firstUsableMs:metric(rows.map(s=>s.firstUsableMs).filter(v=>v!==null)),
    translations:sum(rows.map(r=>r.translations)),publishedDefinitions:sum(rows.map(r=>r.publishedDefinitions)),missingDefinitions:sum(rows.map(r=>r.missingDefinitions)),
    fullyDefinedResponses:rows.filter(r=>r.allReturnedTranslationsDefined).length,
    candidateTranslations:sum(rows.map(r=>r.candidateTranslations)),candidateDefinitions:sum(rows.map(r=>r.candidateDefinitions)),candidateAssessedDefinitions:sum(rows.map(r=>r.candidateAssessedDefinitions)),
    partialQualityParents:sum(rows.map(r=>r.qualityParents.filter(q=>q.state==='partial').length)),selectedConceptCovered:sum(rows.map(r=>r.selectedCovered)),selectedConceptRequired:sum(rows.map(r=>r.selectedRequired)),selectedConceptCoverage:sum(rows.map(r=>r.selectedCovered))/sum(rows.map(r=>r.selectedRequired)),ownerMatches:rows.filter(r=>r.ownerCorrect).length,surfaceLinks:rows.filter(r=>r.surfaceLinked).length,categories,byRole,
    startedAtUtc:run.startedAtUtc,finishedAtUtc:run.finishedAtUtc,rows};
  reports.push(total);
}
const baseline=reports[0];
const delta=(after,before)=>before?100*(after-before)/before:null;
const comparisons=reports.slice(1).map(report=>({condition:report.condition,costDeltaPercent:delta(report.knownUsd,baseline.knownUsd),
  allP50DeltaPercent:delta(report.allLatencyMs.p50,baseline.allLatencyMs.p50),cleanP50DeltaPercent:delta(report.cleanLatencyMs.p50,baseline.cleanLatencyMs.p50),
  outputTokenDeltaPercent:delta(report.outputTokens,baseline.outputTokens),cleanResolvedDelta:report.cleanResolved-baseline.cleanResolved,
  missingDefinitionDelta:report.missingDefinitions-baseline.missingDefinitions,
  paired:report.rows.map(r=>{const b=baseline.rows.find(b=>b.caseId===r.caseId&&b.repetition===r.repetition);if(!b)throw new Error('Missing paired request');return {caseId:r.caseId,repetition:r.repetition,bothClean:b.clean&&r.clean,costDeltaUsd:r.knownUsd-b.knownUsd,latencyDeltaMs:r.latencyMs-b.latencyMs,translationDelta:r.translations-b.translations,missingDefinitionDelta:r.missingDefinitions-b.missingDefinitions};})}));
for (const comparison of comparisons) {
  const report=reports.find(r=>r.condition===comparison.condition);
  const pairRows=report.rows.map(r=>({after:r,before:baseline.rows.find(b=>b.caseId===r.caseId&&b.repetition===r.repetition)})).filter(p=>p.after.clean&&p.before.clean);
  const before=usd(pairRows.map(p=>p.before.knownUsd)), after=usd(pairRows.map(p=>p.after.knownUsd));
  comparison.matchedClean={pairs:pairRows.length,beforeUsd:before,afterUsd:after,costDeltaPercent:delta(after,before),beforeLatencyMs:metric(pairRows.map(p=>p.before.latencyMs)),afterLatencyMs:metric(pairRows.map(p=>p.after.latencyMs)),pairedMedianLatencyDeltaMs:quantile(pairRows.map(p=>p.after.latencyMs-p.before.latencyMs),.5)};
}
const result={kind:reports.length===5?'five_independent_hybrid_optimization_conditions':'partial_optimization_diagnostic',requests:sum(reports.map(r=>r.requests)),knownUsd:usd(reports.map(r=>r.knownUsd)),quantileMethod:'linear interpolation at (n-1)*p',reports,comparisons,
  limitations:['Sequential A-E order; time/load/cache-warmth confounding','Six simple previously observed cases, five repetitions; exploratory only',
    'Frozen selected-fact matching is not exhaustive linguistic gold; definitions are not semantically adjudicated',
    'Legacy precision treats unlisted extra glosses as unmatched, not proven linguistic errors; raw grammatical-slot coverage exceeds this lazy core projection',
    'Clean resolved status is separate from all published definitions','Cache layout change is part of E; paid writes and reads both counted',
    'Only Hybrid cold PostgreSQL trials; no application database, end-to-end UI, concurrent or full second thesis run']};
await fs.mkdir(output,{recursive:false});
await fs.writeFile(path.join(output,'analysis.json'),JSON.stringify(result,null,2)+'\n',{flag:'wx'});
const csv=v=>v===null||v===undefined?'':('"'+String(v).replaceAll('"','""')+'"');
const cols=['condition','requests','cleanResolved','failed','knownUsd','costPerRequest','physicalCalls','generationCalls','inputTokens','outputTokens','reasoningTokens','cachedReadTokens','cacheWrite30mTokens','translations','publishedDefinitions','missingDefinitions','fullyDefinedResponses','selectedConceptCovered','selectedConceptRequired','selectedConceptCoverage'];
await fs.writeFile(path.join(output,'summary.csv'),[cols.join(','),...reports.map(r=>cols.map(k=>csv(r[k])).join(','))].join('\n')+'\n',{flag:'wx'});
const rowCols=['condition','order','caseId','query','repetition','status','failure','clean','latencyMs','firstUsableMs','knownUsd','inputTokens','outputTokens','reasoningTokens','translations','publishedDefinitions','missingDefinitions','allReturnedTranslationsDefined','candidateTranslations','candidateDefinitions','candidateAssessedDefinitions'];
await fs.writeFile(path.join(output,'requests.csv'),[rowCols.join(','),...reports.flatMap(r=>r.rows.map(row=>rowCols.map(k=>csv(row[k])).join(',')))].join('\n')+'\n',{flag:'wx'});
console.log(JSON.stringify({requests:result.requests,knownUsd:result.knownUsd,reports:reports.map(({rows,byRole,...r})=>r),comparisons:comparisons.map(({paired,...c})=>c)},null,2));
