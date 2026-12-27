-- Fills a database with tickets, so that speed can be measured on a realistic volume.
--
--   psql -d nexus_perf_100k -v tickets=100000 -f scripts/performance/generate.sql
--
-- It writes tickets that nobody opened, so it refuses every database whose name does not begin with
-- "nexus_perf", and one that has been filled before. The database needs the schema and the starting data
-- (--migrate --seed) first. docs/performance.md describes the whole procedure.
--
-- What it imitates: two years of a company with 440 people. More tickets lately than long ago, few at
-- weekends, most of them in IT, and most of the old ones closed. Every row that a ticket would have left
-- behind is there: comments, notes, history, assignments, targets, outbox messages.

\set ON_ERROR_STOP on
\if :{?tickets}
\else
  \set tickets 100000
\endif

BEGIN;

DO $$
BEGIN
    IF current_database() !~ '^nexus_perf' THEN
        RAISE EXCEPTION 'Refusing to fill the database "%". Its name has to begin with "nexus_perf".', current_database();
    END IF;

    IF (SELECT count(*) FROM nexus.tickets) > 1000 THEN
        RAISE EXCEPTION 'The database "%" has been filled before. Drop it and start again.', current_database();
    END IF;
END $$;

SET LOCAL search_path = nexus, pg_temp;
SET LOCAL work_mem = '256MB';
SET LOCAL synchronous_commit = off;
SELECT setseed(0.42);

-- The application's identifiers are UUIDs of version 7. Random ones would spread index pages differently.
CREATE FUNCTION pg_temp.uuid7(moment timestamptz) RETURNS uuid LANGUAGE sql VOLATILE AS $$
    SELECT encode(set_bit(set_bit(overlay(uuid_send(gen_random_uuid())
        PLACING substring(int8send((extract(epoch FROM moment) * 1000)::bigint) FROM 3) FROM 1 FOR 6), 52, 1), 53, 1), 'hex')::uuid
$$;

CREATE TEMP TABLE words AS
SELECT row_number() OVER () AS n, word FROM regexp_split_to_table(
    'laptop monitor keyboard printer scanner headset docking station battery charger cable adapter screen display '
    'network wifi vpn firewall router switch server database backup storage disk memory update patch version license '
    'account password login access permission group folder drive share mailbox calendar meeting invite signature '
    'invoice payment expense receipt supplier contract order budget payroll salary bonus tax report approval '
    'vacation leave onboarding training interview badge parking desk chair room heating light door key alarm elevator '
    'customer delivery refund shipment warehouse return address phone number ticket request question problem error '
    'message warning since yesterday morning again still never always sometimes after before during while restart '
    'install remove replace check please help urgent colleague manager team office floor building project deadline '
    'cannot open close send receive print connect sync upload download save load slow broken missing wrong new old '
    'because the and with from this that have need would like tried twice already without success thanks', ' ') AS word;

-- People. Without a password, so nobody can sign in as one of them.
CREATE TEMP TABLE people AS
SELECT pg_temp.uuid7(now() - interval '800 days') AS id, i AS n, i <= 60 AS is_agent
FROM generate_series(1, 440) i;

INSERT INTO users (id, organization_id, display_name, is_active, created_at, updated_at, user_name, normalized_user_name,
    email, normalized_email, email_confirmed, security_stamp, lockout_enabled, access_failed_count)
SELECT p.id, (SELECT id FROM organizations ORDER BY id LIMIT 1), 'Person ' || lpad(p.n::text, 3, '0'), true, now(), now(),
    'person' || p.n || '@volume.example', upper('person' || p.n || '@volume.example'),
    'person' || p.n || '@volume.example', upper('person' || p.n || '@volume.example'), false, 'none', true, 0
FROM people p;

INSERT INTO user_roles (user_id, role_id)
SELECT p.id, r.id FROM people p JOIN roles r ON r.name = CASE WHEN p.is_agent THEN 'Agent' ELSE 'Requester' END;

