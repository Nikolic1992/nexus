import { PaperclipIcon, XIcon } from 'lucide-react';
import { useRef, useState } from 'react';
import { Button } from '@/components/ui/button';
import { formatFileSize } from '@/lib/format';
import { acceptedFiles, whyRefused } from '../attachment-rules';

interface FilePickerProps {
  files: readonly File[];
  onChange: (files: File[]) => void;
}

export function FilePicker({ files, onChange }: FilePickerProps) {
  const input = useRef<HTMLInputElement>(null);
  const [refused, setRefused] = useState<{ name: string; reason: string }[]>([]);

  function add(chosen: File[]) {
    const checked = chosen.map((file) => ({ file, reason: whyRefused(file) }));
    setRefused(checked.flatMap(({ file, reason }) => (reason ? [{ name: file.name, reason }] : [])));
    onChange([...files, ...checked.filter(({ reason }) => !reason).map(({ file }) => file)]);
  }

  return (
    <div className="min-w-0 space-y-2">
      <input
        ref={input}
        type="file"
        multiple
        hidden
        accept={acceptedFiles}
        aria-label="Files to attach"
        onChange={(event) => {
          add([...(event.target.files ?? [])]);
          // Lets the same file be chosen again after it was removed.
          event.target.value = '';
        }}
      />
      <Button
        type="button"
        variant="outline"
        size="sm"
        onClick={() => {
          input.current?.click();
        }}
      >
        <PaperclipIcon aria-hidden />
        Attach files
      </Button>
      {files.length > 0 && (
        <ul aria-label="Files to send" className="flex flex-wrap gap-1.5">
          {files.map((file, index) => (
            <li
              key={`${file.name}-${index}`}
              className="flex max-w-full items-center gap-1.5 rounded-md bg-secondary pl-2.5 text-sm"
            >
              <span className="truncate">{file.name}</span>
              <span className="shrink-0 text-xs text-muted-foreground">{formatFileSize(file.size)}</span>
              <Button
                type="button"
                variant="ghost"
                size="icon-xs"
                aria-label={`Remove ${file.name}`}
                onClick={() => {
                  onChange(files.filter((_, other) => other !== index));
                }}
              >
                <XIcon aria-hidden />
              </Button>
            </li>
          ))}
        </ul>
      )}
      {refused.length > 0 && (
        <ul role="alert" className="space-y-1 text-sm text-tone-danger">
          {refused.map(({ name, reason }) => (
            <li key={name}>
              <span className="font-medium">{name}:</span> {reason}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
