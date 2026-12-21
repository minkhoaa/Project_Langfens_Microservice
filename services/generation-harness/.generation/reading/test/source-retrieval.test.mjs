import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import {
  retrieveSource,
  createSourceRetrievalTools,
  validateUrl,
  resolveAndValidateHost,
  isPrivateOrRestrictedIp,
  safeFetch,
  sanitizeContent,
  computeContentHash,
  buildCitation,
} from '../source-retrieval.ts';
import sourceRetrievalExtension from '../source-retrieval.ts';

test('source retrieval returns verified metadata completeness in offline mock mode', async () => {
  const result = await retrieveSource({ query: 'mangrove carbon sequestration' });
  assert.equal(result.status, 'VERIFIED');
  assert.equal(result.sourceId, 'mock-science-2021-mangrove-carbon');
  assert.equal(result.title, 'Global Carbon Sequestration in Subtropical Mangrove Forests');
  assert.equal(result.publisher, 'American Association for the Advancement of Science');
  assert.equal(result.doi, '10.1126/science.abf1234');
  assert.equal(result.url, 'https://www.science.org/doi/10.1126/science.abf1234');
  assert.ok(result.retrievedAt);
  assert.ok(!isNaN(Date.parse(result.retrievedAt)));
  assert.ok(result.citation.includes('Global Carbon Sequestration'));
  assert.ok(result.citation.includes('American Association for the Advancement of Science'));
  assert.ok(result.citation.includes('10.1126/science.abf1234'));
  assert.ok(result.contentHash);
  assert.equal(result.contentHash.length, 64);
  assert.equal(result.provenance.environment, 'offline-fixture');
  assert.equal(result.provenance.mode, 'search');
});

test('retrieval distinguishes direct URL, DOI, and semantic search query provenance', async () => {
  // Direct URL
  const byUrl = await retrieveSource({ url: 'https://www.science.org/doi/10.1126/science.abf1234' });
  assert.equal(byUrl.status, 'VERIFIED');
  assert.equal(byUrl.provenance.mode, 'direct');
  assert.equal(byUrl.sourceId, 'mock-science-2021-mangrove-carbon');

  // DOI
  const byDoi = await retrieveSource({ doi: '10.1038/s41586-023-01234-x' });
  assert.equal(byDoi.status, 'VERIFIED');
  assert.equal(byDoi.provenance.mode, 'doi');
  assert.equal(byDoi.sourceId, 'mock-nature-2023-microplastics');

  // Search Query
  const bySearch = await retrieveSource({ query: 'microplastics marine cod' });
  assert.equal(bySearch.status, 'VERIFIED');
  assert.equal(bySearch.provenance.mode, 'search');
  assert.equal(bySearch.provenance.query, 'microplastics marine cod');
});

test('offline direct URL fixtures never perform DNS and excerpt limits are clamped', async () => {
  let lookups = 0;
  const result = await retrieveSource({
    url: 'https://www.science.org/doi/10.1126/science.abf1234',
    maxExcerptLength: 100000,
    dnsResolver: async () => { lookups++; throw new Error('DNS must not run for fixture retrieval'); },
  });
  assert.equal(result.status, 'VERIFIED');
  assert.equal(lookups, 0);
  assert.ok(result.excerpt.length <= 4096);
});

test('injected retrieval transports are explicitly marked mock even without offline flags', async () => {
  const previousHarnessOffline = process.env.GENERATION_HARNESS_OFFLINE;
  const previousOffline = process.env.OFFLINE;
  delete process.env.GENERATION_HARNESS_OFFLINE;
  delete process.env.OFFLINE;
  try {
    const result = await retrieveSource({
      url: 'https://safe.example.com/mock-source',
      dnsResolver: async () => [{ address: '93.184.216.34', family: 4 }],
      fetchFn: async () => new Response('Mocked article body', { headers: { 'content-type': 'text/plain' } }),
    });
    assert.equal(result.status, 'VERIFIED');
    assert.equal(result.provenance.environment, 'injected-mock');
  } finally {
    if (previousHarnessOffline === undefined) delete process.env.GENERATION_HARNESS_OFFLINE;
    else process.env.GENERATION_HARNESS_OFFLINE = previousHarnessOffline;
    if (previousOffline === undefined) delete process.env.OFFLINE;
    else process.env.OFFLINE = previousOffline;
  }
});

