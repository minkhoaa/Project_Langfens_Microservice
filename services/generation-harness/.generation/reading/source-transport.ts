import http from 'node:http';
import https from 'node:https';
import net from 'node:net';

export type SourceRequest = typeof https.request;

/** A per-request, non-pooled connection. DNS cannot be repeated by the transport.
 * The original hostname remains the HTTP Host and TLS certificate/SNI identity.
 * requestFn is an offline test seam, never a live evidence transport.
 */
export async function pinnedSourceRequest(
  url: URL, addresses: readonly string[], signal: AbortSignal, requestFn?: SourceRequest,
): Promise<Response> {
  signal.throwIfAborted();
  const address = addresses[0];
  const family = net.isIP(address ?? '');
  if (!family) throw new Error('INVALID_PINNED_ADDRESS');
  return new Promise<Response>((resolve, reject) => {
    const request = requestFn ?? (url.protocol === 'https:' ? https.request : http.request);
    const req = request(url, {
      agent: false,
      signal,
      headers: { accept: 'text/html, text/plain, application/json, application/xml', 'accept-encoding': 'identity' },
      // A fresh connection cannot use an environment proxy or a pooled socket.
      lookup: (_host, options, callback) => {
        if (signal.aborted) { callback(new Error('CANCELLED'), '', 0); return; }
        if (options.all) callback(null, [{ address, family }]);
        else callback(null, address, family);
      },
    }, incoming => {
      try {
        const headers = new Headers();
        for (const [key, value] of Object.entries(incoming.headers)) {
          if (value !== undefined) headers.set(key, Array.isArray(value) ? value.join(', ') : String(value));
        }
        const status = incoming.statusCode ?? 502;
        if ([204, 205, 304].includes(status)) incoming.destroy();
        let closed = false;
        const body = [204, 205, 304].includes(status) ? null : new ReadableStream<Uint8Array>({
          start(controller) {
            incoming.pause();
            incoming.on('data', (chunk: Buffer) => {
              if (!closed) { controller.enqueue(new Uint8Array(chunk)); incoming.pause(); }
            });
            incoming.once('end', () => { if (!closed) { closed = true; controller.close(); } });
            incoming.once('error', () => { if (!closed) { closed = true; controller.error(new Error('SOURCE_STREAM_ERROR')); } });
            incoming.once('aborted', () => { if (!closed) { closed = true; controller.error(new Error('SOURCE_STREAM_ABORTED')); } });
          },
          pull() { incoming.resume(); },
          cancel() { closed = true; incoming.destroy(); },
        });
        resolve(new Response(body, { status, headers }));
      } catch (error) { incoming.destroy(); reject(error); }
    });
    req.on('error', reject);
    req.end();
  });
}
