import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { XIcon } from 'lucide-react';
import { useState } from 'react';
import { z } from '@/lib/zod';
import { ConfirmDialog } from '@/components/confirm-dialog';
import { DataTable } from '@/components/data-table/data-table';
import { dataTableColumns } from '@/components/data-table/features';
import { Pagination } from '@/components/data-table/pagination';
import { useDataTable } from '@/components/data-table/use-data-table';
import { useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import type { ManagedListQuery } from '@/components/managed/use-managed-list';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { roleLabel } from '@/features/auth/labels';
import { RequesterField } from '@/features/directory/components/requester-field';
import { counted } from '../labels';
import { addTeamMemberOptions, removeTeamMemberOptions } from '../mutations/administration.mutations';
import { administrationQueries } from '../queries/administration.options';
import type { ManagedTeam, TeamMember } from '../schemas/administration.schemas';

interface MembersDialogProps {
  team: ManagedTeam;
  /** Everybody else only looks. */
  mayManage: boolean;
  onClose: () => void;
}

const helper = dataTableColumns<TeamMember>();
const noteOf = ({ isActive, countsAsStaff }: TeamMember) =>
  !isActive ? 'Deactivated' : countsAsStaff ? undefined : 'Does not work on tickets';

const columnsFor = (onRemove: (member: TeamMember) => void) =>
  helper.columns([
    helper.accessor('displayName', {
      id: 'name',
      header: 'Name',
      meta: { label: 'Name' },
      cell: ({ row: { original: member }, table }) => {
        const note = noteOf(member);

        return (
          <>
            <span className="block truncate font-medium">{member.displayName}</span>
            <span className="block truncate text-xs text-muted-foreground">{member.email}</span>
            {table.options.meta?.crowdedOut.has('role') && member.role && (
              <span className="block text-xs">{roleLabel(member.role)}</span>
            )}
            {note && <span className="block text-xs text-tone-warning">{note}</span>}
          </>
        );
      },
    }),
    helper.display({
      id: 'role',
      header: 'Role',
      meta: { label: 'Role', from: 480 },
      size: 130,
      cell: ({ row: { original } }) => original.role && roleLabel(original.role),
    }),
    helper.display({
      id: 'remove',
      header: () => <span className="sr-only">Remove</span>,
      meta: { label: 'Remove', align: 'end' },
      size: 72,
      cell: ({ row: { original } }) => (
        <Button
          variant="ghost"
          size="icon-sm"
          className="text-muted-foreground"
          aria-label={`Remove ${original.displayName}`}
          onClick={() => {
            onRemove(original);
          }}
        >
          <XIcon aria-hidden />
        </Button>
      ),
    }),
  ]);

const none: TeamMember[] = [];
const lookOnly = ['remove'];

export function MembersDialog({ team, mayManage, onClose }: MembersDialogProps) {
  const [list, setList] = useState<ManagedListQuery>({ page: 1, pageSize: 25, sort: 'name' });
  const [leaving, setLeaving] = useState<TeamMember>();
  const query = useQuery(administrationQueries.teamMembers(team.id, list));
  const [columns] = useState(() => columnsFor(setLeaving));
  const model = useDataTable({
    id: 'team-members',
    columns,
    rows: query.data?.items ?? none,
    getRowId: ({ id }) => id,
    without: mayManage ? undefined : lookOnly,
    compactBelow: 0,
  });

  return (
    <Dialog open onOpenChange={onClose}>
      <DialogContent className="sm:max-w-2xl">
        <DialogTitle>People in {team.name}</DialogTitle>
        <DialogDescription>
          They see and work on every ticket of {team.department.name}, whichever team it is with.
        </DialogDescription>
        {mayManage && team.isActive && <AddMember team={team} />}
        <div className="mt-4">
          <DataTable
            model={model}
            label={`People in ${team.name}`}
            query={query}
            loadingLabel="Loading people"
            empty={<p className="text-muted-foreground">Nobody is in this team yet.</p>}
            pagination={
              query.data &&
              query.data.totalCount > query.data.items.length && (
                <Pagination
                  page={query.data.page}
                  pageSize={query.data.pageSize}
                  totalCount={query.data.totalCount}
                  onPageChange={(page) => {
                    setList({ ...list, page });
                  }}
                  onPageSizeChange={(pageSize) => {
                    setList({ ...list, page: 1, pageSize });
                  }}
                />
              )
            }
          />
        </div>
        {leaving && (
          <RemoveMember
            team={team}
            member={leaving}
            onClose={() => {
              setLeaving(undefined);
            }}
          />
        )}
      </DialogContent>
    </Dialog>
  );
}

const addSchema = z.object({ userId: z.string().min(1, 'Choose a person.') });

function AddMember({ team }: { team: ManagedTeam }) {
  const add = useMutation(addTeamMemberOptions(useQueryClient(), team.id));
  const form = useAppForm({
    defaultValues: { userId: '' },
    validators: { onSubmit: addSchema },
    onSubmit: async ({ value, formApi }) => {
      // A failure is shown above the field, which keeps the person.
      await add.mutateAsync(value.userId).then(
        () => {
          formApi.reset();
        },
        () => undefined,
      );
    },
  });

  return (
    <Form className="mt-5 space-y-3" onSubmit={() => form.handleSubmit()}>
      <FormError error={add.error} />
      <div className="grid items-start gap-3 sm:grid-cols-[1fr_auto]">
        <form.AppField name="userId">
          {() => (
            <RequesterField
              label="Add somebody"
              description={`From then on they see all tickets of ${team.department.name}, internal notes included.`}
            />
          )}
        </form.AppField>
        <form.AppForm>
          <form.SubmitButton label="Add to team" pendingLabel="Adding…" className="sm:mt-6.5" />
        </form.AppForm>
      </div>
    </Form>
  );
}

function RemoveMember({
  team,
  member,
  onClose,
}: {
  team: ManagedTeam;
  member: TeamMember;
  onClose: () => void;
}) {
  const impact = useQuery(administrationQueries.memberImpact(team.id, member.id));
  const remove = useMutation(removeTeamMemberOptions(useQueryClient(), team.id));
  const isReady = impact.data !== undefined && !impact.isFetching;

  return (
    <ConfirmDialog
      open
      onOpenChange={onClose}
      title={`Remove ${member.displayName} from ${team.name}?`}
      confirmLabel="Remove from team"
      pendingLabel={remove.isPending ? 'Removing…' : 'Counting…'}
      isPending={remove.isPending || !isReady}
      error={remove.error ?? impact.error}
      onConfirm={() => {
        remove.mutate(member.id, { onSuccess: onClose });
      }}
    >
      {impact.data === undefined
        ? 'Finding out what this affects…'
        : impact.data.losesDepartment
          ? `They are in no other team of ${team.department.name}, so they will not see its tickets any more.${
              impact.data.ticketsReleased > 0
                ? ` ${counted(impact.data.ticketsReleased, 'open ticket')} of theirs ${impact.data.ticketsReleased === 1 ? 'goes' : 'go'} back without an assignee.`
                : ''
            }`
          : `They still see the tickets of ${team.department.name} through another team.${
              impact.data.ticketsReleased > 0
                ? ` ${counted(impact.data.ticketsReleased, 'open ticket')} of this team ${impact.data.ticketsReleased === 1 ? 'loses its' : 'lose their'} assignee.`
                : ''
            }`}
    </ConfirmDialog>
  );
}
