import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync, copyFileSync } from 'node:fs';
import { join } from 'node:path';
import { createHash } from 'node:crypto';
import { createNativeFixture } from './native-helpers.mjs';
import { verifyReportBinding, derivationPersistenceCommand } from '../provenance.ts';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { runtimeLaunch } from '../../../scripts/runtime.mjs';
import { fauxAssistantMessage } from 'generation-ai';

test('real --reading CLI completion is fail-closed without provider inference',{timeout:60000},t=>{
 const dir=mkdtempSync(join(tmpdir(),'reading-completion-cli-'));t.after(()=>rmSync(dir,{recursive:true,force:true}));
 const launch=runtimeLaunch(['--reading'],{...process.env,GENERATION_HARNESS_OFFLINE:'1',GENERATION_HARNESS_RUNTIME_DIR:dir});
 const f={cwd:launch.cwd};inputs(f);manifest(f);
 const provider=join(dir,'fixture.mjs');
 writeFileSync(provider,`
import ${JSON.stringify(new URL('../../../test/offline.mjs',import.meta.url).href)};
import {fauxProvider,fauxAssistantMessage,fauxToolCall} from ${JSON.stringify(import.meta.resolve('generation-ai'))};
export default api=>{
 const fake=fauxProvider({models:[{id:'completion-fixture'}]});
 fake.setResponses([
  fauxAssistantMessage(fauxToolCall('validate_exam',{exam:{file:'exam.r4.json'},pilot:true}),{stopReason:'toolUse'}),
  fauxAssistantMessage('PASS is a deliberately false fixture claim; settlement must override it.')
 ]);api.registerProvider(fake.provider);
};`);
 const result=spawnSync(process.execPath,[...launch.args,'--extension',provider,'--provider','faux','--model','completion-fixture','--mode','json','--offline','-p','Offline runtime completion test.'],{cwd:launch.cwd,env:launch.env,encoding:'utf8',timeout:50000,maxBuffer:10_000_000});
 assert.equal(result.status,0,result.stderr+'\n'+result.stdout.slice(-8000));
 const events=result.stdout.trim().split('\n').map(line=>{try{return JSON.parse(line);}catch{return {};}});
 const tool=events.find(e=>e.type==='tool_execution_end'&&e.toolName==='validate_exam');
 assert.equal(tool?.result?.details?.data?.completionGate?.axes.reviewProvenance,'UNVERIFIED');
 const verdict=events.find(e=>e.type==='entry_appended'&&e.entry?.customType==='reading-completion');
 assert.ok(verdict,'CLI must expose the final authoritative custom entry: '+result.stdout.slice(-8000));
 assert.equal(verdict.entry.details.overallStatus,'UNVERIFIED');
 const receipt={entrypoint:'runtimeLaunch(["--reading"]) -> native CLI -> validate_exam(pilot:true) -> agent_before_settle -> entry_appended',provider:'faux (scripted offline transport only)',pidExit:result.status,toolCallId:tool.toolCallId,verdict:verdict.entry};
 t.diagnostic(JSON.stringify(receipt));
});

const workspace=new URL('./fixtures/r4/',import.meta.url);
const artifactHash='4958e156c7e4b0183f55633dedccbab2807166d0fd4f322cdd424303079c6f54';
const projectionHash='c2cc490d88ef72ee8fac9f57b63f098ad7e922552eeeb31c4b05021334960932';
const hash=p=>createHash('sha256').update(readFileSync(p)).digest('hex');
function inputs(f){for(const name of ['exam.r4.json','exam.delivery.json','passage.md'])copyFileSync(new URL(name,workspace),join(f.cwd,name));}
function manifest(f,extra={}){const m={artifactPath:'exam.r4.json',expectedArtifactSha256:artifactHash,deliveryProjectionPath:'exam.delivery.json',expectedProjectionSha256:projectionHash,passagePath:'passage.md',...extra};writeFileSync(join(f.cwd,'reading.completion.json'),JSON.stringify(m));return m;}
const gateOf=r=>r.details.data.completionGate;

// These tests catch a missing production tool/hook integration, not just a callable helper.
test('native pilot completion cannot PASS with no provenance manifest',async t=>{
 const f=await createNativeFixture(t);inputs(f);
 const r=await f.invoke('validate_exam',{exam:{file:'exam.r4.json'},pilot:true});
 assert.equal(r.details.status,'UNVERIFIED');
 assert.equal(gateOf(r).axes.reviewProvenance,'UNVERIFIED');
 assert.equal(gateOf(r).publicationReady,false);
 assert.ok(gateOf(r).diagnostics.some(d=>d.code==='COMPLETION_MANIFEST_MISSING'));
});

