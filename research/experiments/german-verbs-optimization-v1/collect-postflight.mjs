import fs from 'node:fs/promises';
import path from 'node:path';
import {execFile} from 'node:child_process';
const [sequence,output,psql='C:/Program Files/PostgreSQL/16/bin/psql.exe']=process.argv.slice(2);
if(!sequence||!output)throw new Error('Expected completed private sequence directory and new JSON output');
const read=async p=>JSON.parse((await fs.readFile(p,'utf8')).replace(/^\uFEFF/,''));
const summary=await read(path.join(sequence,'sequence-summary.json'));
const target={port:55480,dataDirectory:'C:/Users/ehsan/AppData/Local/Temp/lexiloop-benchmark-phase3-20261212/cluster'};
const sql=async(database,query)=>{
  if(database!=='postgres'&&!/^lexiloop_benchmark_[a-f0-9]{32}$/.test(database))throw new Error('Non-research database refused');
  const args=['-X','-w','-h','127.0.0.1','-p',String(target.port),'-U','lexiloop_test','-d',database,'-At','-c',query];
  const value=await new Promise((resolve,reject)=>execFile(psql,args,{windowsHide:true,maxBuffer:16000000},(error,stdout,stderr)=>error?reject(new Error('Read-only postflight failed: '+stderr)):resolve(stdout)));
  return JSON.parse(value.trim());
};
const identity=await sql('postgres',"SELECT jsonb_build_object('user',current_user,'port',inet_server_port(),'directory',current_setting('data_directory'))");
if(identity.user!=='lexiloop_test'||identity.port!==target.port||identity.directory.replaceAll('\\','/').toLowerCase()!==target.dataDirectory.toLowerCase())throw new Error('Disposable identity mismatch');
const records=[];
for(const entry of summary.completed){
  const run=await read(entry.path);
  for(const trial of run.trials){
    if(!trial.state?.storage)throw new Error('Missing trial database identity');
    const data=await sql(trial.state.storage,`SELECT jsonb_build_object(
      'counts',jsonb_build_object('words',(SELECT count(*) FROM words),'lexemes',(SELECT count(*) FROM word_lexemes),'senses',(SELECT count(*) FROM word_senses),'translations',(SELECT count(*) FROM sense_translations),'publishedDefinitions',(SELECT count(*) FROM sense_translations WHERE reference_definition_text IS NOT NULL),'users',(SELECT count(*) FROM users),'userMeanings',(SELECT count(*) FROM user_meanings),'collections',(SELECT count(*) FROM collections),'collectionItems',(SELECT count(*) FROM collection_items),'migrations',(SELECT count(*) FROM "__EFMigrationsHistory")),
      'jobs',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',id,'schema',schema_version,'state',state,'requestKey',request_key,'failure',last_failure_code,'context',jsonb_build_object('qualityGate',context_json->'qualityGate','researchExecution',context_json->'researchExecution','providerPolicy',context_json->'providerPolicy','tokenBillingReceipts',context_json->'tokenBillingReceipts')) ORDER BY created_at_utc,id),'[]') FROM dictionary_query_jobs),
      'attempts',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',id,'jobId',job_id,'kind',request_kind,'state',state,'inputTokens',actual_input_tokens,'outputTokens',actual_output_tokens,'reasoningTokens',actual_reasoning_tokens,'actualUsd',actual_usd,'countedInputTokens',counted_input_tokens,'dispatchedAtUtc',dispatched_at_utc) ORDER BY created_at_utc,id),'[]') FROM dictionary_query_attempts),
      'sources',(SELECT coalesce(jsonb_agg(jsonb_build_object('name',name,'version',version,'attribution',attribution)),'[]') FROM dictionary_sources))`);
    if(data.counts.users||data.counts.userMeanings||data.counts.collections||data.counts.collectionItems)throw new Error('Unexpected personal data');
    if(data.attempts.filter(a=>a.dispatchedAtUtc).length!==trial.calls.length)throw new Error('Database/export physical-call count mismatch');
    for(const call of trial.calls){const a=data.attempts.find(a=>a.id===call.id);if(!a||a.state!==call.state||a.countedInputTokens!==call.countedInputTokens||call.kind==='generation'&&(Math.abs((a.actualUsd??0)-(call.actualUsd??0))>1e-8||a.inputTokens!==call.inputTokens||a.outputTokens!==call.outputTokens||a.reasoningTokens!==call.reasoningTokens)||call.kind==='count'&&(call.actualUsd!==0||call.inputTokens!==0||call.outputTokens!==0||call.reasoningTokens!==0))throw new Error('Database/export settlement mismatch');}
    records.push({condition:entry.condition,order:trial.order,caseId:trial.caseId,database:trial.state.storage,identity,...data});
  }
}
await fs.writeFile(output,JSON.stringify(records,null,2)+'\n',{flag:'wx'});
console.log(JSON.stringify({databases:records.length,personalRows:0,physicalCalls:records.reduce((n,r)=>n+r.attempts.length,0),knownUsd:records.reduce((n,r)=>n+r.attempts.reduce((n,a)=>n+(a.actualUsd??0),0),0)},null,2));
