// Offline reconstruction attempt, never overwrites historical artifacts.
import '../../../test/offline.mjs';
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { callTool } from '../domain.ts';
const workspace=new URL('../../../benchmarks/runs/postfix-minimal-run-2/runtime/reading/workspace/',import.meta.url);
const source=readFileSync(new URL('exam.corrected.json',workspace));
const hash=b=>createHash('sha256').update(b).digest('hex');
const sourceHash='882c2f68f912d0542c44efe2cc47c362faa2e680d044ffb64ec0f0a551c5c592';
const expected='693ed4b879ccb85490c9078d2bb24d3f0b34eef639c5c186b10966881afa0b00';
if(hash(source)!==sourceHash)throw Error('Immutable r3 source hash mismatch');
const paper=JSON.parse(source);
for(const s of paper.sections){
 delete s.examId;
 for(const g of s.questionGroups){
  delete g.sectionId;
  g.questions=g.questions.map(question=>{
   const r=callTool('inspect_delivery_projection',{question});
   if(r.data?.fieldPrivacyStatus!=='PASS'||!r.data.studentQuestion)throw Error('Native projection failed');
   return r.data.studentQuestion;
  });
 }
}
// Current public format is used ONLY for key order, never as a source of r3 values.
const current=JSON.parse(readFileSync(new URL('exam.delivery.json',workspace)));
const reordered=Object.fromEntries(Object.keys(current).map(k=>[k,paper[k]]));
const candidates=[];
for(const [format,document] of [['source-root-order',paper],['r4-root-order',reordered]]){
 for(const newline of [false,true]){
  const bytes=JSON.stringify(document,null,2)+(newline?'\n':'');
  candidates.push({format,newline,sha256:hash(bytes),bytes});
 }
}
const recovered=candidates.find(c=>c.sha256===expected);
let archive;
if(recovered){
 const output=process.argv[2];
 if(!output)throw Error('Exact recovery found; specify a NEW archive directory to preserve it');
 mkdirSync(output,{recursive:true});archive=resolve(output,'exam.delivery.r3.json');
 writeFileSync(archive,recovered.bytes,{flag:'wx'});
}
console.log(JSON.stringify({source:fileURLToPath(new URL('exam.corrected.json',workspace)),sourceSha256:sourceHash,expectedSha256:expected,candidates:candidates.map(({bytes,...c})=>c),recovered:!!recovered,archive:archive??null,conclusion:recovered?'Exact byte-identity recovery; archive created exclusively.':'Original bytes not recovered. No historical projection file has been created; semantically equivalent reconstruction is NOT historical evidence.'},null,2));
