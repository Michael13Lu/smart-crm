"use server";

import { updateTag } from "next/cache";

/** After a demo is saved, hidden or deleted: its public page reads the new version at once. */
export async function refreshDemo(slug: string) {
  if (/^[a-z0-9-]{1,60}$/.test(slug)) updateTag(`demo:${slug}`);
}
