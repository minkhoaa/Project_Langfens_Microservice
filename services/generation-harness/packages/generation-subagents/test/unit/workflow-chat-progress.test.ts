import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import * as fs from "node:fs";
import * as os from "node:os";
import * as path from "node:path";
import { describe, it } from "node:test";
import { buildWorkflowChatProgressRows, isSameGitRepository, resolveWorkflowChatProgress } from "../../src/workflows/chat-progress.ts";
import { bindMissionWorkflowChildAsyncLaunch, createSubagentExecutor, foregroundResultIntercomStatus, missionWorkflowChildStatus, runMissionWorkflowChild, shouldSuppressRoutineResultIntercom } from "../../src/runs/foreground/subagent-executor.ts";
import { encodeIndexSegment } from "../../src/runs/background/index-segment.ts";
import { readMissionBinding } from "../../src/missions/lifecycle.ts";
import { nestedRunScope } from "../../src/runs/shared/nested-events.ts";
import { createMission, readMission } from "../../src/missions/store.ts";
import { DIRS, type SingleResult, type SubagentState } from "../../src/shared/types.ts";

function git(cwd: string, args: string[]): string {
	const result = spawnSync("git", ["-C", cwd, ...args], { encoding: "utf-8" });
	if (result.status !== 0) throw new Error(result.stderr.trim() || result.stdout.trim() || `git ${args.join(" ")} failed`);
	return result.stdout.trim();
}

function createRepo(prefix: string): string {
	const repo = fs.mkdtempSync(path.join(os.tmpdir(), prefix));
	git(repo, ["init"]);
	git(repo, ["config", "user.email", "tests@example.com"]);
	git(repo, ["config", "user.name", "Workflow Progress Tests"]);
	fs.writeFileSync(path.join(repo, "tracked.txt"), "initial\n", "utf-8");
	git(repo, ["add", "-A"]);
	git(repo, ["commit", "-m", "initial"]);
	return repo;
}

function createState(): SubagentState {
	return {
		baseCwd: "",
		currentSessionId: null,
		asyncJobs: new Map(),
		foregroundRuns: new Map(),
		foregroundControls: new Map(),
		lastForegroundControlId: null,
		pendingForegroundControlNotices: new Map(),
		cleanupTimers: new Map(),
		lastUiContext: null,
		poller: null,
		completionSeen: new Map(),
		watcher: null,
		watcherRestartTimer: null,
		resultFileCoalescer: { schedule: () => false, clear: () => {} },
	};
}

function createExecutor() {
	return createSubagentExecutor({
		pi: { events: { emit() {}, on() { return () => {}; } }, getSessionName() { return "parent"; } } as any,
		state: createState(),
		config: { maxSubagentDepth: 2, control: {}, intercomBridge: {} } as any,
		asyncByDefault: false,
		tempArtifactsDir: os.tmpdir(),
		getSubagentSessionRoot: () => os.tmpdir(),
		expandTilde: (value) => value,
		discoverAgents: () => ({ agents: [] as any[] }),
	});
}

function ctx(root: string) {
	return {
		cwd: root,
		hasUI: false,
		sessionManager: { getSessionId() { return "session"; }, getSessionFile() { return null; } },
		modelRegistry: { getAvailable() { return []; } },
		model: { provider: "test", id: "test-model" },
	} as any;
}

