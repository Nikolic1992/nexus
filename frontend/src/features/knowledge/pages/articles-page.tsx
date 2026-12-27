import { useQuery } from '@tanstack/react-query';
import { PlusIcon } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router';
import { ManagedPage } from '@/components/managed/managed-page';
import { isText, only, useManagedList } from '@/components/managed/use-managed-list';
import { SearchBox } from '@/components/search-box';
import { Button } from '@/components/ui/button';
import { NativeSelect } from '@/components/ui/native-select';
import { DepartmentFilter } from '@/features/administration/components/department-filter';
import { useCurrentUser } from '@/features/auth/current-user';
import { directoryQueries } from '@/features/directory/queries/directory.options';
import { Notice } from '@/features/tickets/components/notice';
import { isIdentifier } from '@/lib/identifier';
import { articleColumnsFor, WHOLE_ORGANISATION } from '../components/article-columns';
import { articleQueries } from '../queries/article.options';
import { articleStates } from '../schemas/article.schemas';

const NO_DEPARTMENT = 'none';
const isState = (value: string) => articleStates.some((state) => state === value);

export function ArticlesPage() {
  const mayManage = useCurrentUser().permissions.includes('knowledge.manage');
  // Without a chosen order the server puts the best matches first, or the latest when nothing is searched for.
  const [list, changeList, filters] = useManagedList(['', 'title', 'state', 'updatedAt'], {
    search: isText,
    department: (value) => value === NO_DEPARTMENT || isIdentifier(value),
    category: isIdentifier,
    state: isState,
  });
  const [columns] = useState(() => articleColumnsFor(mayManage));
  const { data: abilities } = useQuery({ ...articleQueries.abilities(), enabled: mayManage });
  const { data: allCategories = [] } = useQuery(directoryQueries.categories());
  const [search] = filters.search;
  const [department] = filters.department;
  const [category] = filters.category;
  const [state] = mayManage ? filters.state : [];
  const categories = allCategories.filter(({ departmentId }) => departmentId === department);

  return (
    <ManagedPage
      title="Knowledge base"
      description={
        mayManage
          ? 'Answers that everybody can find by themselves. You see the drafts of your departments as well.'
          : 'Answers to common questions. If yours is not here, open a ticket.'
      }
      actions={
        abilities?.write && (
          <Button asChild size="sm">
            <Link to="/knowledge/new">
              <PlusIcon aria-hidden />
              New article
            </Link>
          </Button>
        )
      }
      notice={<Notice />}
      tableId="articles"
      columns={columns}
      query={useQuery(
        articleQueries.list({
          ...list,
          ...(search && { search }),
          ...(department && { departmentId: department }),
          ...(category && { categoryId: category }),
          ...(state && { state }),
        }),
      )}
      list={list}
      onListChange={changeList}
      isSortable
      isFiltered={[search, department, category, state].some((value) => value !== undefined)}
      toolbar={
        <>
          <SearchBox
            value={search ?? ''}
            label="Search articles"
            placeholder="Title or text"
            onSearch={(text) => {
              // Whoever searches wants the best match first, not the order they looked at before.
              changeList({ sort: '' }, { search: only(text.trim()) }, { replace: true });
            }}
          />
          <DepartmentFilter
            value={department}
            otherOption={{ value: NO_DEPARTMENT, label: WHOLE_ORGANISATION }}
            onChange={(value) => {
              changeList({}, { department: value, category: [] });
            }}
          />
          {(categories.length > 0 || category !== undefined) && (
            <NativeSelect
              aria-label="Category"
              className="w-48 [&>select]:h-8 [&>select]:text-sm"
              value={category ?? ''}
              onChange={(event) => {
                changeList({}, { category: only(event.target.value) });
              }}
            >
              <option value="">All categories</option>
              {categories.map(({ id, name }) => (
                <option key={id} value={id}>
                  {name}
                </option>
              ))}
              {category !== undefined && !categories.some(({ id }) => id === category) && (
                <option value={category}>Another category</option>
              )}
            </NativeSelect>
          )}
          {mayManage && (
            <NativeSelect
              aria-label="State"
              className="w-44 [&>select]:h-8 [&>select]:text-sm"
              value={state ?? ''}
              onChange={(event) => {
                changeList({}, { state: only(event.target.value) });
              }}
            >
              <option value="">Drafts and published</option>
              <option value="Draft">Drafts</option>
              <option value="Published">Published</option>
            </NativeSelect>
          )}
        </>
      }
      emptyTitle="No article yet"
      emptyText={
        abilities?.write
          ? 'Start with the question that you answer most often.'
          : 'Articles appear here as soon as a department publishes one.'
      }
    />
  );
}
