import type { Article } from '@/features/knowledge/schemas/article.schemas';

export const article: Article = {
  id: '0197f3a0-0000-7000-8000-00000000e001',
  title: 'Connect to the VPN from home',
  body: '## Connect\n\n1. Open the **client**.\n2. Sign in.',
  department: { id: 'dep-it', name: 'IT Support' },
  category: { id: 'cat-hw', name: 'Hardware' },
  state: 'Published',
  author: { id: '0197f3a0-0000-7000-8000-000000000002', displayName: 'Tomas Novak' },
  createdAt: '2027-01-03T08:00:00Z',
  publishedAt: '2027-01-03T08:00:00Z',
  updatedAt: '2027-01-04T08:00:00Z',
  version: 3,
  mayChange: true,
};

export const draft: Article = {
  ...article,
  id: '0197f3a0-0000-7000-8000-00000000e002',
  title: 'Install software',
  category: null,
  state: 'Draft',
  publishedAt: null,
};
