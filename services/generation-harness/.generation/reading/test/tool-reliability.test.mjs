import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync, mkdtempSync, rmSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { Value } from 'typebox/value';
import { declarations } from '../bench/tool-replay.mjs';
import { resolveWorkflowResource } from '../../../packages/generation-subagents/src/workflows/workflow-resources.ts';
import { SubagentParams } from '../../../packages/generation-subagents/src/extension/schemas.ts';
import { harnessRoot, runtimeLaunch } from '../../../scripts/runtime.mjs';
import { q } from './helpers.mjs';
import { createNativeFixture } from './native-helpers.mjs';
import { stream } from '../../../packages/ai/src/api/openai-completions.ts';
import { groqProvider } from '../../../packages/ai/src/providers/groq.ts';
const fixture=JSON.parse(readFileSync(new URL('./fixtures/minimax-tool-failures.json',import.meta.url),'utf8'));

test('recorded failures stay rejected without coercion, and explicit fixture corrections are accepted',async t=>{
 const f=await createNativeFixture(t);
 for(const c of fixture.cases){
  const raw=structuredClone(c.arguments),before=structuredClone(raw),tool=declarations().tools.find(t=>t.name===c.name);
  assert.throws(()=>tool.prepareArguments(raw));assert.deepEqual(raw,before,c.id);
  const result=await f.invoke(c.name,raw);assert.equal(result.isError,true,c.id);
  assert.deepEqual(result.details.diagnostics.map(({code,path})=>({code,path})),c.diagnostics,c.id);
  assert.doesNotThrow(()=>tool.prepareArguments(c.corrected),c.id);
 }
});

test('parallel declaration catches item wrappers before the unchanged native resource resolver',()=>{
 const nativeBefore=JSON.stringify(SubagentParams),{subagent}=declarations(),tasks=[{agent:'semantic-checker',task:'Review frozen exam.json r1 independently.'},{agent:'ielts-examiner',task:'Review frozen exam.json r1 independently.'}];
 for(const bad of [{item:tasks},JSON.stringify(tasks),[],[{agent:'semantic-checker'}]]){
  const call={workflow:'parallel',args:{tasks:bad}},before=structuredClone(call);
  assert.equal(Value.Check(subagent.parameters,call),false);
  assert.equal(resolveWorkflowResource(call.workflow,call.args).ok,false);assert.deepEqual(call,before);
 }
 assert.equal(JSON.stringify(SubagentParams),nativeBefore,'registered native schema must not be mutated');
 for(const call of [{workflow:'parallel'},{workflow:'parallel',args:{}}]){
  assert.equal(Value.Check(subagent.parameters,call),false);
  assert.equal(resolveWorkflowResource(call.workflow,call.args).ok,false);
 }
 const call={workflow:'parallel',async:true,output:'review.md',options:{context:'fresh',outputMode:'file-only'},args:{tasks}};
 assert.equal(Value.Check(subagent.parameters,call),true);
 const resolved=resolveWorkflowResource(call.workflow,call.args);assert.equal(resolved.ok,true);
 assert.match(resolved.resource.script,/runs\.all/);
 assert.match(resolved.resource.script,/semantic-checker/);assert.match(resolved.resource.script,/ielts-examiner/);
 for(const call of [{agent:'passage-author',task:'Author passage.'},{action:'guide'},{workflow:true,args:{custom:[1,2],tasks:{custom:'raw script data'}}},{workflow:'run-ci',args:{command:'npm test'}}])assert.equal(Value.Check(subagent.parameters,call),true);
});

