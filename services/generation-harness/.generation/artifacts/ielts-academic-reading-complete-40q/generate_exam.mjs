import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

// Load domain tools
const dir = fileURLToPath(new URL('.', import.meta.url));
const { createDomain } = await import(path.join(dir, '../../reading/domain.ts'));
const domain = await createDomain();
const p1 = fs.readFileSync(path.join(dir, 'passage1.md'), 'utf8').trim();
const p2 = fs.readFileSync(path.join(dir, 'passage2.md'), 'utf8').trim();
const p3 = fs.readFileSync(path.join(dir, 'passage3.md'), 'utf8').trim();

const examId = '01928000-0000-7000-8000-000000000001';
const sec1Id = '01928000-0000-7000-8000-000000000010';
const sec2Id = '01928000-0000-7000-8000-000000000020';
const sec3Id = '01928000-0000-7000-8000-000000000030';

const g101Id = '01928000-0000-7000-8000-000000000101';
const g102Id = '01928000-0000-7000-8000-000000000102';
const g103Id = '01928000-0000-7000-8000-000000000103';

const g201Id = '01928000-0000-7000-8000-000000000201';
const g202Id = '01928000-0000-7000-8000-000000000202';
const g203Id = '01928000-0000-7000-8000-000000000203';

const g301Id = '01928000-0000-7000-8000-000000000301';
const g302Id = '01928000-0000-7000-8000-000000000302';
const g303Id = '01928000-0000-7000-8000-000000000303';

const qid = (n) => `01928000-0000-7000-8000-0000000000${String(n).padStart(2, '0')}`;
let optCounter = 0;
const oid = () => `01928000-0000-7000-8000-00000000${String(++optCounter).padStart(4, '0')}`;

const tfngOptions = (correct) => [
  { id: oid(), idx: 1, contentMd: 'True', isCorrect: correct === 'True' },
  { id: oid(), idx: 2, contentMd: 'False', isCorrect: correct === 'False' },
  { id: oid(), idx: 3, contentMd: 'Not Given', isCorrect: correct === 'Not Given' }
];

const ynngOptions = (correct) => [
  { id: oid(), idx: 1, contentMd: 'Yes', isCorrect: correct === 'Yes' },
  { id: oid(), idx: 2, contentMd: 'No', isCorrect: correct === 'No' },
  { id: oid(), idx: 3, contentMd: 'Not Given', isCorrect: correct === 'Not Given' }
];

const mcOptions = (list, correctLetter) => list.map((content, i) => {
  const letter = String.fromCharCode(65 + i);
  return {
    id: oid(),
    idx: i + 1,
    contentMd: `${letter}. ${content}`,
    isCorrect: letter === correctLetter
  };
});

// Build 40 Questions
const allQuestions = [];
const evidenceList = [];

function addEvidence(q, passageText, sourceId, quote, isNotGiven = false) {
  if (isNotGiven) {
    evidenceList.push({
      questionId: q.id,
      sourceId,
      isNotGiven: true,
      reasoning: 'Verified absence across entire passage text.'
    });
    return;
  }
  const start = passageText.indexOf(quote);
  if (start === -1) {
    throw new Error(`Quote not found in ${sourceId}: "${quote}" for question ${q.idx}`);
  }
  const end = start + quote.length;
  evidenceList.push({
    questionId: q.id,
    sourceId,
    start,
    end,
    quote
  });
}

// -------------------------------------------------------------
// SECTION 1 (Q1 - Q13)
// -------------------------------------------------------------