test('citation integrity and content hash match retrieved document content', async () => {
  const result = await retrieveSource({ doi: '10.1038/s41586-023-01234-x' });
  assert.equal(result.status, 'VERIFIED');

  // Verifiable content hash
  const expectedHash = computeContentHash(
    'Pelagic fish larvae ingest microplastic fibers at rates significantly higher than previously recorded. In controlled mesocosm trials, concentration of synthetic polymers exceeding 50 particles per liter caused observable metabolic stress and decreased feeding efficiency in juvenile cod. Across three distinct ocean basins, fiber ingestion correlated with reduced lipid reserves.'
  );
  assert.equal(result.contentHash, expectedHash);

  // Citation format check
  const citation = buildCitation({
    title: result.title,
    publisher: result.publisher,
    year: 2023,
    doi: result.doi,
  });
  assert.equal(result.citation, citation);
  assert.ok(citation.startsWith('"Accumulation of Microplastics in Marine Ecosystems"'));
  assert.ok(citation.includes('Nature Publishing Group'));
  assert.ok(citation.includes('DOI: 10.1038/s41586-023-01234-x'));
});

test('SSRF security guard rejects dangerous, loopback, private, and internal addresses', async () => {
  const dangerousUrls = [
    'http://localhost/secret',
    'http://localhost:8080/data',
    'http://127.0.0.1/admin',
    'http://127.0.0.2:80/status',
    'http://10.0.0.1/internal',
    'http://10.254.0.1/',
    'http://172.16.0.1/metadata',
    'http://172.31.255.255/',
    'http://192.168.1.1/router',
    'http://192.168.0.254/',
    'http://169.254.169.254/latest/meta-data/',
    'http://100.64.0.1/cgnat',
    'http://[::1]/',
    'http://[::ffff:127.0.0.1]/',
    'http://[fc00::1]/',
    'http://[fe80::1]/',
    'file:///etc/passwd',
    'ftp://files.example.com/data',
    'gopher://gopher.floodgap.com/',
    'http://service.local/api',
    'http://admin.internal/',
    'http://test.corp/',
    'http://user:pass@example.com/',
    'http://example.com:8080/resource', // non-standard port on http
    'https://example.com:8443/resource', // non-standard port on https
  ];

  for (const url of dangerousUrls) {
    const check = validateUrl(url);
    assert.equal(check.valid, false, `Expected ${url} to be rejected by validateUrl`);

    const res = await retrieveSource({ url });
    assert.equal(res.status, 'FAILED', `Expected ${url} to fail with FAILED status`);
    assert.ok(res.error?.includes('SSRF_PROTECTION_VIOLATION'), `Expected SSRF error for ${url}`);
  }
});

test('SSRF guard accepts valid standard public URLs', () => {
  const allowed = [
    'https://www.nature.com/articles/s41586-023-01234-x',
    'https://www.science.org/doi/10.1126/science.abf1234',
    'http://example.com/article',
    'https://example.com:443/article',
    'http://example.com:80/article',
  ];
  for (const url of allowed) {
    const check = validateUrl(url);
    assert.equal(check.valid, true, `Expected ${url} to be allowed`);
  }
});

