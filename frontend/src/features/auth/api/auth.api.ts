import { z } from '@/lib/zod';
import { apiRequest } from '@/lib/api';
import {
  type ChangePasswordInput,
  currentUserSchema,
  type ProfileInput,
  type RegisterInput,
  sessionSchema,
  type SignInInput,
} from '../schemas/auth.schemas';

const noContent = z.undefined();

export function postLogin(body: SignInInput) {
  return apiRequest('/auth/login', { method: 'POST', schema: sessionSchema, body, anonymous: true });
}

export function postRegister(body: RegisterInput) {
  return apiRequest('/auth/register', { method: 'POST', schema: sessionSchema, body, anonymous: true });
}

export function postRefresh(signal: AbortSignal) {
  return apiRequest('/auth/refresh', { method: 'POST', schema: sessionSchema, signal, anonymous: true });
}

export function postLogout() {
  return apiRequest('/auth/logout', { method: 'POST', schema: noContent, anonymous: true });
}

export function postLogoutEverywhere() {
  return apiRequest('/auth/logout-everywhere', { method: 'POST', schema: noContent });
}

export function postChangePassword(body: ChangePasswordInput) {
  return apiRequest('/auth/change-password', { method: 'POST', schema: sessionSchema, body });
}

export function patchProfile(body: ProfileInput) {
  return apiRequest('/auth/me', { method: 'PATCH', schema: currentUserSchema, body });
}