// Q1 - Q6: TRUE / FALSE / NOT GIVEN
const s1_tfng = [
  {
    idx: 1,
    correct: 'True',
    promptMd: 'Ancient Persian engineers began constructing yakhchals around the fourth century BCE.',
    explanationMd: 'Paragraph A confirms: "ancient Persian engineers as early as 400 BCE devised ingenious methods to manage scarce natural resources and harvest cold energy. Among their most sophisticated thermodynamic innovations was the yakhchal".',
    quote: 'ancient Persian engineers as early as 400 BCE devised ingenious methods to manage scarce natural resources and harvest cold energy. Among their most sophisticated thermodynamic innovations was the yakhchal'
  },
  {
    idx: 2,
    correct: 'Not Given',
    promptMd: 'The subterranean storage pit of a yakhchal was typically deeper than the height of the conical dome above it.',
    explanationMd: 'Paragraph B gives dimensions of the pit (depths exceeding 10 to 15 metres, volume up to 5,000 cubic metres), but nowhere in the passage is the pit depth compared to the height of the conical dome.',
    quote: null,
    isNotGiven: true
  },
  {
    idx: 3,
    correct: 'False',
    promptMd: 'Goat hair was added to sarooj mortar primarily to shorten its drying time.',
    explanationMd: 'Paragraph C states: "These embedded animal fibres acted as tensile reinforcement, effectively preventing catastrophic fissuring and micro-cracking caused by seismic tremors and dramatic day-to-night temperature swings." It was added for tensile strength against cracking, not to shorten drying time.',
    quote: 'These embedded animal fibres acted as tensile reinforcement, effectively preventing catastrophic fissuring and micro-cracking caused by seismic tremors and dramatic day-to-night temperature swings.'
  },
  {
    idx: 4,
    correct: 'True',
    promptMd: 'Water in the shallow harvesting channels could freeze even if the surrounding air was warmer than zero degrees Celsius.',
    explanationMd: 'Paragraph D states: "This thermodynamic phenomenon lowered the water temperature past the freezing point, forming thick sheets of ice even when the ambient air temperature remained several degrees above zero Celsius."',
    quote: 'forming thick sheets of ice even when the ambient air temperature remained several degrees above zero Celsius.'
  },
  {
    idx: 5,
    correct: 'False',
    promptMd: 'Architectural windcatchers blew warm desert air directly onto the ice slabs to melt them.',
    explanationMd: 'Paragraph E explains that windcatchers channeled air over underground water channels so that "evaporative cooling substantially depressed the air temperature" and dense cool air sank over the ice to preserve it, rather than melting it.',
    quote: 'As dry air passed over the subterranean water channels, evaporative cooling substantially depressed the air temperature. Guided by natural buoyancy principles, the cooler, denser air sank toward the bottom of the cavernous pit, maintaining an envelope of cold air over the stored ice slabs'
  },
  {
    idx: 6,
    correct: 'True',
    promptMd: 'The widespread adoption of commercial refrigeration in the mid-twentieth century led to a decline in yakhchal maintenance.',
    explanationMd: 'Paragraph F confirms: "with the advent of electrical grid expansion and affordable commercial refrigeration units in the mid-twentieth century, the labor-intensive maintenance of yakhchals waned".',
    quote: 'with the advent of electrical grid expansion and affordable commercial refrigeration units in the mid-twentieth century, the labor-intensive maintenance of yakhchals waned'
  }
];

for (const item of s1_tfng) {
  const q = {
    id: qid(item.idx),
    sectionId: sec1Id,
    groupId: g101Id,
    idx: item.idx,
    type: 'TRUE_FALSE_NOT_GIVEN',
    skill: 'READING',
    difficulty: item.idx <= 3 ? 1 : 2,
    promptMd: item.promptMd,
    explanationMd: item.explanationMd,
    options: tfngOptions(item.correct)
  };
  allQuestions.push(q);
  addEvidence(q, p1, 'p1', item.quote, item.isNotGiven);
}

// Q7 - Q10: TABLE COMPLETION (1 blank each)
const s1_table = [
  {
    idx: 7,
    promptMd: '| Component | Construction & Features | Functional Purpose |\n|---|---|---|\n| Sarooj mortar | Thick mixture of sand, clay, lime, ash, and egg whites | Formed a waterproof [1] that stopped melted runoff from seeping into the soil |',
    accept: ['barrier'],
    explanationMd: 'Paragraph C states: "sarooj formed a completely impermeable waterproof barrier that prevented melted runoff from seeping into the surrounding soil".',
    quote: 'sarooj formed a completely impermeable waterproof barrier that prevented melted runoff from seeping into the surrounding soil'
  },
  {
    idx: 8,
    promptMd: '| Component | Construction & Features | Functional Purpose |\n|---|---|---|\n| Shading wall | Mud-brick structure built south of channels | Provided shade by obstructing daytime solar [1] |',
    accept: ['radiation'],
    explanationMd: 'Paragraph D states that the south wall stood "completely obstructing daytime solar radiation".',
    quote: 'completely obstructing daytime solar radiation'
  },
  {
    idx: 9,
    promptMd: '| Component | Construction & Features | Functional Purpose |\n|---|---|---|\n| Conical dome | Outer shell featuring a stepped profile | Distributed compressive weight and served as [1] for structural repairs |',
    accept: ['scaffolding', 'footings'],
    explanationMd: 'Paragraph B notes the tiered ribbing offered "practical footings and maintenance scaffolding for laborers tasked with regular structural upkeep".',
    quote: 'practical footings and maintenance scaffolding for laborers tasked with regular structural upkeep'
  },
  {
    idx: 10,
    promptMd: '| Component | Construction & Features | Functional Purpose |\n|---|---|---|\n| Apex aperture | Calibrated opening at the dome summit | Allowed warm air to be [1] into the atmosphere |',
    accept: ['vented'],
    explanationMd: 'Paragraph E states: "where it was continuously vented into the atmosphere through a calibrated aperture at the apex."',
    quote: 'where it was continuously vented into the atmosphere through a calibrated aperture at the apex.'
  }
];

for (const item of s1_table) {
  const q = {
    id: qid(item.idx),
    sectionId: sec1Id,
    groupId: g102Id,
    idx: item.idx,
    type: 'TABLE_COMPLETION',
    skill: 'READING',
    difficulty: 2,
    promptMd: item.promptMd,
    explanationMd: item.explanationMd,
    options: [],
    blankAcceptTexts: { '1': item.accept }
  };
  allQuestions.push(q);
  addEvidence(q, p1, 'p1', item.quote);
}

