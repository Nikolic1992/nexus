import { z } from '@/lib/zod';

/** Matches PasswordPolicy on the server, which has the final word. */
export const PASSWORD_MIN_LENGTH = 12;
const PASSWORD_MAX_LENGTH = 128;

export const currentUserSchema = z.object({
  id: z.uuid(),
  email: z.string(),
  displayName: z.string(),
  // Plain strings: a role or permission added on the server must not break a tab opened before the release.
  roles: z.array(z.string()),
  permissions: z.array(z.string()),
});

export const sessionSchema = z.object({
  accessToken: z.string().min(1),
  user: currentUserSchema,
});

const email = z
  .string()
  .trim()
  .min(1, 'Enter your email address.')
  .pipe(z.email('Enter an email address such as name@company.com.'));
const displayName = z.string().trim().min(1, 'Enter your name.').max(80, 'Use 80 characters or fewer.');
const existingPassword = z.string().min(1, 'Enter your password.');
const newPassword = z
  .string()
  .min(PASSWORD_MIN_LENGTH, `Use at least ${PASSWORD_MIN_LENGTH} characters.`)
  .max(PASSWORD_MAX_LENGTH, `Use ${PASSWORD_MAX_LENGTH} characters or fewer.`);

export const signInSchema = z.object({ email, password: existingPassword });
export const registerSchema = z.object({ displayName, email, password: newPassword });
export const profileSchema = z.object({ displayName });
export const changePasswordSchema = z
  .object({ currentPassword: existingPassword, newPassword })
  .refine((value) => value.newPassword !== value.currentPassword, {
    path: ['newPassword'],
    error: 'Choose a password that differs from the current one.',
  });

export type CurrentUser = z.infer<typeof currentUserSchema>;
export type Session = z.infer<typeof sessionSchema>;
export type SignInInput = z.infer<typeof signInSchema>;
export type RegisterInput = z.infer<typeof registerSchema>;
export type ProfileInput = z.infer<typeof profileSchema>;
export type ChangePasswordInput = z.infer<typeof changePasswordSchema>;
