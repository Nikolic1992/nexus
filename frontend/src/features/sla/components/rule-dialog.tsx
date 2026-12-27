import { useSelector } from '@tanstack/react-form';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { serverErrors, submitAfresh, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { LabelledCheckbox } from '@/components/form/labelled-checkbox';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { directoryQueries } from '@/features/directory/queries/directory.options';
import { PriorityMark } from '@/features/tickets/components/ticket-badges';
import { ticketPriorities } from '@/features/tickets/schemas/ticket.schemas';
import { deleteRuleOptions, saveRuleOptions } from '../mutations/sla.mutations';
import { optionsWith } from '@/components/managed/options-with';
import { slaQueries } from '../queries/sla.options';
import { NAME_MAX_LENGTH, ruleFormSchema, toRuleBody, toRuleForm } from '../schemas/sla-form.schemas';
import type { WorkflowRule } from '../schemas/sla.schemas';
import { useVersionedSave } from '@/components/managed/use-versioned-save';
import { ConflictNotice } from '@/components/managed/conflict-notice';
import { EditorFooter } from '@/components/managed/editor-footer';
import { GroupError } from '@/components/managed/group-error';

interface RuleDialogProps {
  /** Undefined for a new rule. */
  rule: WorkflowRule | undefined;
  onClose: () => void;
}

export function RuleDialog({ rule, onClose }: RuleDialogProps) {
  return (
    <Dialog open onOpenChange={onClose}>
      <DialogContent className="sm:max-w-2xl">
        <DialogTitle>{rule ? `Edit “${rule.name}”` : 'New workflow rule'}</DialogTitle>
        <DialogDescription>
          Runs a few seconds after somebody opens a ticket, or changes it so that the conditions begin to
          hold. Existing tickets are left alone.
        </DialogDescription>
        <RuleForm rule={rule} onClose={onClose} />
      </DialogContent>
    </Dialog>
  );
}

function RuleForm({ rule, onClose }: RuleDialogProps) {
  const queryClient = useQueryClient();
  const { submit, error, theirs, dismissTheirs } = useVersionedSave({
    item: rule,
    options: saveRuleOptions(queryClient),
    load: (id) => queryClient.query({ ...slaQueries.rule(id), staleTime: 0 }),
  });

  const form = useAppForm({
    defaultValues: toRuleForm(rule),
    validators: { onSubmit: ruleFormSchema },
    onSubmit: async ({ value, formApi }) => {
      try {
        if (await submit(toRuleBody(value))) onClose();
      } catch (failure) {
        formApi.setErrorMap(serverErrors(failure));
      }
    },
  });
  const departmentId = useSelector(form.store, (state) => state.values.departmentId);
  const teamId = useSelector(form.store, (state) => state.values.teamId);
  const { data: departments = [] } = useQuery(directoryQueries.departments());
  const { data: categories = [] } = useQuery(directoryQueries.categories());
  const { data: teams = [] } = useQuery(directoryQueries.teams());
  const { data: people = [] } = useQuery({
    ...directoryQueries.assignees({ departmentId, teamId }),
    enabled: departmentId !== '' && teamId !== '',
  });
  // What the rule has now is offered only where it still belongs.
  const isSameDepartment = departmentId === (rule?.department?.id ?? '');
  const assignee = rule?.assignee && { id: rule.assignee.id, name: rule.assignee.displayName };

  return (
    <Form className="mt-5 space-y-5" onSubmit={() => submitAfresh(form)}>
      <FormError error={error} />
      {theirs && (
        <ConflictNotice
          key={theirs.version}
          onTakeTheirs={() => {
            form.reset(toRuleForm(theirs), { keepDefaultValues: true });
            dismissTheirs();
          }}
        />
      )}
      <div className="grid gap-4 sm:grid-cols-[1fr_8rem]">
        <form.AppField name="name">
          {(field) => <field.TextField label="Name" maxLength={NAME_MAX_LENGTH} autoComplete="off" />}
        </form.AppField>
        <form.AppField name="position">
          {(field) => <field.TextField label="Position" inputMode="numeric" autoComplete="off" />}
        </form.AppField>
      </div>
      <p className="-mt-3 text-sm text-muted-foreground">
        Rules run from the lowest position to the highest, so a later one has the last word.
      </p>

      <fieldset className="space-y-4">
        <legend className="mb-3 font-medium">When a ticket is like this</legend>
        <form.Field name="priorities">
          {(field) => (
            <div role="group" aria-labelledby="rule-priorities" className="space-y-1.5">
              <p id="rule-priorities" className="text-sm font-medium">
                Priority is one of
              </p>
              <div className="flex flex-wrap gap-x-5 gap-y-1">
                {ticketPriorities.map((priority) => (
                  <LabelledCheckbox
                    key={priority}
                    checked={field.state.value.includes(priority)}
                    onChange={(isChecked) => {
                      const others = field.state.value.filter((other) => other !== priority);
                      field.handleChange(isChecked ? [...others, priority] : others);
                    }}
                  >
                    <PriorityMark priority={priority} />
                  </LabelledCheckbox>
                ))}
              </div>
              <GroupError errors={field.state.meta.errors} />
            </div>
          )}
        </form.Field>
        <div className="grid gap-4 sm:grid-cols-2">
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
                placeholder="Any"
                options={optionsWith(departments, rule?.department)}
              />
            )}
          </form.AppField>
          <form.AppField name="categoryId">
            {(field) => (
              <field.SelectField
                label="Category"
                placeholder="Any"
                disabled={!departmentId && !field.state.value}
                options={optionsWith(
                  categories.filter((category) => !departmentId || category.departmentId === departmentId),
                  isSameDepartment ? rule?.category : null,
                )}
              />
            )}
          </form.AppField>
        </div>
      </fieldset>

      <fieldset>
        <legend className="mb-3 font-medium">Do this</legend>
        <div className="grid gap-4 sm:grid-cols-2">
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
                label="Hand to team"
                placeholder={departmentId ? 'Keep the team' : 'Needs a department'}
                disabled={!departmentId}
                options={optionsWith(
                  teams.filter((team) => team.departmentId === departmentId),
                  isSameDepartment ? rule?.team : null,
                )}
              />
            )}
          </form.AppField>
          <form.AppField name="assigneeId">
            {(field) => (
              <field.SelectField
                label="Assign to"
                placeholder={teamId ? 'Nobody in particular' : 'Needs a team'}
                disabled={!teamId}
                options={optionsWith(
                  people.map(({ id, displayName }) => ({ id, name: displayName })),
                  isSameDepartment && teamId === rule?.team?.id ? assignee : null,
                )}
              />
            )}
          </form.AppField>
          <form.AppField name="setPriority">
            {(field) => (
              <field.SelectField
                label="Set priority to"
                placeholder="Keep the priority"
                options={ticketPriorities.map((priority) => ({ value: priority, label: priority }))}
              />
            )}
          </form.AppField>
        </div>
      </fieldset>

      <form.Field name="isActive">
        {(field) => (
          <LabelledCheckbox
            checked={field.state.value}
            onChange={(isChecked) => {
              field.handleChange(isChecked);
            }}
            className="font-medium"
          >
            Switched on
          </LabelledCheckbox>
        )}
      </form.Field>

      <EditorFooter
        onCancel={onClose}
        deletion={
          rule && {
            target: rule,
            options: deleteRuleOptions(queryClient),
            title: `Delete “${rule.name}”?`,
            consequence:
              'The list of its runs is deleted as well. What it did to tickets stays in their activity.',
            confirmLabel: 'Delete rule',
            onDeleted: onClose,
          }
        }
      >
        <form.AppForm>
          <form.SubmitButton
            label={theirs ? 'Replace their version' : rule ? 'Save changes' : 'Create rule'}
            pendingLabel="Saving…"
            size="sm"
          />
        </form.AppForm>
      </EditorFooter>
    </Form>
  );
}
