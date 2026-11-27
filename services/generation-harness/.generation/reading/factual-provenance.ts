import { readFileSync, statSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { resolve } from 'node:path';
import { auditNativeRead, derivationPersistenceCommand, verifyReportBinding } from './provenance.ts';
import type { CompletionGateOptions, ReviewEvidence, VerifiedReviewReceipt } from './provenance.ts';
import type { CanonicalRecord } from './types.ts';

const hash=(text: string)=>createHash('sha256').update(text).digest('hex');
const validHash=(value: unknown)=>typeof value==='string'&&/^[a-f0-9]{64}$/.test(value);
function read(path: string): string {
  if(!statSync(path).isFile()||statSync(path).size>16*1024*1024)throw Error('FACTUAL_EVIDENCE_UNBOUNDED');
  return readFileSync(path,'utf8');
}
const text=(m: CanonicalRecord)=>(m.content??[]).filter((c: CanonicalRecord)=>c.type==='text').map((c: CanonicalRecord)=>c.text).join('');

/** Audits native plumbing, NOT cryptographic origin, independent judgment, or scientific truth.
 * All files can be authored by the same OS user. No local report can grant publication PASS.
 */
export function verifyFactualReceipt(e: ReviewEvidence, o: CompletionGateOptions): {
  receipt: VerifiedReviewReceipt; mocked: boolean; contradicted: boolean; allSupported: boolean;
} {
  for(const key of ['report','transcript'] as const){
    const path=e[`${key}Path`],expected=e[`${key}Sha256`];
    if(!path||!validHash(expected)||hash(read(path))!==expected)throw Error(`MISSING_OR_CHANGED_FACTUAL_${key.toUpperCase()}`);
  }
  const reportText=read(e.reportPath!),report=JSON.parse(reportText);
  if(!report||typeof report!=='object'||Array.isArray(report))throw Error('FACTUAL_REPORT_NOT_STRUCTURED_JSON');
  const binding=verifyReportBinding(report,o.expectedArtifactSha256,'fact-checker',o.expectedProjectionSha256);
  if(binding.status!=='PASS')throw Error(binding.code);
  const passagePaths=(o.passagePaths?.length?o.passagePaths:[o.passagePath!]).map(p=>resolve(p));
  const passages=passagePaths.map(p=>read(p)),passageHashes=passages.map(hash);
  if(report.coverage!=='ALL_MATERIAL_CLAIMS_REVIEWED'||!Array.isArray(report.passageSha256s)||
    report.passageSha256s.length!==passageHashes.length||!passageHashes.every((h,i)=>report.passageSha256s[i]===h))throw Error('FACTUAL_COVERAGE_MISSING');
  const claims=report.claims;
  if(!Array.isArray(claims)||claims.length===0)throw Error('FACTUAL_EVIDENCE_EMPTY');
  const rows=read(e.transcriptPath!).trim().split('\n').map(line=>JSON.parse(line));
  const header=rows[0];
  if(header.type!=='session'||!e.sessionId||header.id!==e.sessionId||(report.sessionId!==undefined&&report.sessionId!==e.sessionId)||typeof header.cwd!=='string')throw Error('NATIVE_SESSION_MISMATCH');
  if(rows.some(r=>['compaction','context_edit','branch_summary'].includes(r.type)))throw Error('TRACE_REQUIRES_MANUAL_BRANCH_AUDIT');
  const publicPath=resolve(o.deliveryProjectionPath!),reportPath=resolve(e.reportPath!);
  const covered=new Map<string,Set<number>>([publicPath,...passagePaths].map(p=>[p,new Set<number>()]));
  const readFiles=new Set<string>(),pending=new Map<string,CanonicalRecord>(),seen=new Set<string>();
  const sources=new Map<string,CanonicalRecord>(),calls: CanonicalRecord[]=[];
  let persisted=false;
  for(const row of rows){
    const m=row.message;if(row.type!=='message'||!m)continue;
    if(m.role==='assistant'){
      if(['error','aborted'].includes(m.stopReason))throw Error('REVIEW_NOT_SETTLED');
      for(const call of m.content??[]){
        if(call.type!=='toolCall')continue;
        if(!call.id||seen.has(call.id))throw Error('DUPLICATE_TOOL_CALL_ID');
        seen.add(call.id);
        const a=call.arguments??{},path=typeof a.path==='string'?resolve(header.cwd,a.path):'';
        const reportWrite=(call.name==='write'&&path===reportPath&&a.content===reportText)||
          (call.name==='bash'&&a.command===derivationPersistenceCommand(e.reportPath!,reportText));
        if(!reportWrite&&call.name!=='retrieve_source'&&!(call.name==='read'&&covered.has(path)))throw Error('FACTUAL_UNAUDITED_TOOL');
        if(reportWrite&&readFiles.size!==covered.size)throw Error('FACTUAL_PUBLIC_INPUTS_NOT_READ');
        if(reportWrite&&claims.some((c: CanonicalRecord)=>!Array.isArray(c.citations)||c.citations.some((cite: CanonicalRecord)=>!sources.has(cite.retrievalToolCallId))))throw Error('FACTUAL_RETRIEVAL_NOT_COMPLETED');
        pending.set(call.id,{...call,path,reportWrite});
      }
    }
    if(m.role==='toolResult'){
      const call=pending.get(m.toolCallId);
      if(!call||call.name!==m.toolName)throw Error('UNMATCHED_TOOL_RESULT');
      pending.delete(m.toolCallId);
      calls.push({phase:call.reportWrite?'report_write':call.name==='retrieve_source'?'source_retrieval':'public_read',toolName:call.name,toolCallId:call.id,success:!m.isError});
      if(m.isError)continue;
      if(call.name==='read'&&auditNativeRead(m,call.arguments??{},call.path,covered.get(call.path)!))readFiles.add(call.path);
      if(call.reportWrite){persisted=true;calls.push({phase:'report_persisted',toolCallId:call.id,sha256:e.reportSha256});}
      if(call.name==='retrieve_source'){
        let source: CanonicalRecord;
        try { source=JSON.parse(text(m)); } catch { throw Error('FACTUAL_SOURCE_RESULT_INVALID'); }
        if(source.status!=='VERIFIED'||source.retrievalId!==call.id||!validHash(source.contentHash)||typeof source.excerpt!=='string'||!source.excerpt.trim()||
          !['offline-fixture','injected-mock','live-network'].includes(source.provenance?.environment))throw Error('FACTUAL_SOURCE_RESULT_INVALID');
        sources.set(call.id,source);
      }
    }
  }
  if(pending.size||!persisted)throw Error('MISSING_SUCCESSFUL_FACTUAL_PERSISTENCE');
  const last=rows.filter(r=>r.type==='message').at(-1)?.message;
  if(last?.role!=='assistant'||last.stopReason!=='stop')throw Error('REVIEW_NOT_SETTLED');
  const reviewedPassages=new Set<string>();
  let mocked=false,contradicted=false,allSupported=true;
  const verdicts=['SUPPORTED','CONTRADICTED','INSUFFICIENT_EVIDENCE','CONFLICTING','UNVERIFIED'];
  for(const c of claims){
    const index=passageHashes.indexOf(c.passageSha256);
    if(index<0||typeof c.claim!=='string'||!c.claim.trim()||!passages[index].includes(c.claim)||
      !verdicts.includes(c.verdict)||c.verdict!==c.externalAccuracy||typeof c.passageEntailment!=='boolean'||
      typeof c.reasoningSummary!=='string'||!c.reasoningSummary.trim())throw Error('FACTUAL_CLAIM_INVALID');
    reviewedPassages.add(c.passageSha256);
    if(!Array.isArray(c.citations)||c.citations.length===0)throw Error('FACTUAL_CITATIONS_MISSING');
    for(const citation of c.citations){
      const source=sources.get(citation.retrievalToolCallId);
      if(!source||['sourceId','title','publisher','url','contentHash','excerpt'].some(k=>citation[k]!==source[k])||
        citation.excerptHash!==hash(source.excerpt)||citation.environment!==source.provenance.environment)throw Error('FACTUAL_SOURCE_BINDING_MISMATCH');
      if(source.provenance.environment!=='live-network'||source.sourceId?.startsWith('mock-'))mocked=true;
    }
    contradicted ||= c.verdict==='CONTRADICTED';allSupported &&= c.verdict==='SUPPORTED';
  }
  if(reviewedPassages.size!==passageHashes.length)throw Error('FACTUAL_COVERAGE_MISSING');
  const expectedVerdict=contradicted?'FAIL':allSupported?'PASS':'UNVERIFIED';
  if(report.verdict!==expectedVerdict)throw Error('FACTUAL_VERDICT_INCONSISTENT');
  return {mocked,contradicted,allSupported,receipt:{
    reviewer:'fact-checker',verdict:contradicted?'FAIL':'UNVERIFIED',sessionId:e.sessionId,
    artifactSha256:o.expectedArtifactSha256,projectionSha256:o.expectedProjectionSha256!,
    transcriptSha256:e.transcriptSha256!,reportSha256:e.reportSha256,derivationsSha256:'',calls,
    model:rows.find(r=>r.message?.model)?.message.model,timestamp:header.timestamp,
  }};
}
