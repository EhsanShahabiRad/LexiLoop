// Recover original context without changing exported content or consulting verifier verdicts.
export function linkCandidates(prepared,post){
 const items=new Map(prepared.items.map(i=>[i.id,i])),links=[];
 const at=p=>p.split('/').slice(1).reduce((a,k)=>a[k],post);
 for(const o of prepared.observations.filter(o=>o.arm==='hybrid'))for(const owner of o.ownerRecords)for(const sense of owner.senses){
  const key=s=>JSON.stringify(s.itemIds.map(id=>items.get(id).translation).sort()),publishedKey=key(sense),matches=[];
  for(const v of prepared.verifier.filter(v=>v.observationId===o.id&&v.kind==='translation')){
   if(items.get(v.itemId).lemma!==owner.lemma)continue;
   const pointer=v.candidatePointer.replace(/\/translations\/\d+$/,''),raw=at(pointer);
   if(JSON.stringify(raw.translations.map(t=>t.translationText).sort())!==publishedKey)continue;
   if(!matches.some(m=>m.pointer===pointer))matches.push({pointer,raw});
  }
  if(matches.length!==1||owner.senses.filter(s=>key(s)===publishedKey).length!==1)continue;
  const matched=matches[0];
  for(const id of sense.itemIds){
   const item=items.get(id),v=prepared.verifier.find(v=>v.observationId===o.id&&v.kind==='translation'&&v.candidatePointer.startsWith(matched.pointer+'/translations/')&&items.get(v.itemId).translation===item.translation);
   links.push({observationId:o.id,ownerIndex:owner.ownerIndex,senseIndex:sense.senseIndex,publishedItemId:id,candidateItemId:v.itemId,candidateSensePointer:matched.pointer,candidatePointer:v.candidatePointer,sourceDefinition:matched.raw.definitionText,method:'Unique exact complete translation multiset within the same observation and lemma;original raw candidate,published payload preserved.'});
  }
 }
 return links;
}
