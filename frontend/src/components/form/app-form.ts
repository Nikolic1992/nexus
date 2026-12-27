import { createFormHook } from '@tanstack/react-form';
import { ApiError } from '@/lib/api';
import { fieldContext, formContext } from './form-context';
import { SubmitButton } from './submit-button';
import { TagsField } from './tags-field';
import { PasswordField, SelectField, TextAreaField, TextField } from './text-field';

/** TanStack Form with the shared fields registered. Every form in NEXUS starts here. */
export const { useAppForm, withForm } = createFormHook({
  fieldContext,
  formContext,
  fieldComponents: { TextField, TextAreaField, SelectField, TagsField, PasswordField },
  formComponents: { SubmitButton },
});

/** The server's messages in the shape that setErrorMap expects, so each appears next to its input. */
export function serverErrors(error: unknown) {
  return { onSubmit: { form: undefined, fields: error instanceof ApiError ? error.fieldErrors : {} } };
}

/** True when every part of the failure is already shown next to an input. */
export function isShownInFields(error: unknown): boolean {
  return error instanceof ApiError && Object.keys(error.fieldErrors).length > 0;
}
