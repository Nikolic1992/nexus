import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { counted } from '../labels';
import { saveTeamOptions } from '../mutations/administration.mutations';
import { administrationQueries } from '../queries/administration.options';
import type { ManagedTeam } from '../schemas/administration.schemas';
import { Blocked, Consequences } from './consequences';
import { InDepartmentForm } from './in-department-form';
import { OpenTicketsLink } from './tickets-link';

interface TeamDialogProps {
  /** Undefined for a new team. */
  team: ManagedTeam | undefined;
  onClose: () => void;
}

export function TeamDialog({ team, onClose }: TeamDialogProps) {
  const queryClient = useQueryClient();
  const [isLeaving, setIsLeaving] = useState(false);
  const impact = useQuery({ ...administrationQueries.teamImpact(team?.id ?? ''), enabled: isLeaving });
  const { data } = impact;

  return (
    <Dialog open onOpenChange={onClose}>
      <DialogContent className="sm:max-w-xl">
        <DialogTitle>{team ? `Edit “${team.name}”` : 'New team'}</DialogTitle>
        <DialogDescription>
          Everybody in a team sees all tickets of its department, not only those of the team.
        </DialogDescription>
        <InDepartmentForm
          item={team}
          noun="team"
          options={saveTeamOptions(queryClient)}
          load={(id) => queryClient.query({ ...administrationQueries.team(id), staleTime: 0 })}
          onLeavingChange={setIsLeaving}
          onClose={onClose}
          warning={{
            isReady: data !== undefined && !impact.isFetching && data.blocker === null,
            content:
              team &&
              (data?.blocker ? (
                <Blocked>
                  {data.blocker}{' '}
                  {data.openTickets > 0 && (
                    <OpenTicketsLink search={{ teamId: [team.id] }}>Show them</OpenTicketsLink>
                  )}
                </Blocked>
              ) : (
                <Consequences title="No ticket can be handed to this team any more" query={impact}>
                  {({ peopleLosingDepartment, ticketsReleased, workflowRules, escalations, savedViews }) => [
                    peopleLosingDepartment > 0
                      ? `${counted(peopleLosingDepartment, 'person is', 'people are')} in no other team of ${team.department.name}, and will not see its tickets any more.`
                      : `Everybody in it still sees the tickets of ${team.department.name} through another team.`,
                    ticketsReleased > 0 &&
                      `${counted(ticketsReleased, 'open ticket')} of theirs without a team ${ticketsReleased === 1 ? 'loses its' : 'lose their'} assignee.`,
                    workflowRules > 0 &&
                      `${counted(workflowRules, 'workflow rule')} can no longer hand tickets to it.`,
                    escalations > 0 &&
                      `${counted(escalations, 'escalation')} can no longer hand tickets to it.`,
                    savedViews > 0 &&
                      `${counted(savedViews, 'saved view')} ${savedViews === 1 ? 'filters' : 'filter'} by this team.`,
                  ]}
                </Consequences>
              )),
          }}
        />
      </DialogContent>
    </Dialog>
  );
}
