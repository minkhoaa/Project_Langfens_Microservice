// ponytail: pure Node inline image validation without photon WASM resize/conversion; add native resize if vision prompts exceed 4.5MB
const DEFAULT_MAX_IMAGE_BYTES = 4.5 * 1024 * 1024;

export interface ProcessImageOptions {
	/** Kept for caller compatibility; oversized images are rejected without resizing. */
	autoResizeImages?: boolean;
	/** Optional size override (defaults to 4.5MB). */
	resizeOptions?: { maxBytes?: number };
}

export type ProcessImageResult =
	| {
			ok: true;
			data: string;
			mimeType: string;
			hints: string[];
	  }
	| {
			ok: false;
			message: string;
	  };

function baseMimeType(mimeType: string): string {
	return mimeType.split(";")[0]?.trim().toLowerCase() ?? mimeType.toLowerCase();
}

function normalizeSupportedImageMimeType(mimeType: string): string | null {
	switch (baseMimeType(mimeType)) {
		case "image/png":
			return "image/png";
		case "image/jpeg":
		case "image/jpg":
			return "image/jpeg";
		case "image/gif":
			return "image/gif";
		case "image/webp":
			return "image/webp";
		default:
			return null;
	}
}

export async function processImage(
	bytes: Uint8Array,
	mimeType: string,
	options?: ProcessImageOptions,
): Promise<ProcessImageResult> {
	const normalizedMimeType = normalizeSupportedImageMimeType(mimeType);
	if (!normalizedMimeType) {
		return {
			ok: false,
			message: "[Image omitted: unsupported inline image format.]",
		};
	}

	const maxBytes = options?.resizeOptions?.maxBytes ?? DEFAULT_MAX_IMAGE_BYTES;
	if (bytes.byteLength > maxBytes) {
		return {
			ok: false,
			message: "[Image omitted: exceeds the inline image size limit.]",
		};
	}

	return {
		ok: true,
		data: Buffer.from(bytes).toString("base64"),
		mimeType: normalizedMimeType,
		hints: [],
	};
}
