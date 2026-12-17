import fs from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
export const matchedIds=['V01','V05','V08','V10','V16','V18'];
export function build(reference,sources){
 const snapshots=[{id:'empty',initialData:{owners:[]}}],cases=[],omissions=[];
 for(const v of reference.verbs){
  const key=v.canonicalLemma+'|'+v.variant;
  const expected=[{id:v.id+'-lemma',category:'lemma',key,allowedValues:[v.canonicalLemma],evidenceIds:v.sourceIds},{id:v.id+'-pos',category:'pos',key,allowedValues:['verb'],evidenceIds:v.sourceIds},...v.common.map(c=>({id:c.id,category:'translation',key,allowedValues:c.translations,evidenceIds:c.sourceIds}))];
  const forms=[{text:v.canonicalLemma,type:'infinitive'},...v.inflectedQueryAnalyses.map(({note,...a})=>({text:v.form,...a}))];
  const senses=v.common.map(c=>({sourceDefinition:c.sourceDefinition,translations:[{text:c.translations[0],definition:c.definition}]}));
  const conditions=['empty'];
  if(matchedIds.includes(v.id))for(const state of ['preloaded','incomplete']){
   const selected=structuredClone(state==='incomplete'?senses.slice(0,-1):senses);
   if(state==='incomplete'){
    selected[0].translations[0].definition=null;
    omissions.push({verbId:v.id,snapshotId:v.id+'-incomplete',removedCommonConcepts:[v.common.at(-1).id],removedDefinitions:[{conceptId:v.common[0].id,translation:v.common[0].translations[0]}],retainedUsable:true});
   }
   snapshots.push({id:v.id+'-'+state,initialData:{owners:[{lemma:v.canonicalLemma,variant:v.variant,partOfSpeech:'verb',senses:selected,forms}]}});conditions.push(state);
  }
  for(const state of conditions)for(const kind of ['lemma','form'])cases.push({id:v.id+'-'+state+'-'+kind,query:kind==='lemma'?v.submittedLemmaQuery:v.form,queryLanguage:'de',snapshotId:state==='empty'?'empty':v.id+'-'+state,expected,expectedEmpty:false});
 }
 const plan={version:'lexiloop-comparative-benchmark-v1',id:'german-verbs-unseen-v1',referenceStatus:'source_reviewed',evidence:sources.sources.map(s=>({id:s.id,source:s.name,locator:s.url+' ; '+s.section+' ; accessed '+s.accessDate})),cases,snapshots,arms:['db_only','direct_llm','hybrid'],scenarios:['cold'],repetitions:2,repeatedRequests:1,concurrentClients:1,requestTimeoutSeconds:180,rotateArmOrder:true};
 const schedule=[];
 for(let rep=1;rep<=2;rep++)for(const c of cases)for(let a=0;a<3;a++)schedule.push({order:schedule.length+1,trialId:String(schedule.length+1).padStart(6,'0'),caseId:c.id,verbId:c.id.split('-')[0],query:c.query,queryKind:c.id.endsWith('-form')?'form':'lemma',state:c.snapshotId==='empty'?'empty':c.snapshotId.split('-')[1],snapshotId:c.snapshotId,arm:plan.arms[(a+rep-1)%3],scenario:'cold',repetition:rep,occurrence:1,study:c.snapshotId==='empty'?'A':'B-additional'});
 return {plan,snapshots:{version:'lexiloop-unseen-snapshots-v1',snapshots,omissions,matchedVerbIds:matchedIds,emptyStudyBPolicy:'Reuse matching Study A empty observations; never execute twice.'},schedule:{version:'lexiloop-unseen-schedule-v1',algorithm:'Existing BenchmarkRunner: repetition, cold, plan case order, rotating arm order by repetition',logicalRequests:384,effectiveLexicalN:20,slots:schedule}};
}
async function main(){
 const dir=path.dirname(fileURLToPath(import.meta.url));
 const r=JSON.parse(await fs.readFile(path.join(dir,'reference-dataset.json'),'utf8'));
 const s=JSON.parse(await fs.readFile(path.join(dir,'reference-sources.json'),'utf8'));
 const out=build(r,s);
 for(const [name,value]of [['plan.json',out.plan],['snapshots.json',out.snapshots],['execution-schedule.json',out.schedule]]){
  const actual=await fs.readFile(path.join(dir,name),'utf8');
  if(actual!==JSON.stringify(value,null,2)+'\n')throw new Error('Frozen derived input differs: '+name);
 }
 console.log(JSON.stringify({valid:true,verbs:r.verbs.length,cases:out.plan.cases.length,snapshots:out.plan.snapshots.length,slots:out.schedule.slots.length,paidCalls:0}));
}
if(typeof process!=='undefined'&&process.argv[1]&&path.resolve(process.argv[1])===fileURLToPath(import.meta.url))main().catch(e=>{console.error(e.message);process.exitCode=1;});
