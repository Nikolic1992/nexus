// Measures the API as a client on the same machine sees it, HTTP included.
//
//   DEMO_PASSWORD=… node scripts/performance/measure.mjs http://localhost:5081 [what] [requests]
//
// "read" times every list, search and report for each role, one request after the other. "read:sla" only
// those with "sla" in their name. "load" sends a mixture, eight at once. "write" opens and changes tickets,
// and "policy" changes policies and hours while tickets are opened.
//
// Point it at an API whose database was filled by generate.sql; it checks first that the volume is there.
// "write" and "policy" need an API with a high RateLimiting__SubmissionsPerMinute. docs/performance.md has
// the results.

const [base = 'http://localhost:5081', filter = 'read', count = '60'] = process.argv.slice(2);
const requests = Number(count);
const password = process.env.DEMO_PASSWORD;

if (!password) {
  console.error('Set DEMO_PASSWORD to the password of the demonstration accounts.');
  process.exit(1);
}

const api = `${base}/api/v1`;
const sessions = new Map();

async function signIn(who) {
  const response = await fetch(`${api}/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email: `${who}@nexus.example`, password }),
  });
  if (!response.ok) throw new Error(`Signing in as ${who}: ${response.status}`);
  const { accessToken } = await response.json();
  sessions.set(who, { accessToken, at: Date.now() });
}

async function send(who, method, path, body) {
  // An access token lives for ten minutes.
  if (!sessions.has(who) || Date.now() - sessions.get(who).at > 480_000) await signIn(who);
  const started = performance.now();
  const response = await fetch(api + path, {
    method,
    headers: { Authorization: `Bearer ${sessions.get(who).accessToken}`, 'Content-Type': 'application/json' },
    body: body && JSON.stringify(body),
  });
  const text = await response.text();
  const elapsed = performance.now() - started;
  if (!response.ok) throw new Error(`${method} ${path} as ${who}: ${response.status} ${text.slice(0, 300)}`);
  return { elapsed, data: text ? JSON.parse(text) : null };
}

function report(name, times) {
  const sorted = times.toSorted((a, b) => a - b);
  const at = (share) => sorted[Math.min(sorted.length - 1, Math.ceil(share * sorted.length) - 1)].toFixed(0).padStart(5);
  console.log(`${name.padEnd(58)} ${at(0.5)} ${at(0.95)} ${at(1)}`);
}

async function measure(who, name, path) {
  const times = [];
  // The first answers also compile queries and fill connection pools.
  for (let i = -3; i < requests; i++) {
    const { elapsed } = await send(who, 'GET', typeof path === 'function' ? path(i + 3) : path);
    if (i >= 0) times.push(elapsed);
  }
  report(`${who}: ${name}`, times);
}

const day = (daysAgo) => new Date(Date.now() - daysAgo * 86_400_000).toISOString().slice(0, 10);

// Every request asks for other days, so that none is answered from the cache.
const seed = 1 + Math.floor(Math.random() * 40);
const period = (length) => (i) => `range=Custom&from=${day(length + seed + i)}&to=${day(seed + i)}`;

const { data: first } = await send('admin', 'GET', '/tickets?pageSize=100');
if (first.totalCount < 10_000) {
  console.error(`Only ${first.totalCount} tickets: this is not a volume database.`);
  process.exit(1);
}
console.log(`${first.totalCount} tickets, ${requests} requests each. Milliseconds: median, 95th percentile, maximum.\n`);

if (filter.startsWith('read')) {
  const only = filter.split(':')[1] ?? '';
  const run = async (who, name, path) => (`${who}: ${name}`.includes(only) ? measure(who, name, path) : undefined);

  for (const who of ['admin', 'manager', 'agent', 'requester']) {
    await run(who, 'list, default order', '/tickets');
    await run(who, 'list, page 200', '/tickets?page=200');
    await run(who, 'list, open', '/tickets?status=New&status=Open&status=InProgress');
    await run(who, 'list, sort=-priority', '/tickets?sort=-priority');
    await run(who, 'list, sort=slaDueAt', '/tickets?sort=slaDueAt');
    await run(who, 'list, open, sort=slaDueAt', '/tickets?status=New&status=Open&status=InProgress&sort=slaDueAt');
    await run(who, 'list, sla=Breached', '/tickets?sla=Breached');
    await run(who, 'list, sla=AtRisk&sla=OnTrack', '/tickets?sla=AtRisk&sla=OnTrack');
    await run(who, 'list, assignee=me', '/tickets?assignee=me');
    await run(who, 'list, assignee=none, open', '/tickets?assignee=none&status=New&status=Open');
    await run(who, 'list, overdue', '/tickets?overdue=true');
    await run(who, 'list, tag', '/tickets?tag=topic-7');
    await run(who, 'search, frequent word', '/tickets?search=laptop');
    await run(who, 'search, two words', '/tickets?search=laptop%20vpn');
    await run(who, 'search, rare word', (i) => `/tickets?search=${50_000 + i}`);
    await run(who, 'search, ticket number', (i) => `/tickets?search=NEX-0${50_000 + i}`);
    const { data: list } = await send(who, 'GET', '/tickets?pageSize=100');
    const id = (i) => list.items[i % list.items.length].id;
    await run(who, 'ticket', (i) => `/tickets/${id(i)}`);
    await run(who, 'ticket, comments', (i) => `/tickets/${id(i)}/comments`);
    await run(who, 'ticket, history', (i) => `/tickets/${id(i)}/history`);
    await run(who, 'queues', '/queues');
    await run(who, 'tags', '/tags');
    await run(who, 'dashboard, summary, 30 days', (i) => `/dashboard/summary?${period(29)(i)}`);
    await run(who, 'dashboard, summary, a year', (i) => `/dashboard/summary?${period(364)(i)}`);
    await run(who, 'dashboard, trends, a year', (i) => `/dashboard/trends?${period(364)(i)}`);
    await run(who, 'dashboard, breakdowns, a year', (i) => `/dashboard/breakdowns?${period(364)(i)}`);
    if (who === 'admin' || who === 'manager') {
      await run(who, 'dashboard, performance, a year', (i) => `/dashboard/performance?${period(364)(i)}`);
    }
    await run(who, 'dashboard, activity', '/dashboard/activity');
    await run(who, 'notifications, unread count', '/notifications/unread-count');
    await run(who, 'notifications, list', '/notifications?pageSize=10');
    await run(who, 'notifications, unread', '/notifications?unread=true');
    if (who !== 'requester') {
      await run(who, 'requesters', '/customers');
      await run(who, 'requesters, by open tickets', '/customers?sort=-openTickets');
      await run(who, 'requesters, search', '/customers?search=person%201');
      await run(who, 'departments', '/departments/overview');
      await run(who, 'teams', '/teams/overview');
      await run(who, 'colleagues for a mention', (i) => `/tickets/${id(i)}/colleagues?search=per`);
    }
    if (who === 'admin' || who === 'manager') {
      for (const groupBy of ['Department', 'Team', 'Category']) {
        await run(who, `reports, by ${groupBy.toLowerCase()}, a year`, (i) => `/reports/service?${period(364)(i)}&groupBy=${groupBy}`);
      }
      await run(who, 'reports, agents, a year', (i) => `/reports/agents?${period(364)(i)}`);
      await run(who, 'reports, trends, a year', (i) => `/reports/trends?${period(364)(i)}`);
    }
    if (who === 'admin') {
      await run(who, 'users', '/users');
      await run(who, 'users, last page', '/users?page=200');
      await run(who, 'users, search', '/users?search=visitor%2012');
      await run(who, 'users, agents by date', '/users?role=Agent&sort=-createdAt');
      const { data: users } = await send(who, 'GET', '/users?role=Agent&pageSize=100');
      await run(who, 'users, consequences', (i) => `/users/${users.items[i % users.items.length].id}/impact`);
      await run(who, 'categories', '/categories/overview');
      await run(who, 'roles', '/roles');
      await run(who, 'audit log', '/admin/audit-log');
    }
  }
}

if (filter === 'write') {
  const { data: departments } = await send('admin', 'GET', '/departments');
  const department = departments.find((d) => d.key === 'IT').id;
  const [create, reply, note, change] = [[], [], [], []];

  for (let i = -3; i < requests; i++) {
    const opened = await send('admin', 'POST', '/tickets', {
      subject: `Measured ${i}`, description: 'Opened by the measurement.', departmentId: department, priority: 'High',
    });
    const path = `/tickets/${opened.data.id}`;
    const said = await send('admin', 'POST', `${path}/comments`, { body: 'A reply.', isInternal: false });
    const noted = await send('admin', 'POST', `${path}/comments`, { body: 'A note.', isInternal: true });
    // A rule may have changed the ticket in the meantime.
    const { data: now } = await send('admin', 'GET', path);
    const changed = await send('admin', 'POST', `${path}/status`, { version: now.version, status: 'InProgress' });
    if (i >= 0) [[create, opened], [reply, said], [note, noted], [change, changed]].forEach(([to, from]) => to.push(from.elapsed));
  }

  report('admin: open a ticket', create);
  report('admin: reply', reply);
  report('admin: write a note', note);
  report('admin: change the status', change);
}

if (filter === 'load') {
  // Eight people who never pause, for twenty seconds.
  const mix = [
    ['agent', '/tickets'], ['agent', '/tickets?assignee=me'], ['manager', '/tickets?sla=Breached'], ['requester', '/tickets'],
    ['admin', '/tickets?sort=slaDueAt&status=New&status=Open'], ['agent', '/tickets?search=laptop%20vpn'],
    ['agent', '/dashboard/summary'], ['manager', '/dashboard/activity'], ['manager', '/queues'],
  ];
  for (const [who] of mix) if (!sessions.has(who)) await signIn(who);
  const times = [];
  const end = Date.now() + 20_000;
  await Promise.all(Array.from({ length: 8 }, async (_, worker) => {
    for (let i = worker; Date.now() < end; i++) times.push((await send(...[mix[i % mix.length][0], 'GET', mix[i % mix.length][1]])).elapsed);
  }));
  report(`8 at once, mixed: ${(times.length / 20).toFixed(0)} requests a second`, times);
}

if (filter === 'policy') {
  // An administrator changes policies while six people open tickets, as the web app does it: with a key.
  const { data: departments } = await send('admin', 'GET', '/departments');
  const { data: policies } = await send('admin', 'GET', '/sla/policies');
  for (const who of ['agent', 'manager', 'requester']) await signIn(who);
  const answers = new Map();
  const waits = [];
  let isDone = false;

  const people = Array.from({ length: 6 }, async (_, worker) => {
    const who = ['agent', 'manager', 'requester'][worker % 3];
    for (let i = 0; !isDone; i++) {
      const started = performance.now();
      const response = await fetch(`${api}/tickets`, {
        method: 'POST',
        headers: {
          Authorization: `Bearer ${sessions.get(who).accessToken}`,
          'Content-Type': 'application/json',
          'Idempotency-Key': crypto.randomUUID(),
        },
        body: JSON.stringify({
          subject: `Opened during a change ${worker}-${i}`, description: 'By the measurement.',
          departmentId: departments[i % departments.length].id, priority: 'High',
        }),
      });
      await response.text();
      waits.push(performance.now() - started);
      answers.set(response.status, (answers.get(response.status) ?? 0) + 1);
      await new Promise((resolve) => setTimeout(resolve, 200));
    }
  });

  await new Promise((resolve) => setTimeout(resolve, 1_000));
  const replace = async (what, path, body) => {
    const started = performance.now();
    const response = await fetch(api + path, {
      method: 'PUT',
      headers: { Authorization: `Bearer ${sessions.get('admin').accessToken}`, 'Content-Type': 'application/json' },
      body: JSON.stringify(body),
    });
    console.log(`Changing ${what}: ${response.status} after ${(performance.now() - started).toFixed(0)} ms`);
    if (!response.ok) console.log((await response.text()).slice(0, 300));
    await new Promise((resolve) => setTimeout(resolve, 1_000));
  };
  for (const policy of policies.items) {
    await replace(`the policy "${policy.name}"`, `/sla/policies/${policy.id}`, {
      name: policy.name, departmentId: policy.department?.id ?? null, businessHoursId: policy.businessHours.id,
      warningPercent: policy.warningPercent === 80 ? 75 : 80, targets: policy.targets,
      escalations: policy.escalations.map((e) => ({ kind: e.kind, trigger: e.trigger, teamId: e.team?.id ?? null, priority: e.priority })),
      version: policy.version,
    });
  }
  const { data: hours } = await send('admin', 'GET', '/sla/business-hours');
  for (const item of hours.items) {
    const [first, ...others] = item.periods;
    await replace(`the hours "${item.name}", which every ticket is measured in`, `/sla/business-hours/${item.id}`, {
      name: item.name, version: item.version,
      periods: [{ ...first, closesAt: first.closesAt === '17:45:00' ? '17:30:00' : '17:45:00' }, ...others],
    });
  }
  isDone = true;
  await Promise.all(people);
  report(`opening tickets meanwhile (${waits.length})`, waits);
  console.log('Answers:', Object.fromEntries(answers));
}
