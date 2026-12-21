# Wave P2-B · offline Koel0 18K v2

**Default active engine: `p2b_prod_conformer`.** Compose (`deploy/compose*.yaml`),
`deploy/envs/ai.env`, and `AppHost/Program.cs` mount `/app/models/koel0-18k-v2`
read-only alongside `/app/models/koel-ens3` (which supplies the shared base `koel/`
weights and rollback bundle). Select exactly one engine per worker process; restart
with `PRONUNCIATION_ENGINE=ens3` to roll back immediately, or `p2b_e2e_u16` for E2E.
A bad pin, missing file or offline guard failure stops the selected engine. It never
silently substitutes another model.

## Prepare weights separately from serving

Run from `services/ai-service` using the service environment (Python 3.12, NumPy 2,
PyTorch 2.11 and the existing requirements). The public checkpoints are pinned to
`minkhoaa/langfens-mdd-koel0-18k-v2@3763ecfae34e38ec8b84ac23f91f14f919882f8d`.
The online preparation script downloads to temporary files, checks SHA-256 before
atomic install, and refuses to replace mismatched existing files.

```sh
.venv/bin/python scripts/download_p2b_koel0_models.py  # or --engine p2b_e2e_u16
.venv/bin/python scripts/download_p2b_koel0_models.py --verify-only
```

Both commands accept `--model-dir` and `--engine`. The default directory is
`models/koel0-18k-v2/`, preserving the repository's `checkpoints/{e2e,prod_heads}/`
layout. Weights are not in Git or the image. The worker independently verifies the
chosen checkpoint, Koel's `config.json` and `model.safetensors` at lazy initialization.
It uses local safetensors plus a restricted PyTorch weights-only load for the
checkpoint's tensors and embedded NumPy arrays. Neither runtime uses remote code.

## Select a worker

Keep the current read-only ENS3 mount. The base is `$ENS3_MODEL_DIR/koel` unless
`P2B_KOEL_DIR` points directly to an equivalent hash-pinned Koel directory.
An **example** separate Compose override next to `deploy/compose.yaml`:

```yaml
services:
  ai-service:
    environment:
      PRONUNCIATION_ENGINE: p2b_prod_conformer
      PRONUNCIATION_DEVICE: cpu
      P2B_MODEL_DIR: /app/models/koel0-18k-v2
      HF_HUB_OFFLINE: "1"
      TRANSFORMERS_OFFLINE: "1"
    volumes:
      - type: bind
        source: ../services/ai-service/models/koel0-18k-v2
        target: /app/models/koel0-18k-v2
        read_only: true
        bind:
          create_host_path: false
```

Do not replace the existing internal worker key. For CUDA, provide a CUDA-enabled
build and device access; `PRONUNCIATION_DEVICE=cuda` falls back to CPU if CUDA is
unavailable. For strict IEEE math on TF32-capable GPUs set `NVIDIA_TF32_OVERRIDE=0`
before worker launch. A single request at a time remains the default.

| Selector | Model | Locked Watchdog430 (target, gap, temperature, bias) |
| --- | --- | --- |
| `p2b_e2e_u16` | Koel0 layers 16–23 + final norm + joint head | 0.40, 0.41, 1.58227, −3.635426 |
| `p2b_prod_conformer` | Frozen Koel0 + k0_prod 138/66, d384 Conformer seeds 42/137/2026 | 0.38, 0.26, 1.054914, −2.231482 |

The Conformer is one architecture with three seeds, not the optional three-architecture
ensemble. Both use FP32 neural inference, no AMP, and the existing NumPy Viterbi
implementation (no C++ build). Only `bank_round` emulates the original Conformer
feature bank's binary16 **storage** boundaries, restoring FP32 before any network
operation. Seed aggregation follows the reference log-op. Long recordings use
320-aligned 192,080-sample windows with a 128,000-sample hop and mandatory full
coverage. The API keeps its existing segmentation, rejection, uncertainty and
heard-phone gates. Acoustic issue sources identify the selected engine; text
issues remain `asr_text_alignment`. `versions.model` and `versions.model_sha256`
identify the selected checkpoint. The schema remains `pronunciation-v2`.

## Validation scope

Run the unit suite without deployment secrets. The router tests expect gateway
auth to be enabled; the placeholder below is for this process only.

```sh
AI_SERVICE_ENV_FILE=/dev/null DISABLE_INGESTION_ON_STARTUP=1 \
REQUIRE_GATEWAY_AUTH=true GATEWAY_INTERNAL_AUTH_SECRET=offline-p2b-only-credential-no-production-access \
HF_HUB_OFFLINE=1 TRANSFORMERS_OFFLINE=1 \
.venv/bin/python -m pytest -m "not live"
```

Reference: `minkhoaa/langfens-p2b-assets-v1/p2_scripts.tar.bin` (observed SHA-256
`509527fbb8795cd6f87a607aa798a15093f076332609fe949bc15c68b3166b43`).
The comparison uses the original W14A predictor, original multibb extraction,
probe, PCA, sequence heads, seed fusion and calibration functions with the
published compact column order. Base loading and the existing allophone alignment
are shared. Compare **on the same device**, not CPU output to GPU output.
The two local real L2 read-aloud demos (`tent`, 4.05s and `forest`, 5.60s) use
provided reference text as a controlled transcript, not live ASR. A 16.2s
concatenation of the first demo checks the direct long-audio path separately.

An accepted schema can still say `partial` when the lexicon marks variants or
uncertain phones. Do not turn that into a perfect-coverage or accuracy claim.
Offline tests and fixture parity **do not replace consented real-student
shadow/canary validation** before changing the production default. No second
model runs automatically in this worker.
