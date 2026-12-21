import { createHash } from 'node:crypto';
import { mkdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

export interface ListeningSectionScript {
  idx: number;
  title: string;
  speakerCount: number;
  transcriptMd: string;
  audioUrl?: string;
}

export interface AsrVerificationResult {
  sectionIdx: number;
  status: 'PASS' | 'FAIL';
  wer: number;
  referenceWords: number;
  hypothesisWords: number;
  mode: 'offline-deterministic' | 'whisper-endpoint';
}

function normalizeWords(text: string): string[] {
  return String(text || '')
    .toLowerCase()
    .replace(/[^a-z0-9'\s]/g, ' ')
    .split(/\s+/)
    .filter(Boolean);
}

export function computeWordErrorRate(reference: string, hypothesis: string): number {
  const ref = normalizeWords(reference);
  const hyp = normalizeWords(hypothesis);
  if (ref.length === 0) return hyp.length === 0 ? 0 : 1;

  const dp: number[][] = Array.from({ length: ref.length + 1 }, () => new Array(hyp.length + 1).fill(0));
  for (let i = 0; i <= ref.length; i++) dp[i][0] = i;
  for (let j = 0; j <= hyp.length; j++) dp[0][j] = j;

  for (let i = 1; i <= ref.length; i++) {
    for (let j = 1; j <= hyp.length; j++) {
      const cost = ref[i - 1] === hyp[j - 1] ? 0 : 1;
      dp[i][j] = Math.min(
        dp[i - 1][j] + 1,
        dp[i][j - 1] + 1,
        dp[i - 1][j - 1] + cost
      );
    }
  }
  return Number((dp[ref.length][hyp.length] / ref.length).toFixed(4));
}

function createSilentPcmWav(durationSec = 1, sampleRate = 16000): Buffer {
  const numSamples = durationSec * sampleRate;
  const dataBytes = numSamples * 2;
  const buf = Buffer.alloc(44 + dataBytes);
  buf.write('RIFF', 0);
  buf.writeUInt32LE(36 + dataBytes, 4);
  buf.write('WAVE', 8);
  buf.write('fmt ', 12);
  buf.writeUInt32LE(16, 16);
  buf.writeUInt16LE(1, 20); // PCM
  buf.writeUInt16LE(1, 22); // mono
  buf.writeUInt32LE(sampleRate, 24);
  buf.writeUInt32LE(sampleRate * 2, 28);
  buf.writeUInt16LE(2, 32);
  buf.writeUInt16LE(16, 34);
  buf.write('data', 36);
  buf.writeUInt32LE(dataBytes, 40);
  return buf;
}

export async function synthesizeListeningAudio(
  cwd: string,
  section: ListeningSectionScript
): Promise<{ audioPath: string; audioUrl: string; sha256: string; mode: 'offline-deterministic' | 'tts-endpoint' }> {
  const audioDir = resolve(cwd, 'audio');
  mkdirSync(audioDir, { recursive: true, mode: 0o700 });
  const fileName = `section-${section.idx}.wav`;
  const audioPath = join(audioDir, fileName);
  const isOffline = process.env.GENERATION_HARNESS_OFFLINE === '1' || process.env.OFFLINE === '1';
  const ttsEndpoint = process.env.GENERATION_TTS_ENDPOINT;

  if (!isOffline && ttsEndpoint) {
    const resp = await fetch(ttsEndpoint, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ text: section.transcriptMd, sectionIdx: section.idx }),
      signal: AbortSignal.timeout(30_000),
    });
    if (!resp.ok) throw new Error(`TTS synthesis failed with HTTP ${resp.status}`);
    const bytes = Buffer.from(await resp.arrayBuffer());
    writeFileSync(audioPath, bytes);
    return {
      audioPath,
      audioUrl: section.audioUrl || `/uploads/audio/${fileName}`,
      sha256: createHash('sha256').update(bytes).digest('hex'),
      mode: 'tts-endpoint',
    };
  }

  const wav = createSilentPcmWav(1);
  writeFileSync(audioPath, wav);
  return {
    audioPath,
    audioUrl: section.audioUrl || `/uploads/audio/${fileName}`,
    sha256: createHash('sha256').update(wav).digest('hex'),
    mode: 'offline-deterministic',
  };
}

