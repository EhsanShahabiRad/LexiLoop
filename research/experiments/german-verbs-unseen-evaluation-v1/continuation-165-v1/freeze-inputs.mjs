import fs from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {collect,verify,version} from '../../../tools/freeze-implementation.mjs';
const root=fileURLToPath(new URL('../../../../',import.meta.url));
const definition=JSON.parse(await fs.readFile(new URL('measurement-inputs.json',import.meta.url),'utf8'));
const output=path.resolve(root,definition.freeze);
if(process.argv[2]==='create'){
 const files=await collect(root,definition.inventory);
 const snapshot={version,implementation:'test03-unstarted165-research-only-continuation-v1',
  createdAtUtc:new Date().toISOString(),qualityStatus:'source_based_agent_not_human_expert_gold',
  paidRunAuthorized:false,comparison:'Same original384-slot scientific design;only165verified unstarted slots selected.',
  exclusions:definition.exclusions,files};
 await fs.writeFile(output,JSON.stringify(snapshot,null,2)+'\n',{flag:'wx'});
}else if(process.argv[2]!=='verify')throw Error('Use create or verify');
console.log(JSON.stringify(await verify(root,definition.inventory,output)));
