# RQ1: kiểm tra ENS3 + Feedback v2 cục bộ

**Mục tiêu:** Kiểm tra đường đi từ một WAV đến cờ âm/khe và lời nhắc Feedback v2. [Runner](smoke_read_aloud.py) chỉ dùng câu cố định **“Please wait.”** với ARPAbet `P L IY Z | W EY T` và ánh xạ thủ công `/t/` cuối `wait` (index 6). WAV tổng hợp đọc **“Please weigh.”** để tạo khác biệt có chủ đích; không phải mẫu người học hay nhãn âm vị đã phân xử.

## Chạy lại (Bash, từ gốc worktree)

Cần workspace nghiên cứu **đã có mã phụ trợ, `.venv` và Base Koel cục bộ**; riêng checkout Git `f220461` không đủ. Dùng workspace tin cậy vì engine nghiên cứu đọc bundle `.pt`. Runner kiểm SHA-256 của bundle theo [BUNDLE_CARD](evidence/BUNDLE_CARD.json) và của hai tệp Base Koel theo [milestone](https://github.com/minkhoaa/l2-english-phoneme-mdd/blob/f220461/research/KOEL_ENS3_SCORECARD_20261126_v1/MILESTONE_VI.md) trước khi nạp.

```bash
(
  set -euo pipefail
  worktree="$PWD"
  rq="$HOME/Projects/Pronunciation-Dataset-220K"
  test "$(git -C "$rq" rev-parse HEAD)" = f220461c9bd53781e9da27d1ab9c4c6f6b449ee6
  git -C "$rq" diff --exit-code HEAD -- deploy/koel_ens3_mdd
  run=$(mktemp -d)
  espeak-ng -v en-us -s 145 --stdout 'Please weigh.' |
    ffmpeg -nostdin -v error -n -i pipe:0 -c:a pcm_s16le -ac 1 -ar 16000 "$run/please-weigh.wav"
  cd "$rq"
  PYTHONPATH="$rq" HF_HUB_OFFLINE=1 TRANSFORMERS_OFFLINE=1 HF_HUB_DISABLE_TELEMETRY=1 \
    OMP_NUM_THREADS=2 MKL_NUM_THREADS=2 OPENBLAS_NUM_THREADS=1 \
    .venv/bin/python -B "$worktree/research/pronunciation-rq1/smoke_read_aloud.py" \
    "$run/please-weigh.wav" | tee "$run/result.json"
  printf 'WAV và biên nhận: %s\n' "$run"
)
```

## Kết quả cục bộ (28/11/2026)

- CPU offline; Python 3.11.17, PyTorch 2.6.0+cu124, Transformers 5.22.1, eSpeak NG 1.52.0, FFmpeg n9.1. WAV PCM 16-bit mono 16 kHz, 1,245 giây, SHA-256 `06f9c6ac5f81f151b0ee9b759ffa2e8a72d64b35237bb761c1c1261310ed42bf`.
- **PASS kỹ thuật:** SHA-256 bundle và Base Koel khớp; đủ 3 head và policy Cal khóa. Đầu ra 7 đích `CCCCCCC` và 8 khe `NNNNNNNN` khớp lượt gọi engine trực tiếp trên cùng WAV. `/t/` cuối `wait` nhận cờ `C`, nên Feedback v2 không nhắc (`feedback: []`). Kiểm luật với cờ giả lập `S` và `O` cho `listen_again`; không cấp bằng chứng độc lập và không phát lời sửa cụ thể.
- Engine không gắn cờ `/t/` dù câu đưa vào TTS khác câu tham chiếu. Đây chỉ là kiểm tra pipeline trên một WAV, không phải xác nhận chất lượng, parity toàn bộ benchmark hay đo SLA. Không xuất `realized_top1` hoặc điểm; không nối API, grader Speaking hay production.

**Tiếp theo:** Dùng bộ câu tham chiếu có ánh xạ từ–âm và biến thể hợp lệ được rà soát; chỉ đánh giá chất lượng lời nhắc với nhãn nghe độc lập (EXP‑6).
