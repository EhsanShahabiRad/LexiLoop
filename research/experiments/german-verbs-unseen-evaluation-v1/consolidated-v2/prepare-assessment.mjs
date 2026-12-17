import fs from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
export const key=value=>JSON.stringify(value);
export function expandCandidateTexts(input){
 const texts=new Map((input.candidates??[]).map(c=>[c.reference,c.text]));
 const visit=(v,seen=[])=>{
  if(Array.isArray(v))return v.map(x=>visit(x,seen));
  if(v&&typeof v==='object'){
   if(Object.keys(v).length===1&&typeof v.candidateText==='string'){
    if(!texts.has(v.candidateText)||seen.includes(v.candidateText))throw Error('Missing or cyclic original candidateText binding');
    return visit(texts.get(v.candidateText),[...seen,v.candidateText]);
   }
   return Object.fromEntries(Object.entries(v).map(([k,x])=>[k,visit(x,seen)]));
  }
  return v;
 };
 return visit(input);
}
export function payloads(body){
 const rows=[];
 for(const [mi,m]of (body?.output??[]).entries())if(m.type==='message')for(const [ci,c]of(m.content??[]).entries())if(c.type==='output_text'){
  try{rows.push({messageIndex:mi,contentIndex:ci,phase:m.phase??null,value:JSON.parse(c.text)});}catch{rows.push({messageIndex:mi,contentIndex:ci,phase:m.phase??null,unparseable:true});}
 }
 return rows;
}
export async function prepare(runFile,contextFile,wireDir,out){
 const run=JSON.parse(await fs.readFile(runFile,'utf8')),context=JSON.parse(await fs.readFile(contextFile,'utf8'));
 if(run.runId!==context.runId)throw Error('Run/context mismatch');
 await fs.mkdir(out,{recursive:true});
 let registry=[];try{registry=JSON.parse(await fs.readFile(path.join(out,'registry.json'),'utf8'));}catch(e){if(e.code!=='ENOENT')throw e;}
 const byKey=new Map(registry.map(i=>[key({kind:i.kind,value:i.value}),i]));
 const register=(kind,value)=>{const k=key({kind,value});if(!byKey.has(k)){const item={id:'J'+String(registry.length+1).padStart(6,'0'),kind,value};registry.push(item);byKey.set(k,item);}return byKey.get(k).id;};
 const occurrences=[],observations=[],verifier=[],rawCandidates=[],rawAssertions=[],limitations=[];
 if(run.isMeasuredRun!==false||run.version!=='lexiloop-analytical-union-v2')throw Error('Explicit analytical union required');
 const trialOrders=new Set(run.trials.map(t=>t.order));
 const wireDirs=JSON.parse(await fs.readFile(wireDir,'utf8')).wireDirectories.map(d=>path.resolve(path.dirname(wireDir),d));
 const wireReads=(await Promise.all(wireDirs.map(async dir=>Promise.all((await fs.readdir(dir)).filter(n=>n.endsWith('.json')).map(async file=>{try{return {file:path.relative(path.dirname(wireDir),path.join(dir,file)).replaceAll('\\','/'),...JSON.parse(await fs.readFile(path.join(dir,file),'utf8'))};}catch{return null;}}))))).flat();
 const allWire=wireReads.filter(r=>r&&trialOrders.has(Number(r.binding?.trialId)));
 const notes=(sense={},tr={})=>({senseUsage:sense.usageNote??null,senseRegister:sense.registerLabel??null,senseDomain:sense.domainLabel??null,translationUsage:tr.usageNote??null,translationRegister:tr.registerLabel??null});
 const binding=(owner,sense,tr,definition)=>({lemma:owner.lemma,variant:owner.variant??owner.variantCode??null,sourceDefinition:sense.sourceDefinition??sense.definitionText??null,translation:tr.text??tr.translationText,definition:definition??null,notes:notes(sense,tr)});
 for(const t of run.trials){
  for(const sample of t.samples){
   const obsId='O'+String(t.order).padStart(6,'0')+'-'+sample.occurrence;
   const obs={id:obsId,order:t.order,arm:t.arm,caseId:t.caseId,query:t.query,repetition:t.repetition,status:sample.status,failure:sample.failure??t.failure??null,latencyMs:sample.latencyMs,cacheHit:sample.cacheHit,owners:[]};
   const db=context.records.find(r=>r.order===t.order);
   for(const [oi,o]of sample.answer.owners.entries()){
    const identityId=register('identity',{query:t.query,lemma:o.lemma,variant:o.variant,partOfSpeech:o.partOfSpeech});
    occurrences.push({observationId:obsId,order:t.order,arm:t.arm,kind:'identity',itemId:identityId,publication:'returned',pointer:'/trials/'+run.trials.indexOf(t)+'/samples/'+t.samples.indexOf(sample)+'/answer/owners/'+oi});
    const owner={lemma:o.lemma,variant:o.variant,identityId,forms:[],senses:[]};
    for(const f of o.forms){const itemId=register('form',{lemma:o.lemma,variant:o.variant,...f});owner.forms.push(itemId);occurrences.push({observationId:obsId,order:t.order,arm:t.arm,kind:'form',itemId,publication:'returned'});}
    for(const [si,sense]of o.senses.entries()){
     const matches=(db?.owners??[]).filter(d=>d.lemma===o.lemma&&d.features?.lexiloopIdentity?.variantCode===o.variant).flatMap(d=>d.senses.filter(s=>key(s.translations.map(x=>[x.text,x.definition??null]).sort())===key(sense.translations.map(x=>[x.text,x.definition??null]).sort())));
     const unique=matches.length===1;
     const sourceSense=unique?matches[0]:{sourceDefinition:sense.sourceDefinition??null};
     const row={index:si,canonicalSenseId:unique?sourceSense.senseId:null,sourceRecovery:unique?'exact_unique_canonical_translation_definition_multiset':sense.sourceDefinition?'original_export':'unavailable',items:[]};
     for(const tr of sense.translations){const canonical=unique?sourceSense.translations.find(x=>x.text===tr.text&&x.definition===tr.definition):null;const itemId=register('binding',binding(o,sourceSense,{...tr,usageNote:canonical?.usageNote,registerLabel:canonical?.registerLabel},tr.definition));row.items.push(itemId);occurrences.push({observationId:obsId,order:t.order,arm:t.arm,kind:'binding',itemId,publication:'returned',ownerIndex:oi,senseIndex:si,canonicalSenseId:row.canonicalSenseId,canonicalTranslationId:canonical?.translationId??null});}
     owner.senses.push(row);
    }
    obs.owners.push(owner);
   }
   observations.push(obs);
  }
 }
 for(const r of allWire.filter(r=>r.endpoint==='/v1/responses')){
  const response=allWire.find(x=>x.id===r.id&&x.httpStatus);if(!response)continue;
  let input;try{input=JSON.parse(r.body.input);}catch{continue;}
  const decoded=expandCandidateTexts(input);
  const parsed=payloads(response.body);
  for(const payload of parsed.filter(p=>!p.unparseable&&p.phase!=='commentary')){
   const value=payload.value,schema=input.schemaVersion??'direct';
   if(schema.startsWith('lexiloop-ai-core-quality-')){
    const assessments=value.data?.candidateAssessments??[];
    for(const c of decoded.candidates??[]){
     const ed=decoded.existingData??{},owners=ed.owners??(ed.owner?[ed.owner]:[]);
     let candidates=owners;
     if(c.kind==='identity')candidates=owners.filter(o=>o.reference===c.reference);
     else if(c.kind==='sense')candidates=owners.filter(o=>(o.senses??[]).some(s=>s.reference===c.reference));
     else if(c.kind==='form')candidates=owners.filter(o=>o.matchedForm?.formText===c.text);
     else if(c.parentSenseRef)candidates=owners.filter(o=>(o.senses??[]).some(s=>s.reference===c.parentSenseRef||s.existingSenseRef===c.parentSenseRef));
     const owner=candidates.length===1?candidates[0]:null;
     const sense=owner?.senses?.find(s=>s.reference===(c.kind==='sense'?c.reference:c.parentSenseRef)||(c.parentSenseRef!=null&&s.existingSenseRef===c.parentSenseRef));
     let itemId=null,kind=c.kind,translation=null;
     if(owner&&c.kind==='identity')itemId=register('identity',{query:ed.lemma,lemma:owner.lemma,variant:owner.variantCode,partOfSpeech:owner.partOfSpeechCode});
     if(owner&&c.kind==='translation'){
      translation=c.text;
      const def=(ed.translationDefinitionBindings??[]).find(d=>d.senseRef===c.parentSenseRef&&d.translationText===c.text)?.definition?.text;
      const tr=sense?.translations?.find(x=>x.translationText===c.text)??{translationText:c.text};
      itemId=register('binding',binding(owner,sense??{},tr,def));
     }
     if(owner&&c.kind==='translation_definition'){
      const d=(ed.translationDefinitionBindings??[]).filter(d=>d.reference===c.reference);
      if(d.length===1){translation=d[0].translationText;const tr=sense?.translations?.find(x=>x.translationText===translation)??{translationText:translation};itemId=register('binding',binding(owner,sense??{},tr,c.text));}
     }
     if(owner&&c.kind==='form'&&owner.matchedForm){const f=owner.matchedForm;itemId=register('form',{lemma:owner.lemma,variant:owner.variantCode,text:f.formText,type:f.formType??'inflected',mood:f.mood??null,tense:f.tense??null,person:f.person??null,number:f.number??null});}
     if(owner&&c.kind==='sense')itemId=register('source_definition',{lemma:owner.lemma,sourceDefinition:c.text,notes:notes(sense??c,{})});
     const a=assessments.find(a=>a.reference===c.reference);
     verifier.push({id:'V'+String(verifier.length+1).padStart(6,'0'),order:Number(r.binding.trialId),arm:r.binding.arm,requestFile:r.file,responseFile:response.file,schema,parentSchema:input.parentSchemaVersion,reference:c.reference,kind,itemId,lemma:owner?.lemma??null,sourceSense:sense?.definitionText??null,translation,originalCandidateText:c.text,verdict:a?.verdict??null,reasonCodes:a?.reasonCodes??[],summary:a?.summary??null,bindingStatus:itemId?'original_wire_request_binding':'unassessable_owner_or_kind',messageIndex:payload.messageIndex});
    }
   }else if(schema==='lexiloop-ai-verb-core-v3'){
    for(const owner of value.data?.candidates??[])for(const sense of owner.senses??[])for(const tr of sense.translations??[]){const d=value.translationDefinitions?.find(d=>d.senseRef===sense.reference&&d.translationText===tr.translationText);const itemId=register('binding',binding(owner,sense,tr,d?.definition?.text));rawCandidates.push({order:Number(r.binding.trialId),arm:r.binding.arm,itemId,ownerReference:owner.reference,senseReference:sense.reference,translation:tr.translationText,definitionAssessment:d?.definition?.assessmentStatus??null,requestFile:r.file,responseFile:response.file,messageIndex:payload.messageIndex});}
   }
   if(schema==='direct'||schema==='lexiloop-ai-verb-core-v3'||schema==='lexiloop-ai-verb-resolution-v1'){
    const producerOwners=schema==='direct'?(value.owners??[]):(value.data?.candidates??[]);
    for(const owner of producerOwners){
     const variant=owner.variant??owner.variantCode??null;
     const evidence={order:Number(r.binding.trialId),arm:r.binding.arm,schema,requestFile:r.file,responseFile:response.file,messageIndex:payload.messageIndex};
     const itemId=register('identity',{query:input.queryText??input.query,lemma:owner.lemma,variant,partOfSpeech:owner.partOfSpeechCode??owner.partOfSpeech});
     rawAssertions.push({...evidence,kind:'identity',itemId});
     const forms=schema==='direct'?(owner.forms??[]):owner.matchedForm?[{text:owner.matchedForm.formText,type:owner.matchedForm.formType??'inflected',mood:owner.matchedForm.mood??null,tense:owner.matchedForm.tense??null,person:owner.matchedForm.person??null,number:owner.matchedForm.number??null}]:[];
     for(const f of forms)rawAssertions.push({...evidence,kind:'form',itemId:register('form',{lemma:owner.lemma,variant,...f})});
    }
   }
  }
 }
 for(const v of verifier)if(v.itemId){const tr=run.trials.find(t=>t.order===v.order),db=context.records.find(r=>r.order===v.order);const item=registry.find(i=>i.id===v.itemId);if(item.kind==='binding'){
  const b=item.value,canonical=(db?.owners??[]).filter(o=>o.lemma===b.lemma).flatMap(o=>o.senses.filter(s=>s.sourceDefinition===b.sourceDefinition).flatMap(s=>s.translations.filter(t=>t.text===b.translation).map(t=>({sense:s,tr:t}))));
  v.publication=canonical.length===1?(b.definition!==null&&canonical[0].tr.definition===b.definition?'translation_and_definition_persisted':b.definition!==null?'translation_persisted_definition_not_persisted':'translation_persisted'):'not_persisted_or_unbound';
  v.canonicalMatches=canonical.map(x=>({senseId:x.sense.senseId,translationId:x.tr.translationId,definition:x.tr.definition??null}));
  v.returned=occurrences.some(x=>x.order===v.order&&x.itemId===v.itemId&&x.publication==='returned');
 }}
 for(const list of [occurrences,observations,verifier,rawCandidates,rawAssertions])for(const x of list){const t=run.trials.find(t=>t.order===x.order);if(t){x.sourceRunId=t.sourceRunId;x.sourceBatch=t.sourceBatch;}}
 const activeIds=new Set([...occurrences,...verifier,...rawCandidates,...rawAssertions].map(x=>x.itemId).filter(Boolean));
 const items=registry.filter(x=>activeIds.has(x.id));
 const result={version:'lexiloop-unseen-assessment-preparation-v1',runId:run.runId,items,occurrences,observations,verifier,rawCandidates,rawAssertions,limitations,masking:'items.json contains complete content only;arm/verdict/publication/frequency/provenance are separate. Reviewer knew vocabulary/design and saw selected schema/progress examples;masking is partial,not independent human blinding.'};
 for(const [name,value]of Object.entries({registry,items,occurrences,observations,verifier,rawCandidates,rawAssertions,preparation:{version:result.version,runId:run.runId,masking:result.masking,limitations}}))await fs.writeFile(path.join(out,name+'.json'),JSON.stringify(value,null,2)+'\n');
 return result;
}
if(process.argv[1]&&path.resolve(process.argv[1])===fileURLToPath(import.meta.url)){
 const args=process.argv.slice(2);if(args.length!==4)throw Error('Use run-or-exact-checkpoint-snapshot,assessment-context,wire-directory,derived-output-directory');
 const r=await prepare(...args);console.log(JSON.stringify({items:r.items.length,observations:r.observations.length,verifierItems:r.verifier.length,rawCandidates:r.rawCandidates.length,unbound:r.verifier.filter(v=>!v.itemId).length}));
}