test('all six builder examples declare required fields and pass the real builder',async()=>{
 const tools=declarations().tools.filter(t=>t.name.startsWith('create_'));assert.equal(tools.length,6);
 for(const tool of tools){
  assert.ok(tool.description.includes(' Example: '),`${tool.name} must show a complete wire example`);
  const example=JSON.parse(tool.description.split(' Example: ')[1]);
  assert.equal(Value.Check(tool.parameters,example),true,tool.name);
  const result=await tool.execute('example',example);assert.equal(result.isError,false,JSON.stringify(result.details));
  assert.ok(tool.parameters.properties.difficulty.description.includes('Required'));
  for(const required of tool.parameters.required)assert.ok(Object.hasOwn(example,required),`${tool.name}.${required}`);
 }
 const completion=tools.find(t=>t.name==='create_completion').parameters.properties.blankAcceptTexts;
 assert.match(completion.description,/string\[\]/);assert.match(completion.description,/"2019"/);
});

test('builder declarations never relax type, idx ownership or nested answer arrays',()=>{
 const tools=declarations().tools,single=tools.find(t=>t.name==='create_single_choice'),completion=tools.find(t=>t.name==='create_completion');
 const valid=JSON.parse(single.description.split(' Example: ')[1]),missingType=structuredClone(valid);delete missingType.type;
 assert.throws(()=>single.prepareArguments(missingType));
 assert.doesNotThrow(()=>single.prepareArguments(valid),'option idx is assigned by the builder, not required from callers');
 const base=JSON.parse(completion.description.split(' Example: ')[1]);
 for(const blankAcceptTexts of [{'1':'roots'},{'1':{item:['roots']}},{'1':[2019]}]){
  const args={...base,blankAcceptTexts},before=structuredClone(args);
  assert.throws(()=>completion.prepareArguments(args));assert.deepEqual(args,before);
 }
});

test('Groq OpenAI-completions adapter preserves nested declarations and incoming arrays/wrappers exactly',async()=>{
 const {tools,subagent,handlers}=declarations(),model=groqProvider().getModels().find(m=>m.id==='llama-3.3-70b-versatile');
 const tasks=[{agent:'semantic-checker',task:'Review frozen exam.json independently.'},{agent:'ielts-examiner',task:'Review frozen exam.json independently.'}];
 for(const args of [{tasks},{tasks:{item:tasks}}]){
  let payload;
  const wire={workflow:'parallel',args};
  const chunks=JSON.stringify(wire).match(/.{1,19}/gs);
  const sse=[
   {id:'chatcmpl-fixture',object:'chat.completion.chunk',created:0,model:model.id,choices:[{index:0,delta:{role:'assistant',tool_calls:[{index:0,id:'fixture-call',type:'function',function:{name:'subagent',arguments:''}}]},finish_reason:null}]},
   ...chunks.map(part=>({id:'chatcmpl-fixture',object:'chat.completion.chunk',created:0,model:model.id,choices:[{index:0,delta:{tool_calls:[{index:0,function:{arguments:part}}]},finish_reason:null}]})),
   {id:'chatcmpl-fixture',object:'chat.completion.chunk',created:0,model:model.id,choices:[{index:0,delta:{},finish_reason:'tool_calls'}],usage:{prompt_tokens:0,completion_tokens:0,total_tokens:0}},
  ].map(c=>`data: ${JSON.stringify(c)}\n\n`).join('')+'data: [DONE]\n\n';
  // In-memory SDK transport: no HTTP, provider credentials or network calls.
  const mockFetch=async(_url,init)=>{payload=JSON.parse(init.body);return new Response(sse,{status:200,headers:{'content-type':'text/event-stream'}});};
  const result=await stream(model,{messages:[{role:'system',content:'Offline fixture',toolsAdded:[subagent,...tools]},{role:'user',content:'Replay',timestamp:0}]},{apiKey:'test-groq-key',fetch:mockFetch,cacheRetention:'none',onPayload:p=>handlers.before_provider_request?.({type:'before_provider_request',payload:p})}).result();
  assert.equal(result.stopReason,'toolUse',result.errorMessage);
  assert.deepEqual(result.content[0].arguments,wire);
  const declared=payload.tools.find(t=>t.function.name==='subagent').function.parameters;
  assert.equal(Value.Check(declared,wire),Array.isArray(args.tasks));
  for(const tool of tools.filter(t=>t.name.startsWith('create_'))){
   const sent=payload.tools.find(t=>t.function.name===tool.name).function;
   assert.deepEqual(sent.parameters.properties,tool.parameters.properties);
   assert.deepEqual(sent.parameters.required,tool.parameters.required);
   assert.equal(sent.description,tool.description);
  }
 }
});