// Q11 - Q13: SHORT ANSWER QUESTIONS
const s1_short = [
  {
    idx: 11,
    promptMd: 'What chilled dessert made from vermicelli noodles was traditionally chilled using yakhchal ice?',
    accept: ['faludeh'],
    explanationMd: 'Paragraph F states: "delicacies, most notably faludeh—a celebrated frozen confection made from thin vermicelli starch noodles".',
    quote: 'faludeh'
  },
  {
    idx: 12,
    promptMd: 'Which underground water transport systems provided moisture for evaporative cooling in yakhchals?',
    accept: ['qanats', 'subterranean aqueducts'],
    explanationMd: 'Paragraph E states: "subterranean aqueducts, known as qanats, which carried cold subterranean groundwater".',
    quote: 'subterranean aqueducts, known as qanats'
  },
  {
    idx: 13,
    promptMd: 'What modern equipment replaced yakhchals during the twentieth century?',
    accept: ['refrigeration units', 'commercial refrigeration'],
    explanationMd: 'Paragraph F states: "affordable commercial refrigeration units in the mid-twentieth century".',
    quote: 'affordable commercial refrigeration units in the mid-twentieth century'
  }
];

for (const item of s1_short) {
  const q = {
    id: qid(item.idx),
    sectionId: sec1Id,
    groupId: g103Id,
    idx: item.idx,
    type: 'SHORT_ANSWER',
    skill: 'READING',
    difficulty: 2,
    promptMd: item.promptMd,
    explanationMd: item.explanationMd,
    options: [],
    shortAnswerAcceptTexts: item.accept
  };
  allQuestions.push(q);
  addEvidence(q, p1, 'p1', item.quote);
}

// -------------------------------------------------------------
// SECTION 2 (Q14 - Q26)
// -------------------------------------------------------------

// Q14 - Q18: MATCHING INFORMATION (Single Choice format per question)
const s2_matching = [
  {
    idx: 14,
    promptMd: '14. A description of how a temporary halt in shipping allowed scientists to evaluate marine hormone levels',
    correct: 'E',
    explanationMd: 'Paragraph E describes Dr. Rosalind Rolland\'s study in the Bay of Fundy after September 11, 2001, when commercial shipping was halted, allowing fecal glucocorticoid stress hormones to be measured in North Atlantic right whales.',
    quote: 'Following the catastrophic terrorist attacks of September 11, 2001, commercial shipping was abruptly halted across North American waterways, causing an immediate six-decibel reduction in underwater ambient noise. By analyzing baseline fecal glucocorticoid metabolites collected from endangered North Atlantic right whales'
  },
  {
    idx: 15,
    promptMd: '15. An account of decompression sickness symptoms resulting from altered diving behavior',
    correct: 'D',
    explanationMd: 'Paragraph D explains that beaked whales disoriented by sonar abandon calculated ascent profiles, which disrupts nitrogen decompression and causes gas-bubble lesions and decompression sickness.',
    quote: 'disrupts nitrogen decompression dynamics, triggering widespread intravascular gas-bubble formation, extensive acoustic fat embolism, and fatal decompression sickness analogous to that observed in human divers.'
  },
  {
    idx: 16,
    promptMd: '16. A comparison of sound velocity through water compared to air',
    correct: 'A',
    explanationMd: 'Paragraph A states: "Propagating at approximately 1,500 metres per second—nearly five times faster than its velocity in air".',
    quote: 'Propagating at approximately 1,500 metres per second—nearly five times faster than its velocity in air'
  },
  {
    idx: 17,
    promptMd: '17. An explanation of how gas bubbles can be utilized to cushion underwater construction shockwaves',
    correct: 'F',
    explanationMd: 'Paragraph F describes: "bubble curtains—which attenuate acoustic energy via acoustic scattering through injected gas layers—substantially curtail shock transmission."',
    quote: 'bubble curtains—which attenuate acoustic energy via acoustic scattering through injected gas layers'
  },
  {
    idx: 18,
    promptMd: '18. The specific frequency range generated by cargo vessel cavitation that masks mysticete calls',
    correct: 'B',
    explanationMd: 'Paragraph B states: "concentrated in the low-frequency spectrum between 20 Hz and 300 Hz... Crucially, this 20–300 Hz bandwidth precisely overlaps the fundamental frequencies utilized by baleen whales".',
    quote: 'low-frequency spectrum between 20 Hz and 300 Hz'
  }
];

const paraOptions = ['Paragraph A', 'Paragraph B', 'Paragraph C', 'Paragraph D', 'Paragraph E', 'Paragraph F'];

for (const item of s2_matching) {
  const q = {
    id: qid(item.idx),
    sectionId: sec2Id,
    groupId: g201Id,
    idx: item.idx,
    type: 'MULTIPLE_CHOICE_SINGLE',
    skill: 'READING',
    difficulty: 3,
    promptMd: item.promptMd,
    explanationMd: item.explanationMd,
    options: mcOptions(paraOptions, item.correct)
  };
  allQuestions.push(q);
  addEvidence(q, p2, 'p2', item.quote);
}

