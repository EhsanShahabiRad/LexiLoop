import fs from 'node:fs/promises';
import path from 'node:path';

if (process.argv.length !== 5) throw Error('Usage: node analyze.mjs <run.json> <rubric.json> <new-output-directory>');
const [runFile, rubricFile, output] = process.argv.slice(2);
const run = JSON.parse(await fs.readFile(runFile, 'utf8'));
const rubric = JSON.parse(await fs.readFile(rubricFile, 'utf8'));
if (!['live','measured_db_only'].includes(run.mode) || run.referenceStatus !== 'source_reviewed'
    || run.planId !== rubric.id) throw Error('A matching source-reviewed measured run is required.');
const norm = value => String(value).normalize('NFC').trim().toLowerCase();
const gloss = value => norm(value).replace(/^to /, '');
const groups = new Map(), samples = [], definitions = [];
for (const trial of run.trials) {
    const rule = rubric.cases[trial.caseId];
    if (!rule) throw Error('Case missing from frozen rubric: ' + trial.caseId);
    const key = [trial.arm, trial.scenario, trial.caseId].join('|');
    if (!groups.has(key)) groups.set(key, {arm:trial.arm, scenario:trial.scenario, caseId:trial.caseId,
        requests:0, failed:0, resolved:0, notFound:0, payloads:0, identityHits:0, requiredConcepts:0, coveredConcepts:0,
        latencies:[], correctSlotFacts:0, requiredSlotFacts:0});
    const g = groups.get(key);
    for (const sample of trial.samples) {
        const failed = sample.failure != null || trial.failure != null || sample.status === 'failed';
        const owners = sample.answer.owners.filter(o => norm(o.lemma)+'|'+o.variant === rule.owner && o.partOfSpeech === 'verb');
        const words = new Set(owners.flatMap(o => o.senses.flatMap(s => s.translations.map(t => gloss(t.text)))));
        const covered = rule.requiredTranslationConcepts.filter(c => c.alternatives.some(a => words.has(gloss(a)))).length;
        g.requests++; g.failed += Number(failed); g.resolved += Number(sample.status === 'resolved' && !failed);
        g.notFound += Number(sample.status === 'not_found' && !failed); g.payloads += Number(sample.answer.owners.length > 0);
        g.identityHits += Number(owners.length > 0);
        g.requiredConcepts += rule.requiredTranslationConcepts.length; g.coveredConcepts += covered;
        if (!failed) g.latencies.push(sample.latencyMs);
        const formScore = sample.quality?.categories?.form;
        g.correctSlotFacts += formScore?.covered ?? 0; g.requiredSlotFacts += formScore?.required ?? 0;
        samples.push({arm:trial.arm,scenario:trial.scenario,repetition:trial.repetition,caseId:trial.caseId,
            occurrence:sample.occurrence,status:sample.status,failure:sample.failure??trial.failure??'',
            identity:owners.length>0,conceptsCovered:covered,conceptsRequired:rule.requiredTranslationConcepts.length,latencyMs:sample.latencyMs});
        for (const owner of sample.answer.owners) for (const sense of owner.senses) for (const translation of sense.translations)
            definitions.push({arm:trial.arm,scenario:trial.scenario,repetition:trial.repetition,caseId:trial.caseId,
                occurrence:sample.occurrence,lemma:owner.lemma,variant:owner.variant,translation:translation.text,
                definition:translation.definition??'',reviewStatus:'unadjudicated'});
    }
}
const percentile = (values, p) => values.length ? [...values].sort((a,b)=>a-b)[Math.ceil(values.length*p)-1] : null;
const summaries = [...groups.values()].map(({latencies,...g}) => ({...g,conceptCoverage:g.requiredConcepts?g.coveredConcepts/g.requiredConcepts:null,
    identityCoverage:g.identityHits/g.requests,formCoverage:g.requiredSlotFacts?g.correctSlotFacts/g.requiredSlotFacts:null,
    meanMs:latencies.length?latencies.reduce((a,b)=>a+b,0)/latencies.length:null,p50Ms:percentile(latencies,.5),p95Ms:percentile(latencies,.95)}));
const escaped = value => { const raw = String(value??''); const s = /^[=+@-]/.test(raw) ? "'"+raw : raw; return '"'+s.replaceAll('"','""')+'"'; };
const csv = rows => { const keys = Object.keys(rows[0]??{}); return keys.map(escaped).join(',')+'\r\n'+rows.map(r=>keys.map(k=>escaped(r[k])).join(',')).join('\r\n')+'\r\n'; };
await fs.mkdir(output);
await fs.writeFile(path.join(output,'concept-summary.csv'),csv(summaries),{flag:'wx'});
await fs.writeFile(path.join(output,'concept-samples.csv'),csv(samples),{flag:'wx'});
await fs.writeFile(path.join(output,'definitions-review.csv'),csv(definitions),{flag:'wx'});
await fs.writeFile(path.join(output,'analysis.json'),JSON.stringify({analysisVersion:2,runId:run.runId,planId:run.planId,mode:run.mode,
    measuredRequests:samples.length,trialCount:run.trials.length,failed:samples.filter(s=>s.failure).length,
    limitations:['Four convenience-selected lemmas; no population claim.','Repeated/concurrent samples are not independent lexical items.',
    'Concept coverage is lexical-string coverage, not contextual semantic certification.','Definitions and additional unlisted glosses require independent review.',
    'Raw scorer precision is closed-reference agreement, not adjudicated linguistic precision.'],summaries},null,2)+'\n',{flag:'wx'});
console.log(JSON.stringify({runId:run.runId,trials:run.trials.length,requests:samples.length,groups:summaries.length,output}));
