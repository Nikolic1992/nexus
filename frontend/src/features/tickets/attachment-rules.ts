import { ApiError, describeError } from '@/lib/api';
import { formatFileSize } from '@/lib/format';

const MAX_FILE_BYTES = 10 * 1024 * 1024;
const extensions = ['png', 'jpg', 'jpeg', 'gif', 'webp', 'pdf', 'txt', 'log', 'csv', 'docx', 'xlsx', 'pptx'];

export const acceptedFiles = extensions.map((extension) => `.${extension}`).join(',');

/** Saves an upload that the server would refuse. The server also looks inside the file. */
export function whyRefused(file: File): string | undefined {
  const extension = file.name.split('.').at(-1)?.toLowerCase() ?? '';
  if (!file.name.includes('.') || !extensions.includes(extension)) {
    return 'This kind of file cannot be attached. Use images, PDF, text, CSV or Office documents.';
  }
  if (file.size === 0) return 'This file is empty.';
  if (file.size > MAX_FILE_BYTES) return `This file has ${formatFileSize(file.size)}. The limit is 10 MB.`;
  return undefined;
}

/** Why the server did not take a file, in one sentence. */
export function whyFailed(error: unknown): string {
  const [message] = error instanceof ApiError ? Object.values(error.fieldErrors).flat() : [];
  return message ?? `${describeError(error).title}.`;
}