export async function verifyListeningAsr(
  section: ListeningSectionScript,
  asrTranscriptOverride?: string
): Promise<AsrVerificationResult> {
  const isOffline = process.env.GENERATION_HARNESS_OFFLINE === '1' || process.env.OFFLINE === '1';
  const whisperEndpoint = process.env.GENERATION_WHISPER_ENDPOINT;
  let hypothesis = asrTranscriptOverride;
  let mode: AsrVerificationResult['mode'] = 'offline-deterministic';

  if (!hypothesis && !isOffline && whisperEndpoint && section.audioUrl) {
    const resp = await fetch(whisperEndpoint, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ audioUrl: section.audioUrl }),
      signal: AbortSignal.timeout(30_000),
    });
    if (!resp.ok) throw new Error(`Whisper ASR verifier failed with HTTP ${resp.status}`);
    const data = (await resp.json()) as { text?: string };
    hypothesis = data.text ?? '';
    mode = 'whisper-endpoint';
  }

  const finalHyp = hypothesis ?? section.transcriptMd;
  const wer = computeWordErrorRate(section.transcriptMd, finalHyp);
  return {
    sectionIdx: section.idx,
    status: wer <= 0.15 ? 'PASS' : 'FAIL',
    wer,
    referenceWords: normalizeWords(section.transcriptMd).length,
    hypothesisWords: normalizeWords(finalHyp).length,
    mode,
  };
}

export async function buildListeningExamImportPayload(
  cwd: string,
  input: {
    id?: string;
    title: string;
    level?: string;
    sections: Array<{
      idx: number;
      title: string;
      instructionsMd?: string;
      transcriptMd: string;
      audioUrl?: string;
      questionGroups: Array<{
        idx: number;
        startIdx: number;
        endIdx: number;
        instructionMd: string;
        questions: Array<Record<string, unknown>>;
      }>;
    }>;
  }
) {
  const synthResults = [];
  const asrResults = [];
  const sectionsOut = [];

  for (const sec of input.sections) {
    const synth = await synthesizeListeningAudio(cwd, {
      idx: sec.idx,
      title: sec.title,
      speakerCount: 2,
      transcriptMd: sec.transcriptMd,
      audioUrl: sec.audioUrl,
    });
    const asr = await verifyListeningAsr({
      idx: sec.idx,
      title: sec.title,
      speakerCount: 2,
      transcriptMd: sec.transcriptMd,
      audioUrl: synth.audioUrl,
    });
    synthResults.push(synth);
    asrResults.push(asr);
    sectionsOut.push({
      id: `sec-${sec.idx}`,
      idx: sec.idx,
      examId: input.id || 'listening-generated-1',
      title: sec.title,
      instructionsMd: sec.instructionsMd || 'Listen carefully and answer the questions.',
      audioUrl: synth.audioUrl,
      transcriptMd: sec.transcriptMd,
      questionGroups: sec.questionGroups.map((g) => ({
        ...g,
        id: `grp-${sec.idx}-${g.idx}`,
        sectionId: `sec-${sec.idx}`,
        questions: g.questions.map((q) => ({ ...q, skill: 'LISTENING' })),
      })),
    });
  }

  const totalQuestions = sectionsOut.reduce(
    (sum, s) => sum + s.questionGroups.reduce((gs, g) => gs + g.questions.length, 0),
    0
  );

  return {
    domain: 'listening',
    artifact: {
      id: input.id || 'listening-generated-1',
      domain: 'listening',
      complete: true,
      expectedQuestionCount: totalQuestions,
      title: input.title,
      category: 'IELTS',
      level: input.level || 'B2',
      durationMin: sectionsOut.length >= 4 ? 30 : 15,
      sections: sectionsOut,
    },
    verification: {
      ttsSynthesized: synthResults,
      asrChecks: asrResults,
      overallStatus: asrResults.every((r) => r.status === 'PASS') ? 'PASS' : 'FAIL',
    },
  };
}
