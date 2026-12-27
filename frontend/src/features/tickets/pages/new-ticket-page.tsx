import { useSelector } from '@tanstack/react-form';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useNavigate } from 'react-router';
import { ErrorState } from '@/components/error-state';
import { serverErrors, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { Page } from '@/components/layout/page';
import { Button } from '@/components/ui/button';
import { RequesterField } from '@/features/directory/components/requester-field';
import { directoryQueries } from '@/features/directory/queries/directory.options';
import { ArticleSuggestions } from '@/features/knowledge/components/article-suggestions';
import { fromDateTimeInput } from '@/lib/format';
import type { CreateTicketBody } from '../api/tickets.api';
import { whyFailed } from '../attachment-rules';
import { FilePicker } from '../components/file-picker';
import { createTicketOptions, type FailedFile } from '../mutations/ticket.mutations';
import { withNotice } from '../notice';
import { type CreateTicketForm, createTicketFormSchema } from '../schemas/ticket-form.schemas';
import { ticketPriorities } from '../schemas/ticket.schemas';
import { useIdempotencyKey } from '../use-idempotency-key';

const emptyForm: CreateTicketForm = {
  subject: '',
  description: '',
  departmentId: '',
  categoryId: '',
  priority: 'Medium',
  requesterId: '',
  teamId: '',
  assigneeId: '',
  dueAt: '',
  tags: [],
};

export function NewTicketPage() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const departments = useQuery(directoryQueries.departments());
  const { data: categories = [] } = useQuery(directoryQueries.categories());
  const { data: teams = [] } = useQuery(directoryQueries.teams());
  const { data: tags = [] } = useQuery(directoryQueries.tags());
  const [files, setFiles] = useState<File[]>([]);
  const create = useMutation(createTicketOptions(queryClient));
  const idempotency = useIdempotencyKey();

  const form = useAppForm({
    defaultValues: emptyForm,
    validators: { onSubmit: createTicketFormSchema },
    onSubmit: async ({ value, formApi }) => {
      const body = toBody(createTicketFormSchema.parse(value), worksHere(value.departmentId));
      try {
        const { ticket, failedFiles } = await create.mutateAsync({
          body,
          key: idempotency.keyFor(body),
          files,
        });
        await navigate(`/tickets/${ticket.id}`, withNotice(describeResult(ticket.number, failedFiles)));
      } catch (error) {
        formApi.setErrorMap(serverErrors(error));
      }
    },
  });

  const departmentId = useSelector(form.store, (state) => state.values.departmentId);
  const teamId = useSelector(form.store, (state) => state.values.teamId);
  const department = departments.data?.find(({ id }) => id === departmentId);
  const handlesTicket = worksHere(departmentId);
  const { data: people = [] } = useQuery({
    ...directoryQueries.assignees({ departmentId, teamId: teamId || undefined }),
    enabled: handlesTicket,
  });

  function worksHere(id: string): boolean {
    return departments.data?.find((choice) => choice.id === id)?.worksHere ?? false;
  }

  if (departments.error && !departments.data) {
    return (
      <Page title="New ticket">
        <ErrorState
          error={departments.error}
          onRetry={() => void departments.refetch()}
          isRetrying={departments.isFetching}
        />
      </Page>
    );
  }

  return (
    <Page
      title="New ticket"
      description="Describe what you need. The department you choose will take it from there."
    >
      {/* Suggestions come last for the keyboard, and stand below or beside the subject for the eye. */}
      <Form
        className="grid max-w-3xl grid-cols-[minmax(0,1fr)] gap-x-8 xl:max-w-none xl:grid-cols-[minmax(0,1fr)_15rem]"
        onSubmit={() => form.handleSubmit()}
      >
        <div className="space-y-6">
          <FormError error={create.error} />
          <form.AppField name="subject">
            {(field) => (
              <field.TextField
                label="Subject"
                description="A short summary, as you would tell a colleague."
              />
            )}
          </form.AppField>
        </div>
        <div className="row-start-3 space-y-6 xl:row-start-2 xl:mt-4">
          <div className="space-y-4">
            <form.AppField name="description">
              {(field) => (
                <field.TextAreaField
                  label="Description"
                  rows={7}
                  description="What happened, what you expected and since when."
                />
              )}
            </form.AppField>
            <div className="grid items-start gap-4 sm:grid-cols-3">
              <form.AppField
                name="departmentId"
                listeners={{
                  onChange: () => {
                    form.setFieldValue('categoryId', '');
                    form.setFieldValue('teamId', '');
                    form.setFieldValue('assigneeId', '');
                  },
                }}
              >
                {(field) => (
                  <field.SelectField
                    label="Department"
                    placeholder={departments.isPending ? 'Loading…' : 'Choose a department'}
                    disabled={departments.isPending}
                    description={department?.description ?? undefined}
                    options={(departments.data ?? []).map(({ id, name }) => ({ value: id, label: name }))}
                  />
                )}
              </form.AppField>
              <form.AppField name="categoryId">
                {(field) => (
                  <field.SelectField
                    label="Category"
                    placeholder="Not sure"
                    disabled={!departmentId}
                    options={categories
                      .filter((category) => category.departmentId === departmentId)
                      .map(({ id, name }) => ({ value: id, label: name }))}
                  />
                )}
              </form.AppField>
              <form.AppField name="priority">
                {(field) => (
                  <field.SelectField
                    label="Priority"
                    options={ticketPriorities.map((priority) => ({ value: priority, label: priority }))}
                  />
                )}
              </form.AppField>
            </div>
            <FilePicker files={files} onChange={setFiles} />
          </div>

          {handlesTicket && (
            <fieldset className="space-y-4 rounded-lg border bg-card p-4">
              <legend className="float-left w-full font-semibold">Handling</legend>
              <p className="clear-both text-sm text-muted-foreground">
                You handle tickets of {department?.name}, so you can plan this one now. All of this is
                optional.
              </p>
              <form.AppField name="requesterId">
                {() => (
                  <RequesterField
                    label="On behalf of"
                    description="Leave empty if the request is your own."
                  />
                )}
              </form.AppField>
              <div className="grid items-start gap-4 sm:grid-cols-2">
                <form.AppField
                  name="teamId"
                  listeners={{
                    onChange: () => {
                      form.setFieldValue('assigneeId', '');
                    },
                  }}
                >
                  {(field) => (
                    <field.SelectField
                      label="Team"
                      placeholder="No team"
                      options={teams
                        .filter((team) => team.departmentId === departmentId)
                        .map(({ id, name }) => ({ value: id, label: name }))}
                    />
                  )}
                </form.AppField>
                <form.AppField name="assigneeId">
                  {(field) => (
                    <field.SelectField
                      label="Assignee"
                      placeholder="Nobody"
                      options={people.map(({ id, displayName }) => ({ value: id, label: displayName }))}
                    />
                  )}
                </form.AppField>
                <form.AppField name="dueAt">
                  {(field) => <field.TextField label="Due" type="datetime-local" />}
                </form.AppField>
                <form.AppField name="tags">
                  {(field) => (
                    <field.TagsField
                      label="Tags"
                      suggestions={tags}
                      description="Press Enter after each tag."
                    />
                  )}
                </form.AppField>
              </div>
            </fieldset>
          )}

          <div className="flex gap-2">
            <form.AppForm>
              <form.SubmitButton label="Create ticket" pendingLabel="Creating…" />
              <form.LeaveGuard what="What you have written" hasMore={files.length > 0} />
            </form.AppForm>
            <Button asChild variant="ghost">
              <Link to="/tickets">Cancel</Link>
            </Button>
          </div>
        </div>
        <form.Subscribe selector={(state) => state.values.subject}>
          {(subject) => (
            <ArticleSuggestions
              subject={subject}
              className="row-start-2 my-1 h-6 xl:col-start-2 xl:row-span-2 xl:row-start-1 xl:my-0 xl:h-auto"
            />
          )}
        </form.Subscribe>
      </Form>
    </Page>
  );
}

/** Handling fields are left out where the API refuses them, even if they were filled in before. */
function toBody(form: CreateTicketForm, withHandling: boolean): CreateTicketBody {
  const { subject, description, departmentId, priority } = form;

  return {
    subject,
    description,
    departmentId,
    priority,
    ...(form.categoryId && { categoryId: form.categoryId }),
    ...(withHandling && {
      ...(form.requesterId && { requesterId: form.requesterId }),
      ...(form.teamId && { teamId: form.teamId }),
      ...(form.assigneeId && { assigneeId: form.assigneeId }),
      ...(form.dueAt && { dueAt: fromDateTimeInput(form.dueAt) ?? undefined }),
      ...(form.tags.length > 0 && { tags: form.tags }),
    }),
  };
}

function describeResult(number: string, failed: readonly FailedFile[]): string {
  const problems = failed.map(({ file, error }) => `${file.name} was not attached: ${whyFailed(error)}`);
  return [`${number} was created.`, ...problems].join(' ');
}
