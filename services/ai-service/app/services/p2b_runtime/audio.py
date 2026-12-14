"""Single-utterance waveform normalization and exact 320-sample frame stitching."""

import numpy as np
import torch


def normalize_wav_single(audio) -> np.ndarray:
    raw = np.asarray(audio)
    w = np.asarray(raw, dtype=np.float32)
    if w.ndim != 1 or len(w) < 400 or not np.isfinite(w).all():
        raise ValueError("Invalid 16 kHz mono waveform")
    if np.issubdtype(raw.dtype, np.integer) or float(np.max(np.abs(w))) > 50.0:
        w = w / 32768.0
    mu = float(w.mean())
    sd = float(np.sqrt(np.mean((w - mu) ** 2) + 1e-5))
    return np.ascontiguousarray((w - mu) / sd, dtype=np.float32)


def hardstitch(encode, waveform: np.ndarray, device: torch.device, *, e2e: bool):
    """Run one utterance at a time; hold only the current Koel window on device.

    Window = 600 frames, hop = 400 frames, each valid receptive field = 400 samples.
    Retain 100-frame margins except at the utterance edges. Window cutoffs and
    short-tail margins differ between W14A and the k0_prod extractor.
    """
    n = len(waveform)
    win, hop = 320 * 599 + 400, 320 * 400

    def run(segment):
        return encode(torch.from_numpy(segment).unsqueeze(0).to(device))

    if n <= (248000 if e2e else win):
        return run(waveform)

    frames = (n - 400) // 320 + 1
    covered = np.zeros(frames, dtype=bool)
    buffers = None
    for pos in range(0, n, hop):
        end = min(n, pos + win)
        # A final chunk is >4s because win - hop = 64,080 samples.
        outputs = run(waveform[pos:end])
        if buffers is None:
            buffers = [torch.empty((frames, *x.shape[1:]), dtype=torch.float32, device="cpu") for x in outputs]
        size = (end - pos - 400) // 320 + 1
        lo = 0 if pos == 0 else min(100, size // (4 if e2e else 3))
        hi = size if end == n else size - 100
        dst = slice(pos // 320 + lo, pos // 320 + hi)
        for buffer, value in zip(buffers, outputs, strict=True):
            if len(value) != size:
                raise RuntimeError("Unexpected Koel frame count")
            buffer[dst] = value[lo:hi].cpu()
        covered[dst] = True
        if end == n:
            break
    if buffers is None or not covered.all():
        raise RuntimeError("Koel hard-stitch left uncovered frames")
    return tuple(buf.to(device) for buf in buffers)
