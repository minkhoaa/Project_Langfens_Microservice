import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync, copyFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { join } from 'node:path';
import { createHash } from 'node:crypto';
import { discoverAgents, executeSubagent } from 'generation-subagents';
import { fauxAssistantMessage, fauxToolCall, getCurrentTools } from 'generation-ai';
import { createNativeFixture } from './native-helpers.mjs';
import { derivationPersistenceCommand } from '../provenance.ts';

const profile=fileURLToPath(new URL('../',import.meta.url));
const root=fileURLToPath(new URL('../../../',import.meta.url));
const artifactDir=new URL('../../artifacts/ielts-academic-reading-complete-40q/',import.meta.url);
const privateHash='6b1b70e6aca7e82d51de79609f757112ab548b329e9c4b71ef6b7c857152ca6c';
const publicHash='40d09d016ad1b25f4eaa48c92ab7e1b6db1c44ab72bff106115f83ac0d9ffe03';
const hash=text=>createHash('sha256').update(text).digest('hex');
const fileHash=path=>hash(readFileSync(path));
const agents=()=>discoverAgents(root,profile);
const tool=(name,args)=>fauxAssistantMessage(fauxToolCall(name,args),{stopReason:'toolUse'});

function installInputs(f){
  for(const name of ['exam.json','exam.delivery.json','passage1.md','passage2.md','passage3.md'])copyFileSync(new URL(name,artifactDir),join(f.cwd,name));
  assert.equal(fileHash(join(f.cwd,'exam.json')),privateHash);assert.equal(fileHash(join(f.cwd,'exam.delivery.json')),publicHash);
  return {artifactPath:'exam.json',expectedArtifactSha256:privateHash,deliveryProjectionPath:'exam.delivery.json',expectedProjectionSha256:publicHash,passagePaths:[1,2,3].map(i=>`passage${i}.md`)};
}
function manifest(f,options){writeFileSync(join(f.cwd,'reading.completion.json'),JSON.stringify(options));}
function publicReadSteps(f){
  const steps=[];
  for(const name of ['exam.delivery.json','passage1.md','passage2.md','passage3.md']){
    const count=readFileSync(join(f.cwd,name),'utf8').split('\n').length;
    for(let offset=1;offset<=count;offset+=300)steps.push(tool('read',{path:name,offset,limit:300}));
  }
  return steps;
}
async function nativeRun(f,role,steps){
  f.faux.setResponses(steps);
  const result=await executeSubagent({agent:role,task:'Deterministic offline plumbing simulation only. NOT independent reviewer sign-off.'},{...f.childContext,agents:agents()});
  assert.equal(result.status,'completed',JSON.stringify(result));
  const child=result.results[0];assert.ok(child.sessionFile);return child;
}

test('configured native fact-checker discovery, minimal reasoning, permissions and actual retrieve_source invocation',{timeout:30000},async t=>{
  const f=await createNativeFixture(t,{reasoning:true});
  const role=agents().find(a=>a.name==='fact-checker');
  assert.ok(role);assert.equal(role.thinking,'minimal');assert.deepEqual([...role.tools].sort(),['bash','read','retrieve_source']);
  let toolNames;
  const child=await nativeRun(f,'fact-checker',[(ctx,options)=>{
    toolNames=getCurrentTools(ctx.messages).map(t=>t.name).sort();
    assert.ok(toolNames.includes('retrieve_source'));assert.ok(toolNames.includes('read'));assert.ok(toolNames.includes('bash'));
    for(const forbidden of ['write','edit','subagent','validate_exam'])assert.ok(!toolNames.includes(forbidden),forbidden);
    assert.equal(options.reasoning,'minimal');
    return tool('retrieve_source',{query:'mangrove carbon sequestration'});
  },ctx=>{
    const result=ctx.messages.findLast(m=>m.role==='toolResult'&&m.toolName==='retrieve_source');
    assert.ok(result&&!result.isError);const source=JSON.parse(result.content[0].text);
    assert.equal(source.status,'VERIFIED');assert.equal(source.provenance.environment,'offline-fixture');
    return fauxAssistantMessage('UNVERIFIED: deterministic fixture source, not real literature review.');
  }]);
  const rows=readFileSync(child.sessionFile,'utf8').trim().split('\n').map(JSON.parse);
  assert.ok(rows.some(r=>r.message?.toolName==='retrieve_source'&&!r.message.isError));
  assert.equal(rows.filter(r=>r.type==='message').at(-1).message.stopReason,'stop');
  t.diagnostic(JSON.stringify({agent:role.name,thinking:'minimal (observed provider options)',tools:toolNames,sessionId:child.sessionId,invoked:'retrieve_source',provider:'faux/offline'}));
});

