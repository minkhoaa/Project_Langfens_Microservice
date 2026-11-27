import json
import os

PRICING = {
    'input': 0.3 / 1_000_000,
    'output': 1.2 / 1_000_000,
    'cacheRead': 0.06 / 1_000_000,
    'cacheWrite': 0.375 / 1_000_000,
}

sessions_dir = 'services/generation-harness/benchmarks/runs/trial-3/runtime/reading/sessions/2026-11-02T09-34-27-163Z_01a19b9c-315b-71e0-890c-8065d6a7dc56'
parent_session_file = 'services/generation-harness/benchmarks/runs/trial-3/runtime/reading/sessions/2026-11-02T09-34-27-163Z_01a19b9c-315b-71e0-890c-8065d6a7dc56.jsonl'

canonical_files = {'parent': parent_session_file}
agent_roles = {'parent': 'orchestrator'}

# Map child ids to agents
for meta_f in os.listdir('services/generation-harness/benchmarks/runs/trial-3/runtime/reading/sessions/subagent-artifacts'):
    if meta_f.endswith('_meta.json'):
        cid = meta_f.split('_')[0]
        meta_path = os.path.join('services/generation-harness/benchmarks/runs/trial-3/runtime/reading/sessions/subagent-artifacts', meta_f)
        try:
            m = json.load(open(meta_path))
            agent_roles[cid] = m.get('agent', 'unknown')
        except:
            pass

for d in os.listdir(sessions_dir):
    p = os.path.join(sessions_dir, d, 'run-0', 'session.jsonl')
    if os.path.exists(p):
        canonical_files[d] = p

print(f'Total canonical sessions: {len(canonical_files)}')

overall = {
    'turns': 0,
    'input': 0,
    'output': 0,
    'reasoning': 0,
    'cacheRead': 0,
    'cacheWrite': 0,
    'totalTokens': 0,
    'cost': 0.0,
    'tools': {},
    'tool_failures': 0,
    'durations': []
}

breakdown = {}

for label, filepath in canonical_files.items():
    role = agent_roles.get(label, label)
    stats = {
        'id': label,
        'role': role,
        'turns': 0,
        'input': 0,
        'output': 0,
        'reasoning': 0,
        'cacheRead': 0,
        'cacheWrite': 0,
        'totalTokens': 0,
        'cost': 0.0,
        'tools': {},
        'tool_failures': 0,
        'modelRequestMs': 0
    }
    
    with open(filepath) as f:
        for line in f:
            if not line.strip(): continue
            try:
                ev = json.loads(line)
            except:
                continue
            
            if ev.get('type') == 'message' and 'message' in ev:
                msg = ev['message']
                if msg.get('role') == 'assistant':
                    stats['turns'] += 1
                    overall['turns'] += 1
                    u = msg.get('usage', {})
                    inp = u.get('input', 0)
                    out = u.get('output', 0)
                    cread = u.get('cacheRead', 0)
                    cwrite = u.get('cacheWrite', 0)
                    reas = u.get('reasoning', 0)
                    
                    stats['input'] += inp
                    stats['output'] += out
                    stats['cacheRead'] += cread
                    stats['cacheWrite'] += cwrite
                    stats['reasoning'] += reas
                    
                    overall['input'] += inp
                    overall['output'] += out
                    overall['cacheRead'] += cread
                    overall['cacheWrite'] += cwrite
                    overall['reasoning'] += reas
                    
                    dur = msg.get('durationMs', 0)
                    stats['modelRequestMs'] += dur
                    overall['durations'].append(dur)
                    
                    content = msg.get('content', [])
                    if isinstance(content, list):
                        for part in content:
                            if part.get('type') == 'toolCall':
                                name = part.get('name')
                                stats['tools'][name] = stats['tools'].get(name, 0) + 1
                                overall['tools'][name] = overall['tools'].get(name, 0) + 1
                                
                elif msg.get('role') == 'toolResult':
                    if msg.get('isError'):
                        stats['tool_failures'] += 1
                        overall['tool_failures'] += 1
                        
    stats['totalTokens'] = stats['input'] + stats['output'] + stats['cacheRead'] + stats['cacheWrite']
    stats['cost'] = (
        stats['input'] * PRICING['input'] +
        stats['output'] * PRICING['output'] +
        stats['cacheRead'] * PRICING['cacheRead'] +
        stats['cacheWrite'] * PRICING['cacheWrite']
    )
    breakdown[label] = stats

overall['totalTokens'] = overall['input'] + overall['output'] + overall['cacheRead'] + overall['cacheWrite']
overall['cost'] = (
    overall['input'] * PRICING['input'] +
    overall['output'] * PRICING['output'] +
    overall['cacheRead'] * PRICING['cacheRead'] +
    overall['cacheWrite'] * PRICING['cacheWrite']
)

print('=== OVERALL TOTALS ===')
print(f"Model Turns: {overall['turns']}")
print(f"Input Tokens: {overall['input']:,}")
print(f"Output Tokens: {overall['output']:,}")
print(f"Reasoning Tokens: {overall['reasoning']:,}")
print(f"CacheRead Tokens: {overall['cacheRead']:,}")
print(f"Total Tokens: {overall['totalTokens']:,}")
print(f"Total Cost: ${overall['cost']:.4f}")
print(f"Total Tool Calls: {sum(overall['tools'].values())}")
print(f"Tool Failures: {overall['tool_failures']}")
print('Tools Breakdown:', json.dumps(overall['tools'], indent=2))
print('\n=== PER SESSION BREAKDOWN ===')
for k, s in breakdown.items():
    print(f"[{s['role']}] {k[:8]}: {s['turns']} turns | {s['totalTokens']:,} tokens (inp: {s['input']:,}, out: {s['output']:,}, reas: {s['reasoning']:,}, cache: {s['cacheRead']:,}) | ${s['cost']:.4f} | tools: {sum(s['tools'].values())} (fails: {s['tool_failures']})")

with open('services/generation-harness/benchmarks/metrics/trial-3-computed.json', 'w') as out_f:
    json.dump({'overall': overall, 'breakdown': breakdown}, out_f, indent=2)
print('\nSaved to services/generation-harness/benchmarks/metrics/trial-3-computed.json')
