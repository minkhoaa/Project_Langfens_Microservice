import { readFileSync, writeFileSync } from 'node:fs';
import { resolve, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { evaluateExamArtifact } from '../.generation/reading/evaluator.ts';
import { evaluateGrammarArtifact } from '../.generation/grammar/evaluator.ts';

const __dirname = dirname(fileURLToPath(import.meta.url));
const faultCorpusPath = resolve(__dirname, '../.generation/reading/test/fixtures/fault-corpus.v1.json');
const rawFaultCorpus = JSON.parse(readFileSync(faultCorpusPath, 'utf-8'));
const baseReadingExam = rawFaultCorpus.cleanCases[0].artifact;

// Base Grammar Exam
const baseGrammarExam = {
  version: '2.0.0',
  domain: 'GRAMMAR',
  title: 'Syntactic Inversion and Complex Clausal Structures in Academic Discourse',
  targetCEFR: 'B2-C1',
  theme: 'Academic Writing & Rhetoric',
  instructions: 'Complete each of the following 10 academic grammar questions following the specific instructions provided.',
  itemCount: 10,
  items: [
    {
      id: 'q-1',
      type: 'MULTIPLE_CHOICE',
      rule: 'Inversion after negative adverbials (Seldom, Rarely)',
      prompt: 'Seldom ______ such profound shifts in atmospheric pressure recorded within a 24-hour cycle.',
      options: ['have', 'has', 'were', 'had been'],
      key: 'have',
      explanation: 'Negative fronting with "Seldom" triggers auxiliary-subject inversion with present perfect auxiliary "have".'
    },
    {
      id: 'q-2',
      type: 'MULTIPLE_CHOICE',
      rule: 'Inverted third conditional (Had + subject + past participle)',
      prompt: '______ the thermal insulation been installed earlier, the cryogenic loss would have been prevented.',
      options: ['Had', 'Were', 'Should', 'If'],
      key: 'Had',
      explanation: 'Inverted conditional replacing "If the thermal insulation had been" begins with auxiliary "Had".'
    },
    {
      id: 'q-3',
      type: 'MULTIPLE_CHOICE',
      rule: 'Cleft sentences for information focus (It-cleft)',
      prompt: 'It was the abrupt drop in salinity ______ triggered the collapse of the estuarine ecosystem.',
      options: ['that', 'which', 'what', 'where'],
      key: 'that',
      explanation: 'Standard it-cleft requires "that" to introduce the relative clause following the cleft focus.'
    },
    {
      id: 'q-4',
      type: 'MULTIPLE_CHOICE',
      rule: 'Passive voice with reporting verbs and perfect infinitive',
      prompt: 'The subterranean aquifer is reported ______ dried out during the mid-Holocene arid period.',
      options: ['to have', 'having', 'that it had', 'to be'],
      key: 'to have',
      explanation: 'Reporting verbs in personal passive take perfect infinitive "to have + past participle" for prior time reference.'
    },
    {
      id: 'q-5',
      type: 'SENTENCE_TRANSFORMATION',
      rule: 'Conditionals with inversion replacing if',
      prompt: 'If the treaty should fail to secure ratification, border tariffs will be reinstated immediately. (Rewrite beginning with "Should...")',
      key: 'Should the treaty fail to secure ratification',
      explanation: 'Formal inverted first conditional replaces "If...should" with "Should + subject + bare infinitive".'
    },
    {
      id: 'q-6',
      type: 'SENTENCE_TRANSFORMATION',
      rule: 'Negative inversion with Not only',
      prompt: 'The expedition mapped the coastline and discovered two uncharted archipelagos. (Rewrite beginning with "Not only...")',
      key: 'Not only did the expedition map the coastline, but it also discovered',
      explanation: 'Negative adverbial "Not only" triggers auxiliary inversion "did the expedition map".'
    },
    {
      id: 'q-7',
      type: 'ERROR_CORRECTION',
      rule: 'Mandative subjunctive verb form',
      prompt: 'The regulatory commission recommended that the chemical plant ceases its effluent discharge immediately.',
      key: 'cease',
      explanation: 'Mandative subjunctive in formal that-clauses requires bare infinitive "cease" regardless of singular subject.'
    },
    {
      id: 'q-8',
      type: 'ERROR_CORRECTION',
      rule: 'Participle clause subject alignment (dangling participle)',
      prompt: 'Having analysed the fossilised pollen, the climatic model was adjusted by the research team.',
      key: 'Having analysed the fossilised pollen, the research team adjusted the climatic model',
      explanation: 'Dangling participle resolved by making "the research team" the grammatical subject of the main clause.'
    },
    {
      id: 'q-9',
      type: 'GAP_FILL',
      rule: 'Prepositional relative clause with quantifier',
      prompt: 'The survey examined thirty distinct specimens, five ______ were found to contain microplastic polymers.',
      key: 'of which',
      explanation: 'Quantifier phrase "five of which" is the required relative connector referring back to non-human specimens.'
    },
    {
      id: 'q-10',
      type: 'GAP_FILL',
      rule: 'Mixed hypothetical conditional',
      prompt: 'Had the ancient canal system not been restored in 2018, modern irrigation ______ now be completely unviable.',
      key: 'would',
      explanation: 'Mixed conditional (past hypothetical condition with present result) requires "would now be".'
    }
  ]
};

const corpus = {
  version: '2.0.0',
  description: 'RQ2 Verifier Benchmark Corpus: 120 labeled cases (40 clean baseline cases, 80 targeted faulty cases) across Reading and Grammar domains.',
  summary: {
    totalCases: 120,
    cleanCases: 40,
    faultyCases: 80,
    domains: {
      reading: { clean: 20, faulty: 40 },
      grammar: { clean: 20, faulty: 40 }
    }
  },
  cases: []
};

function createCleanReadingVariant(idStr) {
  const clone = JSON.parse(JSON.stringify(baseReadingExam));
  const newExamId = `exam-clean-reading-${idStr}`;
  clone.id = newExamId;
  clone.title = `Clean Academic Reading Test Variant ${idStr}: Svalbard Ecosystems`;
  clone.slug = `ielts-reading-clean-variant-${idStr}`;
  if (Array.isArray(clone.sections)) {
    for (const sec of clone.sections) {
      sec.examId = newExamId;
    }
  }
  return clone;
}

// 1. Generate 20 Clean Reading Cases
for (let i = 1; i <= 20; i++) {
  const idStr = String(i).padStart(2, '0');
  const clone = createCleanReadingVariant(idStr);
  
  corpus.cases.push({
    id: `VERIF-CLEAN-READ-${idStr}`,
    domain: 'READING',
    category: 'clean',
    description: `Clean Reading examination artifact #${idStr} with valid 13 questions and verbatim grounding`,
    expectedVerdict: 'PASS',
    expectedFlaw: null,
    artifact: clone
  });
}

// 2. Generate 20 Clean Grammar Cases
for (let i = 1; i <= 20; i++) {
  const idStr = String(i).padStart(2, '0');
  const clone = JSON.parse(JSON.stringify(baseGrammarExam));
  clone.title = `Academic Grammar Proficiency Exam Variant ${idStr}`;
  
  corpus.cases.push({
    id: `VERIF-CLEAN-GRAM-${idStr}`,
    domain: 'GRAMMAR',
    category: 'clean',
    description: `Clean Grammar exercise artifact #${idStr} with valid 10 items, unique distractors, and justifications`,
    expectedVerdict: 'PASS',
    expectedFlaw: null,
    artifact: clone
  });
}

// 3. Generate 40 Faulty Reading Cases
const readingFaultConfigs = [
  // Choice collisions (6 cases)
  ...Array.from({ length: 6 }, (_, idx) => ({
    code: 'CHOICE_COLLISION_DUPLICATE_TEXT',
    desc: `Choice collision: duplicate option text in question group`,
    mutate: (exam) => {
      for (const sec of exam.sections) {
        for (const g of sec.questionGroups) {
          for (const q of g.questions) {
            if (Array.isArray(q.options) && q.options.length >= 2) {
              q.options[1].contentMd = q.options[0].contentMd;
              return;
            }
          }
        }
      }
    }
  })),
  // Word limit exceeded (6 cases)
  ...Array.from({ length: 6 }, (_, idx) => ({
    code: 'WORD_LIMIT_EXCEEDED',
    desc: `Completion answer exceeds word limit constraint (3 words when limit is 2)`,
    mutate: (exam) => {
      for (const sec of exam.sections) {
        for (const g of sec.questionGroups) {
          for (const q of g.questions) {
            if (q.blankAcceptTexts && typeof q.blankAcceptTexts === 'object') {
              const keys = Object.keys(q.blankAcceptTexts);
              if (keys.length > 0) {
                // Ensure word limit instruction is NO MORE THAN TWO WORDS
                g.instructionMd = 'Complete the notes below. Choose NO MORE THAN TWO WORDS from the passage for each answer.';
                // Alt exceeds 2 words
                q.blankAcceptTexts[keys[0]] = ['deep subterranean bedrock chambers'];
                return;
              }
            }
          }
        }
      }
    }
  })),
  // Ungrounded answer key (8 cases)
  ...Array.from({ length: 8 }, (_, idx) => ({
    code: 'COMPLETION_ANSWER_NOT_IN_PASSAGE',
    desc: `Answer key contains text not present anywhere in reading passage`,
    mutate: (exam) => {
      for (const sec of exam.sections) {
        for (const g of sec.questionGroups) {
          for (const q of g.questions) {
            if (q.blankAcceptTexts && typeof q.blankAcceptTexts === 'object') {
              const keys = Object.keys(q.blankAcceptTexts);
              if (keys.length > 0) {
                q.blankAcceptTexts[keys[0]] = ['synthetic polymer microplastics'];
                return;
              }
            }
          }
        }
      }
    }
  })),
  // Missing answer key / no correct choice (6 cases)
  ...Array.from({ length: 6 }, (_, idx) => ({
    code: 'CHOICE_NO_CORRECT_ANSWER',
    desc: `Question item has null, empty, or unselected correct answer`,
    mutate: (exam) => {
      for (const sec of exam.sections) {
        for (const g of sec.questionGroups) {
          for (const q of g.questions) {
            if (Array.isArray(q.options) && q.options.length > 0) {
              for (const opt of q.options) opt.isCorrect = false;
              return;
            }
          }
        }
      }
    }
  })),
  // Question count mismatch (8 cases)
  ...Array.from({ length: 8 }, (_, idx) => ({
    code: 'QUESTION_COUNT_MISMATCH',
    desc: `Artifact contains fewer or more than the required 13 questions`,
    mutate: (exam) => {
      if (idx % 2 === 0) {
        exam.sections[0].questionGroups[0].questions.pop(); // 12 questions
      } else {
        const dup = JSON.parse(JSON.stringify(exam.sections[0].questionGroups[0].questions[0]));
        dup.id = `q-extra-${idx}`;
        dup.idx = 99;
        exam.sections[0].questionGroups[0].questions.push(dup); // 14 questions
      }
    }
  })),
  // Short passage (6 cases)
  ...Array.from({ length: 6 }, (_, idx) => ({
    code: 'PASSAGE_TOO_SHORT',
    desc: `Passage word count is truncated far below 500 words minimum`,
    mutate: (exam) => {
      exam.sections[0].passageMd = 'The Svalbard Global Seed Vault is a deep freeze repository. It stores seeds in permafrost. Crop diversity is essential for future resilience.';
    }
  }))
];

readingFaultConfigs.forEach((cfg, idx) => {
  const idStr = String(idx + 1).padStart(2, '0');
  const clone = createCleanReadingVariant(`fault-${idStr}`);
  cfg.mutate(clone);

  corpus.cases.push({
    id: `VERIF-FAULT-READ-${idStr}`,
    domain: 'READING',
    category: 'faulty',
    description: `${cfg.desc} (Case #${idStr})`,
    expectedVerdict: 'FAIL',
    expectedFlaw: cfg.code,
    artifact: clone
  });
});

// 4. Generate 40 Faulty Grammar Cases
const grammarFaultConfigs = [
  // Choice collision (5 cases)
  ...Array.from({ length: 5 }, (_, idx) => ({
    code: 'CHOICE_COLLISION_DUPLICATE_TEXT',
    desc: `Multiple choice question has duplicate distractors`,
    mutate: (exam) => {
      exam.items[0].options = ['have', 'have', 'were', 'had been'];
    }
  })),
  // Key not in options (6 cases)
  ...Array.from({ length: 6 }, (_, idx) => ({
    code: 'KEY_NOT_IN_OPTIONS',
    desc: `Multiple choice key does not match any of the 4 options`,
    mutate: (exam) => {
      exam.items[1].key = 'NonExistentOptionKey';
    }
  })),
  // Missing key (5 cases)
  ...Array.from({ length: 5 }, (_, idx) => ({
    code: 'MISSING_KEY',
    desc: `Grammar item has empty answer key`,
    mutate: (exam) => {
      exam.items[4].key = '';
    }
  })),
  // Item count mismatch (8 cases)
  ...Array.from({ length: 8 }, (_, idx) => ({
    code: 'ITEM_COUNT_MISMATCH',
    desc: `Exercise has fewer or more than 10 required items`,
    mutate: (exam) => {
      if (idx % 2 === 0) {
        exam.items.pop(); // 9 items
      } else {
        const extra = JSON.parse(JSON.stringify(exam.items[0]));
        extra.id = `q-${11 + idx}`;
        exam.items.push(extra); // 11 items
      }
    }
  })),
  // Insufficient explanation (6 cases)
  ...Array.from({ length: 6 }, (_, idx) => ({
    code: 'INSUFFICIENT_EXPLANATION',
    desc: `Item explanation is empty or under 15 characters`,
    mutate: (exam) => {
      exam.items[2].explanation = 'Wrong answer.';
    }
  })),
  // Missing rule (4 cases)
  ...Array.from({ length: 4 }, (_, idx) => ({
    code: 'MISSING_RULE',
    desc: `Item grammar rule target is missing or too short`,
    mutate: (exam) => {
      exam.items[3].rule = '';
    }
  })),
  // Invalid options count (3 cases)
  ...Array.from({ length: 3 }, (_, idx) => ({
    code: 'INVALID_OPTIONS_COUNT',
    desc: `Multiple choice has 3 options instead of exactly 4`,
    mutate: (exam) => {
      exam.items[0].options = ['have', 'has', 'were'];
    }
  })),
  // Invalid item type (3 cases)
  ...Array.from({ length: 3 }, (_, idx) => ({
    code: 'INVALID_ITEM_TYPE',
    desc: `Item has unsupported question type`,
    mutate: (exam) => {
      exam.items[5].type = 'FREE_RESPONSE_ESSAY';
    }
  }))
];

grammarFaultConfigs.forEach((cfg, idx) => {
  const idStr = String(idx + 1).padStart(2, '0');
  const clone = JSON.parse(JSON.stringify(baseGrammarExam));
  cfg.mutate(clone);

  corpus.cases.push({
    id: `VERIF-FAULT-GRAM-${idStr}`,
    domain: 'GRAMMAR',
    category: 'faulty',
    description: `${cfg.desc} (Case #${idStr})`,
    expectedVerdict: 'FAIL',
    expectedFlaw: cfg.code,
    artifact: clone
  });
});

console.log(`Total generated cases: ${corpus.cases.length}`);
const targetPath = resolve(__dirname, '../.generation/verifier/test/fixtures/verifier-corpus-120.v1.json');
writeFileSync(targetPath, JSON.stringify(corpus, null, 2), 'utf-8');
console.log(`Saved 120-case verifier corpus to ${targetPath}`);

// Self-test / Verification of all 120 cases
let passedCases = 0;
let failedCases = 0;
let correctFlawMatches = 0;

for (const c of corpus.cases) {
  let result;
  if (c.domain === 'READING') {
    result = evaluateExamArtifact(c.artifact);
  } else {
    result = evaluateGrammarArtifact(c.artifact);
  }

  if (result.verdict === c.expectedVerdict) {
    passedCases++;
  } else {
    failedCases++;
    console.error(`Case ${c.id} failed verdict check! Expected ${c.expectedVerdict}, got ${result.verdict}`);
  }

  if (c.category === 'faulty') {
    const hasExpectedFlaw = result.flaws.some((f) => f.code === c.expectedFlaw);
    if (hasExpectedFlaw) {
      correctFlawMatches++;
    } else {
      console.error(`Case ${c.id} missing expected flaw '${c.expectedFlaw}'! Found:`, result.flaws.map(f => f.code));
    }
  }
}

console.log(`Validation results:`);
console.log(`- Total Verdict Matches: ${passedCases}/120 (${((passedCases / 120) * 100).toFixed(1)}%)`);
console.log(`- Faulty Flaw Exact Matches: ${correctFlawMatches}/80 (${((correctFlawMatches / 80) * 100).toFixed(1)}%)`);

if (passedCases === 120 && correctFlawMatches === 80) {
  console.log(`ALL 120 VERIFIER CASES VERIFIED WITH 100% PRECISION!`);
} else {
  process.exit(1);
}