test('unreachable or unknown source fails gracefully as UNVERIFIED', async () => {
  // Query with no match in fixture
  const unknownQuery = await retrieveSource({ query: 'quantum computing superconducting qbits' });
  assert.equal(unknownQuery.status, 'UNVERIFIED');
  assert.ok(unknownQuery.error?.includes('NO_AUTHORITATIVE_SOURCE_FOUND'));
  assert.equal(unknownQuery.excerpt, '');
  assert.equal(unknownQuery.citation, '');

  // Unknown DOI
  const unknownDoi = await retrieveSource({ doi: '10.9999/nonexistent-doi-12345' });
  assert.equal(unknownDoi.status, 'UNVERIFIED');
  assert.ok(unknownDoi.error?.includes('NO_AUTHORITATIVE_SOURCE_FOUND'));

  // Valid public URL not present in offline mock fixture
  const unknownUrl = await retrieveSource({ url: 'https://www.example.com/some/scholarly/paper' });
  assert.equal(unknownUrl.status, 'UNVERIFIED');
  assert.ok(unknownUrl.error?.includes('NO_AUTHORITATIVE_SOURCE_FOUND'));
});

test('content bounds and sanitization strip control characters and truncate to max bound', () => {
  // Dangerous control chars: null bytes, bell, escape, backspace, etc.
  const dirty = 'Intro\u0000text\u0007with\u001Bescape\u0008and\nnewlines\tand\rtabs.';
  const sanitized = sanitizeContent(dirty);
  assert.equal(sanitized, 'Introtextwithescapeand\nnewlines\tand\rtabs.');

  // Bounds enforcement
  const longText = 'A'.repeat(5000);
  const bounded = sanitizeContent(longText, 4096);
  assert.equal(bounded.length, 4096);

  // Surrogate pair preservation at cutoff
  const highSurrogate = '\uD83D\uDE00'; // 😀
  const surrogateText = 'A'.repeat(9) + highSurrogate; // length 11
  const cutSurrogate = sanitizeContent(surrogateText, 10);
  assert.equal(cutSurrogate.length, 9); // backtracks to avoid splitting 😀
});

test('custom maxExcerptLength option truncates retrieved source excerpt cleanly', async () => {
  const result = await retrieveSource({
    doi: '10.1038/s41586-023-01234-x',
    maxExcerptLength: 50,
  });
  assert.equal(result.status, 'VERIFIED');
  assert.ok(result.excerpt.length <= 50);
  // Entire document hash remains authoritative
  assert.equal(result.contentHash.length, 64);
});

test('createSourceRetrievalTools() exports harness tool definition with execute()', async () => {
  const tools = createSourceRetrievalTools();
  assert.equal(tools.length, 1);
  const tool = tools[0];
  assert.equal(tool.name, 'retrieve_source');
  assert.equal(tool.parameters.type, 'object');
  assert.equal(tool.parameters.additionalProperties, false);
  assert.ok(tool.parameters.properties.query);
  assert.ok(tool.parameters.properties.url);
  assert.ok(tool.parameters.properties.doi);

  // Execution via tool wrapper
  const execResult = await tool.execute('call-1', { query: 'respiratory health pm2.5' });
  assert.equal(execResult.isError, false);
  assert.equal(execResult.details.status, 'VERIFIED');
  assert.equal(execResult.details.sourceId, 'mock-who-2022-air-quality');
  assert.ok(execResult.details.excerpt.includes('PM2.5'));

  // Execution with invalid URL returns error
  const failResult = await tool.execute('call-2', { url: 'http://127.0.0.1/secret' });
  assert.equal(failResult.isError, true);
  assert.equal(failResult.details.status, 'FAILED');
  assert.ok(failResult.details.error?.includes('SSRF_PROTECTION_VIOLATION'));
});

test('source-retrieval exports valid ExtensionAPI entrypoint registering retrieve_source', () => {
  const registered = [];
  const fakeApi = {
    registerTool(tool) {
      registered.push(tool);
    },
  };
  sourceRetrievalExtension(fakeApi);
  assert.equal(registered.length, 1);
  assert.equal(registered[0].name, 'retrieve_source');
  assert.equal(registered[0].label, 'retrieve_source');
});

