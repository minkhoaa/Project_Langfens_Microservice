declare module "generation-agent-core" {
	interface AgentToolResult<T> {
		/** Runtime error flag emitted by generation-harness tool execution. */
		isError?: boolean;
	}
}

export {};