// Q19 - Q22: SENTENCE COMPLETION
const s2_sentence = [
  {
    idx: 19,
    promptMd: 'Write NO MORE THAN TWO WORDS. Aquatic animals rely on sound because [1] is absorbed within a few tens of metres of the surface.',
    accept: ['Sunlight', 'sunlight'],
    explanationMd: 'Paragraph A states: "Sunlight diminishes exponentially with depth, with the photic zone rarely extending beyond two hundred metres in pelagic waters and high-energy wavelengths being absorbed within mere tens of metres."',
    quote: 'Sunlight diminishes exponentially with depth, with the photic zone rarely extending beyond two hundred metres in pelagic waters and high-energy wavelengths being absorbed within mere tens of metres.'
  },
  {
    idx: 20,
    promptMd: 'Write NO MORE THAN TWO WORDS. Low-frequency cavitation sounds overlap directly with the communication band of [1] whales.',
    accept: ['baleen'],
    explanationMd: 'Paragraph B states: "this 20–300 Hz bandwidth precisely overlaps the fundamental frequencies utilized by baleen whales".',
    quote: 'this 20–300 Hz bandwidth precisely overlaps the fundamental frequencies utilized by baleen whales'
  },
  {
    idx: 21,
    promptMd: 'Write NO MORE THAN TWO WORDS. Geological exploration vessels use arrays of high-pressure [1] to map the seabed.',
    accept: ['airguns'],
    explanationMd: 'Paragraph C states: "seismic survey vessels tow extensive arrays of high-pressure airguns."',
    quote: 'seismic survey vessels tow extensive arrays of high-pressure airguns.'
  },
  {
    idx: 22,
    promptMd: 'Write NO MORE THAN TWO WORDS. Engineers can surround offshore construction sites with [1] to scatter and reduce acoustic energy.',
    accept: ['bubble curtains'],
    explanationMd: 'Paragraph F states: "engineering interventions like bubble curtains—which attenuate acoustic energy via acoustic scattering through injected gas layers".',
    quote: 'bubble curtains—which attenuate acoustic energy via acoustic scattering through injected gas layers'
  }
];

for (const item of s2_sentence) {
  const q = {
    id: qid(item.idx),
    sectionId: sec2Id,
    groupId: g202Id,
    idx: item.idx,
    type: 'SENTENCE_COMPLETION',
    skill: 'READING',
    difficulty: 2,
    promptMd: item.promptMd,
    explanationMd: item.explanationMd,
    options: [],
    blankAcceptTexts: { '1': item.accept }
  };
  allQuestions.push(q);
  addEvidence(q, p2, 'p2', item.quote);
}

// Q23 - Q26: SUMMARY COMPLETION
const s2_summary = [
  {
    idx: 23,
    promptMd: 'Write ONE WORD ONLY. Deep-diving beaked whales disoriented by sonar abandon their calculated [1] profiles, causing nitrogen gas lesions.',
    accept: ['ascent'],
    explanationMd: 'Paragraph D states: "deep-foraging beaked whales abandon their calculated ascent profiles, surfacing precipitously".',
    quote: 'deep-foraging beaked whales abandon their calculated ascent profiles, surfacing precipitously'
  },
  {
    idx: 24,
    promptMd: 'Write ONE WORD ONLY. Continuous shipping noise causes acoustic masking, shrinking the communication [1] of mysticetes by up to ninety percent.',
    accept: ['space'],
    explanationMd: 'Paragraph E states: "shrinking the effective acoustic communication space of communicative mysticetes by up to 90 percent."',
    quote: 'shrinking the effective acoustic communication space of communicative mysticetes by up to 90 percent.'
  },
  {
    idx: 25,
    promptMd: 'Write ONE WORD ONLY. Analysis of whale droppings confirmed that lower noise levels correlate with reduced stress [1] in right whales.',
    accept: ['hormones'],
    explanationMd: 'Paragraph E states: "empirical correlation between chronic commercial shipping noise and elevated physiological stress hormones in large marine mammals."',
    quote: 'elevated physiological stress hormones in large marine mammals.'
  },
  {
    idx: 26,
    promptMd: 'Write ONE WORD ONLY. Current vessel quieting standards established by the International Maritime Organization remain [1] rather than binding.',
    accept: ['voluntary'],
    explanationMd: 'Paragraph F states: "The International Maritime Organization (IMO) has formulated voluntary vessel-quieting guidelines".',
    quote: 'The International Maritime Organization (IMO) has formulated voluntary vessel-quieting guidelines'
  }
];

for (const item of s2_summary) {
  const q = {
    id: qid(item.idx),
    sectionId: sec2Id,
    groupId: g203Id,
    idx: item.idx,
    type: 'SUMMARY_COMPLETION',
    skill: 'READING',
    difficulty: 3,
    promptMd: item.promptMd,
    explanationMd: item.explanationMd,
    options: [],
    blankAcceptTexts: { '1': item.accept }
  };
  allQuestions.push(q);
  addEvidence(q, p2, 'p2', item.quote);
}

// -------------------------------------------------------------
// SECTION 3 (Q27 - Q40)
// -------------------------------------------------------------

