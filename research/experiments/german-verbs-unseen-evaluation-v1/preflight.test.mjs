import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import {build,matchedIds} from './build-plan.mjs';
const read=async n=>JSON.parse(await fs.readFile(new URL(n,import.meta.url),'utf8'));
const reference=await read('reference-dataset.json'),sources=await read('reference-sources.json');
const {plan,snapshots,schedule}=build(reference,sources);
test('exact 384 distribution and matched empty reuse',()=>{
 assert.equal(reference.verbs.length,20);assert.equal(new Set(reference.verbs.map(v=>v.canonicalLemma)).size,20);
 assert.equal(plan.cases.length,64);assert.equal(plan.snapshots.length,13);assert.equal(schedule.slots.length,384);
 for(const arm of plan.arms){const slots=schedule.slots.filter(s=>s.arm===arm);assert.equal(slots.length,128);for(const [state,n]of [['empty',80],['preloaded',24],['incomplete',24]])assert.equal(slots.filter(s=>s.state===state).length,n);}
 assert.equal(schedule.slots.filter(s=>s.study==='A').length,240);assert.equal(schedule.slots.filter(s=>s.study==='B-additional').length,144);
 for(const id of matchedIds)assert.equal(schedule.slots.filter(s=>s.verbId===id).length,36);
 assert.deepEqual(schedule.slots.slice(0,3).map(s=>s.arm),plan.arms);
 assert.deepEqual(schedule.slots.slice(192,195).map(s=>s.arm),['direct_llm','hybrid','db_only']);
});
test('frozen outputs reproduce byte for byte',async()=>{
 for(const [name,value]of [['plan.json',plan],['snapshots.json',snapshots],['execution-schedule.json',schedule]])assert.equal(await fs.readFile(new URL(name,import.meta.url),'utf8'),JSON.stringify(value,null,2)+'\n');
});
test('reference has independent evidence and explicit ambiguity',()=>{
 assert.equal(reference.verbs.reduce((n,v)=>n+v.common.length,0),53);assert.equal(reference.verbs.reduce((n,v)=>n+v.secondary.length,0),28);
 for(const v of reference.verbs){assert.equal(v.partOfSpeech,'verb');assert.ok(v.inflectedQueryAnalyses.length);assert.ok(v.sourceIds.every(id=>sources.sources.some(s=>s.id===id&&s.status==='accessed')));for(const c of [...v.common,...v.secondary]){assert.ok(c.definition);assert.ok(c.translations.length);assert.ok(c.sourceIds.length);}}
 for(const id of ['V16','V17']){const v=reference.verbs.find(v=>v.id===id);assert.ok(v.citationForm.startsWith('sich '));assert.ok(!v.submittedLemmaQuery.includes(' '));assert.equal(v.canonicalLemma,v.submittedLemmaQuery);}
 const modal=reference.verbs.find(v=>v.id==='V08');assert.equal(modal.form,'sollte');assert.equal(modal.inflectedQueryAnalyses.length,4);
 assert.equal(reference.verbs.filter(v=>v.primaryCategory==='Modal').length,1);
});
test('incomplete fixtures retain identity and form but omit frozen concepts and definitions',()=>{
 for(const o of snapshots.omissions){const v=reference.verbs.find(v=>v.id===o.verbId),full=plan.snapshots.find(s=>s.id===v.id+'-preloaded').initialData.owners[0],partial=plan.snapshots.find(s=>s.id===o.snapshotId).initialData.owners[0];assert.equal(partial.lemma,full.lemma);assert.deepEqual(partial.forms,full.forms);assert.equal(partial.senses.length,full.senses.length-1);assert.ok(partial.senses.length>0);assert.equal(partial.senses[0].translations[0].definition,null);assert.deepEqual(o.removedCommonConcepts,[v.common.at(-1).id]);}
 assert.equal(plan.snapshots[0].initialData.owners.length,0);
});
test('profiles exactly retain previous stabilized configuration',async()=>{
 const p=await read('profiles.json'),old=await read('../german-verbs-final-comparison-v1/profiles.json');
 for(const k of ['mapping','content','direct','verification','contextPacking','explicitPrefixCaching','prompt'])assert.deepEqual(p[k],old[k]);
 const grant=await read('approval-template.disabled.json');assert.equal(grant.maximumUsd,0);assert.equal(grant.allowPaidProvider,false);assert.equal(grant.allowDisposableDatabase,false);assert.ok(new Date(grant.expiresAtUtc)<new Date('2026-01-01'));assert.equal(grant.id,'00000000-0000-0000-0000-000000000000');assert.equal(grant.target.port,55480);
});
