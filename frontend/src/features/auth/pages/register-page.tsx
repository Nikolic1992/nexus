import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Link, useLocation, useNavigate } from 'react-router';
import { serverErrors, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { registerOptions } from '../mutations/auth.mutations';
import { readReturnPath, SIGN_IN_PATH } from '../return-path';
import { PASSWORD_MIN_LENGTH, registerSchema } from '../schemas/auth.schemas';

export function RegisterPage() {
  const navigate = useNavigate();
  const { search } = useLocation();
  const register = useMutation(registerOptions(useQueryClient()));

  const form = useAppForm({
    defaultValues: { displayName: '', email: '', password: '' },
    validators: { onSubmit: registerSchema },
    onSubmit: async ({ value, formApi }) => {
      try {
        await register.mutateAsync(registerSchema.parse(value));
        await navigate(readReturnPath(search), { replace: true });
      } catch (error) {
        formApi.setErrorMap(serverErrors(error));
      }
    },
  });

  return (
    <>
      <title>Create an account · NEXUS</title>
      <h1 className="text-2xl font-semibold">Create an account</h1>
      <p className="mt-2 text-muted-foreground">
        New accounts can send requests and follow them. An administrator can give you more access.
      </p>
      <Form className="mt-6 space-y-4" onSubmit={() => form.handleSubmit()}>
        <FormError error={register.error} />
        <form.AppField name="displayName">
          {(field) => <field.TextField label="Full name" autoComplete="name" />}
        </form.AppField>
        <form.AppField name="email">
          {(field) => <field.TextField label="Email" type="email" autoComplete="username" />}
        </form.AppField>
        <form.AppField name="password">
          {(field) => (
            <field.PasswordField
              label="Password"
              autoComplete="new-password"
              description={`At least ${PASSWORD_MIN_LENGTH} characters. A few unrelated words work well.`}
            />
          )}
        </form.AppField>
        <form.AppForm>
          <form.SubmitButton
            label="Create account"
            pendingLabel="Creating account…"
            className="mt-2 w-full"
          />
        </form.AppForm>
      </Form>
      <p className="mt-6 text-sm text-muted-foreground">
        Already have an account?{' '}
        <Link
          to={{ pathname: SIGN_IN_PATH, search }}
          className="font-medium text-primary underline-offset-4 hover:underline"
        >
          Sign in
        </Link>
      </p>
    </>
  );
}
