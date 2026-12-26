import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useLocation, useNavigate } from 'react-router';
import { serverErrors, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { signInOptions } from '../mutations/auth.mutations';
import { sessionOptions } from '../queries/auth.options';
import { readReturnPath } from '../return-path';
import { signInSchema } from '../schemas/auth.schemas';

export function SignInPage() {
  const navigate = useNavigate();
  const { search } = useLocation();
  const { data: session } = useQuery(sessionOptions());
  const signIn = useMutation(signInOptions(useQueryClient()));

  const form = useAppForm({
    defaultValues: { email: '', password: '' },
    validators: { onSubmit: signInSchema },
    onSubmit: async ({ value, formApi }) => {
      try {
        await signIn.mutateAsync(signInSchema.parse(value));
        await navigate(readReturnPath(search), { replace: true });
      } catch (error) {
        formApi.setErrorMap(serverErrors(error));
      }
    },
  });

  return (
    <>
      <title>Sign in · NEXUS</title>
      <h1 className="text-2xl font-semibold">Sign in</h1>
      {session?.expired && !signIn.error && (
        <p role="status" className="mt-2 text-muted-foreground">
          Your session has ended. Sign in to continue where you left off.
        </p>
      )}
      <Form className="mt-6 space-y-4" onSubmit={() => form.handleSubmit()}>
        <FormError error={signIn.error} />
        <form.AppField name="email">
          {(field) => <field.TextField label="Email" type="email" autoComplete="username" />}
        </form.AppField>
        <form.AppField name="password">
          {(field) => <field.PasswordField label="Password" autoComplete="current-password" />}
        </form.AppField>
        <form.AppForm>
          <form.SubmitButton label="Sign in" pendingLabel="Signing in…" className="mt-2 w-full" />
        </form.AppForm>
      </Form>
      <p className="mt-6 text-sm text-muted-foreground">
        No account yet?{' '}
        <Link
          to={{ pathname: '/register', search }}
          className="font-medium text-primary underline-offset-4 hover:underline"
        >
          Create one
        </Link>
      </p>
    </>
  );
}