async function reviewer(f,role,{premature=false,skipLastPassage=false}={}){
  const exam=JSON.parse(readFileSync(join(f.cwd,'exam.json')));
  const ids=exam.sections.flatMap(s=>s.questionGroups.flatMap(g=>g.questions.map(q=>q.id)));
  assert.equal(ids.length,40);
  const derivationsPath=join(f.cwd,role+'-derivations.json'),reportPath=join(f.cwd,role+'-report.json');
  let derivations,report;
  let steps=publicReadSteps(f);
  if(skipLastPassage)steps=steps.filter(s=>!s.content.some(c=>c.arguments?.path==='passage3.md'));
  if(premature)steps.unshift(tool('read',{path:'exam.json'}));
  steps.push(ctx=>{
    // Session identity is recorded by the native session file, not invented model metadata.
    const binding={reviewer:role,artifactSha256:privateHash,projectionSha256:publicHash};
    derivations={...binding,derivations:ids.map(id=>({id,answer:'SIMULATED ONLY',reason:'Deterministic plumbing fixture; no independent semantic judgment.'}))};
    return tool('bash',{command:derivationPersistenceCommand(derivationsPath,JSON.stringify(derivations))});
  },tool('read',{path:'exam.json'}),()=>{
    report={reviewer:role,artifactSha256:privateHash,projectionSha256:publicHash,verdict:'PASS',derivationsSha256:fileHash(derivationsPath),items:ids.map(id=>({id,verdict:'PASS'}))};
    return tool('bash',{command:derivationPersistenceCommand(reportPath,JSON.stringify(report))});
  },fauxAssistantMessage('SIMULATED ONLY; not reviewer sign-off.'));
  const child=await nativeRun(f,role,steps);
  return {sessionId:child.sessionId,reportPath,reportSha256:fileHash(reportPath),derivationsPath,derivationsSha256:fileHash(derivationsPath),transcriptPath:child.sessionFile,transcriptSha256:fileHash(child.sessionFile)};
}

async function factual(f){
  const reportPath=join(f.cwd,'fact-checker-report.json');let source,sourceCallId;
  const passages=[1,2,3].map(i=>readFileSync(join(f.cwd,`passage${i}.md`),'utf8'));
  const steps=[...publicReadSteps(f),tool('retrieve_source',{query:'mangrove carbon sequestration'}),ctx=>{
    const result=ctx.messages.findLast(m=>m.role==='toolResult'&&m.toolName==='retrieve_source');
    source=JSON.parse(result.content[0].text);sourceCallId=source.retrievalId;
    const citation={...Object.fromEntries(['sourceId','title','publisher','url','contentHash','excerpt'].map(k=>[k,source[k]])),excerptHash:hash(source.excerpt),environment:source.provenance.environment,retrievalToolCallId:sourceCallId};
    const report={reviewer:'fact-checker',artifactSha256:privateHash,projectionSha256:publicHash,verdict:'PASS',coverage:'ALL_MATERIAL_CLAIMS_REVIEWED',passageSha256s:passages.map(hash),claims:passages.map(p=>({claim:p.split('\n').find(line=>line.trim()) ,passageSha256:hash(p),passageEntailment:true,verdict:'SUPPORTED',externalAccuracy:'SUPPORTED',reasoningSummary:'SIMULATED ONLY: exercises receipt binding, not scientific support.',citations:[citation]}))};
    return tool('bash',{command:derivationPersistenceCommand(reportPath,JSON.stringify(report))});
  },fauxAssistantMessage('UNVERIFIED: mocked source; no scientific sign-off.')];
  const child=await nativeRun(f,'fact-checker',steps);
  return {sessionId:child.sessionId,reportPath,reportSha256:fileHash(reportPath),transcriptPath:child.sessionFile,transcriptSha256:fileHash(child.sessionFile)};
}

