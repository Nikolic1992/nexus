import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { cn } from 'cn';
import { BookmarkIcon, CheckIcon, ChevronDownIcon, TriangleAlertIcon } from 'lucide-react';
import { useState } from 'react';
import { ConfirmDialog } from '@/components/confirm-dialog';
import { serverErrors, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogTitle } from '@/components/ui/dialog';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { criteriaKey, fromSavedView, type ListSearch, toCriteria } from '../list-search';
import { deleteViewOptions, saveViewOptions } from '../mutations/ticket.mutations';
import { ticketQueries } from '../queries/ticket.options';
import type { SavedView } from '../schemas/ticket.schemas';

interface SavedViewsMenuProps {
  search: ListSearch;
  onChange: (changes: Partial<ListSearch>, options?: { replace: boolean }) => void;
}

type Task = { kind: 'save' } | { kind: 'rename' | 'delete'; view: SavedView };

/** A view keeps the filters and the order under a name. How the columns look belongs to the browser. */
export function SavedViewsMenu({ search, onChange }: SavedViewsMenuProps) {
  const queryClient = useQueryClient();
  const { data = [], error, isPending } = useQuery(ticketQueries.savedViews());
  const save = useMutation(saveViewOptions(queryClient));
  const remove = useMutation(deleteViewOptions(queryClient));
  const [task, setTask] = useState<Task>();

  const views = data.map((view) => ({
    view,
    search: view.filter ? fromSavedView(view.filter, view.sort) : undefined,
  }));
  const active = views.find(({ view }) => view.id === search.saved);
  const isChanged =
    active !== undefined &&
    (!active.search ||
      active.search.sort !== search.sort ||
      criteriaKey(toCriteria(active.search)) !== criteriaKey(toCriteria(search)));
  const current = { filter: toCriteria(search), sort: search.sort };

  const close = () => {
    setTask(undefined);
  };

  return (
    <>
      <DropdownMenu>
        <DropdownMenuTrigger asChild>
          <Button
            variant="outline"
            size="sm"
            aria-label={active ? `Saved views, ${active.view.name} open` : 'Saved views'}
            className={cn('max-w-52 font-normal', active && 'border-primary/50')}
          >
            <BookmarkIcon aria-hidden className="max-sm:hidden" />
            <span className="truncate">{active?.view.name ?? 'Saved views'}</span>
            {isChanged && <span className="text-muted-foreground">changed</span>}
            <ChevronDownIcon aria-hidden className="text-muted-foreground" />
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent
          align="end"
          className="max-h-[min(24rem,var(--radix-dropdown-menu-content-available-height))] w-64"
        >
          {views.map(({ view, search: saved }) => (
            <DropdownMenuItem
              key={view.id}
              onSelect={() => {
                if (saved) {
                  onChange({ ...saved, pageSize: search.pageSize, saved: view.id });
                } else {
                  setTask({ kind: 'delete', view });
                }
              }}
            >
              {!saved ? (
                <TriangleAlertIcon aria-label="Cannot be opened" />
              ) : (
                <CheckIcon aria-hidden className={cn(view !== active?.view && 'invisible')} />
              )}
              <span className="truncate">{view.name}</span>
              {view === active?.view && <span className="sr-only">(open)</span>}
            </DropdownMenuItem>
          ))}
          {views.length === 0 && (
            <DropdownMenuItem disabled>
              {error ? 'The views could not be loaded' : isPending ? 'Loading…' : 'Nothing saved yet'}
            </DropdownMenuItem>
          )}
          <DropdownMenuSeparator />
          <DropdownMenuItem
            onSelect={() => {
              save.reset();
              setTask({ kind: 'save' });
            }}
          >
            Save this view…
          </DropdownMenuItem>
          {active && (
            <>
              {isChanged && (
                <DropdownMenuItem
                  onSelect={() => {
                    save.mutate({ id: active.view.id, body: { name: active.view.name, ...current } });
                  }}
                >
                  Update “{active.view.name}”
                </DropdownMenuItem>
              )}
              {active.search && (
                <DropdownMenuItem
                  onSelect={() => {
                    save.reset();
                    setTask({ kind: 'rename', view: active.view });
                  }}
                >
                  Rename…
                </DropdownMenuItem>
              )}
              <DropdownMenuItem
                variant="destructive"
                onSelect={() => {
                  setTask({ kind: 'delete', view: active.view });
                }}
              >
                Delete…
              </DropdownMenuItem>
            </>
          )}
        </DropdownMenuContent>
      </DropdownMenu>
      {/* Updating has no dialog in which its failure could be shown. */}
      {!task && save.error && (
        <div className="basis-full">
          <FormError error={save.error} />
        </div>
      )}
      <Dialog open={task?.kind === 'save' || task?.kind === 'rename'} onOpenChange={close}>
        <DialogContent>
          {task?.kind === 'rename' ? (
            <NameForm
              title="Rename the view"
              description="Its filters and order stay as they were saved."
              name={task.view.name}
              onCancel={close}
              onSubmit={async (name) => {
                const saved = views.find(({ view }) => view.id === task.view.id)?.search;
                if (!saved) return;
                await save.mutateAsync({
                  id: task.view.id,
                  body: { name, filter: toCriteria(saved), sort: saved.sort },
                });
                close();
              }}
              error={save.error}
            />
          ) : (
            <NameForm
              title="Save this view"
              description="Keeps the filters, the search and the order. Only you can see it."
              name=""
              onCancel={close}
              onSubmit={async (name) => {
                const view = await save.mutateAsync({ body: { name, ...current } });
                onChange({ saved: view.id, page: search.page }, { replace: true });
                close();
              }}
              error={save.error}
            />
          )}
        </DialogContent>
      </Dialog>
      {task?.kind === 'delete' && (
        <ConfirmDialog
          open
          onOpenChange={() => {
            remove.reset();
            close();
          }}
          title={`Delete “${task.view.name}”?`}
          confirmLabel="Delete view"
          pendingLabel="Deleting…"
          isPending={remove.isPending}
          error={remove.error}
          onConfirm={() => {
            remove.mutate(task.view.id, {
              onSuccess: () => {
                if (search.saved === task.view.id) {
                  onChange({ saved: '', page: search.page }, { replace: true });
                }
                close();
              },
            });
          }}
        >
          {views.find(({ view }) => view.id === task.view.id)?.search
            ? 'The tickets stay as they are.'
            : 'It uses filters that no longer exist, so it cannot be opened. The tickets stay as they are.'}
        </ConfirmDialog>
      )}
    </>
  );
}

