import fs from 'node:fs/promises';
import path from 'node:path';
import {execFile} from 'node:child_process';
import os from 'node:os';
const [runFile,targetFile,output]=process.argv.slice(2);
if(!output)throw new Error('Expected measured run.json and new output JSON');
const run=JSON.parse(await fs.readFile(runFile,'utf8'));
const records=[],violations=[];
const target=JSON.parse(await fs.readFile(targetFile,'utf8')).target;
const relative=path.relative(os.tmpdir(),target.dataDirectory).replaceAll('\\','/');
if(target.port<55479||target.port>55579||!/^lexiloop-benchmark-[^/]+\/cluster$/.test(relative)||!path.isAbsolute(target.dataDirectory))throw new Error('Invalid disposable target');
const psql='C:/Program Files/PostgreSQL/16/bin/psql.exe';
const query=async(database,sql)=>{
 if(database!=='postgres'&&!/^lexiloop_benchmark_[a-f0-9]{32}$/.test(database))throw new Error('Non-research database refused');
 const args=['-X','-w','-h','127.0.0.1','-p',String(target.port),'-U','lexiloop_test','-d',database,'-At','-c',sql];
 return JSON.parse(await new Promise((resolve,reject)=>execFile(psql,args,{windowsHide:true,maxBuffer:16000000},(error,stdout,stderr)=>error?reject(new Error(stderr)):resolve(stdout))));
};
const identityMatches=i=>i.user==='lexiloop_test'&&i.port===target.port&&path.resolve(i.directory).toLowerCase()===path.resolve(target.dataDirectory).toLowerCase();
const identity=await query('postgres',"SELECT jsonb_build_object('user',current_user,'port',inet_server_port(),'directory',current_setting('data_directory'))");
if(!identityMatches(identity))throw new Error('Wrong disposable target');
for(const trial of run.trials){
 if(!trial.state){records.push({order:trial.order,arm:trial.arm,caseId:trial.caseId,initialized:false,failure:trial.failure});continue;}
 const data=await query(trial.state.storage,`SELECT jsonb_build_object(
 'identity',jsonb_build_object('user',current_user,'port',inet_server_port(),'directory',current_setting('data_directory')),
 'counts',jsonb_build_object('words',(SELECT count(*) FROM words),'lexemes',(SELECT count(*) FROM word_lexemes),'senses',(SELECT count(*) FROM word_senses),'translations',(SELECT count(*) FROM sense_translations),'publishedDefinitions',(SELECT count(*) FROM sense_translations WHERE reference_definition_text IS NOT NULL),'users',(SELECT count(*) FROM users),'userMeanings',(SELECT count(*) FROM user_meanings),'collections',(SELECT count(*) FROM collections),'collectionItems',(SELECT count(*) FROM collection_items),'applicationTables',(SELECT count(*) FROM information_schema.tables WHERE table_schema='public' AND table_type='BASE TABLE' AND table_name<>'__EFMigrationsHistory'),'columns',(SELECT count(*) FROM information_schema.columns WHERE table_schema='public' AND table_name<>'__EFMigrationsHistory'),'foreignKeys',(SELECT count(*) FROM pg_constraint c JOIN pg_class r ON r.oid=c.conrelid JOIN pg_namespace n ON n.oid=r.relnamespace WHERE n.nspname='public' AND c.contype='f'),'nonPrimaryIndexes',(SELECT count(*) FROM pg_index i JOIN pg_class r ON r.oid=i.indrelid JOIN pg_namespace n ON n.oid=r.relnamespace WHERE n.nspname='public' AND NOT i.indisprimary),'checks',(SELECT count(*) FROM pg_constraint c JOIN pg_class r ON r.oid=c.conrelid JOIN pg_namespace n ON n.oid=r.relnamespace WHERE n.nspname='public' AND c.contype='c')),
 'migrations',(SELECT jsonb_agg("MigrationId" ORDER BY "MigrationId") FROM "__EFMigrationsHistory"),
 'jobs',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',id,'schema',schema_version,'state',state,'requestKey',request_key,'failure',last_failure_code,'context',jsonb_build_object('qualityGate',context_json->'qualityGate','researchExecution',context_json->'researchExecution','providerPolicy',context_json->'providerPolicy','tokenBillingReceipts',context_json->'tokenBillingReceipts')) ORDER BY created_at_utc,id),'[]') FROM dictionary_query_jobs),
 'attempts',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',id,'jobId',job_id,'kind',request_kind,'state',state,'inputTokens',actual_input_tokens,'outputTokens',actual_output_tokens,'reasoningTokens',actual_reasoning_tokens,'actualUsd',actual_usd,'countedInputTokens',counted_input_tokens,'dispatchedAtUtc',dispatched_at_utc,'failure',last_failure_code) ORDER BY created_at_utc,id),'[]') FROM dictionary_query_attempts),
 'canonical',(SELECT coalesce(jsonb_agg(jsonb_build_object('wordId',w.id,'lemma',w.text,'lexemeId',l.id,'features',l.features_json,'senseId',s.id,'sourceDefinition',s.definition_text,'senseSourceId',s.source_id,'translations',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',t.id,'text',t.translation_text,'definition',t.reference_definition_text,'sourceId',t.source_id,'definitionSourceId',t.reference_definition_source_id,'usageNote',t.usage_note,'register',t.register_label) ORDER BY t.id),'[]') FROM sense_translations t WHERE t.sense_id=s.id)) ORDER BY w.text,l.id,s.id),'[]') FROM words w JOIN word_lexemes l ON l.word_id=w.id JOIN word_senses s ON s.word_lexeme_id=l.id),
 'sources',(SELECT coalesce(jsonb_agg(jsonb_build_object('name',name,'version',version,'attribution',attribution)),'[]') FROM dictionary_sources))`);
 if(!identityMatches(data.identity))throw new Error('Database target changed');
 if(data.counts.users||data.counts.userMeanings||data.counts.collections||data.counts.collectionItems)violations.push({order:trial.order,reason:'personal_rows'});
 if(JSON.stringify(data.migrations)!==JSON.stringify(trial.state.migrations))violations.push({order:trial.order,reason:'migration_drift'});
 if(trial.arm==='hybrid'){
  if(data.attempts.filter(a=>a.dispatchedAtUtc).length!==trial.calls.length)violations.push({order:trial.order,reason:'physical_call_count_mismatch'});
  for(const call of trial.calls){const a=data.attempts.find(a=>a.id===call.id);if(!a||a.state!==call.state||a.countedInputTokens!==call.countedInputTokens||call.kind==='generation'&&(Math.abs((a.actualUsd??0)-(call.actualUsd??0))>1e-8||a.inputTokens!==call.inputTokens||a.outputTokens!==call.outputTokens||a.reasoningTokens!==call.reasoningTokens)||call.kind==='count'&&(call.actualUsd!==0||call.inputTokens!==0||call.outputTokens!==0||call.reasoningTokens!==0))violations.push({order:trial.order,reason:'settlement_mismatch',callId:call.id});}
 }else{
  if(data.attempts.length||data.jobs.length)violations.push({order:trial.order,reason:'unexpected_provider_job_in_baseline'});
  if(trial.arm==='db_only'&&trial.calls.length)violations.push({order:trial.order,reason:'db_only_provider_call'});
  const owners=trial.state.initialData.owners;
  const expected={words:new Set(owners.map(o=>o.lemma.normalize('NFC').trim().toLowerCase())).size,lexemes:owners.length,senses:owners.reduce((n,o)=>n+o.senses.length,0),translations:owners.flatMap(o=>o.senses.flatMap(s=>s.translations)).length,publishedDefinitions:owners.flatMap(o=>o.senses.flatMap(s=>s.translations)).filter(t=>t.definition).length};
  for(const [k,v]of Object.entries(expected))if(data.counts[k]!==v)violations.push({order:trial.order,reason:'baseline_snapshot_rows_changed',field:k,expected:v,actual:data.counts[k]});
 }
 records.push({order:trial.order,arm:trial.arm,caseId:trial.caseId,scenario:trial.scenario,repetition:trial.repetition,database:trial.state.storage,initialized:true,...data});
}
const result={version:'lexiloop-canonical-evidence-v2',runId:run.runId,target:identity,records,violations,directAccountingBoundary:'Direct calls are client/export/outer-ledger records,not database attempt rows;only Hybrid durable attempts are compared to database.',authorizesPaidRun:false};
await fs.writeFile(output,JSON.stringify(result,null,2)+'\n',{flag:'wx'});
console.log(JSON.stringify({databases:records.filter(r=>r.initialized).length,violations:violations.length,hybridDurableAttempts:records.filter(r=>r.arm==='hybrid'&&r.initialized).reduce((n,r)=>n+r.attempts.filter(a=>a.dispatchedAtUtc).length,0)},null,2));
if(violations.length)process.exitCode=1;
