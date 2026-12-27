import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import { counted } from '../labels';
import { saveCategoryOptions } from '../mutations/administration.mutations';
import { administrationQueries } from '../queries/administration.options';
import type { ManagedCategory } from '../schemas/administration.schemas';
import { Consequences } from './consequences';
import { InDepartmentForm } from './in-department-form';
import { OpenTicketsLink } from './tickets-link';

interface CategoryDialogProps {
  /** Undefined for a new category. */
  category: ManagedCategory | undefined;
  onClose: () => void;
}

export function CategoryDialog({ category, onClose }: CategoryDialogProps) {
  const queryClient = useQueryClient();
  const [isLeaving, setIsLeaving] = useState(false);
  const impact = useQuery({
    ...administrationQueries.categoryImpact(category?.id ?? ''),
    enabled: isLeaving,
  });

  return (
    <Dialog open onOpenChange={onClose}>
      <DialogContent className="sm:max-w-xl">
        <DialogTitle>{category ? `Edit “${category.name}”` : 'New category'}</DialogTitle>
        <DialogDescription>A category says what kind of request a ticket is.</DialogDescription>
        <InDepartmentForm
          item={category}
          noun="category"
          options={saveCategoryOptions(queryClient)}
          load={(id) => queryClient.query({ ...administrationQueries.category(id), staleTime: 0 })}
          onLeavingChange={setIsLeaving}
          onClose={onClose}
          warning={{
            isReady: impact.data !== undefined && !impact.isFetching,
            content: category && (
              <Consequences title="It can no longer be chosen for a ticket" query={impact}>
                {({ openTickets, workflowRules, savedViews, articles }) => [
                  openTickets > 0 ? (
                    <>
                      <OpenTicketsLink search={{ categoryId: [category.id] }}>
                        {counted(openTickets, 'open ticket')}
                      </OpenTicketsLink>{' '}
                      {openTickets === 1 ? 'keeps' : 'keep'} it.
                    </>
                  ) : (
                    'No open ticket has it.'
                  ),
                  workflowRules > 0 &&
                    `${counted(workflowRules, 'workflow rule')} for this category will have less to do, or nothing.`,
                  savedViews > 0 &&
                    `${counted(savedViews, 'saved view')} ${savedViews === 1 ? 'filters' : 'filter'} by it.`,
                  articles > 0 &&
                    `${counted(articles, 'help article')} ${articles === 1 ? 'keeps' : 'keep'} it.`,
                ]}
              </Consequences>
            ),
          }}
        />
      </DialogContent>
    </Dialog>
  );
}