CREATE TEMP TABLE team_list AS
SELECT t.id, t.department_id, d.key, row_number() OVER (ORDER BY d.key, t.name) AS n,
    row_number() OVER (PARTITION BY d.id ORDER BY t.name) AS position, count(*) OVER (PARTITION BY d.id) AS siblings
FROM teams t JOIN departments d ON d.id = t.department_id WHERE t.is_active;

INSERT INTO team_members (team_id, user_id)
SELECT t.id, p.id FROM people p JOIN team_list t ON t.n = 1 + p.n % (SELECT count(*) FROM team_list) WHERE p.is_agent;

CREATE TEMP TABLE members AS
SELECT m.team_id, m.user_id, row_number() OVER (PARTITION BY m.team_id ORDER BY m.user_id) AS position,
    count(*) OVER (PARTITION BY m.team_id) AS siblings
FROM team_members m;

CREATE TEMP TABLE requesters AS
SELECT ur.user_id AS id, row_number() OVER (ORDER BY ur.user_id) AS n FROM user_roles ur JOIN roles r ON r.id = ur.role_id WHERE r.name = 'Requester';

INSERT INTO tags (id, organization_id, name)
SELECT gen_random_uuid(), (SELECT id FROM organizations ORDER BY id LIMIT 1), 'topic-' || i FROM generate_series(1, 40) i;

-- Rows are drawn first and combined afterwards: random() in a join condition would be drawn once per pair.
CREATE TEMP TABLE draws AS
SELECT i, now() - power(random(), 1.3) * interval '730 days' AS created_at,
    random() AS a, random() AS b, random() AS c, random() AS d, random() AS e, random() AS f, random() AS g, random() AS h, random() AS k
FROM generate_series(1, :tickets) i;

-- Most of what falls on a weekend moves to the Monday after it.
UPDATE draws SET created_at = least(created_at + interval '2 days', now() - h * interval '6 hours')
WHERE extract(isodow FROM created_at) > 5 AND k < 0.85;

CREATE TEMP TABLE facts AS
SELECT pg_temp.uuid7(d.created_at) AS id, d.i, d.created_at,
    CASE WHEN d.a < 0.45 THEN 'IT' WHEN d.a < 0.70 THEN 'CS' WHEN d.a < 0.82 THEN 'HR' WHEN d.a < 0.92 THEN 'OPS' ELSE 'FIN' END AS key,
    CASE WHEN d.b < 0.05 THEN 'Critical' WHEN d.b < 0.25 THEN 'High' WHEN d.b < 0.75 THEN 'Medium' ELSE 'Low' END AS priority,
    CASE
        WHEN d.created_at < now() - interval '30 days' THEN
            CASE WHEN d.c < 0.955 THEN 'Closed' WHEN d.c < 0.975 THEN 'Resolved' WHEN d.c < 0.985 THEN 'PendingCustomer'
                 WHEN d.c < 0.990 THEN 'PendingInternal' WHEN d.c < 0.995 THEN 'InProgress' ELSE 'Open' END
        WHEN d.created_at < now() - interval '7 days' THEN
            CASE WHEN d.c < 0.55 THEN 'Closed' WHEN d.c < 0.75 THEN 'Resolved' WHEN d.c < 0.82 THEN 'PendingCustomer'
                 WHEN d.c < 0.86 THEN 'PendingInternal' WHEN d.c < 0.94 THEN 'InProgress' WHEN d.c < 0.99 THEN 'Open' ELSE 'Reopened' END
        ELSE
            CASE WHEN d.c < 0.10 THEN 'Closed' WHEN d.c < 0.35 THEN 'Resolved' WHEN d.c < 0.42 THEN 'PendingCustomer'
                 WHEN d.c < 0.45 THEN 'PendingInternal' WHEN d.c < 0.65 THEN 'InProgress' WHEN d.c < 0.80 THEN 'Open' ELSE 'New' END
    END AS status,
    d.d, d.e, d.f, d.g, d.h, d.k,
    -- Half of the tickets are resolved within about a day and a half, a few take weeks.
    least(d.created_at + (0.02 + power(d.f, 5) * 45 + d.g * 3) * interval '1 day', now() - interval '1 minute') AS finished_at