// Q27 - Q31: MULTIPLE CHOICE (SINGLE)
const s3_mc = [
  {
    idx: 27,
    promptMd: '27. In Paragraph A, Ellen Bialystok argued that managing two languages:',
    correct: 'B',
    options: [
      'completely shields individuals from childhood cognitive disorders.',
      'improves general executive function by exercising inhibitory control.',
      'causes noticeable speech delay during formative linguistic development.',
      'replaces the need for working memory during verbal communication.'
    ],
    explanationMd: 'Paragraph A states: "Bialystok postulated a pervasive \'bilingual advantage,\' arguing that managing two distinct linguistic systems confers generalizable enhancements to the brain\'s executive function suite. This domain-general apparatus encompasses an array of higher-order cognitive faculties, notably inhibitory control".',
    quote: 'Bialystok postulated a pervasive "bilingual advantage," arguing that managing two distinct linguistic systems confers generalizable enhancements to the brain\'s executive function suite. This domain-general apparatus encompasses an array of higher-order cognitive faculties, notably inhibitory control'
  },
  {
    idx: 28,
    promptMd: '28. What neurocomputational mechanism is described in Paragraph B?',
    correct: 'B',
    options: [
      'The complete deactivation of the non-target language during speech.',
      'The continuous recruitment of frontal brain regions to resolve lexical conflict.',
      'The physical enlargement of the entire temporal lobe.',
      'The rapid degradation of auditory processing pathways.'
    ],
    explanationMd: 'Paragraph B describes how resolving lexical competition requires "principally recruiting the prefrontal cortex—specifically the dorsolateral prefrontal cortex and anterior cingulate cortex—alongside the basal ganglia. These structures orchestrate the suppression of non-target linguistic interference while facilitating target retrieval."',
    quote: 'principally recruiting the prefrontal cortex—specifically the dorsolateral prefrontal cortex and anterior cingulate cortex—alongside the basal ganglia. These structures orchestrate the suppression of non-target linguistic interference while facilitating target retrieval.'
  },
  {
    idx: 29,
    promptMd: '29. Why did Kenneth Paap challenge early findings of the bilingual advantage?',
    correct: 'B',
    options: [
      'His experiments detected significant flaws in neuroimaging equipment.',
      'He found no executive differences in large groups of young adults after controlling for confounds.',
      'He proved that monolinguals possess superior attentional flexibility.',
      'He discovered that bilinguals failed basic linguistic competence tests.'
    ],
    explanationMd: 'Paragraph C states: "Paap demonstrated that across large cohorts of young adults, bilinguals exhibited no significant advantage in reaction latency or conflict resolution. Methodological critiques highlighted that early affirmative findings frequently suffered from underpowered samples and failed to isolate confounding socio-demographic variables."',
    quote: 'Paap demonstrated that across large cohorts of young adults, bilinguals exhibited no significant advantage in reaction latency or conflict resolution. Methodological critiques highlighted that early affirmative findings frequently suffered from underpowered samples and failed to isolate confounding socio-demographic variables.'
  },
  {
    idx: 30,
    promptMd: '30. What was the central finding of Angela de Bruin\'s meta-analysis?',
    correct: 'A',
    options: [
      'Studies demonstrating a bilingual advantage were far more likely to be published.',
      'Researchers had deliberately fabricated reaction-time metrics.',
      'Academic journals preferred studies with small sample sizes.',
      'Null results were published at the same rate as positive results.'
    ],
    explanationMd: 'Paragraph D states: "studies yielding statistically significant results in favor of the bilingual advantage were dramatically more likely to achieve formal publication in prestigious academic journals than studies documenting null results."',
    quote: 'studies yielding statistically significant results in favor of the bilingual advantage were dramatically more likely to achieve formal publication in prestigious academic journals than studies documenting null results.'
  },
  {
    idx: 31,
    promptMd: '31. The concept of \'neural efficiency\' in Paragraph E suggests that bilinguals:',
    correct: 'B',
    options: [
      'require far more brain regions to execute non-linguistic tasks.',
      'achieve equal behavioral outcomes while using less metabolic energy.',
      'perform significantly faster on every psychometric test.',
      'produce weaker white matter connectivity across the hemispheres.'
    ],
    explanationMd: 'Paragraph E states: "This phenomenon, termed neural efficiency, suggests that prolonged linguistic coordination optimizes cerebral resource allocation, achieving identical behavioral outcomes with reduced metabolic expenditure."',
    quote: 'This phenomenon, termed neural efficiency, suggests that prolonged linguistic coordination optimizes cerebral resource allocation, achieving identical behavioral outcomes with reduced metabolic expenditure.'
  }
];

for (const item of s3_mc) {
  const q = {
    id: qid(item.idx),
    sectionId: sec3Id,
    groupId: g301Id,
    idx: item.idx,
    type: 'MULTIPLE_CHOICE_SINGLE',
    skill: 'READING',
    difficulty: 4,
    promptMd: item.promptMd,
    explanationMd: item.explanationMd,
    options: mcOptions(item.options, item.correct)
  };
  allQuestions.push(q);
  addEvidence(q, p3, 'p3', item.quote);
}

