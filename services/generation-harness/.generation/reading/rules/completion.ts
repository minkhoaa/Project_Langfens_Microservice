import type { CanonicalContext, CanonicalRecord, Report, Status } from '../types.ts';
import { at,keysEqual } from '../support.ts';

const wordNumberMap: Record<string, number> = {
 one: 1, '1': 1,
 two: 2, '2': 2,
 three: 3, '3': 3,
 four: 4, '4': 4,
 five: 5, '5': 5,
 six: 6, '6': 6,
 seven: 7, '7': 7,
 eight: 8, '8': 8,
 nine: 9, '9': 9,
 ten: 10, '10': 10
};

export function countIeltsWords(s: string): number {
 if (typeof s !== 'string') return 0;
 return s.trim().split(/\s+/).filter(Boolean).length;
}

export function parseMaxWords(texts: string[]): { maxWords: number | null; ambiguous: boolean; countFound: number } {
 const limitPattern = /\b(?:\d+|one|two|three|four|five|six|seven|eight|nine|ten)\s+(?:words?|numbers?)\b/ig;
 const found = texts.flatMap(text => (typeof text === 'string' ? [...text.matchAll(limitPattern)].map(m => m[0].toLowerCase().replace(/\s+/g, ' ')) : []));
 const distinct = [...new Set(found)];
 if (distinct.length > 1) {
  return { maxWords: null, ambiguous: true, countFound: distinct.length };
 }
 if (distinct.length === 0) {
  return { maxWords: null, ambiguous: false, countFound: 0 };
 }
 const match = distinct[0].match(/\b(\d+|one|two|three|four|five|six|seven|eight|nine|ten)\s+words?\b/i);
 const maxWords = match ? (wordNumberMap[match[1].toLowerCase()] ?? null) : null;
 return { maxWords, ambiguous: false, countFound: 1 };
}