test('DNS resolution rejects hosts resolving to internal, private, or loopback IPs', async () => {
  // Mock DNS resolver mapping hostnames to test IPs
  const mockDns = async (hostname) => {
    if (hostname === 'victim.localtest.me') return [{ address: '127.0.0.1', family: 4 }];
    if (hostname === 'aws-metadata.attacker.com') return [{ address: '169.254.169.254', family: 4 }];
    if (hostname === 'internal-vpc.attacker.com') return [{ address: '10.0.1.5', family: 4 }];
    if (hostname === 'cgnat.attacker.com') return [{ address: '100.64.0.1', family: 4 }];
    if (hostname === 'ipv6-loopback.attacker.com') return [{ address: '::1', family: 6 }];
    if (hostname === 'ipv6-ula.attacker.com') return [{ address: 'fc00::1', family: 6 }];
    if (hostname === 'public.example.com') return [{ address: '93.184.216.34', family: 4 }];
    throw new Error('ENOTFOUND');
  };

  // Rejection cases
  for (const host of [
    'victim.localtest.me',
    'aws-metadata.attacker.com',
    'internal-vpc.attacker.com',
    'cgnat.attacker.com',
    'ipv6-loopback.attacker.com',
    'ipv6-ula.attacker.com',
  ]) {
    const res = await resolveAndValidateHost(host, mockDns);
    assert.equal(res.valid, false, `Expected ${host} to be rejected by resolveAndValidateHost`);
    assert.ok(res.error?.includes('SSRF_PROTECTION_VIOLATION'), `Expected SSRF error for ${host}`);
  }

  // Acceptance case for genuine public IP
  const allowed = await resolveAndValidateHost('public.example.com', mockDns);
  assert.equal(allowed.valid, true);
  assert.deepEqual(allowed.resolvedIps, ['93.184.216.34']);
});

test('alternate IP encodings and edge-case ranges are strictly rejected', () => {
  const restrictedCases = [
    '127.0.0.1',
    '127.0.0.1.', // Trailing dot
    '10.0.0.1',
    '172.16.0.1',
    '192.168.1.1',
    '169.254.169.254',
    '100.64.0.1',
    '192.0.2.1', // TEST-NET-1
    '198.51.100.1', // TEST-NET-2
    '203.0.113.1', // TEST-NET-3
    '224.0.0.1', // Multicast
    '240.0.0.1', // Reserved
    '::1', // IPv6 loopback
    '::', // IPv6 unspecified
    '::ffff:127.0.0.1', // IPv4-mapped
    '::ffff:169.254.169.254',
    '::127.0.0.1', // IPv4-compatible
    '64:ff9b::169.254.169.254', // NAT64
    'fc00::1', // ULA
    'fd00::1', // ULA
    'fe80::1', // Link-local
    'ff02::1', // Multicast
    '2001:db8::1', // Documentation
  ];

  for (const ip of restrictedCases) {
    const cleanIp = ip.replace(/\.+$/, '');
    const check = isPrivateOrRestrictedIp(cleanIp);
    assert.equal(check.restricted, true, `Expected ${ip} to be classified as restricted`);
  }

  // Valid public IPs
  for (const ip of ['93.184.216.34', '8.8.8.8', '2606:2800:220:1:248:1893:25c8:1946']) {
    const check = isPrivateOrRestrictedIp(ip);
    assert.equal(check.restricted, false, `Expected ${ip} to be permitted`);
  }
});

test('safeFetch validates redirects on every hop and blocks hopping to internal metadata', async () => {
  const mockDns = async (hostname) => {
    if (hostname === 'safe.example.com') return [{ address: '93.184.216.34', family: 4 }];
    if (hostname === 'metadata.internal') return [{ address: '169.254.169.254', family: 4 }];
    throw new Error('ENOTFOUND');
  };

  // Mock fetch simulating redirect from public domain to AWS metadata
  const mockFetchRedirectToMetadata = async (url) => {
    if (url === 'https://safe.example.com/paper') {
      return new Response(null, {
        status: 302,
        headers: { location: 'http://169.254.169.254/latest/meta-data/' },
      });
    }
    return new Response('internal secret', { status: 200, headers: { 'content-type': 'text/plain' } });
  };

  const result = await safeFetch('https://safe.example.com/paper', {
    dnsResolver: mockDns,
    fetchFn: mockFetchRedirectToMetadata,
  });

  assert.equal(result.ok, false);
  assert.ok(result.error?.includes('SSRF_PROTECTION_VIOLATION'), `Expected SSRF rejection on redirect hop: ${result.error}`);
});