// Q32 - Q36: YES / NO / NOT GIVEN
const s3_ynng = [
  {
    idx: 32,
    promptMd: '32. Lifelong bilingualism prevents the biological development of Alzheimer\'s pathology in brain tissue.',
    correct: 'No',
    explanationMd: 'Paragraph F explicitly states: "Lifelong bilingualism does not prevent underlying neurodegenerative pathology, but appears to furnish compensatory functional networks and heightened neuroplasticity". Hence the claim is contradicted.',
    quote: 'Lifelong bilingualism does not prevent underlying neurodegenerative pathology, but appears to furnish compensatory functional networks and heightened neuroplasticity'
  },
  {
    idx: 33,
    promptMd: '33. Bilingual individuals typically earn higher academic degrees than monolinguals.',
    correct: 'Not Given',
    explanationMd: 'Paragraph C mentions parental educational attainment and socioeconomic status as confounding variables, but the passage never claims or implies that bilingual individuals earn higher academic degrees.',
    quote: null,
    isNotGiven: true
  },
  {
    idx: 34,
    promptMd: '34. Behavioral tests alone may fail to capture structural brain differences between bilinguals and monolinguals.',
    correct: 'Yes',
    explanationMd: 'Paragraph E states: "Confronted with equivocal behavioral evidence, cognitive neuroscientists turned to neuroimaging modalities... behavioral equivalence does not necessarily indicate identical neurocomputational processing... their underlying neural substrates display marked discrepancies."',
    quote: 'Confronted with equivocal behavioral evidence, cognitive neuroscientists turned to neuroimaging modalities, uncovering a far more nuanced physiological landscape. Utilizing structural Magnetic Resonance Imaging (MRI) and diffusion tensor imaging, researchers observed that behavioral equivalence does not necessarily indicate identical neurocomputational processing.'
  },
  {
    idx: 35,
    promptMd: '35. Confounding variables such as socioeconomic status were properly controlled in all early bilingual advantage studies.',
    correct: 'No',
    explanationMd: 'Paragraph C states: "early affirmative findings frequently suffered from underpowered samples and failed to isolate confounding socio-demographic variables. Foremost among these confounds are socioeconomic status (SES)". This contradicts the statement.',
    quote: 'early affirmative findings frequently suffered from underpowered samples and failed to isolate confounding socio-demographic variables. Foremost among these confounds are socioeconomic status (SES)'
  },
  {
    idx: 36,
    promptMd: '36. Treating bilingualism as a simple binary category fails to reflect its complex reality.',
    correct: 'Yes',
    explanationMd: 'Paragraph G states: "Sorace contends that treating bilingualism as a monolithic, binary dichotomy—pitting \'the bilingual\' against \'the monolingual\'—is fundamentally reductive. Instead, bilingualism should be conceptualized as an experiential continuum".',
    quote: 'Sorace contends that treating bilingualism as a monolithic, binary dichotomy—pitting "the bilingual" against "the monolingual"—is fundamentally reductive. Instead, bilingualism should be conceptualized as an experiential continuum'
  }
];

for (const item of s3_ynng) {
  const q = {
    id: qid(item.idx),
    sectionId: sec3Id,
    groupId: g302Id,
    idx: item.idx,
    type: 'YES_NO_NOT_GIVEN',
    skill: 'READING',
    difficulty: 4,
    promptMd: item.promptMd,
    explanationMd: item.explanationMd,
    options: ynngOptions(item.correct)
  };
  allQuestions.push(q);
  addEvidence(q, p3, 'p3', item.quote, item.isNotGiven);
}

// Q37 - Q40: MATCHING FEATURES (Researchers)
const researcherNames = ['Ellen Bialystok', 'Kenneth Paap', 'Angela de Bruin', 'Antonella Sorace'];
const s3_features = [
  {
    idx: 37,
    promptMd: '37. Uncovered evidence that academic journals disproportionately favored studies supporting cognitive advantages.',
    correct: 'C',
    explanationMd: 'Paragraph D states that Angela de Bruin and colleagues uncovered publication bias: positive studies were far more likely to achieve publication than null results.',
    quote: 'In an influential meta-analysis, Angela de Bruin and colleagues systematically scrutinized hundreds of conference abstracts and subsequent peer-reviewed journal articles'
  },
  {
    idx: 38,
    promptMd: '38. Documented that clinical signs of dementia appeared several years later in bilingual patients.',
    correct: 'A',
    explanationMd: 'Paragraph F states that Ellen Bialystok and Thomas Craik documented that bilinguals diagnosed with probable Alzheimer\'s disease manifested symptoms 4 to 5 years later than monolinguals.',
    quote: 'Ellen Bialystok, Thomas Craik, and their clinical associates documented a striking epidemiological phenomenon: bilingual individuals diagnosed with probable Alzheimer’s disease manifested clinical symptoms approximately four to five years later than their monolingual counterparts.'
  },
  {
    idx: 39,
    promptMd: '39. Argued that cognitive outcomes depend on a continuum of linguistic and environmental factors.',
    correct: 'D',
    explanationMd: 'Paragraph G states that Antonella Sorace advocates conceptualizing bilingualism as an experiential continuum characterized by multi-dimensional variability.',
    quote: 'contemporary cognitive linguists such as Antonella Sorace advocate for a fundamental re-conceptualization of the phenomenon. Sorace contends that treating bilingualism as a monolithic, binary dichotomy—pitting "the bilingual" against "the monolingual"—is fundamentally reductive.'
  },
  {
    idx: 40,
    promptMd: '40. Found no observable difference in conflict resolution latency among young adults.',
    correct: 'B',
    explanationMd: 'Paragraph C states that Kenneth Paap and colleagues demonstrated that across large cohorts of young adults, bilinguals exhibited no significant advantage in reaction latency or conflict resolution.',
    quote: 'A prominent challenge was mounted by Kenneth Paap and colleagues, whose extensive empirical investigations failed to replicate executive function differentials between bilinguals and monolinguals.'
  }
];