export function readBlankMarkers(promptMd: string): {ids: string[]; duplicateIds: string[]; malformed: boolean} {
 const ids=[...promptMd.matchAll(/\[([1-9][0-9]*)\]/g)].map(m=>m[1]);
 const seen=new Set(),duplicateIds=[];for(const id of ids){if(seen.has(id))duplicateIds.push(id);seen.add(id);}
 return {ids,duplicateIds,malformed:/_{2,}|\[\s+[0-9]+\s*\]|\[[0-9]+\s+\]|\[0[0-9]*\]|\[blank-q[^\]]*\]|\[[1-9][0-9]*\]\s*(?:to|[-–—])\s*\[[1-9][0-9]*\]/i.test(promptMd)};
}
export function runCompletionRule(id: string,c: CanonicalContext,r: Report,q: CanonicalRecord,path: string,instructionContext?: {texts: string[]; complete: boolean}): Status {
 const provenance=`${c.schema.$id}#/x-langfens/semanticRules/${id}`,start=r.mark();
 let shape: Status='PASS';
 if(id==='BLANKS'){
  const markers=readBlankMarkers(q.promptMd),keys=Object.keys(q.blankAcceptTexts);
  if(markers.duplicateIds.length)r.diagnostic('BLANK_MARKER_DUPLICATE',at(path,'promptMd'),'A blank marker occurs more than once.','Use one explicit marker per blank.',undefined,'FAIL',id);
  if(markers.malformed || !keysEqual(markers.ids,keys))r.diagnostic('BLANK_MARKER_KEY_MISMATCH',at(path,'promptMd'),'Explicit markers and accepted-text keys do not agree.','Author each [N] marker once; preserve independent blank IDs.',undefined,'FAIL',id);
  for(const k of new Set([...keys,...Object.keys(q.blankAcceptRegex??{})]))if(BigInt(k)>9223372036854775807n)r.diagnostic('BLANK_KEY_OVERFLOW',at(path,'blankAcceptTexts'),'A blank ID exceeds positive signed Int64.','Use a positive decimal identity within signed Int64.', '9223372036854775807','FAIL',id);
  for(const k of Object.keys(q.blankAcceptRegex??{}))if(!Object.hasOwn(q.blankAcceptTexts,k))r.diagnostic('REGEX_KEY_WITHOUT_TEXT',at(at(path,'blankAcceptRegex'),k),'Regex-bearing blank has no accepted text.','Supply accepted text for this exact blank ID.',undefined,'FAIL',id);
  const texts=[q.promptMd,...(instructionContext?.texts??[])];
  const { maxWords, ambiguous, countFound } = parseMaxWords(texts);
  if(ambiguous){r.pending('WORD_LIMIT_CONTEXT_AMBIGUOUS',path,'Supplied instructions contain conflicting recognizable answer limits; precedence is undefined.',id);}
  else if(countFound === 0){
   if(instructionContext?.complete)r.diagnostic('WORD_LIMIT_MISSING',at(path,'promptMd'),'No explicit word/number limit is recognizable in the complete supplied instruction context.','State an explicit answer word/number limit.',undefined,'FAIL',id);
   else r.pending('WORD_LIMIT_CONTEXT_UNAVAILABLE',path,'A containing instruction context was not supplied, so absence of a word/number limit cannot be established.',id);
  } else if (maxWords !== null && q.blankAcceptTexts) {
   for (const [blankId, list] of Object.entries(q.blankAcceptTexts)) {
    if (Array.isArray(list)) {
     for (const ans of list) {
      if (typeof ans === 'string') {
       const words = countIeltsWords(ans);
       if (words > maxWords) {
        r.diagnostic('WORD_LIMIT_EXCEEDED', at(at(path, 'blankAcceptTexts'), blankId), `Accepted answer "${ans}" (${words} words) exceeds the instruction word limit of ${maxWords} ${maxWords === 1 ? 'word' : 'words'}.`, 'Remove or shorten the accepted answer to conform to the word limit.', undefined, 'FAIL', id);
       }
      }
     }
    }
   }
  }
  r.pending('WORD_LIMIT_PROFILE_UNVERIFIED',path,'Accepted-answer word counting requires an independently tested counting convention.',id);

  if (q.blankAcceptTexts) {
   for (const [blankId, list] of Object.entries(q.blankAcceptTexts)) {
    if (!Array.isArray(list)) continue;
    const marker = `[${blankId}]`;
    const markerIdx = q.promptMd.indexOf(marker);
    if (markerIdx === -1) continue;
    const prefix = q.promptMd.slice(0, markerIdx);
    const suffix = q.promptMd.slice(markerIdx + marker.length);
    const preMatch = prefix.match(/\b([A-Za-z0-9]+)\b[^\w]*$/);
    const lastPreWord = preMatch ? preMatch[1].toLowerCase() : '';
    const postMatch = suffix.match(/^[^\w]*\b([A-Za-z0-9]+)\b/);
    const firstPostWord = postMatch ? postMatch[1].toLowerCase() : '';
    for (const alt of list) {
     if (typeof alt !== 'string') continue;
     const altWords = alt.trim().split(/\s+/).map(w => w.replace(/^[^\w]+|[^\w]+$/g, '').toLowerCase()).filter(Boolean);
     if (altWords.length === 0) continue;
     const firstAltWord = altWords[0];
     const lastAltWord = altWords[altWords.length - 1];
     if (firstPostWord && lastAltWord === firstPostWord) {
      r.diagnostic('COMPLETION_SYNTAX_DUPLICATE', at(at(path, 'blankAcceptTexts'), blankId), `Completion alternative "${alt}" duplicates adjacent prompt text ("${firstPostWord}"), creating ungrammatical repeated text.`, 'Adjust the prompt or alternative so boundary words are not duplicated.', undefined, 'FAIL', id);
     } else if (lastPreWord && firstAltWord === lastPreWord) {
      r.diagnostic('COMPLETION_SYNTAX_DUPLICATE', at(at(path, 'blankAcceptTexts'), blankId), `Completion alternative "${alt}" duplicates adjacent prompt text ("${lastPreWord}"), creating ungrammatical repeated text.`, 'Adjust the prompt or alternative so boundary words are not duplicated.', undefined, 'FAIL', id);
     }
    }
   }
  }
 }else if(id==='COMPLETION_LAYOUT'){
  const p=q.promptMd;
  const valid=q.type==='TABLE_COMPLETION'?/^\s*\|?.*\|.*\n\s*\|?\s*:?-{3,}/m.test(p):q.type==='NOTE_COMPLETION'?/^\s*[-*+]\s+.+\[[1-9][0-9]*\]/m.test(p):q.type==='FORM_COMPLETION'?/^[^\n:]+:\s*[^\n]*\[[1-9][0-9]*\]/m.test(p):true;
  if(!valid){shape='UNVERIFIED';r.pending('COMPLETION_LAYOUT_UNVERIFIED',at(path,'promptMd'),'This layout presentation cannot be established by the supported mechanical parser.',id,'Supply independent rendering evidence or use a recognizable public layout.');}
  r.pending('LAYOUT_RENDERING_UNVERIFIED',at(path,'promptMd'),'Renderer input reachability, Markdown behavior and coherent content require independent review.',id);
 }else if(id==='REGEX'){
  if(q.blankAcceptRegex || q.shortAnswerAcceptRegex)r.pending('DOTNET_REGEX_PARITY_UNVERIFIED',path,'Actual .NET regex syntax, anchoring and normalization have not been executed.',id);
  else r.check('REGEX.patterns','PASS',provenance,path);
  r.pending('DOTNET_NORMALIZATION_UNVERIFIED',path,'Actual .NET answer normalization has not been executed.',id);
 }else if(id==='SHORT_INPUT'){
  const texts=[q.promptMd,...(instructionContext?.texts??[])];
  const { maxWords, ambiguous, countFound } = parseMaxWords(texts);
  if(ambiguous){r.pending('WORD_LIMIT_CONTEXT_AMBIGUOUS',path,'Supplied instructions contain conflicting recognizable answer limits; precedence is undefined.',id);}
  else if(countFound === 0){
   if(instructionContext?.complete)r.diagnostic('WORD_LIMIT_MISSING',at(path,'promptMd'),'No explicit word/number limit is recognizable in the complete supplied instruction context.','State an explicit answer word/number limit.',undefined,'FAIL',id);
   else r.pending('WORD_LIMIT_CONTEXT_UNAVAILABLE',path,'A containing instruction context was not supplied, so absence of a word/number limit cannot be established.',id);
  } else if (maxWords !== null && Array.isArray(q.shortAnswerAcceptTexts)) {
   for (const ans of q.shortAnswerAcceptTexts) {
    if (typeof ans === 'string') {
     const words = countIeltsWords(ans);
     if (words > maxWords) {
      r.diagnostic('WORD_LIMIT_EXCEEDED', at(path, 'shortAnswerAcceptTexts'), `Accepted answer "${ans}" (${words} words) exceeds the instruction word limit of ${maxWords} ${maxWords === 1 ? 'word' : 'words'}.`, 'Remove or shorten the accepted answer to conform to the word limit.', undefined, 'FAIL', id);
     }
    }
   }
  }
  r.pending('SHORT_INPUT_UNREACHABLE',path,'One marker-free text input is required; actual renderer reachability is unverified.',id);
 }else if(id==='MEDIA'){
  r.pending('MEDIA_ASSET_UNVERIFIED',path,'Asset accessibility, authorization, content and consumer propagation are unverified.',id);
 }else{
  r.pending('LABEL_ALIGNMENT_UNVERIFIED',path,'Image callouts and answer-input alignment require image and consumer evidence.',id);
 }
 const status=r.statusSince(start);
 if(status==='FAIL'||status==='ERROR')shape=status;
 else if(id!=='COMPLETION_LAYOUT')shape=status;
 r.check(`${id}.shape`,shape,provenance,path);
 r.check(id,status,provenance,path);
 return shape;
}