test('safeFetch enforces streaming response size limits and aborts oversized streams', async () => {
  const mockDns = async () => [{ address: '93.184.216.34', family: 4 }];

  // Mock fetch producing an oversized stream
  const mockFetchOversized = async () => {
    let chunksSent = 0;
    const stream = new ReadableStream({
      pull(controller) {
        if (chunksSent < 10) {
          chunksSent++;
          controller.enqueue(new Uint8Array(500)); // 500 bytes per chunk
        } else {
          controller.close();
        }
      },
    });

    return new Response(stream, {
      status: 200,
      headers: { 'content-type': 'text/plain' },
    });
  };

  // Set tight download limit of 1000 bytes
  const result = await safeFetch('https://safe.example.com/bigfile', {
    maxDownloadBytes: 1000,
    dnsResolver: mockDns,
    fetchFn: mockFetchOversized,
  });

  assert.equal(result.ok, false);
  assert.ok(result.error?.includes('RESPONSE_SIZE_EXCEEDED'), `Expected RESPONSE_SIZE_EXCEEDED, got: ${result.error}`);
});

test('safeFetch rejects unsupported and executable content types', async () => {
  const mockDns = async () => [{ address: '93.184.216.34', family: 4 }];

  for (const badType of ['application/octet-stream', 'application/x-executable', 'image/png', 'video/mp4']) {
    const mockFetch = async () => new Response('binary payload', {
      status: 200,
      headers: { 'content-type': badType },
    });

    const result = await safeFetch('https://safe.example.com/file', {
      dnsResolver: mockDns,
      fetchFn: mockFetch,
    });

    assert.equal(result.ok, false);
    assert.ok(result.error?.includes('UNSUPPORTED_CONTENT_TYPE'), `Expected content type error for ${badType}: ${result.error}`);
  }
});

test('safeFetch disables unpinned default external transport', async () => {
  const result = await safeFetch('https://safe.example.com/no-transport', {
    dnsResolver: async () => { throw new Error('must not resolve when transport is disabled'); },
  });
  assert.equal(result.ok, false);
  assert.match(result.error, /EXTERNAL_RETRIEVAL_DISABLED/);
});

test('safeFetch rejects malformed DNS records and enforces a timeout across DNS', async () => {
  const malformed = await resolveAndValidateHost('safe.example.com', async () => [{ address: 'not-an-ip', family: 4 }]);
  assert.equal(malformed.valid, false);
  const started = Date.now();
  const timedOut = await safeFetch('https://safe.example.com/hang', {
    timeoutMs: 30,
    dnsResolver: async () => new Promise(() => {}),
    fetchFn: async () => { throw new Error('fetch must not run'); },
  });
  assert.equal(timedOut.ok, false);
  assert.equal(timedOut.error, 'FETCH_TIMEOUT_OR_CANCELLED');
  assert.ok(Date.now() - started < 500);
});

test('safeFetch respects timeout and abort cancellation signals', async () => {
  const mockDns = async () => [{ address: '93.184.216.34', family: 4 }];

  // Mock fetch that hangs until cancelled
  const mockHangingFetch = async (url, init) => {
    return new Promise((_, reject) => {
      const rejectAbort = () => {
        const err = new Error('The operation was aborted');
        err.name = 'AbortError';
        reject(err);
      };
      if (init?.signal?.aborted) return rejectAbort();
      init?.signal?.addEventListener('abort', rejectAbort, { once: true });
    });
  };

  // Immediate abort via pre-aborted signal
  const preAborted = new AbortController();
  preAborted.abort();

  const result = await safeFetch('https://safe.example.com/hang', {
    timeoutMs: 100,
    signal: preAborted.signal,
    dnsResolver: mockDns,
    fetchFn: mockHangingFetch,
  });

  assert.equal(result.ok, false);
  assert.ok(result.error?.includes('FETCH_TIMEOUT_OR_CANCELLED'));
});

