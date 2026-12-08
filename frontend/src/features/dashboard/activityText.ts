import { statusLabel } from "@/features/projects/constants";
import type { ProjectStatus } from "@/types";

/** Journal entry types as the API writes them in "Logged {type}". */
const LOGGED: Record<string, string> = {
  WorkReport: "logged work",
  Meeting: "logged a call or meeting",
  ClientMessage: "logged a client message",
  ChangeRequest: "logged a change request",
  Note: "added a note",
  Question: "logged a question",
};

/** Actions whose stored wording talks about "projects" while the app says "orders". */
const FIXED: Record<string, string> = {
  "Created project": "created an order",
  "Created project from client search": "created an order from Find work",
  "Updated project": "updated the order",
  "Deleted project": "deleted an order",
};

/**
 * Turns a stored activity action ("Moved project to InProgress", "Logged WorkReport")
 * into words for the feed. Works for old entries too, because nothing is rewritten in the database.
 */
export function activityText(action: string): string {
  const moved = /^Moved project to (\w+)$/.exec(action);
  if (moved) return `moved the order to “${statusLabel(moved[1] as ProjectStatus)}”`;
  const logged = /^Logged (\w+)$/.exec(action);
  if (logged && LOGGED[logged[1]]) return LOGGED[logged[1]];
  const fixed = FIXED[action];
  if (fixed) return fixed;
  return action.charAt(0).toLowerCase() + action.slice(1);
}