test('native async parallel reviews complete in fresh independent sessions without bg_wait',{timeout:60000},t=>{
 const dir=mkdtempSync(join(tmpdir(),'reading-async-reliability-'));t.after(()=>rmSync(dir,{recursive:true,force:true}));
 const env={...process.env,GENERATION_HARNESS_RUNTIME_DIR:join(dir,'runtime')},launch=runtimeLaunch(['--reading'],env);
 const question=q('MULTIPLE_CHOICE_SINGLE'),paper={id:'e1',sections:[{id:'s1',idx:1,passageMd:'A river flows north.',questions:[question]}]};
 writeFileSync(join(launch.cwd,'exam.json'),JSON.stringify(paper));
 const provider=join(dir,'offline-provider.mjs'),receipt=join(dir,'receipt.json');
 writeFileSync(provider,`
import ${JSON.stringify(new URL('../../../test/offline.mjs',import.meta.url).href)};
import assert from 'node:assert/strict';
import {readFileSync,writeFileSync,existsSync,watch} from 'node:fs';
import {createHash} from 'node:crypto';
import {registerRequiredChildExtensions} from ${JSON.stringify(import.meta.resolve('generation-subagents/required-child-extensions'))};
import {fauxProvider,fauxAssistantMessage,fauxToolCall,getSystemMessageText,getCurrentTools} from ${JSON.stringify(import.meta.resolve('generation-ai'))};
export default api=>{
 const fake=fauxProvider({models:[{id:'parent'}]}),steps={},metrics={turns:{},started:[],checks:{},calls:[],declarationBytes:{},promptBytes:{}};
 api.on('session_start',(_e,ctx)=>registerRequiredChildExtensions({sessionId:ctx.sessionManager.getSessionId(),extensions:[{id:'offline-fixture-provider',path:import.meta.filename}]}));
 let currentRole='parent';
 const save=()=>writeFileSync(${JSON.stringify(receipt)}+'.'+currentRole,JSON.stringify(metrics));
 const call=(name,args)=>{metrics.calls.push(name);save();return fauxAssistantMessage(fauxToolCall(name,args),{stopReason:'toolUse'});};
 const hash=createHash('sha256').update(readFileSync(${JSON.stringify(join(launch.cwd,'exam.json'))})).digest('hex');
 const respond=async ctx=>{
  const user=ctx.messages.filter(m=>m.role==='user').map(m=>JSON.stringify(m.content)).join(' ');
  const role=user.includes('semantic-probe')?'semantic':user.includes('examiner-probe')?'examiner':'parent';currentRole=role;
  const prompt=ctx.messages.filter(m=>m.role==='system').map(getSystemMessageText).join(' '),tools=getCurrentTools(ctx.messages);
  metrics.turns[role]=(metrics.turns[role]??0)+1;
  metrics.declarationBytes[role]=Buffer.byteLength(JSON.stringify(tools));metrics.promptBytes[role]=Buffer.byteLength(prompt);
  const n=steps[role]??0;steps[role]=n+1;
  if(role!=='parent'){
   assert.equal(ctx.messages.filter(m=>m.role==='user').length,1);
   assert.ok(!user.includes('PARENT_PRIVATE_CANARY'));assert.ok(!user.includes('other-review-finding'));
   assert.ok(!tools.some(t=>t.name==='write'||t.name==='subagent'));
   if(n===0){metrics.started.push(role);
    // Filesystem notification barrier proves both native subprocesses overlap; no sleep/poll loop.
    const own=${JSON.stringify(join(dir,'started-'))}+role,other=${JSON.stringify(join(dir,'started-'))}+(role==='semantic'?'examiner':'semantic');
    await new Promise(resolve=>{const w=watch(${JSON.stringify(dir)},()=>{if(existsSync(other)){w.close();resolve();}});writeFileSync(own,'started');if(existsSync(other)){w.close();resolve();}});
    return role==='semantic'?call('verify_evidence',{question:{file:'exam.json',pointer:'/sections/0/questions/0'},passage:{file:'exam.json',pointer:'/sections/0/passageMd'},evidence:{start:0,end:20,quote:'A river flows north.'}}):call('inspect_delivery_projection',{question:{file:'exam.json',pointer:'/sections/0/questions/0'}});
   }
   const result=ctx.messages.filter(m=>m.role==='toolResult').at(-1);assert.equal(result.isError,false,JSON.stringify(result));
   if(n===1){
    metrics.checks[role]={tool:result.toolName,toolCallId:result.toolCallId};
    const text=ctx.messages.filter(m=>m.role==='user').flatMap(m=>typeof m.content==='string'?[m.content]:m.content.filter(c=>c.type==='text').map(c=>c.text)).join(' ');
    const output=text.match(/exactly this path: ([^\\n]+)/)?.[1];assert.ok(output,text);
    metrics.output=output;
    return call('bash',{command:'node -e '+JSON.stringify('const fs=require("node:fs"),p='+JSON.stringify(output)+';fs.mkdirSync(require("node:path").dirname(p),{recursive:true});fs.writeFileSync(p,'+JSON.stringify('UNVERIFIED '+role+' other-review-finding')+')')});
   }
   save();return fauxAssistantMessage('UNVERIFIED '+role+' other-review-finding; mock transport is not quality evidence.');
  }
  assert.ok(prompt.includes('Acceptance Gate 3'),'entry protocol must already be available without a read');
  if(!tools.some(t=>t.name==='subagent'))return call('subagents_enable',{});
  if(!metrics.launched){
   const declared=tools.find(t=>t.name==='subagent');assert.ok(declared.parameters.allOf?.length,'parallel contract must be declared without restricting other workflows');
   metrics.launched=true;return call('subagent',{workflow:'parallel',async:true,output:'review.md',options:{context:'fresh',outputMode:'file-only'},args:{tasks:[
    {agent:'semantic-checker',task:'semantic-probe: independently review frozen exam.json SHA-256 '+hash},
    {agent:'ielts-examiner',task:'examiner-probe: independently review frozen exam.json SHA-256 '+hash}
   ]}});
  }
  const last=ctx.messages.filter(m=>m.role==='toolResult').at(-1);if(last)assert.equal(last.isError,false,JSON.stringify(last));
  save();return fauxAssistantMessage('UNVERIFIED. Return control for native async completion; no polling.');
 };
 fake.setResponses(Array(40).fill(respond));api.registerProvider(fake.provider);
};`);
 const result=spawnSync(process.execPath,[...launch.args,'--extension',provider,'--provider','faux','--model','parent','--mode','json','--no-session','--offline','-p','PARENT_PRIVATE_CANARY: offline independent reviews'],{cwd:launch.cwd,env:launch.env,encoding:'utf8',timeout:50000,maxBuffer:10_000_000});
 assert.equal(result.status,0,result.stderr+'\n'+result.stdout.slice(-14000));
 assert.doesNotMatch(result.stderr,/Auto-drain failed/,result.stderr+'\n'+result.stdout.slice(-16000));
 const all=['parent','semantic','examiner'].map(role=>JSON.parse(readFileSync(receipt+'.'+role,'utf8'))),[parent,semantic,examiner]=all;
 assert.equal(semantic.checks.semantic.tool,'verify_evidence');assert.equal(examiner.checks.examiner.tool,'inspect_delivery_projection');
 assert.notEqual(semantic.checks.semantic.toolCallId,examiner.checks.examiner.toolCallId);
 assert.notEqual(semantic.output,examiner.output);
 assert.match(readFileSync(semantic.output,'utf8'),/UNVERIFIED semantic/);assert.match(readFileSync(examiner.output,'utf8'),/UNVERIFIED examiner/);
 const calls=all.flatMap(m=>m.calls);
 assert.equal(calls.includes('bg_wait'),false);assert.equal(calls.includes('read'),false);
 assert.equal(calls.filter(n=>n==='subagent').length,1);
 assert.match(result.stdout,/subagent-notify/);assert.doesNotMatch(result.stderr,/Auto-drain failed/);
 assert.match(result.stdout,/UNVERIFIED/);t.diagnostic(JSON.stringify({parent,semantic,examiner}));
});