FROM draws d;

CREATE TEMP TABLE placed AS
SELECT f.*, dep.id AS department_id, t.id AS team_id,
    CASE WHEN f.status <> 'New' AND f.e < 0.93 THEN m.user_id END AS assignee_id,
    r.id AS requester_id, c.id AS category_id,
    f.status IN ('Resolved', 'Closed') AS is_finished
FROM facts f
JOIN departments dep ON dep.key = f.key
JOIN requesters r ON r.n = 1 + floor(power(f.h, 1.5) * (SELECT count(*) FROM requesters))::int
LEFT JOIN team_list t ON t.department_id = dep.id AND t.position = 1 + floor(f.d * 0.999 * t.siblings)::int AND f.g < 0.92
LEFT JOIN members m ON m.team_id = t.id AND m.position = 1 + floor(f.k * 0.999 * m.siblings)::int
LEFT JOIN LATERAL (
    SELECT x.id FROM (
        SELECT id, row_number() OVER (ORDER BY name) AS position, count(*) OVER () AS siblings
        FROM ticket_categories WHERE department_id = dep.id) x
    WHERE x.position = 1 + floor(f.f * 0.999 * x.siblings)::int AND f.e < 0.85) c ON true;

CREATE INDEX ON placed (id);
ANALYZE placed;

INSERT INTO tickets (id, organization_id, number, subject, description, status, priority, requester_id, department_id, team_id,
    assignee_id, category_id, due_at, resolved_at, closed_at, deleted_at, version, created_at, updated_at)
SELECT p.id, (SELECT id FROM organizations ORDER BY id LIMIT 1), nextval('ticket_numbers'),
    initcap(split_part(text.body, ' ', 1)) || ' ' || split_part(text.body, ' ', 2) || ' ' || split_part(text.body, ' ', 3)
        || ' ' || split_part(text.body, ' ', 4) || ' ' || p.i,
    text.body, p.status, p.priority, p.requester_id, p.department_id, p.team_id, p.assignee_id, p.category_id,
    CASE WHEN p.d < 0.30 THEN p.created_at + (1 + p.k * 14) * interval '1 day' END,
    CASE WHEN p.is_finished THEN p.finished_at END,
    CASE WHEN p.status = 'Closed' THEN least(p.finished_at + p.k * interval '7 days', now()) END,
    CASE WHEN p.h > 0.995 THEN now() END,
    2 + floor(p.g * 6)::int, p.created_at,
    CASE WHEN p.is_finished THEN least(p.finished_at + p.k * interval '7 days', now())
         ELSE p.created_at + p.k * (now() - p.created_at) END
FROM placed p
CROSS JOIN LATERAL (
    SELECT string_agg(w.word, ' ') AS body
    FROM (SELECT 1 + floor(random() * (SELECT count(*) FROM words))::int AS n
          FROM generate_series(1, 12 + (p.i % 60)) s WHERE p.i > 0 OFFSET 0) x
    JOIN words w ON w.n = x.n) text
ORDER BY p.created_at;

INSERT INTO ticket_tags (ticket_id, tag_id)
SELECT DISTINCT p.id, t.id
FROM placed p CROSS JOIN generate_series(1, 2) s JOIN tags t ON t.name = 'topic-' || (1 + floor(power(CASE s WHEN 1 THEN p.h ELSE p.k END, 2) * 39.9)::int)
WHERE p.e < 0.40;

INSERT INTO ticket_watchers (ticket_id, user_id, created_at)
SELECT p.id, r.id, p.created_at FROM placed p JOIN requesters r ON r.n = 1 + p.i % 300 WHERE p.g < 0.10;

INSERT INTO ticket_assignments (id, ticket_id, assignee_id, started_at)
SELECT pg_temp.uuid7(created_at), id, assignee_id, created_at + (finished_at - created_at) * 0.2 FROM placed WHERE assignee_id IS NOT NULL;

