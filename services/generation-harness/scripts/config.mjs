#!/usr/bin/env node
import { configuration } from './configuration.mjs';
const help=`Langfens Harness configuration (headless CLI, no inference)

  npm run config                              Show preferences and resource inventory as JSON
  npm run config -- --set-key groq KEY        Save an API key for Groq
  npm run config -- --login openai-codex      Sign in with ChatGPT / Codex OAuth (browser or device code)
  npm run config -- --logout PROVIDER         Remove a saved credential (no remote revocation)
  npm run config -- --unset-key PROVIDER      Remove a model provider credential
  npm run config -- --creds                   Show project model credentials and storage path
  npm run config -- --resources               Inspect native resource metadata as JSON
  npm run config -- --show                    Show preferences plus resource, agent, and tool inventory
  npm run config -- --local                   Use Project scope (.generation/settings.json)
  npm run config -- --paths                   Show exact local configuration locations
  npm run config -- --validate                Validate native user/project settings
  npm run config -- --set KEY VALUE           Save a native preference
  npm run config -- --unset KEY               Remove override, restore inheritance
  npm run config -- --scope project --show    Project overrides (default scope: user)

Examples:
  npm run config -- --set defaultProvider openai-codex
  npm run config -- --set defaultModel gpt-6-luna
  npm run config -- --set defaultThinkingLevel high
  npm run config -- --set retry.enabled false

Project: .generation/settings.json
User: .runtime/agent/settings.json (or GENERATION_HARNESS_RUNTIME_DIR/agent/settings.json)
Models/endpoints: isolated agent/models.json. Credential views read only project runtime provider metadata, never print keys.
Model IDs are entered, not discovered or tested. No new live permission is granted.
See .generation/config/README.md.
`;
try {
  const args=process.argv.slice(2);let scope='user',action,operands=[];
  for(let i=0;i<args.length;i++) {
    const arg=args[i];
    if(arg==='--local' || arg==='-l') scope='project';
    else if(arg==='--scope') {scope=args[++i];if(!scope) throw new Error('--scope requires project or user');}
    else if(['--show','--resources','--paths','--validate','--help','--set','--unset','--creds','--set-key','--unset-key','--login','--logout'].includes(arg)) {
      if(action) throw new Error('Choose one configuration action');action=arg;
      const count=['--set','--set-key'].includes(arg)?2:['--unset','--unset-key','--login','--logout'].includes(arg)?1:0;
      operands=args.slice(i+1,i+1+count);
      if(operands.length!==count || operands.some(v=>v.startsWith('--'))) throw new Error(`${arg} requires ${count} argument(s)`);
      i+=count;
    } else throw new Error(`Unknown configuration option: ${arg}`);
  }
  if(action==='--help') console.log(help);
  else {
    const controller=configuration({scope});let output;
    if(action==='--paths') output={scope,paths:controller.paths};
    else if(action==='--set-key') output=controller.setProviderApiKey(...operands);
    else if(action==='--unset-key' || action==='--logout') output=controller.removeProviderApiKey(operands[0]);
    else if(action==='--login') {
      const {openProviderLogin}=await import('./configuration-login.mjs');
      output=await openProviderLogin(controller,operands[0]);
    }
    else if(action==='--creds') output={credentials:controller.show().credentials};
    else if(action==='--set') output=controller.update(...operands);
    else if(action==='--unset') output=controller.update(operands[0],undefined,true);
    else if(action==='--validate') {controller.snapshot();output={settings:'PASS',catalogCredentialsAndEndpoints:'NOT_ACCESSED',authorizesLivePilot:false};}
    else {
      output=controller.show();
      const {inspectResources}=await import('./configuration-resources.mjs');
      output.resources=await inspectResources(controller);
      if(action==='--show') {
        const {getHarnessRoles,getHarnessAgents,getHarnessTools}=await import('./configuration-harness-info.mjs');
        output.roles=getHarnessRoles();
        output.agents=getHarnessAgents(controller.root,controller.runtime);
        output.tools=getHarnessTools(controller.root);
      }
    }
    if(output) console.log(JSON.stringify(output,null,2));
  }
} catch(error) {console.error(error.message);process.exitCode=1;}
