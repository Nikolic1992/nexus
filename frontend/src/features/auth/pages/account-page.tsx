import { useMutation, useQueryClient } from '@tanstack/react-query';
import { CheckIcon } from 'lucide-react';
import { type ReactNode, useId } from 'react';
import { serverErrors, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { Page } from '@/components/layout/page';
import { StatusBadge } from '@/components/status-badge';
import { Button } from '@/components/ui/button';
import { useCurrentUser } from '../current-user';
import { permissionLabel, roleLabel } from '../labels';
import {
  changePasswordOptions,
  signOutEverywhereOptions,
  updateProfileOptions,
} from '../mutations/auth.mutations';
import { changePasswordSchema, PASSWORD_MIN_LENGTH, profileSchema } from '../schemas/auth.schemas';

export function AccountPage() {
  return (
    <Page title="Your account">
      <div className="divide-y border-y">
        <Section title="Profile" description="Your name appears on the requests and replies you write.">
          <ProfileForm />
        </Section>
        <Section
          title="Access"
          description="Your role decides what you can do. An administrator can change it."
        >
          <Access />
        </Section>
        <Section title="Password" description="Changing it signs you out on every other device.">
          <PasswordForm />
        </Section>
        <Section
          title="Sessions"
          description="Use this if you left NEXUS open on a device you no longer have."
        >
          <SignOutEverywhere />
        </Section>
      </div>
    </Page>
  );
}

function Section({
  title,
  description,
  children,
}: {
  title: string;
  description: string;
  children: ReactNode;
}) {
  const headingId = useId();

  return (
    <section
      aria-labelledby={headingId}
      className="grid gap-x-10 gap-y-4 py-7 md:grid-cols-[16rem_minmax(0,24rem)]"
    >
      <div>
        <h2 id={headingId} className="text-lg font-semibold">
          {title}
        </h2>
        <p className="mt-1 text-sm text-muted-foreground">{description}</p>
      </div>
      <div>{children}</div>
    </section>
  );
}

function ProfileForm() {
  const user = useCurrentUser();
  const update = useMutation(updateProfileOptions(useQueryClient()));

  const form = useAppForm({
    defaultValues: { displayName: user.displayName },
    validators: { onSubmit: profileSchema },
    onSubmit: async ({ value, formApi }) => {
      try {
        await update.mutateAsync(profileSchema.parse(value));
      } catch (error) {
        formApi.setErrorMap(serverErrors(error));
      }
    },
  });

  return (
    <Form className="space-y-4" onSubmit={() => form.handleSubmit()}>
      <FormError error={update.error} />
      <form.AppField name="displayName">
        {(field) => <field.TextField label="Full name" autoComplete="name" />}
      </form.AppField>
      <div>
        <p className="text-sm font-medium">Email</p>
        <p className="mt-1 text-muted-foreground">{user.email}</p>
      </div>
      <div className="flex items-center gap-3">
        <form.AppForm>
          <form.SubmitButton label="Save name" pendingLabel="Saving…" size="sm" />
        </form.AppForm>
        <Confirmation>{update.isSuccess && 'Name saved'}</Confirmation>
      </div>
    </Form>
  );
}

function Access() {
  const user = useCurrentUser();

  return (
    <>
      <div className="flex flex-wrap gap-1.5">
        {user.roles.map((role) => (
          <StatusBadge key={role} tone="info">
            {roleLabel(role)}
          </StatusBadge>
        ))}
      </div>
      <ul className="mt-4 grid gap-x-6 gap-y-1.5 text-sm sm:grid-cols-2">
        {user.permissions.map((permission) => (
          <li key={permission} className="flex items-center gap-2">
            <CheckIcon aria-hidden className="size-3.5 shrink-0 text-tone-success-solid" />
            {permissionLabel(permission)}
          </li>
        ))}
      </ul>
    </>
  );
}

function PasswordForm() {
  const { email } = useCurrentUser();
  const change = useMutation(changePasswordOptions(useQueryClient()));

  const form = useAppForm({
    defaultValues: { currentPassword: '', newPassword: '' },
    validators: { onSubmit: changePasswordSchema },
    onSubmit: async ({ value, formApi }) => {
      try {
        await change.mutateAsync(value);
        formApi.reset();
      } catch (error) {
        formApi.setErrorMap(serverErrors(error));
      }
    },
  });

  return (
    <Form className="space-y-4" onSubmit={() => form.handleSubmit()}>
      <FormError error={change.error} />
      {/* Tells password managers which saved login to update. */}
      <input type="text" name="username" autoComplete="username" value={email} readOnly hidden />
      <form.AppField name="currentPassword">
        {(field) => <field.PasswordField label="Current password" autoComplete="current-password" />}
      </form.AppField>
      <form.AppField name="newPassword">
        {(field) => (
          <field.PasswordField
            label="New password"
            autoComplete="new-password"
            description={`At least ${PASSWORD_MIN_LENGTH} characters.`}
          />
        )}
      </form.AppField>
      <div className="flex items-center gap-3">
        <form.AppForm>
          <form.SubmitButton label="Change password" pendingLabel="Changing…" size="sm" />
        </form.AppForm>
        <Confirmation>{change.isSuccess && 'Password changed'}</Confirmation>
      </div>
    </Form>
  );
}

function SignOutEverywhere() {
  const signOut = useMutation(signOutEverywhereOptions(useQueryClient()));

  return (
    <div className="space-y-4">
      <FormError error={signOut.error} />
      <Button
        variant="outline"
        size="sm"
        disabled={signOut.isPending}
        onClick={() => {
          signOut.mutate();
        }}
      >
        {signOut.isPending ? 'Signing out…' : 'Sign out on all devices'}
      </Button>
    </div>
  );
}

/** Always present, because screen readers announce only changes inside an existing live region. */
function Confirmation({ children }: { children: ReactNode }) {
  return (
    <p role="status" className="text-sm text-tone-success">
      {children}
    </p>
  );
}
