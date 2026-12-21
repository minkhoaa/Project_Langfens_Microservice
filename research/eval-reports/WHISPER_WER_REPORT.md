# Whisper STT evaluation report (RQ1-05, SHA-256 Deduplicated)

- **Model:** `faster-whisper:base` (`device=cpu`, `compute_type=int8`, `beam_size=5`, `vad_filter=True`)
- **Deduplication:** SHA-256 audio digest (`raw_rows=230`, `unique_wavs=151`, `duplicates_skipped=79`)
- **Normalization:** lowercase ASCII words + apostrophes, punctuation stripped
- **Utterances evaluated:** 151 (empty transcripts: 0)
- **Reference word denominator:** 1460 words

| Metric | Value | Breakdown |
|---|---:|---|
| **WER** | **8.77%** | S=109, D=6, I=13 / 1460 ref words |
| **CER** | **3.88%** | Character edit distance over normalized reference |
| **P50 latency** | 834.28 ms | Single-utterance CPU transcription |
| **P95 latency** | 986.44 ms | Single-utterance CPU transcription |

> Scope note: This measures standalone ASR transcription accuracy (WER/CER) on SHA-256-deduplicated L2-English read speech using the exact production `speech_eval_service.transcribe_audio` configuration. WER is NOT a pronunciation diagnosis metric and does not replace ENS3 phoneme evaluation.
