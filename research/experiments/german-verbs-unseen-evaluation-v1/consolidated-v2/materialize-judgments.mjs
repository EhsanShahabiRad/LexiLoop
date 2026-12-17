import fs from 'node:fs/promises';import path from 'node:path';import {fileURLToPath} from 'node:url';
const out=path.dirname(fileURLToPath(import.meta.url));
const read=async n=>JSON.parse(await fs.readFile(path.join(out,n),'utf8'));
const items=await read('assessment/items.json'),previous=await read('../assessment/judgments.json'),additional=await read('reviewed-bindings.json');
const key=x=>JSON.stringify({kind:x.kind,value:x.value}),old=new Map(previous.entries.map(x=>[key(x),x])),fresh=new Map(additional.entries.map(x=>[key(x),x]));
if(fresh.size!==additional.entries.length)throw Error('Duplicate complete binding judgment');
const missing=[],entries=[];
for(const i of items){const p=old.get(key(i)),n=fresh.get(key(i)),j=p??n;if(!j){missing.push(i);continue;}entries.push({...j,itemId:i.id,kind:i.kind,value:i.value,judgmentSource:p?'exact_complete_binding_historical_reuse':'new_source_based_agent_assessment'});}
await fs.writeFile(path.join(out,'assessment/unreviewed-items.json'),JSON.stringify(missing,null,2)+'\n');
if(missing.length){console.log(JSON.stringify({unreviewed:missing.length}));process.exitCode=2;}else{const result={version:'lexiloop-test03-consolidated-judgments-v2',notHumanExpertGold:true,referenceUnchanged:true,completeBindingOnlyReuse:true,historicalReused:entries.filter(e=>e.judgmentSource==='exact_complete_binding_historical_reuse').length,newAssessed:entries.filter(e=>e.judgmentSource==='new_source_based_agent_assessment').length,entries};await fs.writeFile(path.join(out,'assessment/judgments.json'),JSON.stringify(result,null,2)+'\n');console.log(JSON.stringify({judgments:entries.length,reused:result.historicalReused,new:result.newAssessed}));}
