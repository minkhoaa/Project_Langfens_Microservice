# Whisper STT evaluation report (RQ1-05)

- **Model:** `faster-whisper:base` (`device=cpu`, `compute_type=int8`, `beam_size=5`, `vad_filter=True`)
- **Normalization:** lowercase ASCII words + apostrophes, punctuation stripped
- **Utterances evaluated:** 100 (empty transcripts: 0)
- **Reference word denominator:** 971 words

| Metric | Value | Breakdown |
|---|---:|---|
| **WER** | **13.18%** | S=109, D=8, I=11 / 971 ref words |
| **CER** | **6.39%** | Character edit distance over normalized reference |
| **P50 latency** | 690.85 ms | Single-utterance CPU transcription |
| **P95 latency** | 779.93 ms | Single-utterance CPU transcription |

> Scope note: This measures standalone ASR transcription accuracy (WER/CER) on L2-English read speech using the exact production `speech_eval_service.transcribe_audio` configuration. WER is NOT a pronunciation diagnosis metric and does not replace ENS3 phoneme evaluation.