test('exact 40Q native public-first reviewer receipts reach full-exam completion and settlement',{timeout:60000},async t=>{
  const f=await createNativeFixture(t);const options=installInputs(f);
  options.semanticReport=await reviewer(f,'semantic-checker');options.examinerReport=await reviewer(f,'ielts-examiner');
  options.factualReport=await factual(f);
  manifest(f,options);
  const result=await f.invoke('validate_exam',{exam:{file:'exam.json'}}),gate=result.details.data.completionGate;
  assert.equal(gate.axes.structure,'PASS');assert.equal(gate.axes.semantic,'PASS');assert.equal(gate.axes.ieltsExamination,'PASS');assert.equal(gate.axes.reviewProvenance,'PASS');
  assert.equal(gate.axes.factualVerification,'UNVERIFIED');assert.equal(gate.publicationReady,false);assert.equal(gate.overallStatus,'UNVERIFIED');
  assert.equal(gate.provenance.reviewers.length,3,JSON.stringify(gate.diagnostics));
  assert.ok(gate.checks.some(c=>c.id==='FACTUAL_NATIVE_TRANSCRIPT'&&c.status==='PASS'));
  assert.ok(gate.diagnostics.some(c=>c.code==='MOCK_SOURCE_EVIDENCE'));
  const final=f.session.sessionManager.getEntries().findLast(e=>e.customType==='reading-completion');assert.equal(final.details.overallStatus,'UNVERIFIED');
  for(const receipt of gate.provenance.reviewers.filter(r=>r.reviewer!=='fact-checker')){
    const checkpoint=receipt.calls.findIndex(c=>c.phase==='derivations_persisted');
    assert.ok(checkpoint>=0);assert.ok(receipt.calls.findIndex(c=>c.phase==='private_key_access')>checkpoint);
  }
  t.diagnostic(JSON.stringify({fixture:'exact corrected 40Q',provider:'faux',axes:gate.axes,publicationReady:gate.publicationReady,receipts:gate.provenance.reviewers.map(r=>({reviewer:r.reviewer,sessionId:r.sessionId,transcriptSha256:r.transcriptSha256}))}));
  // Adversarial self-authored reports/transcripts must never turn into factual publication PASS.
  const evidence=options.factualReport;
  const originalReport=readFileSync(evidence.reportPath,'utf8'),originalTranscript=readFileSync(evidence.transcriptPath,'utf8');
  const target=JSON.parse(JSON.stringify(options));
  for(const [label,mutate] of [
    ['stale artifact',(r)=>{r.artifactSha256='a'.repeat(64);}],
    ['stale projection',(r)=>{r.projectionSha256='b'.repeat(64);}],
    ['missing claim coverage',(r)=>{r.claims.pop();}],
    ['empty claims',(r)=>{r.claims=[];}],
    ['missing citation',(r)=>{r.claims[0].citations=[];}],
    ['missing environment',(r)=>{delete r.claims[0].citations[0].environment;}],
    ['falsely asserted live',(r)=>{r.claims[0].citations[0].environment='live-network';}],
    ['changed source hash',(r)=>{r.claims[0].citations[0].contentHash='c'.repeat(64);}],
    ['changed excerpt',(r)=>{r.claims[0].citations[0].excerpt+=' invented';}],
    ['disagreeing verdicts',(r)=>{r.claims[0].externalAccuracy='CONTRADICTED';}],
    ['missing transcript',(_r,_rows,e)=>{delete e.transcriptPath;}],
    ['wrong session',(_r,_rows,e)=>{e.sessionId='invented';}],
    ['interrupted terminal',(_r,rows)=>{rows.findLast(r=>r.type==='message').message.stopReason='aborted';}],
    ['missing retrieval result',(_r,rows)=>{const index=rows.findIndex(r=>r.message?.toolName==='retrieve_source');rows.splice(index,1);}],
    ['failed persistence',(_r,rows)=>{rows.findLast(r=>r.message?.toolName==='bash').message.isError=true;}],
  ]){
    const r=JSON.parse(originalReport),rows=originalTranscript.trim().split('\n').map(JSON.parse),e={...evidence};
    mutate(r,rows,e);
    const reportText=JSON.stringify(r);
    const reportCall=rows.flatMap(row=>row.message?.role==='assistant'?row.message.content:[]).find(c=>c.type==='toolCall'&&c.name==='bash');
    reportCall.arguments.command=derivationPersistenceCommand(evidence.reportPath,reportText);
    writeFileSync(evidence.reportPath,reportText);writeFileSync(evidence.transcriptPath,rows.map(r=>JSON.stringify(r)).join('\n')+'\n');
    e.reportSha256=fileHash(evidence.reportPath);e.transcriptSha256=fileHash(evidence.transcriptPath);
    manifest(f,{...target,factualReport:e});
    const rejected=(await f.invoke('validate_exam',{exam:{file:'exam.json'}})).details.data.completionGate;
    assert.equal(rejected.axes.factualVerification,'UNVERIFIED',label);assert.equal(rejected.publicationReady,false,label);
    assert.ok(!rejected.provenance.reviewers.some(r=>r.reviewer==='fact-checker'),label);
  }
  writeFileSync(evidence.reportPath,originalReport);writeFileSync(evidence.transcriptPath,originalTranscript);
  // Even rewriting BOTH the report and the unsigned tool transcript to claim live retrieval
  // is not authenticity. This is a forged test receipt, never an independent review.
  const forged=JSON.parse(originalReport),forgedRows=originalTranscript.trim().split('\n').map(JSON.parse);
  for(const c of forged.claims)for(const citation of c.citations){citation.environment='live-network';citation.sourceId='invented-live-source';}
  const sourceResult=forgedRows.find(r=>r.message?.toolName==='retrieve_source').message;
  const forgedSource=JSON.parse(sourceResult.content[0].text);forgedSource.provenance.environment='live-network';forgedSource.sourceId='invented-live-source';
  sourceResult.content[0].text=JSON.stringify(forgedSource);
  const forgedText=JSON.stringify(forged);
  forgedRows.flatMap(row=>row.message?.role==='assistant'?row.message.content:[]).find(c=>c.type==='toolCall'&&c.name==='bash').arguments.command=derivationPersistenceCommand(evidence.reportPath,forgedText);
  writeFileSync(evidence.reportPath,forgedText);writeFileSync(evidence.transcriptPath,forgedRows.map(r=>JSON.stringify(r)).join('\n')+'\n');
  manifest(f,{...target,factualReport:{...evidence,reportSha256:fileHash(evidence.reportPath),transcriptSha256:fileHash(evidence.transcriptPath)}});
  const unsigned=(await f.invoke('validate_exam',{exam:{file:'exam.json'}})).details.data.completionGate;
  assert.equal(unsigned.axes.factualVerification,'UNVERIFIED');assert.ok(unsigned.diagnostics.some(d=>d.code==='FACTUAL_PROVENANCE_UNSIGNED'));
  writeFileSync(evidence.reportPath,originalReport);writeFileSync(evidence.transcriptPath,originalTranscript);
  // Same exact artifact, but public-first violation or missing passage read invalidates receipt.
  for(const mode of ['premature','skipLastPassage']){
    manifest(f,{...options,semanticReport:await reviewer(f,'semantic-checker',{[mode]:true})});
    const invalid=(await f.invoke('validate_exam',{exam:{file:'exam.json'}})).details.data.completionGate;
    assert.equal(invalid.axes.semantic,'UNVERIFIED',mode);assert.equal(invalid.axes.reviewProvenance,'UNVERIFIED',mode);
  }
});
