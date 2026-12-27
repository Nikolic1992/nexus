type Collection = 'users' | 'departments' | 'teams' | 'categories';

export const administrationKeys = {
  all: ['administration'] as const,
  list: (collection: Collection, query: object) =>
    [...administrationKeys.all, collection, 'list', query] as const,
  item: (collection: Collection, id: string) => [...administrationKeys.all, collection, 'item', id] as const,
  impact: (collection: Collection, id: string) =>
    [...administrationKeys.item(collection, id), 'impact'] as const,
  members: (teamId: string, query: object) =>
    [...administrationKeys.item('teams', teamId), 'members', query] as const,
  memberImpact: (teamId: string, userId: string) =>
    [...administrationKeys.item('teams', teamId), 'members', userId, 'impact'] as const,
  roles: () => [...administrationKeys.all, 'roles'] as const,
  settings: () => [...administrationKeys.all, 'settings'] as const,
};