function NameForm({
  title,
  description,
  name,
  onCancel,
  onSubmit,
  error,
}: {
  title: string;
  description: string;
  name: string;
  onCancel: () => void;
  onSubmit: (name: string) => Promise<void>;
  error: unknown;
}) {
  const form = useAppForm({
    defaultValues: { name },
    validators: {
      onSubmit: ({ value }) => (value.name.trim() === '' ? { fields: { name: 'Enter a name.' } } : undefined),
    },
    onSubmit: async ({ value, formApi }) => {
      try {
        await onSubmit(value.name.trim());
      } catch (failure) {
        formApi.setErrorMap(serverErrors(failure));
      }
    },
  });

  return (
    <>
      <DialogTitle>{title}</DialogTitle>
      <DialogDescription>{description}</DialogDescription>
      <Form className="mt-4 space-y-4" onSubmit={() => form.handleSubmit()}>
        <FormError error={error} />
        <form.AppField name="name">
          {(field) => <field.TextField label="Name" maxLength={60} autoComplete="off" />}
        </form.AppField>
        <DialogFooter>
          <Button type="button" variant="outline" size="sm" onClick={onCancel}>
            Cancel
          </Button>
          <form.AppForm>
            <form.SubmitButton label="Save" pendingLabel="Saving…" size="sm" />
          </form.AppForm>
        </DialogFooter>
      </Form>
    </>
  );
}
