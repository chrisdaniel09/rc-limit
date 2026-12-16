import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import type { LucideIcon } from 'lucide-react';
import { Loader2, RotateCw, Send } from 'lucide-react';
import { apiGet, apiPost } from '@/api/client';
import type { PageMeta } from '@/hooks/useFetch';
import { formatDateTime, formatRelative } from '@/lib/format';
import { cn } from '@/lib/cn';
import { Avatar } from '@/layouts/Topbar';
import { Button } from '@/components/ui/button';
import { EmptyState, Skeleton } from '@/components/ui/feedback';
import { Textarea } from '@/components/ui/input';
import { notifyError, notifySuccess } from '@/components/ui/toast';

// §8.19 activity thread: newest-first timeline with paginated infinite scroll as activity grows,
// interleaving comments with system events (status changes, checks, ledger entries).

const DEFAULT_PAGE_SIZE = 20;

interface Comment {
  commentId: string;
  commentText: string;
  createdByUserId: string;
  createdByUserName: string | null;
  createdAt: string;
}

interface CommentsEnvelope {
  data?: Comment[];
  meta?: PageMeta | null;
}

export interface ActivityEvent {
  id: string;
  at: string;
  icon: LucideIcon;
  text: ReactNode;
  by?: string | null;
  tone?: string;
}

interface ActivityThreadProps {
  // Comments endpoint (GET paginated list, POST { text }). Omit for an events-only timeline.
  commentsPath?: string;
  canComment?: boolean;
  events?: ActivityEvent[];
  className?: string;
  listClassName?: string;
  maxLength?: number;
  pageSize?: number;
  onTotalCommentsChange?: (total: number) => void;
}

type Entry = { kind: 'comment'; at: string; comment: Comment } | { kind: 'event'; at: string; event: ActivityEvent };

function parseCommentsResponse(raw: unknown): { items: Comment[]; meta: PageMeta | null } {
  if (Array.isArray(raw)) {
    return { items: raw as Comment[], meta: null };
  }
  if (raw && typeof raw === 'object' && 'data' in raw) {
    const env = raw as CommentsEnvelope;
    return {
      items: Array.isArray(env.data) ? env.data : [],
      meta: env.meta ?? null,
    };
  }
  return { items: [], meta: null };
}

function buildPagedUrl(path: string, page: number, pageSize: number): string {
  const sep = path.includes('?') ? '&' : '?';
  return `${path}${sep}page=${page}&pageSize=${pageSize}`;
}

function mergeCommentsById(existing: Comment[], incoming: Comment[], prepend = false): Comment[] {
  const ordered = prepend ? [...incoming, ...existing] : [...existing, ...incoming];
  const seen = new Set<string>();
  const result: Comment[] = [];
  for (const item of ordered) {
    if (seen.has(item.commentId)) continue;
    seen.add(item.commentId);
    result.push(item);
  }
  return result;
}

