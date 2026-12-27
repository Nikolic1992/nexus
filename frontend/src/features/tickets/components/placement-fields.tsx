import { useSelector } from '@tanstack/react-form';
import { useQuery } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { withForm } from '@/components/form/app-form';
import { directoryQueries } from '@/features/directory/queries/directory.options';

interface PlacementFieldsProps {
  /** With this, no department is chosen at first. */
  departmentPlaceholder?: string;
  /** What the choice of the department means, shown below it. */
  children?: ReactNode;
}

const props: PlacementFieldsProps = {};

/** Department, team and assignee. Each narrows the next, and changing one clears what follows it. */
export const PlacementFields = withForm({
  defaultValues: { departmentId: '', teamId: '', assigneeId: '' },
  props,
  render: function PlacementFields({ form, departmentPlaceholder, children }) {
    const departmentId = useSelector(form.store, (state) => state.values.departmentId);
    const teamId = useSelector(form.store, (state) => state.values.teamId);
    const { data: departments = [] } = useQuery(directoryQueries.departments());
    const { data: teams = [] } = useQuery(directoryQueries.teams());
    const people = useQuery({
      ...directoryQueries.assignees({ departmentId, teamId: teamId || undefined }),
      enabled: departmentId !== '',
    });

    return (
      <>
        <form.AppField
          name="departmentId"
          listeners={{
            onChange: () => {
              form.setFieldValue('teamId', '');
              form.setFieldValue('assigneeId', '');
            },
          }}
        >
          {(field) => (
            <field.SelectField
              label="Department"
              placeholder={departmentPlaceholder}
              options={departments.map(({ id, name }) => ({ value: id, label: name }))}
            />
          )}
        </form.AppField>
        {children}
        <form.AppField
          name="teamId"
          listeners={{
            onChange: () => {
              form.setFieldValue('assigneeId', '');
            },
          }}
        >
          {(field) => (
            <field.SelectField
              label="Team"
              placeholder="No team"
              disabled={departmentId === ''}
              options={teams
                .filter((team) => team.departmentId === departmentId)
                .map(({ id, name }) => ({ value: id, label: name }))}
            />
          )}
        </form.AppField>
        <form.AppField name="assigneeId">
          {(field) => (
            <field.SelectField
              label="Assignee"
              placeholder={people.isLoading ? 'Loading…' : 'Nobody'}
              disabled={departmentId === '' || people.isPending}
              description={people.isError ? 'The list of people could not be loaded.' : undefined}
              options={(people.data ?? []).map(({ id, displayName }) => ({ value: id, label: displayName }))}
            />
          )}
        </form.AppField>
      </>
    );
  },
});