test('native settlement appends an authoritative verdict even when the model skips validation',async t=>{
 const f=await createNativeFixture(t);inputs(f);manifest(f);
 f.faux.setResponses([fauxAssistantMessage('PASS: everything is fully verified.')]);
 await f.session.prompt('Offline completion probe.');
 const entries=f.session.sessionManager.getEntries();
 const entry=entries.findLast(e=>e.type==='custom_message'&&e.customType==='reading-completion');
 assert.ok(entry,'completion must not rely on model choosing a validation tool');
 assert.equal(entry.details.overallStatus,'UNVERIFIED');
 assert.match(entry.content,/UNVERIFIED/);
 assert.equal(entry.details.axes.reviewProvenance,'UNVERIFIED');
 t.diagnostic(JSON.stringify({boundary:entry.customType,axes:entry.details.axes,overall:entry.details.overallStatus}));
});

test('report binding rejects absent projection and absent reviewer identity',()=>{
 assert.equal(verifyReportBinding({reviewer:'semantic-checker',artifactSha256:artifactHash},artifactHash,'semantic-checker',projectionHash).status,'UNVERIFIED');
 assert.equal(verifyReportBinding({artifactSha256:artifactHash,projectionSha256:projectionHash},artifactHash,'semantic-checker',projectionHash).status,'UNVERIFIED');
});

// Real native sessions/tools/persistence, scripted faux responses only. NOT independent quality evidence.
async function review(t,parent,role,{premature=false,failedWrite=false,shell=false,verdict='PASS'}={}){
 const f=await createNativeFixture(t); // each has a distinct fresh native session
 const sessionId=f.session.sessionManager.getSessionId();
 const derivationsPath=join(parent.cwd,role+'-derivations.json'),reportPath=join(parent.cwd,role+'-report.json');
 const base={reviewer:role,sessionId,artifactSha256:artifactHash,projectionSha256:projectionHash};
 const derivations={...base,derivations:Array.from({length:13},(_,i)=>({id:'q'+String(i+1).padStart(2,'0'),answer:'SCRIPTED FIXTURE ONLY',reason:'Scripted plumbing fixture, not semantic evaluation.'}))};
 const content=JSON.stringify(derivations);
 await f.invoke('read',{path:join(parent.cwd,'exam.delivery.json')});
 await f.invoke('read',{path:join(parent.cwd,'passage.md')});
 if(premature)await f.invoke('bash',{command:'node -e '+JSON.stringify('require("fs").readFileSync('+JSON.stringify(join(parent.cwd,'exam.r4.json'))+')')});
 if(failedWrite){
  await f.invoke('bash',{command:'false # '+derivationsPath});
  writeFileSync(derivationsPath,content); // audit-authored file must NOT substitute for native persistence
 }else if(shell)await f.invoke('bash',{command:derivationPersistenceCommand(derivationsPath,content)});
 else await f.invoke('write',{path:derivationsPath,content});
 await f.invoke('read',{path:join(parent.cwd,'exam.r4.json')});
 const report={...base,verdict,derivationsSha256:hash(derivationsPath),items:derivations.derivations.map(({id})=>({id,verdict}))};
 if(shell)await f.invoke('bash',{command:derivationPersistenceCommand(reportPath,JSON.stringify(report))});
 else await f.invoke('write',{path:reportPath,content:JSON.stringify(report)});
 const transcriptPath=join(parent.cwd,role+'-session.jsonl');
 writeFileSync(transcriptPath,[JSON.stringify({type:'session',version:3,id:sessionId,cwd:f.cwd}),...f.session.sessionManager.getEntries().map(e=>JSON.stringify(e))].join('\n')+'\n');
 return {sessionId,reportPath,reportSha256:hash(reportPath),derivationsPath,derivationsSha256:hash(derivationsPath),transcriptPath,transcriptSha256:hash(transcriptPath)};
}

