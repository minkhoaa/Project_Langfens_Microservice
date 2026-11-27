import { readFileSync, statSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { resolve, basename } from 'node:path';
import { isDeepStrictEqual } from 'node:util';
import { fileURLToPath } from 'node:url';
import type { Status, CanonicalRecord } from './types.ts';
import { createDomain } from './domain.ts';
import { verifyBackendEvidence, type BackendEvidenceReference } from './backend-evidence.ts';
import { truncateHead, formatSize, DEFAULT_MAX_BYTES } from 'generation-harness-core';
import { verifyFactualReceipt } from './factual-provenance.ts';

export interface ReviewerTraceEvent {
  type?: string; tool?: string; name?: string; arguments?: CanonicalRecord; path?: string;
  timestamp?: number | string; [key: string]: unknown;
}
export interface TraceAuditResult {
  allowed: boolean; code?: string; message?: string; details?: unknown;
  derivationsPersisted?: boolean; accessedFiles?: string[];
}
export interface ReportBindingResult {
  status: Status; code?: string; message?: string; artifactSha256Matches: boolean;
  projectionSha256Matches?: boolean; reviewerMatches?: boolean;
}
export interface VerifiedReviewReceipt {
  reviewer: string;
  verdict: Status;
  artifactSha256: string;
  projectionSha256: string;
  sessionId: string;
  timestamp?: number | string;
  model?: string;
  transcriptSha256: string;
  derivationsSha256: string;
  reportSha256?: string;
  calls: CanonicalRecord[];
}
export interface FourAxisOutcomes {
  structure: Status; semantic: Status; ieltsExamination: Status; backendParity: Status;
  reviewProvenance: Status;
  factualVerification: Status;
  backendFixtureParity: Status; backendRuntimeEvidence: Status;
}
export interface ReviewEvidence {
  sessionId?: string;
  reportPath?: string; reportSha256?: string;
  derivationsPath?: string; derivationsSha256?: string;
  transcriptPath?: string; transcriptSha256?: string;
  // Legacy inline reports are inspectable, but cannot establish runtime provenance.
  reviewer?: string; artifactSha256?: string; projectionSha256?: string; text?: string;
}
export interface CompletionGateOptions {
  artifactPath: string; expectedArtifactSha256: string;
  deliveryProjectionPath?: string; expectedProjectionSha256?: string;
  passagePath?: string;
  passagePaths?: string[];
  semanticReport?: ReviewEvidence; examinerReport?: ReviewEvidence;
  factualReport?: ReviewEvidence;
  semanticTraceEvents?: ReviewerTraceEvent[]; examinerTraceEvents?: ReviewerTraceEvent[];
  pilotMarksRequired?: number;
  backendEvidence?: BackendEvidenceReference;
  researchEvaluation?: { evaluator: string; verdict: Status; details?: unknown };
}
export interface CompletionGateDiagnostic {
  code: string; status: Exclude<Status, 'PASS'>; message: string; path?: string;
  suggestedCorrection?: string; details?: unknown;
}
export interface CompletionGateResult {
  overallStatus: Status;
  researchAcceptance: Status;
  publicationReady: boolean;
  publicationIntegration: 'NOT_IMPLEMENTED';
  axes: FourAxisOutcomes;
  checks: Array<{ id: string; status: Status; message: string }>;
  diagnostics: CompletionGateDiagnostic[];
  provenance: {
    artifactSha256: string; deliveryProjectionSha256?: string;
    semanticReviewStatus: Status; examinerReviewStatus: Status;
    isolationAudited: false; transcriptAudited: boolean; filesystemIsolation: 'NOT_ENFORCED';
    reviewers: (CanonicalRecord | VerifiedReviewReceipt)[];
  };
}
const sha=(bytes: string | Buffer)=>createHash('sha256').update(bytes).digest('hex');
const validHash=(s: unknown): s is string=>typeof s==='string'&&/^[a-f0-9]{64}$/.test(s);
function bytes(path: string): string {
  if(!statSync(path).isFile()||statSync(path).size>16*1024*1024)throw Error('Evidence must be a bounded regular file');
  return readFileSync(path,'utf8');
}
export function computeFileSha256(filePath: string): string { return sha(readFileSync(filePath)); }

/** Legacy flattened events can find violations; they are NEVER accepted as native evidence. */
export function auditReviewerTrace(events: ReviewerTraceEvent[],privateKeyPatterns=['exam.json','exam.corrected.json','exam.r4.json']): TraceAuditResult {
  let persisted=false;
  for(const event of events){
    const input=JSON.stringify(event.arguments??event.path??'');
    // Inspect the entire input (bash and nested references included), BEFORE any persistence marker.
    if(!persisted&&privateKeyPatterns.some(p=>input.includes(p)))return {allowed:false,code:'FORBIDDEN_PREMATURE_PRIVATE_KEY_ACCESS',message:'Private-key reference before confirmed persistence.',details:event};
    if(event.type==='derivations_persisted')persisted=true;
  }
  return persisted?{allowed:true,derivationsPersisted:true}:{allowed:false,code:'MISSING_INDEPENDENT_DERIVATIONS',message:'A tool call is not proof of successful persistence.'};
}
export function verifyReportBinding(report: {reviewer?: string; artifactSha256?: string; projectionSha256?: string; text?: string},expectedArtifactSha256: string,expectedReviewer?: string,expectedProjectionSha256?: string): ReportBindingResult {
  if(!validHash(expectedArtifactSha256)||report.artifactSha256!==expectedArtifactSha256)return {status:'UNVERIFIED',code:'REVISION_MISMATCH',message:'Missing or stale exact artifact SHA-256 binding.',artifactSha256Matches:false};
  if(expectedReviewer&&report.reviewer!==expectedReviewer)return {status:'UNVERIFIED',code:'REVIEWER_MISMATCH',message:'Missing or mismatched reviewer identity.',artifactSha256Matches:true,reviewerMatches:false};
  if(expectedProjectionSha256&&(!validHash(expectedProjectionSha256)||report.projectionSha256!==expectedProjectionSha256))return {status:'UNVERIFIED',code:'PROJECTION_HASH_MISMATCH',message:'Missing or stale exact public projection SHA-256 binding.',artifactSha256Matches:true,projectionSha256Matches:false};
  return {status:'PASS',artifactSha256Matches:true,projectionSha256Matches:true,reviewerMatches:true};
}

// Shell persistence is intentionally a single, auditable command, not arbitrary shell interpretation.
const blindSkillPaths=new Set(['reading-quality-review','reading-verification'].map(name=>fileURLToPath(new URL(`./skills/${name}/SKILL.md`,import.meta.url))));
const quote=(s: string)=>"'"+s.replaceAll("'","'\\''")+"'";
export function derivationPersistenceCommand(path: string,content: string): string {
  return `printf %s ${quote(content)} > ${quote(path)}`;
}
function textOf(message: CanonicalRecord): string {
  return (message.content??[]).filter((c: CanonicalRecord)=>c.type==='text').map((c: CanonicalRecord)=>c.text).join('');
}
/** Validate native read pages, including native truncation notices, against exact file bytes.
 * Reading a single truncated page is not proof of receiving the complete public artifact.
 */
export function auditNativeRead(message: CanonicalRecord, args: CanonicalRecord, file: string, covered: Set<number>): boolean {
  const lines=bytes(file).split('\n'),start=args.offset===undefined?0:args.offset-1;
  if(!Number.isInteger(start)||start<0||start>=lines.length||
    (args.limit!==undefined&&(!Number.isInteger(args.limit)||args.limit<1)))return false;
  const end=args.limit===undefined?lines.length:Math.min(lines.length,start+args.limit);
  const truncated=truncateHead(lines.slice(start,end).join('\n'));
  if(truncated.firstLineExceedsLimit)return false;
  let expected=truncated.content;
  if(truncated.truncated){
    const last=start+truncated.outputLines,next=last+1;
    expected+=truncated.truncatedBy==='lines'?`\n\n[Showing lines ${start+1}-${last} of ${lines.length}. Use offset=${next} to continue.]`:
      `\n\n[Showing lines ${start+1}-${last} of ${lines.length} (${formatSize(DEFAULT_MAX_BYTES)} limit). Use offset=${next} to continue.]`;
  }else if(args.limit!==undefined&&end<lines.length)expected+=`\n\n[${lines.length-end} more lines in file. Use offset=${end+1} to continue.]`;
  if(textOf(message)!==expected)return false;
  for(let i=start;i<(truncated.truncated?start+truncated.outputLines:end);i++)covered.add(i);
  return covered.size===lines.length;
}
export function verifyNativeReview(e: ReviewEvidence,role: string,o: CompletionGateOptions,ids: string[]): VerifiedReviewReceipt {
  for(const key of ['report','derivations','transcript']){
    const path=e[`${key}Path` as keyof ReviewEvidence],hash=e[`${key}Sha256` as keyof ReviewEvidence];
    try { if(!path||!validHash(hash)||sha(bytes(path))!==hash)throw Error('Mismatch'); }
    catch { throw Error(`MISSING_OR_CHANGED_${key.toUpperCase()}`); }
  }
  let report: CanonicalRecord;
  try {
    report=JSON.parse(bytes(e.reportPath!));
    if(!report||typeof report!=='object'||Array.isArray(report))throw Error('REPORT_NOT_STRUCTURED_JSON');
  } catch (err) {
    if((err as Error).message==='REPORT_NOT_STRUCTURED_JSON')throw err;
    throw Error('REPORT_NOT_STRUCTURED_JSON');
  }
  let derivations: CanonicalRecord;
  const derivationText=bytes(e.derivationsPath!);
  try {
    derivations=JSON.parse(derivationText);
    if(!derivations||typeof derivations!=='object'||Array.isArray(derivations))throw Error('DERIVATIONS_NOT_STRUCTURED_JSON');
  } catch (err) {
    if((err as Error).message==='DERIVATIONS_NOT_STRUCTURED_JSON')throw err;
    throw Error('DERIVATIONS_NOT_STRUCTURED_JSON');
  }
  for(const doc of [report,derivations]){
    const binding=verifyReportBinding(doc,o.expectedArtifactSha256,role,o.expectedProjectionSha256);
    if(binding.status!=='PASS')throw Error(binding.code);
  }
  if(report.derivationsSha256!==e.derivationsSha256)throw Error('REVIEW_DERIVATION_MISMATCH');
  const sameIds=(items: CanonicalRecord[])=>Array.isArray(items)&&items.length===ids.length&&new Set(items.map(i=>i.id)).size===ids.length&&ids.every(id=>items.some(i=>i.id===id));
  if(!sameIds(derivations.derivations)||derivations.derivations.some((d: CanonicalRecord)=>typeof d.answer!=='string'||!d.answer.trim()||typeof d.reason!=='string'||!d.reason.trim()))throw Error('MISSING_INDEPENDENT_DERIVATIONS');
  if(!sameIds(report.items)||report.items.some((i: CanonicalRecord)=>!['PASS','FAIL','UNVERIFIED'].includes(i.verdict))||!['PASS','FAIL','UNVERIFIED'].includes(report.verdict))throw Error('REVIEW_VERDICT_MISSING');
  const transcriptLines=bytes(e.transcriptPath!).trim().split('\n');
  if(!transcriptLines.length||!transcriptLines[0].trim())throw Error('MISSING_OR_CHANGED_TRANSCRIPT');
  let entries: CanonicalRecord[];
  try {
    entries=transcriptLines.map(line=>JSON.parse(line));
  } catch {
    throw Error('MISSING_OR_CHANGED_TRANSCRIPT');
  }
  const header=entries[0];
  if(header.type!=='session'||!e.sessionId||header.id!==e.sessionId||
    (report.sessionId!==undefined&&report.sessionId!==header.id)||
    (derivations.sessionId!==undefined&&derivations.sessionId!==header.id)||typeof header.cwd!=='string')throw Error('NATIVE_SESSION_MISMATCH');
  // Branch/compaction edits hide observations. Do not certify such a trace from a flat log.
  if(entries.some(entry=>['compaction','context_edit','branch_summary'].includes(entry.type)))throw Error('TRACE_REQUIRES_MANUAL_BRANCH_AUDIT');
  const path=(p: unknown)=>typeof p==='string'?resolve(header.cwd,p):'';
  const publicPath=resolve(o.deliveryProjectionPath!);
  const passagePaths=(o.passagePaths?.length?o.passagePaths:[o.passagePath!]).map(p=>resolve(p));
  const derivationPath=resolve(e.derivationsPath!),reportPath=resolve(e.reportPath!);
  const pending=new Map<string,CanonicalRecord>(),seen=new Set<string>();
  let persisted=false,reportPersisted=false,publicRead=false;
  const passageReads=new Set<string>();
  const readCoverage=new Map<string,Set<number>>([publicPath,...passagePaths].map(p=>[p,new Set<number>()]));
  const calls: CanonicalRecord[]=[];
  for(const entry of entries){
    const m=entry.message;if(entry.type!=='message'||!m)continue;
    if(m.role==='assistant')for(const call of m.content??[]){
      if(call.type!=='toolCall')continue;
      if(!call.id||seen.has(call.id))throw Error('DUPLICATE_TOOL_CALL_ID');
      seen.add(call.id);
      const a=call.arguments??{},p=path(a.path);
      const writeDerivation=(call.name==='write'&&p===derivationPath&&a.content===derivationText)||
        (call.name==='bash'&&a.command===derivationPersistenceCommand(e.derivationsPath!,derivationText));
      const writeReport=call.name==='write'&&p===reportPath&&a.content===bytes(e.reportPath!);
      const bashReport=call.name==='bash'&&a.command===derivationPersistenceCommand(e.reportPath!,bytes(e.reportPath!));
      if(!persisted){
        // Every pre-persistence capability must be understood. In particular, no arbitrary bash,
        // nested private artifact references, or inspect_delivery_projection(private) can slip through.
        const publicReadCall=call.name==='read'&&(p===publicPath||passagePaths.includes(p));
        const skillRead=call.name==='read'&&blindSkillPaths.has(p);
        if(!publicReadCall&&!skillRead&&!writeDerivation)throw Error('FORBIDDEN_PREMATURE_PRIVATE_KEY_ACCESS');
        if(writeDerivation&&(!publicRead||passageReads.size!==passagePaths.length))throw Error('PUBLIC_INPUTS_NOT_READ_BEFORE_DERIVATION');
      }
      const privateAccess=p===resolve(o.artifactPath)||JSON.stringify(a).includes(basename(o.artifactPath));
      pending.set(call.id,{...call,writeDerivation,writeReport:writeReport||bashReport,path:p,privateAccess});
    }
    if(m.role==='toolResult'){
      const call=pending.get(m.toolCallId);if(!call||call.name!==m.toolName)throw Error('UNMATCHED_TOOL_RESULT');
      pending.delete(m.toolCallId);
      calls.push({phase:call.privateAccess?'private_key_access':call.writeDerivation?'derivation_write':call.writeReport?'report_write':'tool',toolName:call.name,toolCallId:m.toolCallId,entryId:entry.id,success:!m.isError});
      if(m.isError)continue;
      if(call.name==='read'&&readCoverage.has(call.path)&&auditNativeRead(m,call.arguments??{},call.path,readCoverage.get(call.path)!)){
        if(call.path===publicPath)publicRead=true;
        else passageReads.add(call.path);
      }
      if(call.writeDerivation){persisted=true;calls.push({phase:'derivations_persisted',toolCallId:m.toolCallId,entryId:entry.id,sha256:e.derivationsSha256});}
      if(call.writeReport&&persisted){reportPersisted=true;calls.push({phase:'report_persisted',toolCallId:m.toolCallId,entryId:entry.id,sha256:e.reportSha256});}
    }
  }
  if(pending.size||!persisted||!reportPersisted)throw Error('MISSING_SUCCESSFUL_NATIVE_PERSISTENCE');
  const lastMessage=entries.filter(entry=>entry.type==='message').at(-1)?.message;
  if(lastMessage?.role!=='assistant'||lastMessage.stopReason!=='stop')throw Error('REVIEW_NOT_SETTLED');
  const verdict: Status=report.verdict==='FAIL'||report.items.some((i: CanonicalRecord)=>i.verdict==='FAIL')?'FAIL':report.verdict==='PASS'&&report.items.every((i: CanonicalRecord)=>i.verdict==='PASS')?'PASS':'UNVERIFIED';
  let timestamp: number | string | undefined = header.timestamp ?? header.ts;
  let model: string | undefined = header.model;
  for(const entry of entries){
    if(!timestamp && (entry.timestamp || entry.ts)) timestamp = entry.timestamp ?? entry.ts;
    if(!model && entry.model && typeof entry.model === 'string') model = entry.model;
    if(!model && entry.message?.model && typeof entry.message.model === 'string') model = entry.message.model;
  }
  if(e.reportSha256 && sha(bytes(e.reportPath!)) !== e.reportSha256) throw Error('MISSING_OR_CHANGED_REPORT');
  return {
    reviewer: role,
    sessionId: header.id,
    verdict,
    artifactSha256: o.expectedArtifactSha256,
    projectionSha256: o.expectedProjectionSha256 ?? report.projectionSha256,
    timestamp,
    model,
    transcriptSha256: e.transcriptSha256!,
    derivationsSha256: e.derivationsSha256!,
    reportSha256: e.reportSha256,
    calls
  };
}

export function evaluateCompletionGate(options: CompletionGateOptions): CompletionGateResult {
  const axes: FourAxisOutcomes={structure:'UNVERIFIED',semantic:'UNVERIFIED',ieltsExamination:'UNVERIFIED',factualVerification:'UNVERIFIED',backendParity:'UNVERIFIED',reviewProvenance:'UNVERIFIED',backendFixtureParity:'UNVERIFIED',backendRuntimeEvidence:'UNVERIFIED'};
  const checks: CompletionGateResult['checks']=[],diagnostics: CompletionGateDiagnostic[]=[];
  const verifiedReceipts: VerifiedReviewReceipt[] = [];
  const diagnostic=(code: string,message: string,status: Exclude<Status,'PASS'>='UNVERIFIED')=>diagnostics.push({code,message,status});
  let artifactSha256='',deliveryProjectionSha256='',ids: string[]=[];
  try{
    const raw=bytes(options.artifactPath);artifactSha256=sha(raw);
    if(!validHash(options.expectedArtifactSha256))diagnostic('ARTIFACT_BINDING_REQUIRED','Explicit target SHA-256 is required.');
    else if(artifactSha256!==options.expectedArtifactSha256){axes.structure='FAIL';diagnostic('ARTIFACT_HASH_MISMATCH','Target artifact bytes do not match frozen revision.','FAIL');}
    else {
      const exam=JSON.parse(raw);
      const isPilot=options.pilotMarksRequired!==undefined||exam.sections?.length===1;
      const r=createDomain().call('validate_exam',{exam,pilot:isPilot});
      const pilot=r.checks.find(check=>check.id==='PILOT_13_MARKS');
      const structCheck=r.checks.find(check=>check.id==='STRUCTURE');
      axes.structure=r.status==='FAIL'||r.status==='ERROR'?'FAIL':isPilot?(pilot?.status==='PASS'?'PASS':'UNVERIFIED'):(structCheck?.status==='PASS'?'PASS':'UNVERIFIED');
      checks.push({id:'STRUCTURE',status:axes.structure,message:'Existing canonical Exam structure and hierarchy validation.'});
      if(axes.structure!=='PASS')diagnostic('STRUCTURE_INVALID','Canonical hierarchy/pilot checks did not pass.',axes.structure==='FAIL'?'FAIL':'UNVERIFIED');
      ids=exam.sections.flatMap((s: CanonicalRecord)=>(s.questionGroups??[]).flatMap((g: CanonicalRecord)=>g.questions.map((q: CanonicalRecord)=>q.id)));
    }
  }catch{diagnostic('ARTIFACT_UNAVAILABLE','Target artifact is missing, unreadable or invalid.');}
  let projectionValid=false;
  try{
    if(!validHash(options.expectedProjectionSha256)||!options.deliveryProjectionPath||(!options.passagePath&&!options.passagePaths))throw Error('PROJECTION_BINDING_REQUIRED');
    const raw=bytes(options.deliveryProjectionPath);deliveryProjectionSha256=sha(raw);
    if(deliveryProjectionSha256!==options.expectedProjectionSha256)throw Error('PROJECTION_HASH_MISMATCH');
    const projection=JSON.parse(raw),privateFields=new Set(['isCorrect','explanationMd','blankAcceptTexts','blankAcceptRegex','shortAnswerAcceptTexts','shortAnswerAcceptRegex','matchPairs','orderCorrects','modelAnswers','evidence','reviews']);
    const scan=(v: unknown): boolean=>Array.isArray(v)?v.some(scan):!!v&&typeof v==='object'&&Object.entries(v).some(([k,x])=>privateFields.has(k)||scan(x));
    if(scan(projection))throw Error('STUDENT_LEAKAGE');
    const exam=JSON.parse(bytes(options.artifactPath));
    // A matching hash alone does not prove that the public document belongs to the private artifact.
    const expected=structuredClone(exam);
    for(const s of expected.sections??[]){
      if(!projection.sections?.some((ps: CanonicalRecord)=>ps.examId!==undefined))delete s.examId;
      for(const g of s.questionGroups??[]){
        if(!projection.sections?.some((ps: CanonicalRecord)=>ps.questionGroups?.some((pg: CanonicalRecord)=>pg.sectionId!==undefined)))delete g.sectionId;
        for(const q of g.questions??[]){
          for(const key of privateFields)delete q[key];
          for(const opt of q.options??[])delete opt.isCorrect;
        }
      }
    }
    if(!isDeepStrictEqual(expected,projection))throw Error('PROJECTION_REVISION_MISMATCH');
    if(options.passagePaths&&Array.isArray(options.passagePaths)){
      if(exam.sections.length!==options.passagePaths.length)throw Error('PASSAGE_REVISION_MISMATCH');
      for(let i=0;i<exam.sections.length;i++){
        const fileContent=bytes(options.passagePaths[i]);
        if(exam.sections[i].passageMd!==fileContent&&exam.sections[i].passageMd?.trim()!==fileContent.trim())throw Error('PASSAGE_REVISION_MISMATCH');
      }
    }else if(options.passagePath){
      const fileContent=bytes(options.passagePath);
      if(exam.sections.length!==1||(exam.sections[0].passageMd!==fileContent&&exam.sections[0].passageMd?.trim()!==fileContent.trim()))throw Error('PASSAGE_REVISION_MISMATCH');
    }else{
      throw Error('PROJECTION_BINDING_REQUIRED');
    }
    projectionValid=true;checks.push({id:'DELIVERY_PROJECTION_HASH',status:'PASS',message:deliveryProjectionSha256});
  }catch(error){diagnostic((error as Error).message,'Exact public projection, private revision and passage binding could not be verified.');}
  for(const [key,role,e] of [['semantic','semantic-checker',options.semanticReport],['ieltsExamination','ielts-examiner',options.examinerReport]] as const){
    try{
      if(!e)throw Error('REVIEW_EVIDENCE_MISSING');
      if(!projectionValid||axes.structure!=='PASS')throw Error('REVIEW_TARGET_UNVERIFIED');
      const review=verifyNativeReview(e,role,options,ids);verifiedReceipts.push(review);axes[key]=review.verdict;
      if(review.verdict!=='PASS')diagnostic('REVIEW_NOT_PASS',`${role}: ${review.verdict}`,review.verdict==='FAIL'?'FAIL':'UNVERIFIED');
    }catch(error){diagnostic((error as Error).message,`${role}: native review evidence is missing, invalid or stale.`);}
  }
  const reviewers: (CanonicalRecord | VerifiedReviewReceipt)[] = verifiedReceipts;
  if(verifiedReceipts.length>=2){
    if(verifiedReceipts[0].sessionId===verifiedReceipts[1].sessionId||options.semanticReport?.derivationsPath===options.examinerReport?.derivationsPath){
      axes.semantic='UNVERIFIED';axes.ieltsExamination='UNVERIFIED';diagnostic('REVIEWERS_NOT_DISTINCT','Two distinct fresh reviewer sessions and persisted outputs are required.');
    }else axes.reviewProvenance='PASS';
  }

  // Factual verification gate evaluation
  if(options.factualReport){
    try{
      if(!projectionValid||axes.structure!=='PASS')throw Error('REVIEW_TARGET_UNVERIFIED');
      const factual=verifyFactualReceipt(options.factualReport,options);
      if(verifiedReceipts.some(r=>r.sessionId===factual.receipt.sessionId))throw Error('REVIEWERS_NOT_DISTINCT');
      verifiedReceipts.push(factual.receipt);
      checks.push({id:'FACTUAL_NATIVE_TRANSCRIPT',status:'PASS',message:'Tool calls, public inputs, citation bindings, persistence and terminal transcript audited; unsigned local evidence only.'});
      if(factual.contradicted){
        axes.factualVerification='FAIL';
        diagnostic('FACTUAL_CLAIM_CONTRADICTED','A native report flags a contradiction; content remains blocked pending independent review.','FAIL');
      }else{
        diagnostic(factual.mocked?'MOCK_SOURCE_EVIDENCE':factual.allSupported?'FACTUAL_PROVENANCE_UNSIGNED':'FACTUAL_EVIDENCE_INSUFFICIENT',
          'Native receipt plumbing is not independent scientific sign-off. Fixtures, mocks and unsigned local transcripts cannot certify live factual publication readiness.');
      }

    }catch(err){
      axes.factualVerification='UNVERIFIED';
      diagnostic((err as Error).message,'fact-checker: native factual verification evidence is missing, invalid or stale.');
    }
  }else{
    axes.factualVerification='UNVERIFIED';
    diagnostic('FACT_CHECK_EVIDENCE_MISSING','fact-checker: native factual verification evidence is missing, invalid or stale.');
  }
  try {
    if(axes.structure!=='PASS')throw Error('BACKEND_TARGET_UNVERIFIED');
    const summary=verifyBackendEvidence(options.backendEvidence,artifactSha256);
    axes.backendFixtureParity='PASS';axes.backendParity='PASS'; // legacy alias: fixture parity ONLY
    checks.push({id:'BACKEND_FIXTURE_PARITY',status:'PASS',message:`Unsigned local .NET execution: ${summary.passed}/${summary.total} tests, ${summary.r4Tests.length} r4 tests. EF Core InMemory only; not PostgreSQL/API integration.`});
  } catch(error) { diagnostic((error as Error).message,'Exact r4 .NET execution receipt, TRX, current source/binary hashes and freshness are required; narrative PASS is insufficient.'); }
  diagnostic('BACKEND_RUNTIME_UNVERIFIED','PostgreSQL, deployed API and staging E2E acceptance are separate and have not been established.');
  diagnostic('BLIND_ISOLATION_UNVERIFIED','Native transcript sequencing is audited; OS filesystem isolation is NOT enforced.');
  const overallStatus: Status=axes.structure==='FAIL'||axes.factualVerification==='FAIL'||diagnostics.some(d=>d.status==='FAIL')?'FAIL':'UNVERIFIED';

  // Research acceptance: evaluates structural and content validity under the common rubric,
  // independent of Arm C operational process receipts (which are not a handicap for Arm A/B).
  let researchAcceptance: Status;
  if(options.researchEvaluation?.verdict){
    researchAcceptance=options.researchEvaluation.verdict;
  }else if(axes.structure==='FAIL'||axes.factualVerification==='FAIL'||diagnostics.some(d=>d.status==='FAIL')){
    researchAcceptance='FAIL';
  }else if(axes.structure==='PASS'){
    if(axes.semantic==='FAIL'||axes.ieltsExamination==='FAIL'){
      researchAcceptance='FAIL';
    }else{
      researchAcceptance='PASS';
    }
  }else{
    researchAcceptance='UNVERIFIED';
  }

  return {overallStatus,researchAcceptance,publicationReady:false,publicationIntegration:'NOT_IMPLEMENTED',axes,checks,diagnostics,provenance:{artifactSha256,deliveryProjectionSha256,semanticReviewStatus:axes.semantic,examinerReviewStatus:axes.ieltsExamination,isolationAudited:false,transcriptAudited:axes.reviewProvenance==='PASS',filesystemIsolation:'NOT_ENFORCED',reviewers}};
}

/** One Reading-domain boundary, shared by the existing pilot tool and native settlement hook. */
export function evaluateRuntimeCompletion(cwd: string,target?: unknown): CompletionGateResult {
  let options: CompletionGateOptions;
  try{
    options=JSON.parse(bytes(resolve(cwd,'reading.completion.json')));
    if(!options||typeof options!=='object'||typeof options.artifactPath!=='string'||typeof options.expectedArtifactSha256!=='string')throw Error('Invalid manifest');
    for(const k of ['artifactPath','deliveryProjectionPath','passagePath'] as const)if(options[k])options[k]=resolve(cwd,options[k]!);
    if(options.passagePaths&&Array.isArray(options.passagePaths))options.passagePaths=options.passagePaths.map(p=>resolve(cwd,p));
    for(const e of [options.semanticReport,options.examinerReport,options.factualReport])if(e)for(const k of ['reportPath','derivationsPath','transcriptPath'] as const)if(e[k])e[k]=resolve(cwd,e[k]!);
    if(options.backendEvidence)options.backendEvidence.receiptPath=resolve(cwd,options.backendEvidence.receiptPath);
  }catch(error){
    const g=evaluateCompletionGate({artifactPath:resolve(cwd,'exam.json'),expectedArtifactSha256:''});
    g.diagnostics.unshift({code:(error as NodeJS.ErrnoException).code==='ENOENT'?'COMPLETION_MANIFEST_MISSING':'COMPLETION_MANIFEST_INVALID',status:'UNVERIFIED',message:'Supply reading.completion.json with exact hashes and native review evidence; no quality PASS.'});
    return g;
  }
  const gate=evaluateCompletionGate(options);
  if(target!==undefined){
    const ref=target as CanonicalRecord;
    if(typeof ref?.file!=='string'||(ref.pointer!==undefined&&ref.pointer!=='')||resolve(cwd,ref.file)!==options.artifactPath){
      gate.axes.reviewProvenance='UNVERIFIED';gate.axes.semantic='UNVERIFIED';gate.axes.ieltsExamination='UNVERIFIED';
      gate.axes.backendParity='UNVERIFIED';gate.axes.backendFixtureParity='UNVERIFIED';gate.axes.factualVerification='UNVERIFIED';
      gate.checks=gate.checks.filter(c=>!['FACTUAL_NATIVE_TRANSCRIPT','FACTUAL_VERIFICATION'].includes(c.id));
      gate.provenance.reviewers=[];gate.provenance.transcriptAudited=false;
      gate.provenance.semanticReviewStatus='UNVERIFIED';gate.provenance.examinerReviewStatus='UNVERIFIED';
      gate.diagnostics.push({code:'COMPLETION_TARGET_MISMATCH',status:'UNVERIFIED',message:'Completion must validate the frozen manifest artifact by root file reference, not inline or substituted content.'});
    }
  }
  return gate;
}
