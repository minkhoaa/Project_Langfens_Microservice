import { hasLiveNestedDescendants, projectNestedEvents } from "./nested-events.ts";
import type { NestedRouteInfo, SubagentState } from "../../shared/types.ts";

type LiveWorkState = Pick<SubagentState, "asyncJobs" | "foregroundControls" | "retainedForegroundNestedRoutes">;

export function retainLiveForegroundNestedRoute(state: Pick<SubagentState, "retainedForegroundNestedRoutes">, route: NestedRouteInfo): boolean {
	const nested = projectNestedEvents(route);
	if (!hasLiveNestedDescendants(nested.children)) return false;
	state.retainedForegroundNestedRoutes ??= new Map();
	state.retainedForegroundNestedRoutes.set(route.rootRunId, route);
	return true;
}

export function hasLiveSubagentWork(state: LiveWorkState): boolean {
	for (const job of state.asyncJobs.values()) {
		if (job.status === "queued" || job.status === "running" || hasLiveNestedDescendants(job.nestedChildren)) return true;
	}
	for (const control of state.foregroundControls.values()) {
		if ((control.schedulingOwners ?? 0) > 0
			|| (control.activeChildren?.size ?? 0) > 0
			|| hasLiveNestedDescendants(control.nestedChildren)) return true;
	}
	return (state.retainedForegroundNestedRoutes?.size ?? 0) > 0;
}
