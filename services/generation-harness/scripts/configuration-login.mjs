// App-owned interaction only; PKCE, callback, device polling and tokens stay in the native SDK.
import { createInterface } from 'node:readline/promises';

async function nativeCodexOAuth() {
  const { openaiCodexProvider } = await import('generation-ai/providers/openai-codex');
  return openaiCodexProvider().auth.oauth;
}

export async function loginProvider(controller, provider, interaction, { loadOAuth = nativeCodexOAuth } = {}) {
  if (provider !== 'openai-codex') throw new Error('Supported account login: --login openai-codex');
  // Fail before opening a callback listener or making a request if storage is unsafe/corrupt.
  controller.validateCredentialStorage();
  const signal = interaction.signal ?? new AbortController().signal;
  signal.throwIfAborted();
  const oauth = await loadOAuth();
  const credential = await oauth.login({ ...interaction, signal }, { agentName: 'Langfens' });
  signal.throwIfAborted();
  return controller.setProviderOAuthCredential(provider, credential);
}

export async function openProviderLogin(controller, provider, { input = process.stdin, output = process.stdout } = {}) {
  if (!input.isTTY || !output.isTTY) {
    throw new Error('Account login requires an interactive terminal. Run `npm run config -- --login openai-codex` in a TTY.');
  }
  const abort = new AbortController();
  const cancel = () => abort.abort(new Error('Login cancelled'));
  const rl = createInterface({ input, output });
  const signals = ['SIGINT', 'SIGTERM', 'SIGHUP'];
  for (const signal of signals) process.once(signal, cancel);
  rl.on('SIGINT', cancel);
  rl.on('close', cancel);
  try {
    output.write('Sign in with ChatGPT / Codex (native OAuth). Ctrl+C cancels. No inference is started.\n');
    return await loginProvider(controller, provider, {
      signal: abort.signal,
      async prompt(prompt) {
        const signal = prompt.signal ? AbortSignal.any([abort.signal, prompt.signal]) : abort.signal;
        signal.throwIfAborted();
        if (prompt.type === 'select') {
          output.write(`${prompt.message}\n`);
          prompt.options.forEach((option, i) => output.write(`  ${i + 1}. ${option.label}\n`));
          while (true) {
            const answer = (await rl.question('Choose [1]: ', { signal })).trim();
            const option = !answer ? prompt.options[0] :
              prompt.options.find((item, i) => answer === String(i + 1) || answer === item.id);
            if (option) return option.id;
            output.write('Choose one of the listed options.\n');
          }
        }
        // Codex only asks for a selection or a pasted callback/code. Do not accidentally
        // turn future secret prompts into an echoing input field.
        if (prompt.type !== 'manual_code') throw new Error('Unsupported Codex login prompt');
        return rl.question(`${prompt.message}\n> `, { signal });
      },
      notify(event) {
        if (event.type === 'auth_url') output.write(`Open in your browser:\n${event.url}\n`);
        else if (event.type === 'device_code') output.write(`Open ${event.verificationUri}\nDevice code: ${event.userCode}\n`);
        else if (event.message) output.write(`${event.message}\n`);
      }
    });
  } catch {
    // Provider errors may contain response bodies. Never echo them (tokens/codes).
    throw new Error(abort.signal.aborted ? 'Login cancelled; no credentials saved.' :
      'Codex login failed; no credentials saved. Retry `npm run config -- --login openai-codex`.');
  } finally {
    for (const signal of signals) process.off(signal, cancel);
    rl.off('SIGINT', cancel);
    rl.off('close', cancel);
    rl.close();
  }
}
