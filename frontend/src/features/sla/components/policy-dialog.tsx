import { useSelector } from '@tanstack/react-form';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { PlusIcon, XIcon } from 'lucide-react';
import { serverErrors, submitAfresh, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { directoryQueries } from '@/features/directory/queries/directory.options';
import { PriorityMark } from '@/features/tickets/components/ticket-badges';
import { slaKinds, ticketPriorities } from '@/features/tickets/schemas/ticket.schemas';
import { slaKindLabels } from '@/features/tickets/sla';
import { triggerLabels } from '../labels';
import { deletePolicyOptions, savePolicyOptions } from '../mutations/sla.mutations';
import { optionsWith } from '@/components/managed/options-with';
import { slaQueries } from '../queries/sla.options';
import {
  MAX_ESCALATIONS,
  NAME_MAX_LENGTH,
  policyFormSchema,
  toPolicyBody,
  toPolicyForm,
} from '../schemas/sla-form.schemas';
import { escalationTriggers, type SlaPolicy } from '../schemas/sla.schemas';
import { useVersionedSave } from '@/components/managed/use-versioned-save';
import { WORKING_TIME_HINT } from '../working-time';
import { ConflictNotice } from '@/components/managed/conflict-notice';
import { EditorFooter } from '@/components/managed/editor-footer';
import { GroupError } from '@/components/managed/group-error';

interface PolicyDialogProps {
  /** Undefined for a new policy. */
  policy: SlaPolicy | undefined;
  onClose: () => void;
}

export function PolicyDialog({ policy, onClose }: PolicyDialogProps) {
  return (
    <Dialog open onOpenChange={onClose}>
      <DialogContent className="sm:max-w-3xl">
        <DialogTitle>{policy ? `Edit “${policy.name}”` : 'New SLA policy'}</DialogTitle>
        <DialogDescription>
          Applies to open tickets at once. Working time that a ticket has already used stays used.
        </DialogDescription>
        <PolicyForm policy={policy} onClose={onClose} />
      </DialogContent>
    </Dialog>
  );
}

function PolicyForm({ policy, onClose }: PolicyDialogProps) {
  const queryClient = useQueryClient();
  const { data: departments = [] } = useQuery(directoryQueries.departments());
  const { data: teams = [] } = useQuery(directoryQueries.teams());
  const { data: hours } = useQuery(slaQueries.businessHoursList());
  const { submit, error, theirs, dismissTheirs } = useVersionedSave({
    item: policy,
    options: savePolicyOptions(queryClient),
    load: (id) => queryClient.query({ ...slaQueries.policy(id), staleTime: 0 }),
  });

  const form = useAppForm({
    defaultValues: toPolicyForm(policy),
    validators: { onSubmit: policyFormSchema },
    onSubmit: async ({ value, formApi }) => {
      try {
        if (await submit(toPolicyBody(value))) onClose();
      } catch (failure) {
        formApi.setErrorMap(serverErrors(failure));
      }
    },
  });
  const departmentId = useSelector(form.store, (state) => state.values.departmentId);
  const teamsHere = teams.filter((team) => team.departmentId === departmentId);

  return (
    <Form className="mt-5 space-y-5" onSubmit={() => submitAfresh(form)}>
      <FormError error={error} />
      {theirs && (
        <ConflictNotice
          key={theirs.version}
          onTakeTheirs={() => {
            form.reset(toPolicyForm(theirs), { keepDefaultValues: true });
            dismissTheirs();
          }}
        />
      )}
      <div className="grid gap-4 sm:grid-cols-2">
        <form.AppField name="name">
          {(field) => <field.TextField label="Name" maxLength={NAME_MAX_LENGTH} autoComplete="off" />}
        </form.AppField>
        <form.AppField
          name="departmentId"
          listeners={{
            onChange: () => {
              // Teams belong to a department.
              form.setFieldValue('escalations', (all) => all.map((one) => ({ ...one, teamId: '' })));
            },
          }}
        >
          {(field) => (
            <field.SelectField
              label="Department"
              placeholder="All others, without a policy of their own"
              options={optionsWith(departments, policy?.department)}
            />
          )}
        </form.AppField>
        <form.AppField name="businessHoursId">
          {(field) => (
            <field.SelectField
              label="Business hours"
              placeholder="Choose…"
              options={optionsWith(hours?.items ?? [], policy?.businessHours)}
            />
          )}
        </form.AppField>
        <form.AppField name="warningPercent">
          {(field) => (
            <field.TextField
              label="Warn when this much is used, in %"
              inputMode="numeric"
              autoComplete="off"
            />
          )}
        </form.AppField>
      </div>

      <fieldset>
        <legend className="text-sm font-medium">Targets</legend>
        <p className="mb-3 text-sm text-muted-foreground">
          Working time from the opening of the ticket. {WORKING_TIME_HINT} Leave a field empty to measure
          nothing.
        </p>
        <div className="grid grid-cols-[5.5rem_1fr_1fr] items-start gap-x-3 gap-y-2">
          <span aria-hidden />
          {slaKinds.map((kind) => (
            <span key={kind} aria-hidden className="text-xs text-muted-foreground">
              {slaKindLabels[kind]}
            </span>
          ))}
          {ticketPriorities.map((priority) => (
            <TargetRow key={priority} label={<PriorityMark priority={priority} />}>
              <form.AppField name={`targets.${priority}.firstResponse`}>
                {(field) => (
                  <field.TextField label={`First response, ${priority}`} isLabelHidden autoComplete="off" />
                )}
              </form.AppField>
              <form.AppField name={`targets.${priority}.resolution`}>
                {(field) => (
                  <field.TextField label={`Resolution, ${priority}`} isLabelHidden autoComplete="off" />
                )}
              </form.AppField>
            </TargetRow>
          ))}
        </div>
        <form.Field name="targets">{(field) => <GroupError errors={field.state.meta.errors} />}</form.Field>
      </fieldset>

      <form.Field name="escalations" mode="array">
        {(field) => (
          <fieldset className="space-y-3">
            <legend className="text-sm font-medium">Escalations</legend>
            <p className="-mt-2 text-sm text-muted-foreground">
              What happens to a ticket whose target is still open then. A priority is only ever raised.
              {!departmentId && ' Only the policy of a department can hand tickets to a team.'}
            </p>
            {field.state.value.map((_, index) => (
              <div
                key={index}
                role="group"
                aria-label={`Escalation ${index + 1}`}
                className="grid grid-cols-[1fr_1fr_auto] items-end gap-3 rounded-md border p-3 sm:grid-cols-[1fr_1fr_1fr_1fr_auto]"
              >
                <form.AppField name={`escalations[${index}].kind`}>
                  {(part) => (
                    <part.SelectField
                      label="Target"
                      options={slaKinds.map((kind) => ({ value: kind, label: slaKindLabels[kind] }))}
                    />
                  )}
                </form.AppField>
                <form.AppField name={`escalations[${index}].trigger`}>
                  {(part) => (
                    <part.SelectField
                      label="When"
                      options={escalationTriggers.map((trigger) => ({
                        value: trigger,
                        label: triggerLabels[trigger],
                      }))}
                    />
                  )}
                </form.AppField>
                <Button
                  type="button"
                  variant="ghost"
                  size="icon"
                  aria-label={`Remove escalation ${index + 1}`}
                  className="text-muted-foreground sm:order-last"
                  onClick={() => {
                    field.removeValue(index);
                  }}
                >
                  <XIcon aria-hidden />
                </Button>
                <form.AppField name={`escalations[${index}].teamId`}>
                  {(part) => (
                    <part.SelectField
                      label="Hand to team"
                      placeholder="No change"
                      disabled={!departmentId}
                      options={optionsWith(
                        teamsHere,
                        departmentId === policy?.department?.id
                          ? policy.escalations.find(({ team }) => team?.id === part.state.value)?.team
                          : null,
                      )}
                    />
                  )}
                </form.AppField>
                <form.AppField name={`escalations[${index}].priority`}>
                  {(part) => (
                    <part.SelectField
                      label="Raise priority to"
                      placeholder="No change"
                      options={ticketPriorities
                        .filter((priority) => priority !== 'Low')
                        .map((priority) => ({ value: priority, label: priority }))}
                    />
                  )}
                </form.AppField>
              </div>
            ))}
            <GroupError errors={field.state.meta.errors} />
            {field.state.value.length < MAX_ESCALATIONS && (
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => {
                  field.pushValue({ kind: 'Resolution', trigger: 'Breached', teamId: '', priority: '' });
                }}
              >
                <PlusIcon aria-hidden />
                Add an escalation
              </Button>
            )}
          </fieldset>
        )}
      </form.Field>

      <EditorFooter
        onCancel={onClose}
        deletion={
          policy && {
            target: policy,
            options: deletePolicyOptions(queryClient),
            title: `Delete “${policy.name}”?`,
            consequence: policy.department
              ? 'Open tickets go over to the policy for all other departments, if there is one. Missed deadlines stay on record.'
              : 'Open tickets that no other policy covers are no longer measured. Missed deadlines stay on record.',
            confirmLabel: 'Delete policy',
            onDeleted: onClose,
          }
        }
      >
        <form.AppForm>
          <form.SubmitButton
            label={theirs ? 'Replace their version' : policy ? 'Save changes' : 'Create policy'}
            pendingLabel="Saving…"
            size="sm"
          />
        </form.AppForm>
      </EditorFooter>
    </Form>
  );
}

function TargetRow({ label, children }: { label: React.ReactNode; children: React.ReactNode }) {
  return (
    <>
      <span className="flex h-9 items-center text-sm">{label}</span>
      {children}
    </>
  );
}
