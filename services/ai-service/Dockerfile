FROM python:3.12-slim AS deps
WORKDIR /app
COPY services/ai-service/requirements.txt .
RUN pip install --no-cache-dir --extra-index-url https://download.pytorch.org/whl/cpu -r requirements.txt

# Pre-bake faster-whisper weights into HF_HOME so runtime works with HF_HUB_OFFLINE=1
ARG WHISPER_MODEL_SIZE=base
ENV HF_HOME=/app/models/hf-cache
RUN mkdir -p "${HF_HOME}" && \
    python -c "from faster_whisper import WhisperModel; WhisperModel('${WHISPER_MODEL_SIZE}', device='cpu', compute_type='int8')"

FROM python:3.12-slim AS runtime
WORKDIR /app
RUN apt-get update && apt-get install -y --no-install-recommends espeak-ng ffmpeg && rm -rf /var/lib/apt/lists/*
ENV HF_HOME=/app/models/hf-cache HF_HUB_OFFLINE=1 TRANSFORMERS_OFFLINE=1
COPY --from=deps /usr/local/lib/python3.12/site-packages /usr/local/lib/python3.12/site-packages
COPY --from=deps /usr/local/bin /usr/local/bin
COPY --from=deps /app/models/hf-cache /app/models/hf-cache
COPY services/ai-service/app ./app
COPY services/ai-service/data ./data
EXPOSE 8080
CMD ["uvicorn", "app.main:app", "--host", "0.0.0.0", "--port", "8080"]
