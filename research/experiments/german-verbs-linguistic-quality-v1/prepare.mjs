import fs from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
export const key=value=>JSON.stringify(value);
export async function prepare(root,experiment){
 const selection=JSON.parse(await fs.readFile(path.join(experiment,'sample-selection.json'),'utf8'));
 const sourcePath=selection.observations[0].experiment;
 const run=JSON.parse(await fs.readFile(path.join(root,sourcePath),'utf8'));
 const postPath=path.join(path.dirname(sourcePath),'postflight.json');
 const post=JSON.parse(await fs.readFile(path.join(root,postPath),'utf8'));
 const items=new Map(),occurrences=[],verifier=[],observations=[],responses=[];
 const register=(kind,value)=>{const k=key({kind,...value});if(!items.has(k))items.set(k,{kind,...value});return k;};
 const binding=(lemma,sourceDefinition,translation,definition,notes=null)=>register('binding',{lemma,sourceDefinition:sourceDefinition??null,translation,definition:definition??null,notes});
 for(const selected of selection.observations){
  const t=run.trials[selected.trialIndex],s=t.samples[selected.sampleIndex];
  if(t.order!==selected.trialOrder||t.arm!==selected.arm||t.repetition!==selected.repetition||t.caseId!==selected.caseId||t.scenario!=='cold'||s.occurrence!==selected.occurrence)throw Error('Frozen source coordinates changed');
  const obs={...selected,latencyMs:s.latencyMs,firstUsableMs:s.firstUsableMs,cacheHit:s.cacheHit,owners:s.answer.owners.length,calls:t.calls,ownerRecords:[]};
  for(let oi=0;oi<s.answer.owners.length;oi++){
   const o=s.answer.owners[oi],base=selected.jsonPointer+'/answer/owners/'+oi;
   const identityKey=register('identity',{query:t.query,queryLanguage:t.queryLanguage,lemma:o.lemma,variant:o.variant,partOfSpeech:o.partOfSpeech});
   const owner={ownerIndex:oi,lemma:o.lemma,identityKey,formKeys:[],senses:[]};
   occurrences.push({observationId:selected.id,kind:'identity',itemKey:identityKey,pointer:base});
   for(let fi=0;fi<o.forms.length;fi++){const f=register('form',{lemma:o.lemma,variant:o.variant,...o.forms[fi]});owner.formKeys.push(f);occurrences.push({observationId:selected.id,kind:'form',itemKey:f,pointer:base+'/forms/'+fi});}
   for(let si=0;si<o.senses.length;si++){
    const sense=o.senses[si],result={senseIndex:si,sourceDefinition:sense.sourceDefinition??null,bindings:[]};
    for(let ti=0;ti<sense.translations.length;ti++){const tr=sense.translations[ti],k=binding(o.lemma,sense.sourceDefinition,tr.text,tr.definition);result.bindings.push(k);occurrences.push({observationId:selected.id,kind:'binding',itemKey:k,pointer:base+'/senses/'+si+'/translations/'+ti,ownerIndex:oi,senseIndex:si,translationIndex:ti});}
    owner.senses.push(result);
   }
   obs.ownerRecords.push(owner);
  }
  observations.push(obs);
 }
 const selectedHybrid=new Map(selection.observations.filter(o=>o.arm==='hybrid').map(o=>[o.trialOrder,o]));
 for(let ri=0;ri<post.records.length;ri++){
  const record=post.records[ri],selected=selectedHybrid.get(record.order);if(!selected)continue;
  for(let ji=0;ji<(record.jobs??[]).length;ji++){
   const job=record.jobs[ji],gate=job.context?.qualityGate;if(!gate)continue;
   const candidate=gate.candidate,assessments=gate.verification?.data?.candidateAssessments??[],bound=new Map(),candidates=candidate?.data?.candidates??[];
   const gatePointer='/records/'+ri+'/jobs/'+ji+'/context/qualityGate';
   const target=(kind,itemKey,pointer,extra={})=>({kind,itemKey,candidatePointer:gatePointer+'/candidate'+pointer,...extra});
   if(gate.parentSchemaVersion==='lexiloop-ai-verb-resolution-v1'){
    for(let ci=0;ci<candidates.length;ci++){const c=candidates[ci];bound.set(c.reference,target('identity',register('identity',{query:selected.query,queryLanguage:selected.queryLanguage,lemma:c.lemma,variant:c.variantCode,partOfSpeech:c.partOfSpeechCode}),'/data/candidates/'+ci));}
   }else if(gate.parentSchemaVersion==='lexiloop-ai-verb-core-v3'){
    let ordinal=0;const used=new Set(candidates.flatMap(c=>(c.senses??[]).map(s=>s.reference)));let ambiguous=false;
    for(let ci=0;ci<candidates.length;ci++){
     const c=candidates[ci];if(c.matchedForm){let ref;do{ref='quality_form_'+ ++ordinal;}while(used.has(ref));used.add(ref);bound.set(ref,target('form',register('form',{lemma:c.lemma,variant:c.variantCode,text:c.matchedForm.formText,type:c.matchedForm.formType??'inflected',mood:c.matchedForm.mood??null,tense:c.matchedForm.tense??null,person:c.matchedForm.person??c.matchedForm.grammaticalPerson??null,number:c.matchedForm.number??c.matchedForm.grammaticalNumber??null}),'/data/candidates/'+ci+'/matchedForm'));}
     for(let si=0;si<(c.senses??[]).length;si++){
      const sense=c.senses[si],sp='/data/candidates/'+ci+'/senses/'+si;
      if(sense.existingSenseRef){ambiguous=true;continue;} // Original request may omit existing-equivalent items;do not invent their ordinal mapping.
      const notes=[sense.usageNote,sense.registerLabel,sense.domainLabel].filter(Boolean).join(' | ')||null;
      bound.set(sense.reference,target('source_definition',register('source_definition',{lemma:c.lemma,sourceDefinition:sense.definitionText,notes}),sp+'/definitionText'));
      for(let ti=0;ti<sense.translations.length;ti++){
       const tr=sense.translations[ti],definition=candidate.translationDefinitions?.find(d=>d.senseRef===sense.reference&&d.translationText===tr.translationText)?.definition?.text??null;
       let ref;do{ref='quality_translation_'+ ++ordinal;}while(used.has(ref));used.add(ref);
       bound.set(ref,target('translation',binding(c.lemma,sense.definitionText,tr.translationText,definition,notes),sp+'/translations/'+ti,{senseRef:sense.reference,translation:tr.translationText}));
      }
     }
    }
    if(ambiguous)for(const k of [...bound.keys()])if(k.startsWith('quality_translation_')||k.startsWith('quality_form_'))bound.delete(k);
    // Definition references enumerate the original definition array,including uncertain positions.
    for(let di=0;di<(candidate.translationDefinitions??[]).length;di++){
     const d=candidate.translationDefinitions[di],owner=candidates.find(c=>(c.senses??[]).some(s=>s.reference===d.senseRef)),sense=owner?.senses.find(s=>s.reference===d.senseRef);
     if(!owner||!sense)continue;
     const ref='quality_translation_definition_'+(di+1),notes=[sense.usageNote,sense.registerLabel,sense.domainLabel].filter(Boolean).join(' | ')||null;
     bound.set(ref,target('translation_definition',binding(owner.lemma,sense.definitionText,d.translationText,d.definition.text,notes),'/translationDefinitions/'+di,{senseRef:d.senseRef,translation:d.translationText,assessmentStatus:d.definition.assessmentStatus}));
    }
   }
   for(let ai=0;ai<assessments.length;ai++){
    const a=assessments[ai],b=bound.get(a.reference);
    verifier.push({id:'V'+String(verifier.length+1).padStart(4,'0'),observationId:selected.id,trialOrder:record.order,jobId:job.id,parentSchema:gate.parentSchemaVersion,gateState:gate.state,reference:a.reference,verdict:a.verdict,reasonCodes:a.reasonCodes,originalSummary:a.summary??null,evidenceFile:postPath,verdictPointer:gatePointer+'/verification/data/candidateAssessments/'+ai,...(b??{kind:'unbound',itemKey:null,candidatePointer:null,bindingLimitation:'Original request/history needed to establish an unambiguous binding;not reconstructed.'})});
   }
  }
 }
 const sorted=[...items.entries()].sort(([a],[b])=>a<b?-1:a>b?1:0),ids=new Map(sorted.map(([k],i)=>[k,'J'+String(i+1).padStart(4,'0')]));
 const mapped=sorted.map(([k,v])=>({id:ids.get(k),...v}));
 for(const row of occurrences){row.itemId=ids.get(row.itemKey);delete row.itemKey;}
 for(const row of verifier){row.itemId=row.itemKey?ids.get(row.itemKey):null;delete row.itemKey;}
 for(const obs of observations)for(const owner of obs.ownerRecords){owner.identityId=ids.get(owner.identityKey);delete owner.identityKey;owner.formIds=owner.formKeys.map(k=>ids.get(k));delete owner.formKeys;for(const s of owner.senses)s.itemIds=s.bindings.map(k=>ids.get(k));for(const s of owner.senses)delete s.bindings;}
 return {items:mapped,occurrences,verifier,observations,sourcePath,postPath,masking:'Items sorted by content only;approach,experiment,verdict,frequency and provenance hidden in items.json;separate occurrence/unblinding tables retain traceability. Schema inspection exposed one verifier example before annotation,so masking is partial.'};
}
if(process.argv[1]&&path.resolve(process.argv[1])===fileURLToPath(import.meta.url)){
 const [root,out]=process.argv.slice(2);if(!root||!out)throw Error('Usage: prepare.mjs <repository-root> <new-output-directory>');
 const data=await prepare(path.resolve(root),path.dirname(fileURLToPath(import.meta.url)));await fs.mkdir(out,{recursive:false});
 for(const name of ['items','occurrences','verifier','observations'])await fs.writeFile(path.join(out,name+'.json'),JSON.stringify(data[name],null,2)+'\n',{flag:'wx'});
 await fs.writeFile(path.join(out,'preparation.json'),JSON.stringify({sourcePath:data.sourcePath,postPath:data.postPath,masking:data.masking},null,2)+'\n',{flag:'wx'});
 console.log(JSON.stringify({items:data.items.length,observations:data.observations.length,verifierDecisions:data.verifier.length,unbound:data.verifier.filter(v=>!v.itemId).length}));
}
