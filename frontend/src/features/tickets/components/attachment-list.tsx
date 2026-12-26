import { useMutation } from '@tanstack/react-query';
import { DownloadIcon, LockIcon } from 'lucide-react';
import { FormError } from '@/components/form/form-error';
import { formatFileSize } from '@/lib/format';
import { downloadAttachmentOptions } from '../mutations/ticket.mutations';
import type { TicketAttachment } from '../schemas/ticket.schemas';

export function AttachmentList({ attachments }: { attachments: readonly TicketAttachment[] }) {
  const download = useMutation(downloadAttachmentOptions());
  if (attachments.length === 0) return null;

  return (
    <div className="space-y-2">
      <ul className="flex flex-wrap gap-1.5">
        {attachments.map((attachment) => (
          <li key={attachment.id} className="max-w-full">
            <button
              type="button"
              aria-label={`Download ${attachment.fileName}`}
              disabled={download.isPending && download.variables.id === attachment.id}
              className="flex h-8 max-w-full items-center gap-2 rounded-md border bg-background px-2.5 text-sm outline-none hover:bg-accent focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:opacity-50"
              onClick={() => {
                download.mutate(attachment);
              }}
            >
              {attachment.isInternal ? (
                <LockIcon aria-label="Internal" className="size-3.5 shrink-0 text-tone-warning-solid" />
              ) : (
                <DownloadIcon aria-hidden className="size-3.5 shrink-0 text-muted-foreground" />
              )}
              <span className="truncate">{attachment.fileName}</span>
              <span className="shrink-0 text-xs text-muted-foreground">
                {formatFileSize(attachment.sizeBytes)}
              </span>
            </button>
          </li>
        ))}
      </ul>
      <FormError error={download.error} />
    </div>
  );
}