-- Three comments on average: none on many tickets, up to twelve on some. A quarter are internal notes.
CREATE TEMP TABLE talk AS
SELECT p.id AS ticket_id, p.requester_id, p.assignee_id, s AS position, random() AS a, random() AS b,
    p.created_at + (coalesce(CASE WHEN p.is_finished THEN p.finished_at END, now()) - p.created_at) * (s / 13.0) AS created_at
FROM placed p CROSS JOIN LATERAL generate_series(1, floor(power(p.f, 2) * 12.5)::int) s
WHERE p.status <> 'New';

INSERT INTO ticket_comments (id, ticket_id, author_id, body, is_internal, created_at)
SELECT pg_temp.uuid7(created_at), ticket_id,
    CASE WHEN assignee_id IS NOT NULL AND (position % 2 = 1 OR a < 0.25) THEN assignee_id ELSE requester_id END,
    repeat('What was said about it. ', 1 + floor(b * 20)::int), a < 0.25 AND assignee_id IS NOT NULL, created_at
FROM talk;

CREATE TEMP TABLE entries AS
SELECT id AS ticket_id, requester_id AS actor_id, 'Created' AS action, false AS is_internal, '[]'::jsonb AS changes, created_at AS occurred_at FROM placed
UNION ALL
SELECT id, assignee_id, 'AssignmentChanged', false, '[{"field":"team","from":null,"to":"Service Desk"},{"field":"assignee","from":null,"to":"Person"}]',
    created_at + (finished_at - created_at) * 0.2 FROM placed WHERE assignee_id IS NOT NULL
UNION ALL
SELECT id, assignee_id, 'StatusChanged', false, '[{"field":"status","from":"New","to":"InProgress"}]',
    created_at + (finished_at - created_at) * 0.3 FROM placed WHERE assignee_id IS NOT NULL
UNION ALL
SELECT id, coalesce(assignee_id, requester_id), 'StatusChanged', false, '[{"field":"status","from":"InProgress","to":"Resolved"}]', finished_at FROM placed WHERE is_finished
UNION ALL
SELECT id, coalesce(assignee_id, requester_id), 'StatusChanged', false, '[{"field":"status","from":"Resolved","to":"Closed"}]',
    least(finished_at + k * interval '7 days', now()) FROM placed WHERE status = 'Closed'
UNION ALL
SELECT id, NULL, 'SlaBreached', true, '[{"field":"target","from":null,"to":"Resolution"}]', least(created_at + interval '4 days', now()) FROM placed WHERE f > 0.80
UNION ALL
SELECT ticket_id, coalesce(assignee_id, requester_id), 'CommentAdded', a < 0.25 AND assignee_id IS NOT NULL, '[]', created_at FROM talk;

INSERT INTO ticket_history (id, ticket_id, actor_id, action, is_internal, changes, occurred_at)
SELECT pg_temp.uuid7(occurred_at), ticket_id, actor_id, action, is_internal, changes, occurred_at FROM entries ORDER BY occurred_at;

-- What a dispatcher that keeps up leaves behind: a week of delivered messages.
INSERT INTO outbox_messages (id, type, payload, occurred_at, attempts, next_attempt_at, processed_at)
SELECT pg_temp.uuid7(h.occurred_at),
    'ticket.' || lower(regexp_replace(h.action, '(?<!^)([A-Z])', '_\1', 'g')),
    jsonb_build_object('ticketId', h.ticket_id, 'historyId', h.id, 'actorId', h.actor_id, 'isInternal', h.is_internal),
    h.occurred_at, 1, h.occurred_at, h.occurred_at + interval '3 seconds'
FROM ticket_history h WHERE h.occurred_at > now() - interval '7 days';

-- Two targets for each ticket. The deadline counts calendar days instead of office hours, which changes
-- nothing for the database.
INSERT INTO sla_tracking (ticket_id, kind, business_hours_id, target, warning_percent, consumed, running_since, paused_at,
    warn_at, due_at, warned_at, breached_at, completed_at)
