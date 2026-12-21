import { configuration } from "./configuration.mjs";
import { getHarnessAgents, getHarnessRoles, getHarnessTools } from "./configuration-harness-info.mjs";

const CONFIG_COMMAND_OPTIONS = [
  { value: "full", label: "full — Load and print complete configuration summary" },
  { value: "creds", label: "creds — Show project model credentials and storage path" },
  { value: "local", label: "local — Show configuration summary in Project scope" },
];

export function buildFullConfigSummary(controller,sessionInventory={}) {
  const show = controller.show();
  const roles = getHarnessRoles();
  const agents = getHarnessAgents(controller.root,controller.runtime);
  const tools = getHarnessTools(controller.root,sessionInventory);
  const localCreds = controller.getAuthProviders?.() ?? [];
  const envCreds = controller.getEnvironmentProviders?.() ?? [];

  const lines = [
    `# 🛠️ Langfens Harness — Full Configuration`,
    ``,
    `**Scope:** \`${controller.scope}\``,
    `**Project Settings:** \`${controller.paths.project}\``,
    `**User Settings:** \`${controller.paths.user}\``,
    `**Project Credentials Storage:** \`${controller.paths.auth}\``,
    `**Configuration storage:** \`PROJECT_LOCAL_ONLY\` (not an OS sandbox or a production-readiness claim)`,
    ``,
    `## 🔑 Model Credentials & Authentication (Project Local)`,
    localCreds.length
      ? localCreds.map(c => `- **\`${c.provider}\`** (${c.type}): Ready / Configured in project`).join('\n')
      : `_No credentials configured in project runtime yet._`,
  ];

  if (envCreds.length > 0) {
    lines.push(
      ``,
      `### Injected Environment Providers:`,
      ...envCreds.map(e => `- **\`${e.provider}\`** via \`${e.envVar}\``)
    );
  }

  lines.push(
    ``,
    `_To configure a model provider key: \`npm run config -- --set-key <provider> <key>\`_`,
    ``,
    `## ⚙️ Preferences & Engine Settings`,
    ...Object.entries(show.preferences).map(([k, v]) => `- \`${k}\`: **${v.value ?? 'null'}** _(source: ${v.source})_`),
    ``,
    `## 🎓 IELTS Generation Roles`,
    ...roles.map(r => `- **${r.name}** [${r.status}]: ${r.description} _(${r.scope})_`),
    ``,
    `## 🤖 Specialized Agent Roster`,
    ...agents.map(a => `- **${a.name}** (\`${a.file}\`): ${a.description}\n  _Tools: ${a.tools.join(', ') || 'none'} · Context: ${a.context}_`),
    ``,
    `## 🛠️ Complete Tools Inventory`,
    ...tools.flatMap(cat => [
      `### ${cat.category}`,
      ...cat.items.map(t => `- **\`${t.name}\`** [${t.scope}]: ${t.description}`)
    ]),
    ``,
    `_Use \`npm run config -- --show\` or \`--creds\` from the CLI to inspect or update settings._`
  );

  return lines.join('\n');
}

/** Native extension registering /config slash command for headless/RPC sessions. */
export default function configExtension(api) {
  api.registerCommand("config", {
    description: "Inspect Langfens Harness configuration and credentials (/config [full|creds|local])",
    getArgumentCompletions(prefix) {
      const clean = prefix.trim().toLowerCase();
      return CONFIG_COMMAND_OPTIONS
        .filter(opt => opt.value.startsWith(clean))
        .map(opt => ({ value: opt.value, label: opt.label }));
    },
    async handler(args, ctx) {
      const modeArg = args?.trim().toLowerCase() ?? '';
      const controller = configuration({
        root: process.env.GENERATION_HARNESS_CONFIG_ROOT || ctx.cwd,
        scope: modeArg === "local" || modeArg === "--local" || modeArg === "-l" ? "project" : "user"
      });

      const sessionInventory={runtimeTools:api.getAllTools?.(),activeTools:api.getActiveTools?.()??[]};

      // 1. Creds display action
      if (modeArg === "creds" || modeArg === "--creds") {
        const localCreds = controller.getAuthProviders();
        const envCreds = controller.getEnvironmentProviders();
        const lines = [
          `# 🔑 Project Model Credentials`,
          `- **Storage:** \`${controller.paths.auth}\``,
          `- **Storage:** project runtime only; no global credential discovery or sandbox claim.`,
          ``,
          `### Configured Providers in Project:`,
          localCreds.length ? localCreds.map(c => `- **${c.provider}** (${c.type}): Ready`).join('\n') : '_None configured yet_',
        ];
        if (envCreds.length > 0) {
          lines.push(
            ``,
            `### Active Environment Providers:`,
            ...envCreds.map(e => `- **${e.provider}** (${e.envVar})`)
          );
        }
        lines.push(
          ``,
          `_Configure a provider: \`npm run config -- --set-key <provider> <key>\`_`
        );
        api.sendMessage?.({ customType: "generation:slash-text-result", content: lines.join('\n'), display: true, details: { viewOnly: true } });
        return;
      }

      // 2. Full summary output (headless only)
      const summary = buildFullConfigSummary(controller,sessionInventory);
      api.sendMessage?.({ customType: "generation:slash-text-result", content: summary, display: true, details: { viewOnly: true } });
      ctx.ui?.notify?.("Printed full configuration summary.", "info");
    }
  });
}
