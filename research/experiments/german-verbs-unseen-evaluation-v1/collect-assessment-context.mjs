import fs from 'node:fs/promises';
import path from 'node:path';
import os from 'node:os';
import {execFile} from 'node:child_process';
const [runFile,targetFile,output]=process.argv.slice(2);
if(!output)throw Error('Use run-or-exact-checkpoint-snapshot,target-config,new-output');
const run=JSON.parse(await fs.readFile(runFile,'utf8')),target=JSON.parse(await fs.readFile(targetFile,'utf8')).target;
const relative=path.relative(os.tmpdir(),target.dataDirectory).replaceAll('\\','/');
if(!path.isAbsolute(target.dataDirectory)||!/^lexiloop-benchmark-[^/]+\/cluster$/.test(relative)||target.port<55479||target.port>55579)throw Error('Invalid disposable target');
const query=async(db,sql)=>{if(db!=='postgres'&&!/^lexiloop_benchmark_[a-f0-9]{32}$/.test(db))throw Error('Application database refused');return JSON.parse(await new Promise((resolve,reject)=>execFile('C:/Program Files/PostgreSQL/16/bin/psql.exe',['-X','-w','-h','127.0.0.1','-p',String(target.port),'-U','lexiloop_test','-d',db,'-At','-c',sql],{windowsHide:true,maxBuffer:16000000},(error,out,err)=>error?reject(Error(err)):resolve(out))));};
const identity=await query('postgres',"SELECT jsonb_build_object('user',current_user,'port',inet_server_port(),'directory',current_setting('data_directory'))");
const same=i=>i.user==='lexiloop_test'&&i.port===target.port&&path.resolve(i.directory).toLowerCase()===path.resolve(target.dataDirectory).toLowerCase();
if(!same(identity))throw Error('Disposable identity mismatch');
const records=[];
for(const trial of run.trials){
 if(!trial.state)continue;
 const result=await query(trial.state.storage,`SELECT jsonb_build_object('identity',jsonb_build_object('user',current_user,'port',inet_server_port(),'directory',current_setting('data_directory')),
 'owners',(SELECT coalesce(jsonb_agg(jsonb_build_object('wordId',w.id,'lemma',w.text,'lexemeId',l.id,'features',l.features_json,'senses',(SELECT coalesce(jsonb_agg(jsonb_build_object('senseId',s.id,'senseKey',s.sense_key,'sourceDefinition',s.definition_text,'usageNote',s.usage_note,'registerLabel',s.register_label,'domainLabel',s.domain_label,'sourceId',s.source_id,'translations',(SELECT coalesce(jsonb_agg(jsonb_build_object('translationId',t.id,'text',t.translation_text,'definition',t.reference_definition_text,'usageNote',t.usage_note,'registerLabel',t.register_label,'sourceId',t.source_id,'definitionSourceId',t.reference_definition_source_id) ORDER BY t.id),'[]') FROM sense_translations t WHERE t.sense_id=s.id)) ORDER BY s.id),'[]') FROM word_senses s WHERE s.word_lexeme_id=l.id)) ORDER BY w.text,l.id),'[]') FROM words w JOIN word_lexemes l ON l.word_id=w.id),
 'jobs',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',id,'schema',schema_version,'state',state,'failure',last_failure_code,'qualityGate',context_json->'qualityGate') ORDER BY created_at_utc,id),'[]') FROM dictionary_query_jobs))`);
 if(!same(result.identity))throw Error('Target changed');
 records.push({order:trial.order,database:trial.state.storage,...result});
}
await fs.writeFile(output,JSON.stringify({version:'lexiloop-unseen-assessment-context-v1',runId:run.runId,sourceRunFile:runFile,identity,records,readOnly:true,projectionModified:false},null,2)+'\n',{flag:'wx'});
console.log(JSON.stringify({version:'lexiloop-unseen-assessment-context-v1',databases:records.length,readOnly:true}));