SELECT p.id, k.kind, (SELECT id FROM business_hours ORDER BY id LIMIT 1), x.target, 80,
    CASE WHEN y.is_done THEN least(x.target, interval '3 hours') WHEN y.is_late THEN x.target ELSE interval '0' END,
    CASE WHEN NOT y.is_done AND NOT y.is_late AND NOT y.is_paused THEN p.created_at END,
    CASE WHEN NOT y.is_done AND NOT y.is_late AND y.is_paused THEN p.created_at + interval '1 hour' END,
    CASE WHEN NOT y.is_paused OR y.is_late THEN x.due_at - x.target * 0.6 END,
    CASE WHEN NOT y.is_paused OR y.is_late THEN x.due_at END,
    CASE WHEN y.is_late THEN x.due_at - x.target * 0.6 END,
    CASE WHEN y.is_late THEN x.due_at END,
    CASE WHEN y.is_done THEN CASE k.kind WHEN 'FirstResponse' THEN p.created_at + (p.finished_at - p.created_at) * 0.2 ELSE p.finished_at END END
FROM placed p
CROSS JOIN (VALUES ('FirstResponse', 1), ('Resolution', 5)) k (kind, factor)
CROSS JOIN LATERAL (
    SELECT t.target, p.created_at + t.target * 3 AS due_at
    FROM (SELECT k.factor * CASE p.priority WHEN 'Critical' THEN interval '1 hour' WHEN 'High' THEN interval '4 hours'
        WHEN 'Medium' THEN interval '9 hours' ELSE interval '18 hours' END AS target) t) x
CROSS JOIN LATERAL (
    SELECT p.is_finished OR (k.kind = 'FirstResponse' AND p.status <> 'New') AS is_done,
        x.due_at < least(now(), CASE WHEN p.is_finished THEN p.finished_at ELSE now() END)
            AND (k.kind = 'Resolution' OR p.f > 0.85 OR p.status = 'New') AS is_late,
        k.kind = 'Resolution' AND p.status = 'PendingCustomer' AS is_paused) y;

INSERT INTO workflow_executions (id, rule_id, ticket_id, event_id, outcome, occurred_at)
SELECT pg_temp.uuid7(p.created_at), (SELECT id FROM workflow_rules ORDER BY id LIMIT 1), p.id, gen_random_uuid(), 'Applied', p.created_at + interval '5 seconds'
FROM placed p WHERE p.key = 'IT' AND p.priority IN ('Critical', 'High');

INSERT INTO idempotency_records (user_id, key, request_hash, response_body, created_at, expires_at)
SELECT p.requester_id, 'volume-' || p.i, '\x00', '{}', p.created_at, p.created_at + interval '24 hours'
FROM placed p WHERE p.created_at > now() - interval '90 days';

INSERT INTO refresh_tokens (id, user_id, family_id, token_hash, created_at, expires_at, family_expires_at, used_at)
SELECT gen_random_uuid(), p.id, gen_random_uuid(), sha256((p.id::text || i)::bytea), at, at + interval '7 days', at + interval '30 days', at + interval '10 minutes'
FROM people p CROSS JOIN generate_series(1, 100) i CROSS JOIN LATERAL (SELECT now() - i * interval '18 hours' AS at) x;

-- Only where the schema has it already, so that an older version can be measured as well.
DO $$
BEGIN
    IF to_regclass('nexus.audit_log') IS NOT NULL THEN
        EXECUTE $insert$
            INSERT INTO nexus.audit_log (id, organization_id, actor_id, action, entity_type, entity_id, entity_name, changes, occurred_at)
            SELECT h.id, t.organization_id, h.actor_id, 'ticket.' || lower(regexp_replace(h.action, '(?<!^)([A-Z])', '_\1', 'g')),
                'Ticket', t.id, 'NEX-' || lpad(t.number::text, 6, '0'), h.changes, h.occurred_at
            FROM nexus.ticket_history h JOIN nexus.tickets t ON t.id = h.ticket_id
            ORDER BY h.occurred_at
            $insert$;
    END IF;
END $$;

