import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';
import {
  evaluateFactualClaim,
  aggregateVerificationResults,
  computeContentHash,
  evaluatePassageEntailment,
  evaluateExternalAccuracy
} from '../factual-verification.ts';

const __filename = fileURLToPath(import.meta.url);
const __dirname = dirname(__filename);

const fixturesPath = join(__dirname, 'fixtures', 'fact-check-evaluation.json');
const rawFixtures = readFileSync(fixturesPath, 'utf8');
const evaluationDataset = JSON.parse(rawFixtures);

test('evaluates all 15 claims across 5 claim types deterministically', () => {
  assert.equal(evaluationDataset.length, 15, 'Dataset should contain 15 controlled test claims');

  const claimTypes = new Set(evaluationDataset.map(d => d.claimType));
  assert.deepEqual(
    Array.from(claimTypes).sort(),
    ['CONFLICTING_SOURCES', 'CONTRADICTED', 'INSUFFICIENT_EVIDENCE', 'RETRIEVAL_FAILED', 'SUPPORTED'].sort()
  );

  const results = [];
  for (const item of evaluationDataset) {
    const result = evaluateFactualClaim({
      claim: item.claim,
      passageContext: item.passageContext,
      retrievedEvidence: item.retrievedEvidence,
      retrievalError: item.retrievalError,
      claimType: item.claimType
    });

    assert.equal(result.claim, item.claim);
    assert.equal(result.verdict, item.expectedVerdict, `Verdict mismatch for ${item.id}`);
    assert.equal(result.passageEntailment, item.expectedPassageEntailment, `Entailment mismatch for ${item.id}`);
    assert.equal(result.externalAccuracy, item.expectedExternalAccuracy, `External accuracy mismatch for ${item.id}`);

    // Check citations
    if (item.claimType === 'RETRIEVAL_FAILED') {
      assert.equal(result.citations.length, 0);
    } else {
      assert.ok(result.citations.length > 0);
      for (const citation of result.citations) {
        assert.ok(citation.sourceId, 'Source ID must exist');
        assert.ok(citation.title, 'Title must exist');
        assert.ok(citation.publisher, 'Publisher must exist');
        assert.ok(citation.excerpt, 'Excerpt must exist');
        assert.ok(citation.contentHash, 'Content hash must exist');
      }
    }

    results.push(result);
  }

  // Check aggregate outcomes
  const agg = aggregateVerificationResults(results);
  assert.equal(agg.totalClaims, 15);
  assert.equal(agg.supportedCount, 3);
  assert.equal(agg.contradictedCount, 3);
  assert.equal(agg.insufficientCount, 3);
  assert.equal(agg.conflictingCount, 3);
  assert.equal(agg.unverifiedCount, 3);
  assert.equal(agg.overallStatus, 'FAIL', 'Contradicted claims must drive overallStatus to FAIL');
});

test('distinguishes passage entailment from external factual accuracy', () => {
  // Case A: Claim is true in passage, but contradicted in external science
  const claimRefutedInWorld = 'Sarooj mortar used in yakhchal construction was formulated exclusively from gypsum and volcanic ash, entirely omitting slaked lime or animal fibers.';
  const passageEntailingFalsehood = 'Historical Persian documents record that sarooj mortar used in yakhchal construction was formulated exclusively from gypsum and volcanic ash, entirely omitting slaked lime or animal fibers.';
  const externalRefutationEvidence = [
    {
      sourceId: 'chem-mortar',
      title: 'Chemical Analysis of Sarooj',
      publisher: 'Materials Journal',
      excerpt: 'Slaked lime is the indispensable active binder in all genuine historical sarooj mortars.',
      contentHash: computeContentHash('Slaked lime is the indispensable active binder in all genuine historical sarooj mortars.')
    }
  ];

  const evalA = evaluateFactualClaim({
    claim: claimRefutedInWorld,
    passageContext: passageEntailingFalsehood,
    retrievedEvidence: externalRefutationEvidence,
    claimType: 'CONTRADICTED'
  });

  assert.equal(evalA.passageEntailment, true, 'Passage text directly asserted the claim');
  assert.equal(evalA.externalAccuracy, 'CONTRADICTED', 'External science contradicts it');
  assert.equal(evalA.verdict, 'CONTRADICTED');

  // Case B: Claim is true in the world, but NOT mentioned in the passage
  const claimTrueInWorld = 'Nocturnal radiative cooling allows water to shed heat towards the night sky.';
  const emptyPassage = 'The desert was hot and dry during the afternoon.';
  const externalSupportEvidence = [
    {
      sourceId: 'sky-radiation',
      title: 'Atmospheric Physics of Desert Cooling',
      publisher: 'Atmospheric Sciences',
      excerpt: 'Nocturnal radiative cooling enables water to freeze when exposed to clear desert skies.',
      contentHash: computeContentHash('Nocturnal radiative cooling enables water to freeze when exposed to clear desert skies.')
    }
  ];

  const evalB = evaluateFactualClaim({
    claim: claimTrueInWorld,
    passageContext: emptyPassage,
    retrievedEvidence: externalSupportEvidence,
    claimType: 'SUPPORTED'
  });

  assert.equal(evalB.passageEntailment, false, 'Passage does not mention nocturnal radiative cooling');
  assert.equal(evalB.externalAccuracy, 'SUPPORTED', 'External science confirms the physics');
  assert.equal(evalB.verdict, 'SUPPORTED');
});