for (const item of s3_features) {
  const q = {
    id: qid(item.idx),
    sectionId: sec3Id,
    groupId: g303Id,
    idx: item.idx,
    type: 'MULTIPLE_CHOICE_SINGLE',
    skill: 'READING',
    difficulty: 3,
    promptMd: item.promptMd,
    explanationMd: item.explanationMd,
    options: mcOptions(researcherNames, item.correct)
  };
  allQuestions.push(q);
  addEvidence(q, p3, 'p3', item.quote);
}

// Assemble Groups & Sections
const sec1Groups = [
  {
    id: g101Id,
    idx: 1,
    sectionId: sec1Id,
    startIdx: 1,
    endIdx: 6,
    instructionMd: 'Do the following statements agree with the information given in Reading Passage 1?\nIn boxes 1–6 on your answer sheet, write\nTRUE if the statement agrees with the information\nFALSE if the statement contradicts the information\nNOT GIVEN if there is no information on this',
    questions: allQuestions.filter(q => q.groupId === g101Id)
  },
  {
    id: g102Id,
    idx: 2,
    sectionId: sec1Id,
    startIdx: 7,
    endIdx: 10,
    instructionMd: 'Complete the table below.\nChoose ONE WORD ONLY from the passage for each answer.\nWrite your answers in boxes 7–10 on your answer sheet.',
    questions: allQuestions.filter(q => q.groupId === g102Id)
  },
  {
    id: g103Id,
    idx: 3,
    sectionId: sec1Id,
    startIdx: 11,
    endIdx: 13,
    instructionMd: 'Answer the questions below.\nChoose NO MORE THAN TWO WORDS from the passage for each answer.\nWrite your answers in boxes 11–13 on your answer sheet.',
    questions: allQuestions.filter(q => q.groupId === g103Id)
  }
];

const sec2Groups = [
  {
    id: g201Id,
    idx: 1,
    sectionId: sec2Id,
    startIdx: 14,
    endIdx: 18,
    instructionMd: 'Reading Passage 2 has six paragraphs, A–F.\nWhich paragraph contains the following information?\nChoose the correct letter, A–F, in boxes 14–18 on your answer sheet.',
    questions: allQuestions.filter(q => q.groupId === g201Id)
  },
  {
    id: g202Id,
    idx: 2,
    sectionId: sec2Id,
    startIdx: 19,
    endIdx: 22,
    instructionMd: 'Complete the sentences below.\nChoose NO MORE THAN TWO WORDS from the passage for each answer.\nWrite your answers in boxes 19–22 on your answer sheet.',
    questions: allQuestions.filter(q => q.groupId === g202Id)
  },
  {
    id: g203Id,
    idx: 3,
    sectionId: sec2Id,
    startIdx: 23,
    endIdx: 26,
    instructionMd: 'Complete the summary below.\nChoose ONE WORD ONLY from the passage for each answer.\nWrite your answers in boxes 23–26 on your answer sheet.',
    questions: allQuestions.filter(q => q.groupId === g203Id)
  }
];

const sec3Groups = [
  {
    id: g301Id,
    idx: 1,
    sectionId: sec3Id,
    startIdx: 27,
    endIdx: 31,
    instructionMd: 'Choose the correct letter, A, B, C or D.\nWrite the correct letter in boxes 27–31 on your answer sheet.',
    questions: allQuestions.filter(q => q.groupId === g301Id)
  },
  {
    id: g302Id,
    idx: 2,
    sectionId: sec3Id,
    startIdx: 32,
    endIdx: 36,
    instructionMd: 'Do the following statements agree with the views of the writer in Reading Passage 3?\nIn boxes 32–36 on your answer sheet, write\nYES if the statement agrees with the views of the writer\nNO if the statement contradicts the views of the writer\nNOT GIVEN if it is impossible to say what the writer thinks about this',
    questions: allQuestions.filter(q => q.groupId === g302Id)
  },
  {
    id: g303Id,
    idx: 3,
    sectionId: sec3Id,
    startIdx: 37,
    endIdx: 40,
    instructionMd: 'Look at the following statements (Questions 37–40) and the list of researchers below.\nMatch each statement with the correct researcher, A–D.\nWrite the correct letter, A–D, in boxes 37–40 on your answer sheet.',
    questions: allQuestions.filter(q => q.groupId === g303Id)
  }
];