function ActivityThreadContent({
  commentsPath,
  canComment = false,
  events = [],
  className,
  listClassName,
  maxLength = 2000,
  pageSize = DEFAULT_PAGE_SIZE,
  onTotalCommentsChange,
}: ActivityThreadProps) {
  const [comments, setComments] = useState<Comment[]>([]);
  const [loadedPage, setLoadedPage] = useState(0);
  const [totalComments, setTotalComments] = useState<number | null>(null);
  const [hasMoreComments, setHasMoreComments] = useState(false);
  const [initialLoading, setInitialLoading] = useState(Boolean(commentsPath));
  const [loadingMore, setLoadingMore] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [visibleCount, setVisibleCount] = useState(pageSize);
  const [text, setText] = useState('');
  const [posting, setPosting] = useState(false);

  const scrollRef = useRef<HTMLDivElement | null>(null);
  const sentinelRef = useRef<HTMLDivElement | null>(null);
  const requestSeqRef = useRef(0);
  const loadingMoreRef = useRef(false);
  const commentsRef = useRef<Comment[]>([]);
  const onTotalRef = useRef(onTotalCommentsChange);

  useEffect(() => {
    onTotalRef.current = onTotalCommentsChange;
  }, [onTotalCommentsChange]);

  const fetchCommentsPage = useCallback(
    async (page: number, mode: 'replace' | 'append' | 'prepend') => {
      if (!commentsPath) return;
      const seq = ++requestSeqRef.current;

      if (mode === 'replace') {
        setInitialLoading(true);
      } else if (mode === 'append') {
        loadingMoreRef.current = true;
        setLoadingMore(true);
      }
      setLoadError(null);

      try {
        const raw = await apiGet<unknown>(buildPagedUrl(commentsPath, page, pageSize));
        if (seq !== requestSeqRef.current) return;

        const { items, meta } = parseCommentsResponse(raw);
        const nextComments = mode === 'replace' ? items : mergeCommentsById(commentsRef.current, items, mode === 'prepend');
        commentsRef.current = nextComments;
        setComments(nextComments);
        setVisibleCount((prev) => Math.max(prev, nextComments.length + pageSize));

        if (mode === 'replace' || mode === 'append') {
          setLoadedPage(meta?.page ?? page);
        }

        const nextTotal = meta?.totalCount ?? nextComments.length;
        setTotalComments(nextTotal);
        onTotalRef.current?.(nextTotal);

        if (meta) {
          setHasMoreComments(
            mode === 'prepend'
              ? nextComments.length < meta.totalCount
              : meta.page < meta.totalPages && nextComments.length < meta.totalCount,
          );
        } else {
          setHasMoreComments(false);
        }
      } catch (err) {
        if (seq !== requestSeqRef.current) return;
        setLoadError(err instanceof Error ? err.message : "Activity couldn't be loaded.");
      } finally {
        if (seq === requestSeqRef.current) {
          setInitialLoading(false);
          setLoadingMore(false);
          loadingMoreRef.current = false;
        }
      }
    },
    [commentsPath, pageSize],
  );

  useEffect(() => {
    if (!commentsPath) return;

    let cancelled = false;
    const seq = ++requestSeqRef.current;

    void apiGet<unknown>(buildPagedUrl(commentsPath, 1, pageSize))
      .then((raw) => {
        if (cancelled || seq !== requestSeqRef.current) return;
        const { items, meta } = parseCommentsResponse(raw);
        commentsRef.current = items;
        setComments(items);
        setVisibleCount((prev) => Math.max(prev, items.length + pageSize));
        setLoadedPage(meta?.page ?? 1);
        const total = meta?.totalCount ?? items.length;
        setTotalComments(total);
        onTotalRef.current?.(total);
        setHasMoreComments(meta ? meta.page < meta.totalPages && items.length < meta.totalCount : false);
      })
      .catch((err) => {
        if (cancelled || seq !== requestSeqRef.current) return;
        setLoadError(err instanceof Error ? err.message : "Activity couldn't be loaded.");
      })
      .finally(() => {
        if (!cancelled && seq === requestSeqRef.current) {
          setInitialLoading(false);
        }
      });

    return () => {
      cancelled = true;
    };
  }, [commentsPath, pageSize]);

  // Interleave loaded comments with events in newest-first order.
  // While older comment pages remain on the server, hold back events older than the oldest loaded comment
  // so they appear in their true chronological position as the user scrolls down.
  const allEntries: Entry[] = useMemo(() => {
    const oldestLoadedCommentMs =
      hasMoreComments && comments.length > 0
        ? Math.min(...comments.map((c) => new Date(c.createdAt).getTime()))
        : null;

    const visibleEvents =
      oldestLoadedCommentMs == null
        ? events
        : events.filter((e) => new Date(e.at).getTime() >= oldestLoadedCommentMs);

    return [
      ...comments.map((c) => ({ kind: 'comment' as const, at: c.createdAt, comment: c })),
      ...visibleEvents.map((e) => ({ kind: 'event' as const, at: e.at, event: e })),
    ].sort((a, b) => new Date(b.at).getTime() - new Date(a.at).getTime());
  }, [comments, events, hasMoreComments]);

  const hasMoreLocal = !hasMoreComments && visibleCount < allEntries.length;
  const hasMore = hasMoreComments || hasMoreLocal;
  const displayedEntries = hasMoreComments ? allEntries : allEntries.slice(0, visibleCount);

  const loadMore = useCallback(() => {
    if (initialLoading || loadingMoreRef.current) return;
    if (hasMoreComments) {
      void fetchCommentsPage(loadedPage + 1, 'append');
    } else if (visibleCount < allEntries.length) {
      setVisibleCount((prev) => prev + pageSize);
    }
  }, [initialLoading, hasMoreComments, fetchCommentsPage, loadedPage, visibleCount, allEntries.length, pageSize]);

  // Automatically load the next page as the user scrolls near the bottom of the feed.
  useEffect(() => {
    const root = scrollRef.current;
    const sentinel = sentinelRef.current;
    if (!root || !sentinel || !hasMore || initialLoading || loadingMore || loadError) return;

    const observer = new IntersectionObserver(
      (entries) => {
        if (entries.some((entry) => entry.isIntersecting)) {
          loadMore();
        }
      },
      { root, rootMargin: '120px 0px' },
    );

    observer.observe(sentinel);
    return () => observer.disconnect();
  }, [hasMore, initialLoading, loadingMore, loadError, loadMore]);

  const post = async () => {
    if (!commentsPath || !text.trim()) return;
    setPosting(true);
    try {
      await apiPost(commentsPath, { text: text.trim() });
      setText('');
      notifySuccess('Comment posted');
      await fetchCommentsPage(1, loadedPage > 1 ? 'prepend' : 'replace');
      scrollRef.current?.scrollTo({ top: 0, behavior: 'smooth' });
    } catch (err) {
      notifyError(err, "The comment wasn't posted");
    } finally {
      setPosting(false);
    }
  };

  const totalKnownEntries = (totalComments ?? comments.length) + events.length;
  const showCounter = text.length >= Math.floor(maxLength * 0.8);

  return (
    <div className={cn('flex min-h-0 flex-col', className)}>
      {commentsPath && canComment && (
        <form
          className="mb-4 shrink-0 space-y-2 border-b pb-4"
          onSubmit={(e) => {
            e.preventDefault();
            void post();
          }}
        >
          <label htmlFor="activity-composer" className="sr-only">Add a comment</label>
          <Textarea
            id="activity-composer"
            value={text}
            onChange={(e) => setText(e.target.value)}
            placeholder="Add a comment…"
            rows={2}
            maxLength={maxLength}
            onKeyDown={(e) => {
              if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) {
                e.preventDefault();
                void post();
              }
            }}
          />
          <div className="flex items-center justify-between gap-2">
            <span className="text-caption text-muted-foreground">
              Ctrl/⌘ Enter to post
              {showCounter && (
                <span className="num ml-2">
                  · {text.length.toLocaleString('en-IN')} / {maxLength.toLocaleString('en-IN')}
                </span>
              )}
            </span>
            <Button type="submit" size="sm" icon={Send} loading={posting} loadingText="Posting…" disabled={!text.trim()}>
              Post
            </Button>
          </div>
        </form>
      )}

      <div
        ref={scrollRef}
        className={cn(
          'min-h-0 flex-1 overflow-y-auto pr-1',
          listClassName ?? 'max-h-[min(34rem,calc(100dvh-20rem))]',
        )}
      >
        {initialLoading && comments.length === 0 ? (
          <div className="space-y-3 p-1">
            {Array.from({ length: 3 }).map((_, i) => (
              <Skeleton key={i} className="h-14 w-full" />
            ))}
          </div>
        ) : loadError && displayedEntries.length === 0 ? (
          <div className="flex flex-col items-center justify-center gap-2 py-8 text-center">
            <p className="text-sm text-muted-foreground">{loadError}</p>
            <Button variant="outline" size="sm" icon={RotateCw} onClick={() => void fetchCommentsPage(1, 'replace')}>
              Retry
            </Button>
          </div>
        ) : displayedEntries.length === 0 ? (
          <EmptyState
            title="No activity yet"
            description={canComment ? 'Comments and changes to this record show up here.' : undefined}
            className="py-8"
          />
        ) : (
          <>
            <ol className="space-y-4">
              {displayedEntries.map((entry) => {
                if (entry.kind === 'event') {
                  const Icon = entry.event.icon;
                  return (
                    <li key={`e-${entry.event.id}`} className="flex items-start gap-3 text-sm">
                      <span className="flex size-6 shrink-0 items-center justify-center rounded-full bg-muted">
                        <Icon aria-hidden className={cn('size-3.5 text-muted-foreground', entry.event.tone)} />
                      </span>
                      <p className="min-w-0 flex-1 pt-0.5 text-muted-foreground">
                        <span className="text-foreground">{entry.event.text}</span>
                        {entry.event.by && <> · {entry.event.by}</>}
                        {' · '}
                        <time dateTime={entry.at} title={formatDateTime(entry.at)}>
                          {formatRelative(entry.at)}
                        </time>
                      </p>
                    </li>
                  );
                }
                const c = entry.comment;
                return (
                  <li key={`c-${c.commentId}`} className="flex items-start gap-3">
                    <Avatar name={c.createdByUserName} />
                    <div className="min-w-0 flex-1">
                      <p className="flex flex-wrap items-baseline gap-x-2 text-sm">
                        <span className="font-medium text-foreground">{c.createdByUserName || 'Unknown user'}</span>
                        <time dateTime={c.createdAt} title={formatDateTime(c.createdAt)} className="text-caption text-muted-foreground">
                          {formatRelative(c.createdAt)}
                        </time>
                      </p>
                      <p className="mt-0.5 whitespace-pre-wrap break-words text-sm text-foreground">{c.commentText}</p>
                    </div>
                  </li>
                );
              })}
            </ol>

            {loadError && (
              <div className="mt-4 flex items-center justify-center gap-2 border-t pt-3 text-caption text-muted-foreground">
                <span>Couldn't load older activity.</span>
                <Button variant="link" size="sm" onClick={loadMore}>
                  Retry
                </Button>
              </div>
            )}

            {hasMore && !loadError && (
              <div ref={sentinelRef} className="mt-4 flex items-center justify-center border-t pt-3">
                {loadingMore ? (
                  <span className="inline-flex items-center gap-2 text-caption text-muted-foreground">
                    <Loader2 aria-hidden className="size-3.5 animate-spin" />
                    Loading older activity…
                  </span>
                ) : (
                  <Button variant="ghost" size="sm" onClick={loadMore}>
                    Load older activity
                  </Button>
                )}
              </div>
            )}

            {!hasMore && totalKnownEntries > pageSize && (
              <p className="mt-4 border-t pt-3 text-center text-caption text-muted-foreground">
                All {totalKnownEntries.toLocaleString('en-IN')} activity items loaded
              </p>
            )}
          </>
        )}
      </div>
    </div>
  );
}

export default function ActivityThread(props: ActivityThreadProps) {
  return <ActivityThreadContent key={`${props.commentsPath ?? ''}::${props.pageSize ?? DEFAULT_PAGE_SIZE}`} {...props} />;
}