-- What Phase 8 added, again only where the schema has it.
DO $$
BEGIN
    IF to_regclass('nexus.notifications') IS NOT NULL THEN
        -- A longer list of users: people who have an account and never asked for anything.
        EXECUTE $insert$
            INSERT INTO nexus.users (id, organization_id, display_name, is_active, created_at, updated_at, user_name,
                normalized_user_name, email, normalized_email, email_confirmed, security_stamp, lockout_enabled, access_failed_count)
            SELECT gen_random_uuid(), (SELECT id FROM nexus.organizations ORDER BY id LIMIT 1), 'Visitor ' || lpad(i::text, 4, '0'),
                i % 10 > 0, now() - i * interval '3 hours', now(), x.email, upper(x.email), x.email, upper(x.email), false, 'none', true, 0
            FROM generate_series(1, 5000) i CROSS JOIN LATERAL (SELECT 'visitor' || i || '@volume.example' AS email) x
            $insert$;
        EXECUTE $insert$
            INSERT INTO nexus.user_roles (user_id, role_id)
            SELECT u.id, r.id FROM nexus.users u JOIN nexus.roles r ON r.name = 'Requester' WHERE u.email LIKE 'visitor%@volume.example'
            $insert$;

        -- Ninety days of news for those whom a ticket concerns. What is older than two weeks has been read.
        EXECUTE $insert$
            INSERT INTO nexus.notifications (id, user_id, event_id, ticket_id, kind, is_internal, created_at, read_at)
            SELECT pg_temp.uuid7(h.occurred_at), p.user_id, h.id, h.ticket_id,
                CASE h.action WHEN 'CommentAdded' THEN 'Commented' WHEN 'AssignmentChanged' THEN 'Assigned'
                    WHEN 'SlaBreached' THEN 'SlaBreached' ELSE 'Resolved' END,
                h.is_internal, h.occurred_at + interval '3 seconds',
                CASE WHEN h.occurred_at < now() - interval '14 days' THEN h.occurred_at + interval '1 hour' END
            FROM nexus.ticket_history h
            JOIN nexus.tickets t ON t.id = h.ticket_id
            CROSS JOIN LATERAL (
                SELECT t.requester_id WHERE NOT h.is_internal AND h.action <> 'AssignmentChanged'
                UNION SELECT t.assignee_id WHERE t.assignee_id IS NOT NULL
                UNION SELECT w.user_id FROM nexus.ticket_watchers w
                    WHERE w.ticket_id = t.id AND NOT h.is_internal AND h.action <> 'AssignmentChanged') p (user_id)
            WHERE h.occurred_at > now() - interval '90 days' AND p.user_id IS DISTINCT FROM h.actor_id
                AND (h.action IN ('CommentAdded', 'AssignmentChanged', 'SlaBreached')
                    OR (h.action = 'StatusChanged' AND h.changes @> '[{"to":"Resolved"}]'))
            ORDER BY h.occurred_at
            $insert$;

        -- The hardest case: the demonstration requester used to be an agent, and none of the 5,000 unread
        -- notifications from that time may be shown or counted.
        EXECUTE $insert$
            INSERT INTO nexus.notifications (id, user_id, event_id, ticket_id, kind, is_internal, created_at)
            SELECT pg_temp.uuid7(h.occurred_at), u.id, h.id, h.ticket_id, 'Commented', h.is_internal, h.occurred_at
            FROM (SELECT * FROM nexus.ticket_history WHERE action = 'CommentAdded' ORDER BY occurred_at DESC LIMIT 5200) h
            JOIN nexus.tickets t ON t.id = h.ticket_id
            JOIN nexus.users u ON u.email = 'requester@nexus.example' AND u.id <> t.requester_id
            ON CONFLICT DO NOTHING
            $insert$;
    END IF;
END $$;

COMMIT;

VACUUM (ANALYZE);

SELECT relname AS "table", n_live_tup AS "rows", pg_size_pretty(pg_total_relation_size(relid)) AS "size"
FROM pg_stat_user_tables WHERE schemaname = 'nexus' AND n_live_tup > 1000 ORDER BY pg_total_relation_size(relid) DESC;
SELECT status, count(*), round(100.0 * count(*) / sum(count(*)) OVER (), 1) AS percent FROM nexus.tickets GROUP BY status ORDER BY 2 DESC;