describe("workflow chat progress policy", () => {
	it("treats managed worktrees as same repo and sibling repos as other repo", () => {
		const repo = createRepo("pi-workflow-progress-repo-");
		const other = createRepo("pi-workflow-progress-other-");
		const worktree = path.join(os.tmpdir(), `pi-workflow-progress-wt-${process.pid}-${Date.now()}-${Math.random().toString(36).slice(2)}`);
		try {
			fs.mkdirSync(path.join(repo, "packages"));
			git(repo, ["worktree", "add", "-b", "chat-progress-test", worktree, "HEAD"]);
			assert.equal(isSameGitRepository(repo, path.join(repo, "packages")), true);
			assert.equal(isSameGitRepository(repo, worktree), true);
			assert.equal(isSameGitRepository(repo, other), false);

			assert.equal(resolveWorkflowChatProgress({ requested: "auto", parentCwd: repo, workflowCwd: worktree, background: false }).projection?.mode, "live-card");
			assert.equal(resolveWorkflowChatProgress({ requested: "auto", parentCwd: repo, workflowCwd: worktree, background: true }).projection?.mode, "off");
			assert.equal(resolveWorkflowChatProgress({ requested: "auto", parentCwd: repo, workflowCwd: other, background: false }).projection?.mode, "off");
			assert.match(resolveWorkflowChatProgress({ requested: "live-card", parentCwd: repo, workflowCwd: other, background: false }).error ?? "", /same Git repository/i);
			assert.match(resolveWorkflowChatProgress({ requested: "live-card", parentCwd: repo, workflowCwd: repo, background: true }).error ?? "", /omit chatProgress or use auto\/off.*async:false only when the parent must block/i);
			assert.match(resolveWorkflowChatProgress({ requested: "terminal", parentCwd: repo, workflowCwd: repo, background: false }).error ?? "", /one of: auto, off, live-card/i);
		} finally {
			try { git(repo, ["worktree", "remove", "--force", worktree]); } catch {}
			fs.rmSync(repo, { recursive: true, force: true });
			fs.rmSync(other, { recursive: true, force: true });
			fs.rmSync(worktree, { recursive: true, force: true });
		}
	});
});

