import { useSelector } from '@tanstack/react-form';
import type { UseMutationOptions } from '@tanstack/react-query';
import { useQuery } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { serverErrors, submitAfresh, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { LabelledCheckbox } from '@/components/form/labelled-checkbox';
import { ConflictNotice } from '@/components/managed/conflict-notice';
import { EditorFooter } from '@/components/managed/editor-footer';
import { type Save, useVersionedSave } from '@/components/managed/use-versioned-save';
import { directoryQueries } from '@/features/directory/queries/directory.options';
import type { InDepartmentBody } from '../api/administration.api';
import {
  type InDepartmentForm as FormValues,
  inDepartmentFormSchema,
  NAME_MAX_LENGTH,
} from '../schemas/administration-form.schemas';

interface Item {
  id: string;
  version: number;
  name: string;
  department: { id: string; name: string };
  isActive: boolean;
}

interface InDepartmentFormProps<TItem extends Item> {
  /** Undefined for a new one. */
  item: TItem | undefined;
  /** "team" or "category". */
  noun: string;
  options: UseMutationOptions<TItem, Error, Save<InDepartmentBody>>;
  load: (id: string) => Promise<TItem>;
  /** What a deactivation would do, and whether it may go ahead. */
  warning: { isReady: boolean; content: ReactNode };
  /** Tells the dialog, which then asks the server for the numbers in the warning. */
  onLeavingChange: (isLeaving: boolean) => void;
  onClose: () => void;
}

/** Teams and categories are edited alike: they have a name, belong to one department and can be retired. */
export function InDepartmentForm<TItem extends Item>({
  item,
  noun,
  options,
  load,
  warning,
  onLeavingChange,
  onClose,
}: InDepartmentFormProps<TItem>) {
  const { submit, error, base, theirs, dismissTheirs } = useVersionedSave({ item, options, load });
  const { data: departments = [] } = useQuery(directoryQueries.departments());
  const form = useAppForm({
    defaultValues: toForm(item),
    validators: { onSubmit: inDepartmentFormSchema },
    onSubmit: async ({ value, formApi }) => {
      try {
        if (await submit(inDepartmentFormSchema.parse(value))) onClose();
      } catch (failure) {
        formApi.setErrorMap(serverErrors(failure));
      }
    },
  });
  const isActive = useSelector(form.store, (state) => state.values.isActive);
  const isLeaving = base !== undefined && base.isActive && !isActive;

  return (
    <Form className="mt-5 space-y-5" onSubmit={() => submitAfresh(form)}>
      <FormError error={error} />
      {theirs && (
        <ConflictNotice
          key={theirs.version}
          onTakeTheirs={() => {
            form.reset(toForm(theirs), { keepDefaultValues: true });
            onLeavingChange(false);
            dismissTheirs();
          }}
        />
      )}
      <form.AppField name="name">
        {(field) => <field.TextField label="Name" maxLength={NAME_MAX_LENGTH} autoComplete="off" />}
      </form.AppField>
      {item ? (
        <p className="text-sm text-muted-foreground">
          In {item.department.name}. A {noun} stays in its department.
        </p>
      ) : (
        <form.AppField name="departmentId">
          {(field) => (
            <field.SelectField
              label="Department"
              placeholder="Choose a department"
              description="This cannot be changed later."
              options={departments.map(({ id, name }) => ({ value: id, label: name }))}
            />
          )}
        </form.AppField>
      )}
      {item && (
        <form.Field name="isActive">
          {(field) => (
            <LabelledCheckbox
              checked={field.state.value}
              onChange={(isChecked) => {
                field.handleChange(isChecked);
                onLeavingChange(base?.isActive === true && !isChecked);
              }}
              className="font-medium"
            >
              Active
            </LabelledCheckbox>
          )}
        </form.Field>
      )}
      {isLeaving && warning.content}
      <EditorFooter onCancel={onClose}>
        <form.AppForm>
          <form.SubmitButton
            label={
              theirs
                ? 'Replace their version'
                : isLeaving
                  ? `Deactivate ${noun}`
                  : item
                    ? 'Save changes'
                    : `Create ${noun}`
            }
            pendingLabel="Saving…"
            size="sm"
            variant={isLeaving ? 'destructive' : 'default'}
            disabled={isLeaving && !warning.isReady}
          />
        </form.AppForm>
      </EditorFooter>
    </Form>
  );
}

function toForm(item: Item | undefined): FormValues {
  return {
    departmentId: item?.department.id ?? '',
    name: item?.name ?? '',
    isActive: item?.isActive ?? true,
  };
}