test('reading bootstrap supplies entry protocol without model preflight reads and leaves coding mode alone',t=>{
 const dir=mkdtempSync(join(tmpdir(),'reading-reliability-'));t.after(()=>rmSync(dir,{recursive:true,force:true}));
 const env={...process.env,GENERATION_HARNESS_RUNTIME_DIR:dir},launch=runtimeLaunch(['--reading'],env);
 const append=launch.args.flatMap((v,i)=>v==='--append-system-prompt'?[launch.args[i+1]]:[]);
 assert.equal(append.length,1);assert.match(readFileSync(append[0],'utf8'),/Acceptance Gate 3/);
 assert.equal(launch.args.filter(v=>v==='--skill').length,4);
 assert.equal(runtimeLaunch([],env).args.includes('--append-system-prompt'),false);
});

test('verify_evidence and artifactInput strictly reject quoted offsets, item wrappers and extra reference keys',async t=>{
 const f=await createNativeFixture(t);
 const tool=declarations().tools.find(t=>t.name==='verify_evidence');
 const baseQuestion=q('TRUE_FALSE_NOT_GIVEN'),passage={id:'p',text:'A river flows north.'};
 
 // Quoted offsets (reproducing call_meDRoYx0xyIiSDiNrLZ0inPi)
 const quoted={question:baseQuestion,passage,evidence:{start:'0',end:'7',quote:'A river'}};
 assert.throws(()=>tool.prepareArguments(quoted));
 const quotedRes=await f.invoke('verify_evidence',quoted);
 assert.equal(quotedRes.isError,true);
 assert.equal(quotedRes.details.diagnostics[0].code,'NATIVE_ARGUMENT_INVALID');
 assert.match(quotedRes.details.diagnostics[0].message,/integers, not quoted strings/);

 // Array item wrapper (reproducing call_499c3aba5b5543869e483837)
 const wrapper={question:baseQuestion,passage,evidence:{item:[{start:0,end:7,quote:'A river'}]}};
 assert.throws(()=>tool.prepareArguments(wrapper));
 const wrapperRes=await f.invoke('verify_evidence',wrapper);
 assert.equal(wrapperRes.isError,true);
 assert.equal(wrapperRes.details.diagnostics[0].code,'NATIVE_ARGUMENT_INVALID');
 assert.match(wrapperRes.details.diagnostics[0].message,/\{item:\.\.\.\} wrapper/);

 // Valid numeric offsets accepted
 const valid={question:baseQuestion,passage,evidence:{start:0,end:7,quote:'A river'}};
 assert.doesNotThrow(()=>tool.prepareArguments(valid));
 const validRes=await f.invoke('verify_evidence',valid);
 assert.equal(validRes.isError,false);
 assert.equal(validRes.details.status,'UNVERIFIED');

 // Extra keys inside artifact reference (reproducing call_GEg0j1PPqYvbYJpyW6zNntYR)
 const badRef={exam:{file:'exam.json',complete:true,expectedQuestionCount:13}};
 const badRes=await f.invoke('validate_exam',badRef);
 assert.equal(badRes.isError,true);
 assert.equal(badRes.details.diagnostics[0].code,'ARTIFACT_INPUT_INVALID');
});

