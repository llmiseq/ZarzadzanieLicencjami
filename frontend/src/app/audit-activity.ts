// Grupowanie dziennika do widoku dni, wykonawców i przedziałów aktywności.
export type AuditItem = {
  id: number;
  actor: string | null;
  employeeId: string | null;
  department: string | null;
  operation: string;
  tableName: string | null;
  createdAt: string;
  details: string;
};

type ActivitySession = { events: AuditItem[]; startAt: string; endAt: string };
type ActivityUser = Pick<AuditItem, 'actor' | 'employeeId' | 'department'> & {
  sessions: ActivitySession[];
  eventCount: number;
};
export type ActivityDay = { key: string; label: string; users: ActivityUser[]; eventCount: number };
const SESSION_GAP_MS = 30 * 60 * 1000;

export function buildActivityDays(events: AuditItem[], newestFirst: boolean): ActivityDay[] {
  const days = new Map<string, Map<string, AuditItem[]>>();
  const ordered = [...events].sort((a, b) => Date.parse(a.createdAt) - Date.parse(b.createdAt));
  for (const event of ordered) {
    // Group by the operator's local calendar day, not the UTC date stored by the API.
    const date = new Date(event.createdAt);
    const month = String(date.getMonth() + 1).padStart(2, '0');
    const day = String(date.getDate()).padStart(2, '0');
    const key = `${date.getFullYear()}-${month}-${day}`;
    const dayUsers = days.get(key) ?? new Map<string, AuditItem[]>();
    const userKey = event.employeeId || event.actor || '__unknown__';
    const userEvents = dayUsers.get(userKey) ?? [];
    userEvents.push(event);
    dayUsers.set(userKey, userEvents);
    days.set(key, dayUsers);
  }

  return [...days].sort(([a], [b]) => newestFirst ? b.localeCompare(a) : a.localeCompare(b))
    .map(([key, users]) => {
      const [year, month, day] = key.split('-').map(Number);
      const label = new Intl.DateTimeFormat('pl-PL', {
        weekday: 'long', day: 'numeric', month: 'long', year: 'numeric'
      }).format(new Date(year, month - 1, day));
      const grouped = [...users.values()]
        .map(userEvents => groupUserActivity(userEvents, newestFirst))
        .sort((a, b) => (a.actor || '').localeCompare(b.actor || ''));
      return { key, label, users: grouped, eventCount: grouped.reduce((count, user) => count + user.eventCount, 0) };
    });
}

function groupUserActivity(events: AuditItem[], newestFirst: boolean): ActivityUser {
  const sessions: ActivitySession[] = [];
  let current: ActivitySession | undefined;
  for (const event of events) {
    // A gap longer than 30 minutes starts a new group in the activity view.
    if (!current || Date.parse(event.createdAt) - Date.parse(current.endAt) > SESSION_GAP_MS) {
      current = { events: [], startAt: event.createdAt, endAt: event.createdAt };
      sessions.push(current);
    }
    current.events.push(event);
    current.endAt = event.createdAt;
  }
  if (newestFirst) {
    sessions.reverse();
    for (const session of sessions) session.events.reverse();
  }
  const { actor, employeeId, department } = events[0];
  return { actor, employeeId, department, sessions, eventCount: events.length };
}
