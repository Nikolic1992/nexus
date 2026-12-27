import type { Period } from '../period';

export const dashboardKeys = {
  all: ['dashboard'] as const,
  summary: (period: Period) => [...dashboardKeys.all, 'summary', period] as const,
  trends: (period: Period) => [...dashboardKeys.all, 'trends', period] as const,
  breakdowns: (period: Period) => [...dashboardKeys.all, 'breakdowns', period] as const,
  performance: (period: Period) => [...dashboardKeys.all, 'performance', period] as const,
  workload: () => [...dashboardKeys.all, 'workload'] as const,
  activity: () => [...dashboardKeys.all, 'activity'] as const,
};