test('ensures no fabricated citations or private chain-of-thought are emitted', () => {
  const result = evaluateFactualClaim({
    claim: 'Commercial maritime shipping noise masks mysticete whale communication.',
    passageContext: 'Shipping noise overlaps with baleen whale vocalization frequencies.',
    retrievedEvidence: [
      {
        sourceId: 'src-1',
        title: 'Whale Acoustics',
        publisher: 'BioAcoustics Journal',
        excerpt: 'Propeller cavitation masks mysticete communication sweeps.',
        contentHash: computeContentHash('Propeller cavitation masks mysticete communication sweeps.')
      }
    ],
    claimType: 'SUPPORTED'
  });

  assert.equal(result.citations.length, 1);
  assert.equal(result.citations[0].sourceId, 'src-1');
  assert.ok(result.citations[0].contentHash.length >= 32);

  // Reasoning summary should be concise and clean
  assert.ok(!result.reasoningSummary.includes('<think>'));
  assert.ok(!result.reasoningSummary.includes('</think>'));
  assert.ok(!result.reasoningSummary.includes('Let me think'));
  assert.ok(result.reasoningSummary.length > 0 && result.reasoningSummary.length < 300);
});

test('verifies pure immutability and read-only behavior', () => {
  const input = {
    claim: 'Yakhchals used nocturnal radiative cooling.',
    passageContext: 'The yakhchals shed heat via nocturnal radiative cooling.',
    retrievedEvidence: [
      {
        sourceId: 'src-yakhchal',
        title: 'Yakhchal Cooling',
        publisher: 'Heritage Tech',
        excerpt: 'Nocturnal radiative cooling froze water in shallow channels.',
        contentHash: 'abc123'
      }
    ],
    claimType: 'SUPPORTED'
  };

  const originalPassageContext = input.passageContext;
  const originalClaim = input.claim;

  const result = evaluateFactualClaim(input);

  // Ensure original input was not mutated
  assert.equal(input.passageContext, originalPassageContext);
  assert.equal(input.claim, originalClaim);

  // Result object must be frozen
  assert.ok(Object.isFrozen(result));
  assert.ok(Object.isFrozen(result.citations));
});

test('evaluates aggregation logic across varying subsets', () => {
  // All supported
  const supportedOnly = [
    evaluateFactualClaim({
      claim: 'A',
      passageContext: 'A',
      retrievedEvidence: [{ sourceId: '1', title: 'T', publisher: 'P', excerpt: 'E', contentHash: 'H' }],
      claimType: 'SUPPORTED'
    })
  ];
  assert.equal(aggregateVerificationResults(supportedOnly).overallStatus, 'PASS');

  // Supported + Unverified (no contradictions)
  const supportedAndUnverified = [
    ...supportedOnly,
    evaluateFactualClaim({
      claim: 'B',
      passageContext: 'B',
      retrievalError: 'Network error',
      claimType: 'RETRIEVAL_FAILED'
    })
  ];
  assert.equal(aggregateVerificationResults(supportedAndUnverified).overallStatus, 'UNVERIFIED');

  // Supported + Contradicted
  const withContradiction = [
    ...supportedOnly,
    evaluateFactualClaim({
      claim: 'C',
      passageContext: 'C',
      retrievedEvidence: [{ sourceId: '2', title: 'T2', publisher: 'P2', excerpt: 'E2', contentHash: 'H2' }],
      claimType: 'CONTRADICTED'
    })
  ];
  assert.equal(aggregateVerificationResults(withContradiction).overallStatus, 'FAIL');
});