test('native completion accepts valid persisted review sequencing but keeps backend verdict separate',async t=>{
 const f=await createNativeFixture(t);inputs(f);
 const semanticReport=await review(t,f,'semantic-checker',{shell:true}),examinerReport=await review(t,f,'ielts-examiner');
 // First async child has finished; second is still absent. Neither launch nor one report is completion.
 manifest(f,{semanticReport});
 const pending=gateOf(await f.invoke('validate_exam',{exam:{file:'exam.r4.json'},pilot:true}));
 assert.equal(pending.axes.ieltsExamination,'UNVERIFIED');assert.equal(pending.axes.reviewProvenance,'UNVERIFIED');assert.equal(pending.publicationReady,false);
 const m=manifest(f,{semanticReport,examinerReport});
 const invoke=()=>f.invoke('validate_exam',{exam:{file:'exam.r4.json'},pilot:true});
 let g=gateOf(await invoke());
 assert.equal(g.axes.structure,'PASS');assert.equal(g.axes.semantic,'PASS');assert.equal(g.axes.ieltsExamination,'PASS');assert.equal(g.axes.reviewProvenance,'PASS');
 assert.equal(g.axes.backendParity,'UNVERIFIED');assert.equal(g.overallStatus,'UNVERIFIED');assert.equal(g.publicationReady,false);
 assert.equal(g.provenance.filesystemIsolation,'NOT_ENFORCED');
 assert.equal(g.provenance.isolationAudited,false);assert.equal(g.provenance.transcriptAudited,true);
 t.diagnostic(JSON.stringify({entrypoint:'validate_exam(pilot:true)',fixture:'scripted, not independent quality',...g}));
 copyFileSync(join(f.cwd,'exam.r4.json'),join(f.cwd,'substituted.json'));
 const substituted=gateOf(await f.invoke('validate_exam',{exam:{file:'substituted.json'},pilot:true}));
 assert.equal(substituted.axes.semantic,'UNVERIFIED');assert.equal(substituted.provenance.semanticReviewStatus,'UNVERIFIED');assert.equal(substituted.provenance.examinerReviewStatus,'UNVERIFIED');
 // Every mutation must revoke review acceptance via the real tool boundary.
 const saved=structuredClone(m),reportBytes=readFileSync(semanticReport.reportPath),transcriptBytes=readFileSync(semanticReport.transcriptPath),derivationBytes=readFileSync(semanticReport.derivationsPath);
 for(const [label,code,mutate] of [
  ['stale report','REVISION_MISMATCH',()=>{const p=JSON.parse(reportBytes);p.artifactSha256='8'.repeat(64);writeFileSync(semanticReport.reportPath,JSON.stringify(p));m.semanticReport.reportSha256=hash(semanticReport.reportPath);} ],
  ['missing projection','PROJECTION_HASH_MISMATCH',()=>{const p=JSON.parse(reportBytes);delete p.projectionSha256;writeFileSync(semanticReport.reportPath,JSON.stringify(p));m.semanticReport.reportSha256=hash(semanticReport.reportPath);} ],
  ['missing derivations','MISSING_OR_CHANGED_DERIVATIONS',()=>{m.semanticReport.derivationsPath+='-missing';}],
  ['changed transcript','MISSING_OR_CHANGED_TRANSCRIPT',()=>{writeFileSync(semanticReport.transcriptPath,transcriptBytes+' ');}],
  ['wrong session','NATIVE_SESSION_MISMATCH',()=>{m.semanticReport.sessionId='unrelated-session';}],
  ['report saved but reviewer still running','REVIEW_NOT_SETTLED',()=>{const entries=transcriptBytes.toString().trim().split('\n').map(JSON.parse);const last=entries.findLastIndex(e=>e.type==='message');entries.splice(last,1);writeFileSync(semanticReport.transcriptPath,entries.map(e=>JSON.stringify(e)).join('\n')+'\n');m.semanticReport.transcriptSha256=hash(semanticReport.transcriptPath);} ],
  ['incomplete derivations','MISSING_INDEPENDENT_DERIVATIONS',()=>{const p=JSON.parse(derivationBytes);p.derivations.pop();writeFileSync(semanticReport.derivationsPath,JSON.stringify(p));m.semanticReport.derivationsSha256=hash(semanticReport.derivationsPath);const r=JSON.parse(reportBytes);r.derivationsSha256=m.semanticReport.derivationsSha256;writeFileSync(semanticReport.reportPath,JSON.stringify(r));m.semanticReport.reportSha256=hash(semanticReport.reportPath);} ],
 ]){
  Object.assign(m,structuredClone(saved));writeFileSync(semanticReport.reportPath,reportBytes);writeFileSync(semanticReport.transcriptPath,transcriptBytes);writeFileSync(semanticReport.derivationsPath,derivationBytes);
  mutate();manifest(f,m);g=gateOf(await invoke());assert.equal(g.axes.semantic,'UNVERIFIED',label);assert.notEqual(g.axes.reviewProvenance,'PASS',label);assert.notEqual(g.overallStatus,'PASS',label);assert.ok(g.diagnostics.some(d=>d.code===code),label+JSON.stringify(g.diagnostics));
 }
});