describe("workflow chat progress rendering", () => {
	for (const scenario of ["explicit off", "non-repository auto", "cross-repository auto"] as const) {
		it(`emits foreground lifecycle updates before settlement with ${scenario}`, async () => {
			const root = scenario === "non-repository auto"
				? fs.mkdtempSync(path.join(os.tmpdir(), "pi-workflow-progress-headless-"))
				: createRepo("pi-workflow-progress-off-");
			const other = scenario === "cross-repository auto" ? createRepo("pi-workflow-progress-cross-") : undefined;
			try {
				const updates: Details[] = [];
				let settled = false;
				const result = await createExecutor().execute(
					"wf-headless",
					{
						// A non-literal agent reaches launch-time resolution instead of pre-launch validation.
						workflowScript: `const agent = "missing-agent"; return await runs.run("scout", { agent, task: "scan" });`,
						async: false,
						chatProgress: scenario === "explicit off" ? "off" : "auto",
						...(other ? { cwd: other } : {}),
					},
					new AbortController().signal,
					(update) => {
						assert.equal(settled, false);
						updates.push(structuredClone(update.details));
					},
					ctx(root),
				).then((result) => { settled = true; return result; });
				assert.equal(result.isError, true);
				assert.ok(updates.every((details) => details.chatProgress?.mode === "off"));
				const started = updates.find((details) => details.workflowChildren?.children[0]?.state === "running");
				assert.ok(started, "expected running child inventory before failure");
				assert.equal(started.mode, "workflow");
				assert.equal(started.runId, result.details.runId);
				assert.equal(started.workflowChildren?.parentToolCallId, "wf-headless");
				assert.equal(started.workflowChildren?.workflowRunId, result.details.runId);
				assert.equal(started.workflowChildren?.inventoryComplete, false);
				assert.equal(started.workflow?.trace[0]?.key, "scout");
				assert.ok(updates.some((details) => details.workflow?.trace.some((entry) => entry.state === "failed")));
				assert.equal(result.details.workflowChildren?.inventoryComplete, true);
			} finally {
				fs.rmSync(root, { recursive: true, force: true });
				if (other) fs.rmSync(other, { recursive: true, force: true });
			}
		});
	}

	it("emits headless workflow values before returning final output without an update callback requirement", async () => {
		const root = fs.mkdtempSync(path.join(os.tmpdir(), "pi-workflow-progress-emits-"));
		try {
			const updates: Details[] = [];
			const params = { workflowScript: `emit({ phase: "checking" }); return "done";`, async: false, chatProgress: "off" as const };
			const result = await createExecutor().execute("wf-emits", params, undefined, (update) => {
				assert.equal(update.details.workflow?.value, undefined);
				updates.push(structuredClone(update.details));
			}, ctx(root));
			assert.ok(updates.some((details) => details.workflow?.emits.some((value) => (value as { phase?: string }).phase === "checking")));
			assert.equal(result.details.workflow?.value, "done");
			assert.equal(result.isError, undefined);
			const withoutCallback = await createExecutor().execute("wf-no-callback", params, undefined, undefined, ctx(root));
			assert.equal(withoutCallback.details.workflow?.value, "done");
		} finally {
			fs.rmSync(root, { recursive: true, force: true });
		}
	});

	it("emits live-card updates with bounded workflow ids", async () => {
		const repo = createRepo("pi-workflow-progress-executor-");
		const toolCallId = `wf-live-${"x".repeat(300)}`;
		const workflowRunId = encodeIndexSegment(toolCallId);
		try {
			const updates: Array<{ details?: Details }> = [];
			const result = await createExecutor().execute(
				toolCallId,
				{ workflowScript: `const agent = "missing-agent"; return await runs.run("scout", { agent, task: "scan", phase: "Validation", label: "Find renderer seam" });`, async: false },
				new AbortController().signal,
				(update) => updates.push(update),
				ctx(repo),
			);
			assert.equal(result.isError, true);
			const liveUpdate = updates.find((update) => update.details?.chatProgress?.mode === "live-card");
			assert.ok(liveUpdate, "expected a live-card update");
			assert.equal(liveUpdate.details?.runId, workflowRunId);
			assert.equal(liveUpdate.details?.workflowChildren?.workflowRunId, workflowRunId);
			assert.equal(liveUpdate.details?.workflow?.trace[0]?.key, "scout");
			assert.equal(liveUpdate.details?.workflow?.trace[0]?.phase, "Validation");
			assert.equal(liveUpdate.details?.workflow?.trace[0]?.label, "Find renderer seam");
			const ledgerChild = result.details.mission?.workflowChildren[0];
			assert.equal(ledgerChild?.key, "scout");
			assert.equal(ledgerChild?.workflowRunId, workflowRunId);
			assert.equal(ledgerChild?.agent, "missing-agent");
			assert.equal(ledgerChild?.phase, "Validation");
			assert.equal(ledgerChild?.status, "failed");
			assert.equal(ledgerChild?.heartbeat?.status, "failed");
			assert.equal(result.details.workflowChildren?.workflowRunId, workflowRunId);
		} finally {
			fs.rmSync(repo, { recursive: true, force: true });
		}
	});

	it("keeps async workflow launch receipts running in the mission ledger", () => {
		assert.equal(missionWorkflowChildStatus({
			content: [{ type: "text", text: "Async: worker [run-1]" }],
			details: { mode: "single", runId: "run-1", asyncId: "run-1", asyncDir: "/tmp/run-1", results: [] },
		} as any), "running");
	});

	for (const nestedRootRunId of [undefined, "binding-root"]) it(`writes mission binding at the actual async launch location (${nestedRootRunId ?? "top-level"})`, () => {
		const root = fs.mkdtempSync(path.join(os.tmpdir(), "pi-workflow-child-binding-"));
		const asyncId = `workflow-child-${process.pid}-${Date.now()}`;
		const asyncDir = path.join(nestedRootRunId ? nestedRunScope(nestedRootRunId).asyncDirRoot : DIRS.async, asyncId);
		try {
			const location = {
				projectRoot: root,
				missionDir: path.join(root, ".pi/subagents", "missions"),
				globalIndexDir: path.join(root, ".pi/subagents", "mission-index"),
				writeGlobalIndex: false,
			};
			const mission = createMission(location, { title: "Workflow", objective: "Track child" });
			const params = bindMissionWorkflowChildAsyncLaunch(
				{ agent: "worker", task: "run", async: true },
				{ missionId: mission.id, location, autoCreated: false },
				false,
				asyncId,
				nestedRootRunId,
			);

			assert.equal(params.workflowChildAsyncId, asyncId);
			assert.equal(readMissionBinding(asyncDir)?.missionId, mission.id);
			if (nestedRootRunId) assert.equal(fs.existsSync(path.join(DIRS.async, asyncId)), false);
		} finally {
			fs.rmSync(asyncDir, { recursive: true, force: true });
			fs.rmSync(root, { recursive: true, force: true });
		}
	});

	it("marks workflow launch preparation failures as failed mission children", async () => {
		const root = fs.mkdtempSync(path.join(os.tmpdir(), "pi-workflow-prep-failure-"));
		try {
			const location = {
				projectRoot: root,
				missionDir: path.join(root, ".pi/subagents", "missions"),
				globalIndexDir: path.join(root, ".pi/subagents", "mission-index"),
				writeGlobalIndex: false,
			};
			const mission = createMission(location, { title: "Workflow", objective: "Track child" });

			await assert.rejects(
				() => runMissionWorkflowChild({ missionId: mission.id, location, autoCreated: false }, "wf-prep-failure", "resume", "Prep", async () => {
					throw new Error("gate is not supported with retained resume");
				}),
				/gate is not supported with retained resume/,
			);
			const ledgerChild = readMission(location, mission.id).workflowChildren[0];

			assert.equal(ledgerChild?.key, "resume");
			assert.equal(ledgerChild?.status, "failed");
			assert.equal(ledgerChild?.heartbeat?.status, "failed");
			assert.equal(ledgerChild?.heartbeat?.phase, "Prep");
			assert.match(ledgerChild?.heartbeat?.message ?? "", /gate is not supported with retained resume/);
			assert.ok(ledgerChild?.completedAt);
		} finally {
			fs.rmSync(root, { recursive: true, force: true });
		}
	});

	it("warns once when a workflow child outlives its mission record", async () => {
		const root = fs.mkdtempSync(path.join(os.tmpdir(), "pi-workflow-missing-mission-"));
		const originalWarn = console.warn;
		const warnings: string[] = [];
		try {
			const location = {
				projectRoot: root,
				missionDir: path.join(root, ".pi/subagents", "missions"),
				globalIndexDir: path.join(root, ".pi/subagents", "mission-index"),
				writeGlobalIndex: false,
			};
			const mission = createMission(location, { title: "Workflow", objective: "Track child" });
			fs.rmSync(path.join(location.missionDir, `${mission.id}.json`));
			console.warn = (...args: unknown[]) => warnings.push(args.map(String).join(" "));

			for (const key of ["first", "second"]) {
				await assert.rejects(
					() => runMissionWorkflowChild({ missionId: mission.id, location, autoCreated: false }, "wf-missing-mission", key, "Prep", async () => {
						throw new Error("child failed");
					}),
					/child failed/,
				);
			}

			assert.equal(warnings.length, 1);
			assert.match(warnings[0] ?? "", new RegExp(`Mission '${mission.id}' is no longer in the mission store`));
		} finally {
			console.warn = originalWarn;
			fs.rmSync(root, { recursive: true, force: true });
		}
	});

	it("annotates an authoritative dotted child without adding its declared root", () => {
		const preflight = { version: 1 as const, coverage: "partial" as const, lanes: [{ key: "pr14", mode: "review" as const }] };
		const rows = buildWorkflowChatProgressRows([
			{ operation: "run", key: "pr14.quality", generatedLaneKey: "pr14", state: "started", agent: "reviewer" },
		], preflight);

		assert.deepEqual(rows.map((row) => ({ key: row.key, state: row.state, mode: row.preflight?.mode })), [
			{ key: "pr14.quality", state: "running", mode: "review" },
		]);
	});

	it("prefers a specific preflight lane over an earlier broad generated alias", () => {
		const preflight = {
			version: 1 as const,
			coverage: "partial" as const,
			lanes: [
				{ key: "writer", mode: "mutation" as const },
				{ key: "writer.quality", mode: "review" as const },
			],
		};
		const rows = buildWorkflowChatProgressRows([
			{ operation: "run", key: "writer.quality.deep", generatedLaneKey: "writer", state: "started", agent: "reviewer" },
		], preflight);

		assert.equal(rows[0]?.preflight?.mode, "review");
	});

	it("suppresses only successful routine child result intercom for live-card workflows", () => {
		const completed = { agent: "delegate", exitCode: 0, outputState: "present" } as SingleResult;
		const failed = { agent: "delegate", exitCode: 1, outputState: "present" } as SingleResult;
		const rejected = { agent: "delegate", exitCode: 0, acceptance: { status: "rejected" }, outputState: "present" } as SingleResult;

		assert.equal(shouldSuppressRoutineResultIntercom({ suppressRoutineResultIntercom: true, results: [completed] }), true);
		assert.equal(shouldSuppressRoutineResultIntercom({ suppressRoutineResultIntercom: true, results: [failed] }), false);
		assert.equal(shouldSuppressRoutineResultIntercom({ suppressRoutineResultIntercom: true, results: [rejected] }), false);
		assert.equal(shouldSuppressRoutineResultIntercom({ suppressRoutineResultIntercom: false, results: [completed] }), false);
	});

	it("marks acceptance-rejected foreground intercom results as failed", () => {
		const rejected = { agent: "delegate", exitCode: 0, acceptance: { status: "rejected" }, outputState: "present" } as SingleResult;

		assert.equal(foregroundResultIntercomStatus(rejected), "failed");
	});
});
