export function inspectReviewDraft(raw, recoverFromStdout) {
  let syntaxError;
  if (raw !== null) {
    try {
      const parsed = JSON.parse(raw);
      if (parsed) return { status: 'SUCCESS', examData: parsed };
    } catch (error) {
      // Include parser positions without carrying draft content into the repair prompt.
      const positions = error.message.match(/\b(?:position|line|column) \d+/g);
      syntaxError = positions ? `Malformed JSON (${positions.join(', ')}).` : 'Malformed JSON.';
    }
  }
  const recovered = recoverFromStdout();
  if (recovered) return { status: 'SUCCESS', examData: recovered };
  return raw === null
    ? { status: 'MISSING_ARTIFACT', examData: null }
    : { status: 'INVALID_JSON', examData: null, invalidJson: raw, syntaxError };
}

export async function runSequentialReview({
  initial, maxRepairs, repairInvalidJson, canSpend, runRound, recordRevision, stopOnPass = false,
}) {
  const effectiveMaxRepairs = Math.min(2, Math.max(0, Number(maxRepairs) || 0));
  let current = initial;
  const actions = [];
  for (let round = 1; round <= effectiveMaxRepairs; round++) {
    if (stopOnPass && current.revision.verdict === 'PASS') break;
    const repairSyntax = repairInvalidJson && current.status === 'INVALID_JSON' && current.syntaxError !== undefined;
    if (!repairSyntax && (current.status !== 'SUCCESS' || !current.examData)) break;
    if (!canSpend()) {
      actions.push({ round, type: 'self_review_skipped', reason: 'BUDGET_LIMIT_REACHED' });
      break;
    }

    const type = repairSyntax ? 'syntax_repair' : 'self_review';
    const next = await runRound(round, repairSyntax ? current.syntaxError : undefined, current);
    const revision = recordRevision(round, next, type);
    const previous = current.revision;
    const beforeSha256 = previous.sha256 ?? previous.invalidJsonSha256 ?? null;
    const afterSha256 = revision.sha256 ?? revision.invalidJsonSha256 ?? null;
    actions.push({
      round, type, beforeSha256, afterSha256, changed: beforeSha256 !== afterSha256,
      beforeScore: previous.score, afterScore: revision.score,
      beforeVerdict: previous.verdict, afterVerdict: revision.verdict,
      flawsResolved: Math.max(0, previous.flawCount - revision.flawCount),
    });
    current = { ...next, revision };
    if (beforeSha256 === afterSha256) break;
  }
  return { current, actions };
}
