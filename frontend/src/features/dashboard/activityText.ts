import { trServer } from "@/lib/serverText";
import { statusLabel } from "@/features/projects/constants";
import type { ProjectStatus } from "@/types";
import { msg, tr } from "@/lib/i18n";

/** Journal entry types as the API writes them in "Logged {type}". */
const LOGGED: Record<string, string> = {
  WorkReport: msg("logged work"),
  Meeting: msg("logged a call or meeting"),
  ClientMessage: msg("logged a client message"),
  ChangeRequest: msg("logged a change request"),
  Note: msg("added a note"),
  Question: msg("logged a question"),
};

/** Actions whose stored wording talks about "projects" while the app says "orders". */
const FIXED: Record<string, string> = {
  "Created project": msg("created an order"),
  "Created project from client search": msg("created an order from Find work"),
  "Updated project": msg("updated the order"),
  "Deleted project": msg("deleted an order"),
};

/**
 * Turns a stored activity action ("Moved project to InProgress", "Logged WorkReport")
 * into words for the feed. Works for old entries too, because nothing is rewritten in the database.
 */
export function activityText(action: string): string {
  const moved = /^Moved project to (\w+)$/.exec(action);
  if (moved) return tr("moved the order to “{status}”", { status: statusLabel(moved[1] as ProjectStatus) });
  const logged = /^Logged (\w+)$/.exec(action);
  if (logged && LOGGED[logged[1]]) return tr(LOGGED[logged[1]]);
  const fixed = FIXED[action];
  if (fixed) return tr(fixed);
  const text = trServer(action);
  return text === action ? action.charAt(0).toLowerCase() + action.slice(1) : text;
}
