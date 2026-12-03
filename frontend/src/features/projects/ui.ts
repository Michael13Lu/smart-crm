import type { ProjectDetail } from "@/types";

export const card = "bg-white rounded-2xl border border-gray-100 shadow-sm";
export const input =
  "w-full px-3 py-2 rounded-xl border border-gray-200 text-sm text-gray-700 bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500";

/** Runs an API action that returns the updated project; shows the error on failure. */
export type Run = (action: () => Promise<ProjectDetail>, fallback: string) => Promise<boolean>;
