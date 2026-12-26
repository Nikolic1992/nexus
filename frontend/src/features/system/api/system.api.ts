import { apiRequest } from '@/lib/api';
import { systemStatusSchema } from '../schemas/system.schemas';

export function fetchSystemStatus(signal: AbortSignal) {
  return apiRequest('/system/status', { schema: systemStatusSchema, signal });
}
