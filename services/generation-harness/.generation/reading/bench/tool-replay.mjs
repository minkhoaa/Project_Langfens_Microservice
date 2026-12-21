// Offline, read-only replay: never execute recorded bash/delegation calls or mutate artifacts.
import '../../../test/offline.mjs';
import { readFileSync, readdirSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { Value } from 'typebox/value';
import reading from '../../extensions/reading.ts';
import { SubagentParams } from '../../../packages/generation-subagents/src/extension/schemas.ts';
import { resolveWorkflowResource } from '../../../packages/generation-subagents/src/workflows/workflow-resources.ts';
const root=fileURLToPath(new URL('../../../',import.meta.url));
function files(dir){return readdirSync(dir,{withFileTypes:true}).flatMap(e=>e.isDirectory()?files(join(dir,e.name)):[join(dir,e.name)]);}
export function corpus(){
 const metrics=files(join(root,'benchmarks/metrics')).filter(p=>p.endsWith('.json')).sort().map(p=>JSON.parse(readFileSync(p,'utf8')));
 const calls=new Map(),results=new Map(),turns=new Map();let rows=0,jsonlFiles=0;
 for(const path of files(join(root,'benchmarks/runs')).filter(p=>p.endsWith('.jsonl')).sort()){
  jsonlFiles++;
  for(const [i,line] of readFileSync(path,'utf8').split('\n').entries()){
   if(!line.trim())continue;const row=JSON.parse(line);rows++;
   if(row?.type!=='message')continue;
   const m=row.message;if(!m||typeof m!=='object')continue;
   const source=relative(root,path),canonical=!source.includes('/subagent-artifacts/');
   if(m.role==='assistant'){
    if(canonical)turns.set(`${source}:${row.id??i}`,m);
    for(const c of m.content??[])if(c.type==='toolCall'&&!calls.has(c.id))calls.set(c.id,{source,line:i+1,...c});
   }else if(m.role==='toolResult'&&!results.has(m.toolCallId))results.set(m.toolCallId,m);
  }
 }
 return {metrics,calls,results,turns,rows,jsonlFiles};
}
export function declarations(){
 const tools=[],handlers={};reading({registerTool:t=>tools.push(t),on:(name,fn)=>handlers[name]=fn});
 const original={name:'subagent',description:'Native subagent',parameters:SubagentParams};
 const event={type:'context_with_system',messages:[{role:'system',content:'',toolsAdded:[original,...tools]}]};
 const projected=handlers.context_with_system?.(event)?.messages??event.messages;
 return {tools,handlers,subagent:projected[0].toolsAdded[0]};
}
export async function replay(){
 const c=corpus(),d=declarations(),builders=d.tools.filter(t=>t.name.startsWith('create_'));
 let accepted=0,rejected=0;const failures=[];
 for(const call of c.calls.values()){
  const tool=builders.find(t=>t.name===call.name);if(!tool)continue;
  const before=JSON.stringify(call.arguments);
  try{tool.prepareArguments(call.arguments);accepted++;}catch{rejected++;failures.push({id:call.id,name:call.name,source:call.source,line:call.line});}
  if(JSON.stringify(call.arguments)!==before)throw Error('Replay mutated recorded input');
 }
 const tasks=[{agent:'semantic-checker',task:'Independently review frozen exam.json revision r1.'},{agent:'ielts-examiner',task:'Independently review frozen exam.json revision r1.'}];
 const parallel=[tasks,{item:tasks},[],JSON.stringify(tasks),[{agent:'semantic-checker'}]].map(tasks=>{
  const args={tasks},call={workflow:'parallel',args};const resolved=resolveWorkflowResource('parallel',args);
  return {shape:Array.isArray(tasks)?`array(${tasks.length})`:typeof tasks,declarationAccepted:Value.Check(d.subagent.parameters,call),resolverAccepted:resolved.ok,...(!resolved.ok?{error:resolved.error}:{})};
 });
 const count=name=>[...c.calls.values()].filter(x=>x.name===name).length;
 const parentSkillReads=[...c.calls.values()].filter(x=>x.name==='read'&&/\/sessions\/[^/]+\.jsonl$/.test(x.source)&&/\/skills\/.*\/SKILL\.md$/.test(x.arguments.path??''));
 const usage={};let parentSkillReadTurns=0,nativeWaitTurns=0;
 for(const [source,m] of c.turns){
  for(const k of ['input','output','reasoning','cacheRead','cacheWrite','totalTokens'])usage[k]=(usage[k]??0)+(m.usage?.[k]??0);
  const calls=(m.content??[]).filter(x=>x.type==='toolCall');
  if(/\/sessions\/[^/]+\.jsonl:/.test(source)&&calls.some(x=>x.name==='read'&&/\/skills\/.*\/SKILL\.md$/.test(x.arguments.path??'')))parentSkillReadTurns++;
  if(calls.some(x=>x.name==='bg_wait'))nativeWaitTurns++;
 }
 const corrected=JSON.parse(readFileSync(join(root,'.generation/reading/test/fixtures/minimax-tool-failures.json'),'utf8')).cases;
 let correctedAccepted=0;for(const f of corrected){builders.find(t=>t.name===f.name).prepareArguments(f.corrected);correctedAccepted++;}
 const bytes=x=>Buffer.byteLength(JSON.stringify(x));
 return {methodology:'All metrics and JSONL parsed. Calls deduplicated by toolCallId across mirror transcripts; model responses from canonical sessions only. Actual raw builder inputs replayed through unchanged strict preparation. Parallel cases are synthetic: no recorded workflow call exists. No model/provider execution, no replayed shell commands. Bytes are exact; bytes/4 is only a token proxy, not MiniMax tokens. Historical turns/usage are not an after-run forecast.',metrics:c.metrics.map(m=>({run:m.runId,turns:m.latency.turnCount,calls:m.toolCalls.total,failures:m.toolCalls.failures,tokens:m.tokenUsage.totalTokens})),jsonlFiles:c.jsonlFiles,rows:c.rows,uniqueCalls:c.calls.size,historicalModelResponses:c.turns.size,historicalUsage:usage,recordedWorkflowCalls:[...c.calls.values()].filter(x=>x.name==='subagent'&&'workflow' in x.arguments).length,builderReplay:{accepted,rejected,failures},explicitFixtureCorrections:{accepted:correctedAccepted,total:corrected.length},parallel,parentSkillReads:parentSkillReads.length,parentSkillReadTurns,nativeWaitCalls:count('bg_wait'),nativeWaitTurns,declarations:{readingTools:d.tools.length,readingBytes:bytes(d.tools),builderBytes:bytes(builders),subagentBytes:bytes(d.subagent),subagentSchemaBytes:bytes(d.subagent.parameters),builderTokenProxy:Math.ceil(bytes(builders)/4)},profileBytes:{system:Buffer.byteLength(readFileSync(join(root,'.generation/reading/SYSTEM.md'))),entrySkill:Buffer.byteLength(readFileSync(join(root,'.generation/reading/skills/using-reading-superpowers/SKILL.md')))}};
}
if(process.argv[1]&&import.meta.url===pathToFileURL(process.argv[1]).href)console.log(JSON.stringify(await replay(),null,2));