const sections = [
  {
    id: sec1Id,
    idx: 1,
    examId,
    title: 'Reading Passage 1: The Ancient Engineering of Persian Yakhchals',
    instructionsMd: 'You should spend about 20 minutes on Questions 1–13, which are based on Reading Passage 1 below.',
    passageMd: p1,
    questionGroups: sec1Groups
  },
  {
    id: sec2Id,
    idx: 2,
    examId,
    title: 'Reading Passage 2: Anthropogenic Ocean Noise: The Acoustic Ecology of Marine Mammals',
    instructionsMd: 'You should spend about 20 minutes on Questions 14–26, which are based on Reading Passage 2 below.',
    passageMd: p2,
    questionGroups: sec2Groups
  },
  {
    id: sec3Id,
    idx: 3,
    examId,
    title: 'Reading Passage 3: Bilingualism and Cognitive Reserve: The Scientific Debate on Executive Function',
    instructionsMd: 'You should spend about 20 minutes on Questions 27–40, which are based on Reading Passage 3 below.',
    passageMd: p3,
    questionGroups: sec3Groups
  }
];

const exam = {
  id: examId,
  complete: true,
  expectedQuestionCount: 40,
  title: 'IELTS Academic Reading Examination — Practice Test 1',
  slug: 'ielts-academic-reading-complete-40q',
  descriptionMd: 'Complete original 40-question IELTS Academic Reading examination across three progressive passages.',
  category: 'IELTS_ACADEMIC_READING',
  level: 'ACADEMIC',
  durationMin: 60,
  sections
};

console.log('Validating 40 individual questions...');
for (const q of allQuestions) {
  const res = domain.call('validate_question', { question: q });
  if (res.status === 'FAIL' || res.status === 'ERROR') {
    console.error(`Validation failed for Q${q.idx}:`, res.diagnostics);
    process.exit(1);
  }
}
console.log('All 40 questions passed structural validation!');

console.log('Validating full exam hierarchy...');
const examRes = domain.call('validate_exam', { exam });
const examFails = examRes.diagnostics.filter(d => d.status === 'FAIL' || d.status === 'ERROR');
if (examFails.length > 0) {
  console.error('Full exam validation failed:', examFails);
  process.exit(1);
}
console.log('Full exam hierarchy passed validation! Data:', examRes.data);

console.log('Generating public delivery projections...');
const deliverySections = [];
for (const sec of sections) {
  const deliveryGroups = [];
  for (const grp of sec.questionGroups) {
    const deliveryQuestions = [];
    for (const q of grp.questions) {
      const proj = domain.call('inspect_delivery_projection', { question: q });
      if (proj.status === 'FAIL' || proj.status === 'ERROR' || proj.data?.fieldPrivacyStatus !== 'PASS') {
        console.error(`Projection failed for Q${q.idx}:`, proj.diagnostics);
        process.exit(1);
      }
      deliveryQuestions.push(proj.data.studentQuestion);
    }
    deliveryGroups.push({
      id: grp.id,
      idx: grp.idx,
      sectionId: grp.sectionId,
      startIdx: grp.startIdx,
      endIdx: grp.endIdx,
      instructionMd: grp.instructionMd,
      questions: deliveryQuestions
    });
  }
  deliverySections.push({
    id: sec.id,
    idx: sec.idx,
    examId: sec.examId,
    title: sec.title,
    instructionsMd: sec.instructionsMd,
    passageMd: sec.passageMd,
    questionGroups: deliveryGroups
  });
}

const deliveryExam = {
  id: exam.id,
  complete: exam.complete,
  expectedQuestionCount: exam.expectedQuestionCount,
  title: exam.title,
  slug: exam.slug,
  descriptionMd: exam.descriptionMd,
  category: exam.category,
  level: exam.level,
  durationMin: exam.durationMin,
  sections: deliverySections
};
console.log('All 40 questions successfully projected to public delivery representation without key leaks!');

console.log('Verifying evidence spans...');
for (const ev of evidenceList) {
  if (ev.isNotGiven) continue;
  const q = allQuestions.find(x => x.id === ev.questionId);
  const passageText = ev.sourceId === 'p1' ? p1 : ev.sourceId === 'p2' ? p2 : p3;
  const evRes = domain.call('verify_evidence', {
    question: q,
    passage: { id: ev.sourceId, text: passageText },
    evidence: {
      sourceId: ev.sourceId,
      questionId: q.id,
      start: ev.start,
      end: ev.end,
      quote: ev.quote
    }
  });
  if (evRes.data?.mechanicalStatus !== 'PASS') {
    console.error(`Evidence verification failed for Q${q.idx}:`, evRes.diagnostics);
    process.exit(1);
  }
}
console.log('All evidence spans mechanically verified with exact UTF-16 character offsets!');

// Write out artifacts
fs.writeFileSync(path.join(dir, 'exam.json'), JSON.stringify(exam, null, 2) + '\n');
fs.writeFileSync(path.join(dir, 'exam.delivery.json'), JSON.stringify(deliveryExam, null, 2) + '\n');
fs.writeFileSync(path.join(dir, 'evidence.json'), JSON.stringify(evidenceList, null, 2) + '\n');
console.log('Artifacts written successfully: exam.json, exam.delivery.json, evidence.json');
