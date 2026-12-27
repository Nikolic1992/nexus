# 0011. Who may administer whom

**Status:** accepted and implemented, December 2026.

## Context

Administrators change roles, permissions, teams and departments. A mistake here gives somebody access they should not have, locks everybody out, or leaves tickets that nobody sees. Two administrators can also act at the same moment.

## Decisions

### One question decides

**A person can do to others only what stays within their own access.** `Access` holds somebody's permissions, how far they see (own tickets, departments, organisation) and whether they are SuperAdmin. `Access.Covers` compares two of them. Every rule is this comparison, made in `AccessGuard`:

| Action | Condition |
| --- | --- |
| Give a role | The caller covers the role |
| Change, deactivate or activate a person, or change their teams | The caller covers the person, also when that person is deactivated |
| Change the permissions of a role | The caller covers the role as it is and as it will be |
| Change one's own role, state or role permissions | Never |

- The caller's access is read from the database inside the transaction. The one that the endpoint checked can be up to a minute old.
- The interface asks the server (`mayChange`, `mayGrant`) and does not repeat the rules.
- Identifiers of another organisation answer 404.

### What is fixed

| Fixed | Why |
| --- | --- |
| The five roles and how far each sees | Visibility is in every query. A sixth role would be a feature of its own |
| SuperAdmin has every permission | Somebody must be able to repair the others |
| The last active SuperAdmin stays | 422 `user.last_super_admin`, checked after the change and before the commit |
| Requesters can only have `tickets.read`, `.create` and `.reopen`. Agents and Managers cannot have `users.manage`, `departments.manage`, `settings.manage` or `audit.read` | These concern the whole organisation, which those roles do not see |

Somebody has one role. Giving another replaces it.

### Locks

Every administrative change first takes one advisory lock, so they happen one after another. Two SuperAdmins who demote each other at the same moment therefore cannot both succeed. They are rare enough that waiting costs nothing.

Assigning a ticket holds the rows of its department, team and assignee in shared mode, and a deactivation takes them for itself. A ticket cannot slip into a team that is being closed. Locks are taken in the order administration, department, team, person, ticket.

### When a change takes effect

With the next request, on every instance. After the commit, `UserAccessReader` renews or removes the cached access of everybody concerned, for a role all who have it. A deactivation also changes the security stamp and revokes all refresh tokens, so access tokens that were already issued stop working at once.

### No accounts and no passwords from administrators

People register themselves as Requester, and an administrator gives them a role. Administrators can neither create accounts nor reset passwords, change names or read anything about credentials.

There is no email service, so an invitation or a reset would need a link that the administrator passes on by hand, and a public page that accepts it. That is a second way to sign in, which has to be protected like the first. As registration exists, it would add risk and no ability, except for a forgotten password. That limit is in the [roadmap](../roadmap.md#known-limits-of-authentication) and ends when email is added.

### Taking something out of use

Departments, teams, categories and people are deactivated, never deleted. Before that, the interface shows numbers from the server (`GET …/impact`).

| | Open tickets | Workflow rules and escalations | Saved views |
| --- | --- | --- | --- |
| **Department** | Refused while there are any, and for the last active department | Rules stop working and say why. Its SLA policy stays | Keep working |
| **Team** | Refused while it has any, and for the last active team of a department with open tickets | Both stop working and say why | Keep working |
| **Category** | Keep it. It cannot be chosen for others | Rules stop working and say why | Keep working |
| **Person** deactivated, or without a role that works on tickets | Go back to their team without an assignee | Rules that assign to them stop working and say why | Keep working |
| **Person** removed from a team | Those of the team go back to it. So do those of the department without a team, unless another team keeps the person there | Unchanged | Keep working |

- Help articles keep their department and category ([ADR 0012](0012-knowledge-base.md#when-a-department-or-category-is-deactivated)).
- Refusing protects the rule that every open ticket has somebody who sees it. Moving the tickets silently would hide a decision that a person should make; a bulk change does it in one step.
- Each ticket that goes back gets an entry in its history. The audit log names their number.
- A person who becomes a Requester leaves their teams. Otherwise they would be back unnoticed with the next role. A deactivated person stays in them, so activating restores everything except the tickets.
- A closed ticket can be reopened when its assignee, team or department is gone. It then has no assignee. In a department that is no longer active, an administrator has to move it before anybody can take it.

### Settings

Only the time zone of the organisation, because it is the only setting that the application uses. Changing it recalculates the deadlines of all open tickets, as changing a policy does ([ADR 0009](0009-sla-tracking-and-automation.md)). Everything else is configuration of the installation, listed in the README.

## Consequences

- An Admin can make others Admin, because that gives nothing the Admin lacks. Only a SuperAdmin can change permissions of roles, or anything about a SuperAdmin.
- If a SuperAdmin takes a permission away from Admins, Admins can no longer change a role or a person who has it.
- `--seed` gives a role its permissions when it creates the role, and never again. What administrators changed survives an update. Only SuperAdmin receives new permissions by itself; a migration can give them to others, as for `knowledge.manage`.
- Roles belong to the installation. With several organisations they would have to become part of each.
- A request that read the old access just before the commit can put it back into the cache just after. It is then used for at most 60 seconds, as with signing out everywhere.

## Alternatives

| Alternative | Why not |
| --- | --- |
| Ranking the roles by number | Permissions of roles can change, and a rank would then allow giving away what one lacks |
| Checking the last SuperAdmin with a constraint | PostgreSQL cannot express "at least one row" without a trigger. A lock and a count are easier to follow |
| Free roles for each organisation | Not asked for, and every new role would need its own answer to what it sees |
