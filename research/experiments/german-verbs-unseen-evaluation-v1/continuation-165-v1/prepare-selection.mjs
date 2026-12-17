import fs from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
const directory=path.dirname(fileURLToPath(import.meta.url));
export function reconcile(source,schedule,initial,checkpointNames,wire){
 if(source.mode!=='live'||source.failure!=='incomplete_trial'||schedule.slots.length!==384)throw Error('Invalid original source');
 const rows=new Map();let previous=0;
 for(const t of source.trials){
  const s=schedule.slots.find(s=>s.order===t.order);
  if(!s||rows.has(t.order)||t.order<=previous||['caseId','arm','query','repetition','scenario'].some(k=>s[k]!==t[k]))throw Error('Changed or duplicate original coordinate');
  rows.set(t.order,t);previous=t.order;
 }
 const sourceOrders=source.settings.originalTrialOrders?.split(',').map(Number);
 if(JSON.stringify(sourceOrders)!==JSON.stringify(source.trials.map(t=>t.order)))throw Error('Recorded source inventory mismatch');
 const missing=schedule.slots.filter(s=>!rows.has(s.order));
 if(initial.initializedPrefix!==14||initial.retainedNewDatabases!==14||!initial.noGenerationDispatched
  ||initial.sourceApproval.id!==source.settings.sourceApprovalId||missing.length!==14
  ||missing.some(s=>s.order>14))throw Error('Original unavailable prefix is not proven');
 const selected=[],executed=[];
 for(const t of source.trials){
  if(t.state!=null){executed.push(t.order);continue;}
  if(t.failure!=='benchmark_allocation_stopped'||t.calls.length
   ||t.samples.length!==1||t.samples.some(s=>s.failure!=='benchmark_allocation_stopped'||s.status!=='failed'||s.latencyMs!==0||s.answer.owners.length))throw Error('Ambiguous unstarted state');
  const id=String(t.order).padStart(6,'0');
  if(t.arm==='db_only'||checkpointNames.includes(id+'.initialized.json')
   ||wire.some(w=>Number(w.binding?.trialId)===t.order))throw Error('Historical initialization/provider evidence contradicts selection');
  selected.push({...schedule.slots.find(s=>s.order===t.order),sourceRunId:source.runId,
   evidence:{state:null,providerCalls:0,allocationStoppedBeforeFactoryInitialization:true,initializedCheckpointAbsent:true,providerWireAbsent:true}});
 }
 if(executed.length!==205||selected.length!==165||selected.filter(s=>s.arm==='hybrid').length!==83
  ||selected.filter(s=>s.arm==='direct_llm').length!==82)throw Error('Expected165/205architecture distribution differs');
 return {version:'lexiloop-test03-confirmed-unstarted-165-v1',sourceRunId:source.runId,
  sourceApprovalId:source.settings.approvalId,initialApprovalId:initial.sourceApproval.id,
  planned:384,previousRecordedExecutions:205,originalUnavailable:missing.map(s=>s.order),
  selectedCount:165,selectedOrders:selected.map(s=>s.order),executedOrders:executed,selected,
  noRepeatedDbOnly:true,noUnknownRetry:true,paidAuthorized:false,
  evidencePolicy:'Select original null-state allocation-stop rows only;missing historical rows never become unstarted.'};
}
export async function prepare(action){
 const experiment=path.dirname(directory),read=async p=>JSON.parse(await fs.readFile(path.join(experiment,p),'utf8'));
 const source=await read('observations/continuation-20261214-d60cce44/export/run.json'),schedule=await read('execution-schedule.json'),initial=await read('unstarted-selection.json');
 const journals=path.join(experiment,'observations/continuation-20261214-d60cce44/journals');
 const checkpointNames=await fs.readdir(path.join(journals,'checkpoint-v1'));
 const wire=await Promise.all((await fs.readdir(path.join(journals,'wire-evidence-v1'))).map(async f=>JSON.parse(await fs.readFile(path.join(journals,'wire-evidence-v1',f),'utf8'))));
 const result=reconcile(source,schedule,initial,checkpointNames,wire);
 const ledgerFiles=await fs.readdir(journals);
 for(const s of result.selected)if(ledgerFiles.includes('hybrid-'+s.trialId+'.jsonl'))throw Error('A prior Hybrid budget journal exists for selected slot');
 const prefixWire=path.join(experiment,'observations/interrupted-20261214-58a187a8/journals/wire-evidence-v1');
 for(const f of await fs.readdir(prefixWire)){const w=JSON.parse(await fs.readFile(path.join(prefixWire,f),'utf8'));if(w.endpoint==='/v1/responses')throw Error('Unexpected generation evidence in unavailable prefix');}
 const sourceCalls=source.trials.flatMap(t=>t.calls.map(c=>({...c,order:t.order})));
 const unknown=sourceCalls.filter(c=>c.state==='unknown');
 const financial={version:'lexiloop-test03-165-financial-preflight-v1',authorizesPaidRun:false,
  proposedAdditionalMaximumUsd:10,proposedValidityHours:4,
  knownPriorUsd:Number(sourceCalls.reduce((n,c)=>n+(c.actualUsd??0),0).toFixed(7)),
  priorUnknownAttempts:unknown,priorUnknownGenerationReservationUsd:.043525,
  previousGrantConsumed:true,previousExpiryUtc:'2026-12-15T03:22:52.443Z',
  settlementEvidenceAvailable:false,unknownCleared:false,
  source:'Original source run,wire failure and financial ledger retained;failed generation has no response ID/usage receipt.',
  separateAllocationPolicy:'Fresh explicit authorization only;new allocation cannot retry,refund,reopen or erase prior unknown operations.',
  estimate:{directRequests:82,hybridRequests:83,hybridColdRequests:51,
   directMeanSettledUsd:.38223/40,hybridColdMeanSettledUsd:.9415547/26,
   expectedAdditionalUsd:82*(.38223/40)+51*(.9415547/26),
   limitation:'Historical successful averages and zero-provider fixture reuse estimate,not a promise;unknown,budget or expiry can stop the run.'},
  target:JSON.parse(source.settings.target),host:'127.0.0.1',user:'lexiloop_test',
  ratesVerifiedDate:'2026-12-15',priceSources:['https://developers.openai.com/api/docs/pricing'],
  ratesMatchFrozenProfiles:true};
 for(const [name,value]of Object.entries({'selection.json':result,'financial-preflight.json':financial})){
  const text=JSON.stringify(value,null,2)+'\n',file=path.join(directory,name);
  if(action==='verify'){if(await fs.readFile(file,'utf8')!==text)throw Error('Prepared artifact changed:'+name);}
  else await fs.writeFile(file,text,{flag:'wx'});
 }
 return {eligible:result.selectedCount,originalUnavailable:14,previousExecuted:205,
  expectedAdditionalUsd:financial.estimate.expectedAdditionalUsd,violations:0,paidAuthorized:false};
}
if(process.argv[1]&&path.resolve(process.argv[1])===fileURLToPath(import.meta.url)){
 if(!['create','verify'].includes(process.argv[2]))throw Error('Use create or verify');
 console.log(JSON.stringify(await prepare(process.argv[2])));
}
