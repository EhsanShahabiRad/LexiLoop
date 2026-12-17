import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const analyzer = fileURLToPath(new URL('./analyze.mjs', import.meta.url));
const root = await fs.mkdtemp(path.join(os.tmpdir(), 'lexiloop-analysis-test-'));
const rubric = {id:'unit-test-fixture',cases:{fixture:{owner:'lernen|simple',
    requiredTranslationConcepts:[{id:'knowledge',alternatives:['learn','pick up']},{id:'study',alternatives:['study']}]}}};
const owner = {lemma:'lernen',variant:'simple',partOfSpeech:'verb',senses:[{translations:[
    {text:'to pick up',definition:'=UNSAFE()'},{text:'learn',definition:null}]}],forms:[]};
const run = {mode:'measured_db_only',referenceStatus:'source_reviewed',planId:rubric.id,runId:'UNIT-TEST-ONLY-NOT-A-MEASUREMENT',
    trials:[{arm:'db_only',scenario:'repeated',repetition:1,caseId:'fixture',failure:null,samples:[
        {occurrence:1,status:'resolved',failure:null,answer:{owners:[owner]},latencyMs:1},
        {occurrence:2,status:'failed',failure:'fixture_failure',answer:{owners:[]},latencyMs:2},
        {occurrence:3,status:'resolved',failure:'partial_fixture',answer:{owners:[owner]},latencyMs:3}]}]};
await fs.writeFile(path.join(root,'rubric.json'),JSON.stringify(rubric));

// These files deliberately remain labelled test fixtures and are not experiment results.
test('Synonyms cover one concept, failure retains denominator, CSV neutralizes a formula', async () => {
    const input=path.join(root,'fixture.json'), output=path.join(root,'checked');
    await fs.writeFile(input,JSON.stringify(run));
    const result=spawnSync(process.execPath,[analyzer,input,path.join(root,'rubric.json'),output],{encoding:'utf8'});
    assert.equal(result.status,0,result.stderr);
    const summary=JSON.parse(await fs.readFile(path.join(output,'analysis.json'),'utf8')).summaries[0];
    assert.equal(summary.requiredConcepts,6);
    assert.equal(summary.coveredConcepts,2);
    assert.equal(summary.conceptCoverage,1/3);
    assert.equal(summary.failed,2);
    assert.equal(summary.resolved,1);
    assert.equal(summary.payloads,2);
    assert.equal(summary.identityCoverage,2/3);
    assert.equal(summary.meanMs,1);
    const definitions=await fs.readFile(path.join(output,'definitions-review.csv'),'utf8');
    assert.ok(definitions.includes("'=UNSAFE()"));
    const repeated=spawnSync(process.execPath,[analyzer,input,path.join(root,'rubric.json'),output],{encoding:'utf8'});
    assert.notEqual(repeated.status,0);
});

test('Synthetic and mismatched references are rejected before creating output', async () => {
    for (const [label,change] of [['synthetic',{mode:'synthetic'}],['wrong-reference',{planId:'different'}]]) {
        const input=path.join(root,label+'.json'),output=path.join(root,label+'-output');
        await fs.writeFile(input,JSON.stringify({...run,...change}));
        const result=spawnSync(process.execPath,[analyzer,input,path.join(root,'rubric.json'),output],{encoding:'utf8'});
        assert.notEqual(result.status,0);
        await assert.rejects(fs.stat(output));
    }
});
