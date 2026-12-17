import fs from 'node:fs/promises';import path from 'node:path';import assert from 'node:assert/strict';import {fileURLToPath} from 'node:url';
const out=path.dirname(fileURLToPath(import.meta.url)),read=async n=>JSON.parse(await fs.readFile(out+'/'+n,'utf8'));
const view=await read('combined-view.json'),rec=await read('combined-reconciliation.json'),a=await read('analysis.json'),manifest=await read('inputs.json');
assert.equal(view.isMeasuredRun,false);assert.equal(view.trials.length,rec.totalRecorded);assert.equal(rec.previousRecorded,205);assert.equal(rec.originalUnavailable,14);assert.equal(rec.planned,384);assert.equal(rec.totalRecorded+rec.remainingUnstarted+14,384);assert.equal(new Set(view.trials.map(t=>t.order)).size,view.trials.length);
assert.ok(view.trials.every(t=>t.state&&t.sourceRunId&&t.sourceBatch));assert.ok(view.trials.every(t=>t.order>14));assert.equal(a.summary.reduce((n,s)=>n+s.executed,0),view.trials.reduce((n,t)=>n+t.samples.length,0));
assert.equal(a.reconciliation.postflightViolations,0);assert.equal(a.reconciliation.missingTerminalRecords,0);
const items=await read('assessment/items.json'),judgments=await read('assessment/judgments.json'),byId=new Map(judgments.entries.map(j=>[j.itemId,j]));
assert.equal(items.length,judgments.entries.length);for(const i of items){assert.ok(byId.has(i.id));assert.deepEqual(byId.get(i.id).value,i.value);assert.equal(byId.get(i.id).kind,i.kind);}
assert.equal((await read('assessment/unreviewed-items.json')).length,0);
const idSet=new Set(),wire=[];for(const t of view.trials)for(const c of t.calls){assert.ok(!idSet.has(c.id));idSet.add(c.id);}
for(const dir of manifest.wireDirectories)for(const n of(await fs.readdir(path.resolve(out,dir))).filter(n=>n.endsWith('.json')))wire.push(JSON.parse(await fs.readFile(path.resolve(out,dir,n),'utf8')));
const requests=wire.filter(w=>w.endpoint);assert.equal(requests.length,idSet.size);for(const q of requests){assert.equal(wire.filter(w=>w.id===q.id&&(w.httpStatus||w.exceptionType)).length,1);}
for(const t of view.trials)assert.equal(requests.filter(q=>Number(q.binding.trialId)===t.order).length,t.calls.length);
for(const s of a.summary){assert.ok(s.usable<=s.executed);assert.ok(s.clean<=s.executed);assert.ok(s.definitionAvailable<=s.translationOccurrences);assert.ok(s.commonCovered<=s.commonExpected);}
const budgetOld=view.trials.flatMap(t=>t.calls).find(c=>c.id==='f0947823-d40f-4ecf-9929-583ad5b3ed44');assert.equal(budgetOld.state,'unknown');assert.equal(budgetOld.actualUsd,null);assert.equal(budgetOld.reservedUsd,0.043525);
const inventory=await read('figures/inventory.json');assert.equal(inventory.figures.length,10);for(const f of inventory.figures)for(const k of ['png','svg','spec'])assert.ok((await fs.stat(out+'/figures/'+f[k])).size>0);
console.log(JSON.stringify({version:'lexiloop-consolidated-verification-v2',recorded:rec.totalRecorded,originalUnavailable:14,remainingUnstarted:rec.remainingUnstarted,uniquePhysicalAttempts:idSet.size,completeBindingJudgments:items.length,figures:10,violations:0}));
