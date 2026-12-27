import { useSelector } from '@tanstack/react-form';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { serverErrors, submitAfresh, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { LabelledCheckbox } from '@/components/form/labelled-checkbox';
import { ConflictNotice } from '@/components/managed/conflict-notice';
import { EditorFooter } from '@/components/managed/editor-footer';
import { useVersionedSave } from '@/components/managed/use-versioned-save';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { counted } from '../labels';
import { saveDepartmentOptions } from '../mutations/administration.mutations';
import { administrationQueries } from '../queries/administration.options';
import {
  type DepartmentForm as FormValues,
  departmentFormSchema,
  KEY_MAX_LENGTH,
  NAME_MAX_LENGTH,
} from '../schemas/administration-form.schemas';
import type { ManagedDepartment } from '../schemas/administration.schemas';
import { Blocked, Consequences } from './consequences';
import { OpenTicketsLink } from './tickets-link';

interface DepartmentDialogProps {
  /** Undefined for a new department. */
  department: ManagedDepartment | undefined;
  onClose: () => void;
}

export function DepartmentDialog({ department, onClose }: DepartmentDialogProps) {
  return (
    <Dialog open onOpenChange={onClose}>
      <DialogContent className="sm:max-w-xl">
        <DialogTitle>{department ? `Edit “${department.name}”` : 'New department'}</DialogTitle>
        <DialogDescription>
          {department
            ? 'People choose a department when they ask for something.'
            : 'People can choose it at once. Add a team afterwards: until then only administrators see its tickets.'}
        </DialogDescription>
        <DepartmentForm department={department} onClose={onClose} />
      </DialogContent>
    </Dialog>
  );
}

function toForm(department: ManagedDepartment | undefined): FormValues {
  return {
    key: department?.key ?? '',
    name: department?.name ?? '',
    description: department?.description ?? '',
    isActive: department?.isActive ?? true,
  };
}

function DepartmentForm({ department, onClose }: DepartmentDialogProps) {
  const queryClient = useQueryClient();
  const { submit, error, base, theirs, dismissTheirs } = useVersionedSave({
    item: department,
    options: saveDepartmentOptions(queryClient),
    load: (id) => queryClient.query({ ...administrationQueries.department(id), staleTime: 0 }),
  });
  const form = useAppForm({
    defaultValues: toForm(department),
    validators: { onSubmit: departmentFormSchema },
    onSubmit: async ({ value, formApi }) => {
      const { key, name, description, isActive } = departmentFormSchema.parse(value);
      try {
        if (await submit({ key, name, description: description || null, isActive })) onClose();
      } catch (failure) {
        formApi.setErrorMap(serverErrors(failure));
      }
    },
  });
  const isActive = useSelector(form.store, (state) => state.values.isActive);
  const isLeaving = base !== undefined && base.isActive && !isActive;
  const impact = useQuery({
    ...administrationQueries.departmentImpact(base?.id ?? ''),
    enabled: isLeaving,
  });
  const blocker = impact.data?.blocker;

  return (
    <Form className="mt-5 space-y-5" onSubmit={() => submitAfresh(form)}>
      <FormError error={error} />
      {theirs && (
        <ConflictNotice
          key={theirs.version}
          onTakeTheirs={() => {
            form.reset(toForm(theirs), { keepDefaultValues: true });
            dismissTheirs();
          }}
        />
      )}
      <div className="grid gap-4 sm:grid-cols-[1fr_9rem]">
        <form.AppField name="name">
          {(field) => <field.TextField label="Name" maxLength={NAME_MAX_LENGTH} autoComplete="off" />}
        </form.AppField>
        {department ? (
          <div className="space-y-1.5">
            <p className="text-sm font-medium">Code</p>
            <p className="flex h-9 items-center text-muted-foreground">{department.key}</p>
          </div>
        ) : (
          <form.AppField name="key">
            {(field) => (
              <field.TextField
                label="Code"
                maxLength={KEY_MAX_LENGTH}
                autoComplete="off"
                description="Cannot be changed later"
              />
            )}
          </form.AppField>
        )}
      </div>
      <form.AppField name="description">
        {(field) => (
          <field.TextAreaField
            label="Description"
            rows={2}
            description="Shown to people who choose where their request goes."
          />
        )}
      </form.AppField>
      {department && (
        <form.Field name="isActive">
          {(field) => (
            <LabelledCheckbox
              checked={field.state.value}
              onChange={(isChecked) => {
                field.handleChange(isChecked);
              }}
              className="font-medium"
            >
              Accepts new tickets
            </LabelledCheckbox>
          )}
        </form.Field>
      )}
      {isLeaving &&
        (blocker ? (
          <Blocked>
            {blocker}{' '}
            {(impact.data?.openTickets ?? 0) > 0 && (
              <OpenTicketsLink search={{ departmentId: [base.id] }}>Show them</OpenTicketsLink>
            )}
          </Blocked>
        ) : (
          <Consequences title="Nobody can ask this department for anything any more" query={impact}>
            {({ people, workflowRules, slaPolicies, savedViews, articles }) => [
              'Its finished tickets stay where they are, and the same people see them.',
              people > 0 && `${counted(people, 'person works', 'people work')} here and stay in the teams.`,
              workflowRules > 0 &&
                `${counted(workflowRules, 'workflow rule')} for this department ${workflowRules === 1 ? 'has' : 'have'} nothing to do any more.`,
              slaPolicies > 0 &&
                `${counted(slaPolicies, 'SLA policy', 'SLA policies')} for this department ${slaPolicies === 1 ? 'stays' : 'stay'}, and ${slaPolicies === 1 ? 'measures' : 'measure'} nothing new.`,
              savedViews > 0 &&
                `${counted(savedViews, 'saved view')} ${savedViews === 1 ? 'filters' : 'filter'} by this department and ${savedViews === 1 ? 'keeps' : 'keep'} working.`,
              articles > 0 &&
                `${counted(articles, 'help article')} of this department can still be read and edited.`,
            ]}
          </Consequences>
        ))}
      <EditorFooter onCancel={onClose}>
        <form.AppForm>
          <form.SubmitButton
            label={
              theirs
                ? 'Replace their version'
                : isLeaving
                  ? 'Deactivate department'
                  : department
                    ? 'Save changes'
                    : 'Create department'
            }
            pendingLabel="Saving…"
            size="sm"
            variant={isLeaving ? 'destructive' : 'default'}
            disabled={isLeaving && (impact.data === undefined || impact.isFetching || Boolean(blocker))}
          />
        </form.AppForm>
      </EditorFooter>
    </Form>
  );
}
