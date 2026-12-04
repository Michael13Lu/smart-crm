"use client";

import { useCallback, useEffect, useState } from "react";
import { CheckCircle2, Circle, ClipboardList, Plus } from "lucide-react";
import { tasksService } from "@/services/tasks.service";
import { CreateTaskModal } from "@/features/tasks/CreateTaskModal";
import { formatDate } from "@/lib/utils";
import { card } from "./ui";
import type { Task } from "@/types";

/** Tasks attached to this order: add one here, tick it off when done. */
export function TasksSection({ projectId, canEdit }: { projectId: string; canEdit: boolean }) {
  const [tasks, setTasks] = useState<Task[] | null>(null);
  const [error, setError] = useState("");
  const [adding, setAdding] = useState(false);
  const [now, setNow] = useState(0); // time of the last load, for the "overdue" mark

  const load = useCallback(() => {
    tasksService.getAll({ projectId })
      .then((list) => { setTasks(list); setNow(Date.now()); setError(""); })
      .catch(() => setError("Failed to load tasks."));
  }, [projectId]);

  useEffect(() => { load(); }, [load]);

  async function complete(task: Task) {
    try {
      const done = await tasksService.complete(task.id);
      setTasks((list) => list?.map((t) => (t.id === done.id ? done : t)) ?? null);
    } catch {
      setError("Failed to complete the task.");
    }
  }

  const open = tasks?.filter((t) => t.status !== "Done") ?? [];
  const doneCount = (tasks?.length ?? 0) - open.length;
  return (
    <section className={`${card} p-5 text-sm`}>
      <div className="flex items-center justify-between mb-3">
        <h2 className="flex items-center gap-1.5 text-sm font-semibold text-gray-900">
          <ClipboardList className="w-4 h-4 text-indigo-500" /> Tasks
          {open.length > 0 && <span className="text-xs font-normal text-gray-400">{open.length}</span>}
        </h2>
        {canEdit && (
          <button onClick={() => setAdding(true)} title="Add task"
            className="p-1.5 rounded-lg border border-gray-200 text-gray-500 hover:bg-gray-50"><Plus className="w-3.5 h-3.5" /></button>
        )}
      </div>

      {error && <p className="text-xs text-red-600 mb-2">{error}</p>}
      {tasks === null && !error && <p className="text-xs text-gray-400">Loading…</p>}
      {tasks !== null && open.length === 0 && (
        <p className="text-xs text-gray-400">{doneCount > 0 ? `All ${doneCount} done.` : "No tasks yet."}</p>
      )}

      <ul className="space-y-2">
        {open.map((t) => {
          const overdue = !!t.dueDate && new Date(t.dueDate).getTime() < now;
          return (
            <li key={t.id} className="flex items-start gap-2">
              <button disabled={!canEdit} onClick={() => complete(t)} title="Mark as done" aria-label="Mark as done"
                className="mt-0.5 text-gray-300 hover:text-emerald-500 disabled:hover:text-gray-300">
                <Circle className="w-4 h-4" />
              </button>
              <div className="min-w-0">
                <p className="text-gray-800">{t.title}</p>
                {t.dueDate && (
                  <p className={`text-[11px] ${overdue ? "text-red-600" : "text-gray-400"}`}>
                    {formatDate(t.dueDate)}{overdue ? " · overdue" : ""}
                  </p>
                )}
              </div>
            </li>
          );
        })}
      </ul>
      {doneCount > 0 && open.length > 0 && (
        <p className="mt-3 flex items-center gap-1 text-[11px] text-gray-400"><CheckCircle2 className="w-3 h-3" /> {doneCount} done</p>
      )}

      <CreateTaskModal
        open={adding}
        onClose={() => setAdding(false)}
        onCreated={() => load()}
        defaultProjectId={projectId}
      />
    </section>
  );
}
