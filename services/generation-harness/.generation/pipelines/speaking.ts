export interface SpeakingCueCard {
  topic: string;
  bullets: string[];
  prepSeconds: number;
  speakSeconds: number;
}

export interface SpeakingGenerationInput {
  title: string;
  slug?: string;
  level?: string;
  theme: string;
  part1Questions: string[];
  part2CueCard: SpeakingCueCard;
  part3Questions: string[];
}

export function validateSpeakingPipeline(input: SpeakingGenerationInput): {
  status: 'PASS' | 'FAIL';
  diagnostics: string[];
} {
  const diagnostics: string[] = [];
  if (!input.title || input.title.trim().length < 5) {
    diagnostics.push('Speaking title must be at least 5 characters.');
  }
  if (!Array.isArray(input.part1Questions) || input.part1Questions.length < 4 || input.part1Questions.length > 6) {
    diagnostics.push('Part 1 requires 4–6 familiar interview questions.');
  }
  const cue = input.part2CueCard;
  if (!cue || !cue.topic?.trim() || !Array.isArray(cue.bullets) || cue.bullets.length < 3 || cue.bullets.length > 4) {
    diagnostics.push('Part 2 cue card requires a topic and 3–4 bullet prompts.');
  }
  if (cue && (cue.prepSeconds !== 60 || cue.speakSeconds !== 120)) {
    diagnostics.push('Part 2 timing must specify prepSeconds=60 and speakSeconds=120.');
  }
  if (!Array.isArray(input.part3Questions) || input.part3Questions.length < 4 || input.part3Questions.length > 6) {
    diagnostics.push('Part 3 requires 4–6 abstract discussion questions.');
  }
  return {
    status: diagnostics.length === 0 ? 'PASS' : 'FAIL',
    diagnostics,
  };
}

export function buildSpeakingImportPayload(input: SpeakingGenerationInput) {
  const slug = input.slug || input.title.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '');
  const validation = validateSpeakingPipeline(input);
  return {
    domain: 'speaking',
    importEndpoint: '/api/speaking/admin/exams/import',
    payload: {
      title: input.title,
      slug,
      level: input.level || 'B2_C1',
      theme: input.theme,
      part1Questions: input.part1Questions,
      part2CueCard: input.part2CueCard,
      part3Questions: input.part3Questions,
    },
    verification: {
      overallStatus: validation.status,
      diagnostics: validation.diagnostics,
    },
  };
}
