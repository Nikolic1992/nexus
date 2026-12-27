import { useSelector } from '@tanstack/react-form';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useDeferredValue } from 'react';
import { useNavigate } from 'react-router';
import { serverErrors, submitAfresh, useAppForm } from '@/components/form/app-form';
import { Form } from '@/components/form/form';
import { FormError } from '@/components/form/form-error';
import { ConflictNotice } from '@/components/managed/conflict-notice';
import { EditorFooter } from '@/components/managed/editor-footer';
import { optionsWith } from '@/components/managed/options-with';
import { useVersionedSave } from '@/components/managed/use-versioned-save';
import { directoryQueries } from '@/features/directory/queries/directory.options';
import { withNotice } from '@/features/tickets/notice';
import { deleteArticleOptions, saveArticleOptions } from '../mutations/article.mutations';
import { articleQueries } from '../queries/article.options';
import {
  articleFormSchema,
  type ArticleForm,
  EVERYBODY,
  TITLE_MAX_LENGTH,
} from '../schemas/article-form.schemas';
import type { Article } from '../schemas/article.schemas';
import { WHOLE_ORGANISATION } from './article-columns';
import { FormattingHelp } from './formatting-help';
import { Markdown } from './markdown';

interface ArticleEditorProps {
  /** Undefined for a new article. */
  article: Article | undefined;
  /** Those that this user may write for. */
  departments: readonly { id: string; name: string }[];
  isForEverybody: boolean;
}

function toForm(article: Article): ArticleForm {
  return {
    title: article.title,
    body: article.body,
    departmentId: article.department?.id ?? EVERYBODY,
    categoryId: article.category?.id ?? '',
    state: article.state,
  };
}

export function ArticleEditor({ article, departments, isForEverybody }: ArticleEditorProps) {
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const { data: categories = [] } = useQuery(directoryQueries.categories());
  const { submit, error, base, theirs, dismissTheirs } = useVersionedSave({
    item: article,
    options: saveArticleOptions(queryClient),
    load: (id) => queryClient.query({ ...articleQueries.article(id), staleTime: 0 }),
  });
  const onlyDepartment = !isForEverybody && departments.length === 1 ? departments[0]?.id : undefined;
  const form = useAppForm({
    defaultValues: article
      ? toForm(article)
      : ({
          title: '',
          body: '',
          departmentId: onlyDepartment ?? '',
          categoryId: '',
          state: 'Draft',
        } satisfies ArticleForm as ArticleForm),
    validators: { onSubmit: articleFormSchema },
    onSubmit: async ({ value, formApi }) => {
      const { departmentId, categoryId, ...content } = articleFormSchema.parse(value);
      try {
        const saved = await submit({
          ...content,
          departmentId: departmentId === EVERYBODY ? null : departmentId,
          categoryId: categoryId || null,
        });
        if (saved) await navigate(`/knowledge/${saved.id}`, withNotice(noticeFor(saved, base?.state)));
      } catch (failure) {
        formApi.setErrorMap(serverErrors(failure));
      }
    },
  });
  const departmentId = useSelector(form.store, (state) => state.values.departmentId);
  const state = useSelector(form.store, (current) => current.values.state);
  const wasPublished = base?.state === 'Published';
  // What it has now may stay, also when it is no longer active.
  const stored = theirs ?? article;
  const storedCategory = stored?.department?.id === departmentId ? stored.category : undefined;

  return (
    <div className="grid items-start gap-x-8 gap-y-10 xl:grid-cols-2">
      <Form className="min-w-0 space-y-5" onSubmit={() => submitAfresh(form)}>
        <FormError error={error} />
        {theirs && (
          <ConflictNotice
            key={theirs.version}
            onTakeTheirs={() => {
              form.reset(toForm(theirs), { keepDefaultValues: true });
              dismissTheirs();
            }}
          />
        )}
        <form.AppField name="title">
          {(field) => (
            <field.TextField
              label="Title"
              maxLength={TITLE_MAX_LENGTH}
              autoComplete="off"
              description="In the words of somebody who has the question. It is suggested to people whose ticket is about the same."
            />
          )}
        </form.AppField>
        <div className="grid items-start gap-4 sm:grid-cols-3">
          <form.AppField
            name="departmentId"
            listeners={{
              onChange: () => {
                form.setFieldValue('categoryId', '');
              },
            }}
          >
            {(field) => (
              <field.SelectField
                label="From"
                placeholder={article || onlyDepartment ? undefined : 'Choose'}
                options={[
                  ...(isForEverybody ? [{ value: EVERYBODY, label: WHOLE_ORGANISATION }] : []),
                  ...optionsWith(departments, stored?.department),
                ]}
              />
            )}
          </form.AppField>
          <form.AppField name="categoryId">
            {(field) => (
              <field.SelectField
                label="Category"
                placeholder="None"
                disabled={departmentId === '' || departmentId === EVERYBODY}
                options={optionsWith(
                  categories.filter((category) => category.departmentId === departmentId),
                  storedCategory,
                )}
              />
            )}
          </form.AppField>
          <form.AppField name="state">
            {(field) => (
              <field.SelectField
                label="State"
                options={[
                  { value: 'Draft', label: 'Draft' },
                  { value: 'Published', label: 'Published' },
                ]}
              />
            )}
          </form.AppField>
        </div>
        <div className="[&_textarea]:min-h-80 [&_textarea]:font-mono [&_textarea]:text-sm">
          <form.AppField name="body">{(field) => <field.TextAreaField label="Text" />}</form.AppField>
        </div>
        <FormattingHelp />
        <EditorFooter
          onCancel={() => void navigate(article ? `/knowledge/${article.id}` : '/knowledge')}
          deletion={
            base && {
              target: base,
              options: deleteArticleOptions(queryClient),
              title: `Delete “${base.title}”?`,
              consequence:
                'It is gone for good, and links to it lead nowhere. To take it offline and keep it, save it as a draft.',
              confirmLabel: 'Delete article',
              onDeleted: () => {
                form.reset();
                void navigate('/knowledge', withNotice(`“${base.title}” was deleted.`));
              },
            }
          }
        >
          <form.AppForm>
            <form.SubmitButton
              label={
                theirs
                  ? 'Replace their version'
                  : state === 'Published'
                    ? wasPublished
                      ? 'Save changes'
                      : 'Publish'
                    : wasPublished
                      ? 'Take offline'
                      : 'Save draft'
              }
              pendingLabel="Saving…"
              size="sm"
            />
            <form.LeaveGuard what="What you have changed" />
          </form.AppForm>
        </EditorFooter>
      </Form>
      <section aria-label="Preview" className="min-w-0 rounded-lg border bg-card p-5">
        <p className="mb-4 text-sm font-medium text-muted-foreground">Preview</p>
        <form.Subscribe selector={(current) => current.values.body}>
          {(body) => <Preview text={body} />}
        </form.Subscribe>
      </section>
    </div>
  );
}

/** Follows the typing without holding it up. */
function Preview({ text }: { text: string }) {
  const settled = useDeferredValue(text);

  return settled.trim() === '' ? (
    <p className="text-muted-foreground">What you write appears here the way others will see it.</p>
  ) : (
    <Markdown isPreview>{settled}</Markdown>
  );
}

function noticeFor({ state }: Article, before: Article['state'] | undefined): string {
  if (state === 'Draft') {
    return before === 'Published'
      ? 'The article is offline. Only people who can edit it see it now.'
      : 'The draft was saved. Only people who can edit it see it.';
  }
  return before === 'Published' ? 'Your changes are published.' : 'The article is published.';
}