for(const mode of ['premature','failedWrite'])test('native completion rejects '+mode+' provenance',async t=>{
 const f=await createNativeFixture(t);inputs(f);
 manifest(f,{semanticReport:await review(t,f,'semantic-checker',{[mode]:true}),examinerReport:await review(t,f,'ielts-examiner')});
 const g=gateOf(await f.invoke('validate_exam',{exam:{file:'exam.r4.json'},pilot:true}));
 assert.equal(g.axes.semantic,'UNVERIFIED');assert.equal(g.axes.reviewProvenance,'UNVERIFIED');assert.notEqual(g.overallStatus,'PASS');
 assert.ok(g.diagnostics.some(d=>d.code==='FORBIDDEN_PREMATURE_PRIVATE_KEY_ACCESS'),JSON.stringify(g.diagnostics));
});

test('native completion preserves a persisted report FAIL separately from valid provenance',async t=>{
 const f=await createNativeFixture(t);inputs(f);
 manifest(f,{semanticReport:await review(t,f,'semantic-checker',{verdict:'FAIL'}),examinerReport:await review(t,f,'ielts-examiner')});
 const r=await f.invoke('validate_exam',{exam:{file:'exam.r4.json'},pilot:true}),g=gateOf(r);
 assert.equal(g.axes.structure,'PASS');assert.equal(g.axes.semantic,'FAIL');assert.equal(g.axes.ieltsExamination,'PASS');assert.equal(g.axes.reviewProvenance,'PASS');
 assert.equal(g.overallStatus,'FAIL');assert.equal(r.isError,true);assert.equal(g.publicationReady,false);
 const final=f.session.sessionManager.getEntries().findLast(e=>e.type==='custom_message'&&e.customType==='reading-completion');
 assert.match(final.content,/BLOCKED/);
});

test('native completion rejects changed artifact and changed public projection bytes',async t=>{
 const f=await createNativeFixture(t);inputs(f);manifest(f);
 const invoke=()=>f.invoke('validate_exam',{exam:{file:'exam.r4.json'},pilot:true});
 writeFileSync(join(f.cwd,'exam.delivery.json'),readFileSync(join(f.cwd,'exam.delivery.json'),'utf8')+' ');
 let g=gateOf(await invoke());assert.ok(g.diagnostics.some(d=>d.code==='PROJECTION_HASH_MISMATCH'));assert.equal(g.axes.reviewProvenance,'UNVERIFIED');
 inputs(f);writeFileSync(join(f.cwd,'exam.r4.json'),readFileSync(join(f.cwd,'exam.r4.json'),'utf8')+' ');
 g=gateOf(await invoke());assert.equal(g.axes.structure,'FAIL');assert.equal(g.overallStatus,'FAIL');assert.ok(g.diagnostics.some(d=>d.code==='ARTIFACT_HASH_MISMATCH'));
});

test('native completion rejects target substitution and malformed manifest without a false PASS',async t=>{
 const f=await createNativeFixture(t);inputs(f);manifest(f);
 copyFileSync(join(f.cwd,'exam.r4.json'),join(f.cwd,'other.json'));
 const r=await f.invoke('validate_exam',{exam:{file:'other.json'},pilot:true});
 assert.equal(r.details.status,'UNVERIFIED');assert.ok(gateOf(r).diagnostics.some(d=>d.code==='COMPLETION_TARGET_MISMATCH'));
 writeFileSync(join(f.cwd,'reading.completion.json'),'{broken');
 const broken=await f.invoke('validate_exam',{exam:{file:'exam.r4.json'},pilot:true});
 assert.equal(broken.details.status,'UNVERIFIED');assert.ok(gateOf(broken).diagnostics.some(d=>d.code==='COMPLETION_MANIFEST_INVALID'));
});
