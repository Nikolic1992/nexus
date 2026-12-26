import { whyFailed } from '../attachment-rules';
import type { FailedFile } from '../mutations/ticket.mutations';

/** The message itself has arrived, so only the files are left to repeat. */
export function FailedFiles({ files }: { files: readonly FailedFile[] }) {
  if (files.length === 0) return null;

  return (
    <div role="alert" className="rounded-md bg-tone-warning-surface p-3 text-sm text-tone-warning">
      <p className="font-medium">Your text was saved, but not every file could be attached.</p>
      <ul className="mt-1 space-y-0.5">
        {files.map(({ file, error }, index) => (
          <li key={`${file.name}-${index}`}>
            <span className="font-medium">{file.name}:</span> {whyFailed(error)}
          </li>
        ))}
      </ul>
      <p className="mt-1">You can attach them to another message.</p>
    </div>
  );
}
