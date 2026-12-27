import { type AnyFormApi, createFormHook } from '@tanstack/react-form';
import { ApiError } from '@/lib/api';
import { fieldContext, formContext } from './form-context';
import { LeaveGuard } from './leave-guard';
import { SubmitButton } from './submit-button';
import { TagsField } from './tags-field';
import { PasswordField, SelectField, TextAreaField, TextField } from './text-field';

/** TanStack Form with the shared fields registered. Every form in NEXUS starts here. */
export const { useAppForm, withForm } = createFormHook({
  fieldContext,
  formContext,
  fieldComponents: { TextField, TextAreaField, SelectField, TagsField, PasswordField },
  formComponents: { LeaveGuard, SubmitButton },
});

/** The server's messages in the shape that setErrorMap expects, so each appears next to its input. */
export function serverErrors(error: unknown) {
  return { onSubmit: { form: undefined, fields: error instanceof ApiError ? error.fieldErrors : {} } };
}

/** True when every part of the failure is already shown next to an input. */
export function isShownInFields(error: unknown): boolean {
  return error instanceof ApiError && Object.keys(error.fieldErrors).length > 0;
}

/**
 * Submits a form in which a message can belong to a group of fields. TanStack Form drops a message when its
 * own field changes or is left, which never happens to a group, and refuses to submit while one is there.
 */
export function submitAfresh(form: AnyFormApi): Promise<void> {
  for (const name of Object.keys(form.state.fieldMeta)) {
    form.setFieldMeta(name, (meta) => ({ ...meta, errorMap: {}, errorSourceMap: {} }));
  }
  return form.handleSubmit();
}
