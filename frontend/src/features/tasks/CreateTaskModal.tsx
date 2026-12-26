"use client";

import { useState, useEffect, useRef } from "react";
import { X, Loader2 } from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import { tasksService } from "@/services/tasks.service";
import { projectsService } from "@/services/projects.service";
import type { ProjectSummary, Task, TaskPriority } from "@/types";

interface Props {
  open: boolean;
  onClose: () => void;
  onCreated: (task: Task) => void;
  onUpdated?: (task: Task) => void;
  editTask?: Task | null;
  /** Pre-selects the order when the task is created from an order card. */
  defaultProjectId?: string;
}

const PRIORITIES: { value: TaskPriority; label: string }[] = [
  { value: "Low",    label: msg("Low")    },
  { value: "Medium", label: msg("Medium") },
  { value: "High",   label: msg("High")   },
];

export function CreateTaskModal({ open, onClose, onCreated, onUpdated, editTask, defaultProjectId }: Props) {
  useLang();
  const [title, setTitle] = useState("");
  const [description, setDescription] = useState("");
  const [priority, setPriority] = useState<TaskPriority>("Medium");
  const [dueDate, setDueDate] = useState("");
  const [projectId, setProjectId] = useState("");
  const [orders, setOrders] = useState<ProjectSummary[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");
  const titleRef = useRef<HTMLInputElement>(null);

  const isEdit = !!editTask;

  useEffect(() => {
    if (open) {
      if (editTask) {
        setTitle(editTask.title);
        setDescription(editTask.description ?? "");
        setPriority(editTask.priority);
        setDueDate(editTask.dueDate ? editTask.dueDate.split("T")[0] : "");
        setProjectId(editTask.relatedProject?.id ?? "");
      } else {
        setTitle(""); setDescription(""); setPriority("Medium"); setDueDate("");
        setProjectId(defaultProjectId ?? "");
      }
      setError("");
      setTimeout(() => titleRef.current?.focus(), 50);
    }
  }, [open, editTask, defaultProjectId]);

  // Open orders to attach the task to (closed ones only when the task already points at one).
  useEffect(() => {
    if (!open) return;
    projectsService.getAll().then(setOrders).catch(() => setOrders([]));
  }, [open]);

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => { if (e.key === "Escape") onClose(); };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [open, onClose]);

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    setError("");
    setLoading(true);
    try {
      const payload = {
        title: title.trim(),
        description: description.trim() || undefined,
        priority,
        dueDate: dueDate ? dueDate + "T00:00:00Z" : undefined,
      };
      if (isEdit && editTask) {
        const task = await tasksService.update(editTask.id, {
          ...payload,
          relatedProjectId: projectId || undefined,
          clearProject: !projectId && !!editTask.relatedProject,
        });
        onUpdated?.(task);
      } else {
        const task = await tasksService.create({ ...payload, relatedProjectId: projectId || undefined });
        onCreated(task);
      }
      onClose();
    } catch {
      setError(isEdit ? tr("Failed to update task.") : tr("Failed to create task."));
    } finally {
      setLoading(false);
    }
  }

  if (!open) return null;

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/40 backdrop-blur-sm"
      onClick={(e) => { if (e.target === e.currentTarget) onClose(); }}
    >
      <div className="bg-white rounded-2xl shadow-xl w-full max-w-md">
        <div className="flex items-center justify-between px-6 py-4 border-b border-gray-100">
          <h2 className="text-sm font-semibold text-gray-900">{isEdit ? tr("Edit Task") : tr("New Task")}</h2>
          <button onClick={onClose} className="p-1.5 rounded-lg text-gray-400 hover:bg-gray-100 hover:text-gray-600 transition-colors">
            <X className="w-4 h-4" />
          </button>
        </div>

        <form onSubmit={handleSubmit} className="px-6 py-5 space-y-4">
          <div>
            <label className="block text-xs font-medium text-gray-700 mb-1.5">
              {tr("Task Title")} <span className="text-red-500">*</span>
            </label>
            <input
              ref={titleRef}
              value={title}
              onChange={(e) => setTitle(e.target.value)}
              required
              placeholder={tr("Follow up with client…")}
              className="w-full px-3 py-2 rounded-xl border border-gray-200 text-sm focus:outline-none focus:ring-2 focus:ring-indigo-500"
            />
          </div>

          <div>
            <label className="block text-xs font-medium text-gray-700 mb-1.5">{tr("Description")}</label>
            <textarea
              value={description}
              onChange={(e) => setDescription(e.target.value)}
              rows={2}
              placeholder={tr("Optional details…")}
              className="w-full px-3 py-2 rounded-xl border border-gray-200 text-sm resize-none focus:outline-none focus:ring-2 focus:ring-indigo-500"
            />
          </div>

          <div>
            <label className="block text-xs font-medium text-gray-700 mb-2">{tr("Priority")}</label>
            <div className="flex gap-2">
              {PRIORITIES.map(({ value, label }) => (
                <label key={value} className="flex-1 cursor-pointer">
                  <input
                    type="radio"
                    name="priority"
                    value={value}
                    checked={priority === value}
                    onChange={() => setPriority(value)}
                    className="peer sr-only"
                  />
                  <div className={`text-center py-1.5 rounded-lg border text-xs font-medium transition-colors
                    ${priority === value
                      ? value === "High"   ? "border-red-400 bg-red-50 text-red-600"
                      : value === "Medium" ? "border-amber-400 bg-amber-50 text-amber-600"
                      :                     "border-gray-400 bg-gray-50 text-gray-600"
                      : "border-gray-200 text-gray-500 hover:bg-gray-50"
                    }`}
                  >
                    {label}
                  </div>
                </label>
              ))}
            </div>
          </div>

          <div>
            <label className="block text-xs font-medium text-gray-700 mb-1.5">{tr("Due Date")}</label>
            <input
              type="date"
              value={dueDate}
              onChange={(e) => setDueDate(e.target.value)}
              className="w-full px-3 py-2 rounded-xl border border-gray-200 text-sm text-gray-700 focus:outline-none focus:ring-2 focus:ring-indigo-500"
            />
          </div>

          <div>
            <label className="block text-xs font-medium text-gray-700 mb-1.5">{tr("Order")}</label>
            <select
              value={projectId}
              onChange={(e) => setProjectId(e.target.value)}
              className="w-full px-3 py-2 rounded-xl border border-gray-200 text-sm text-gray-700 bg-white focus:outline-none focus:ring-2 focus:ring-indigo-500"
            >
              <option value="">{tr("No order")}</option>
              {orders
                .filter((o) => o.id === projectId || (o.status !== "Paid" && o.status !== "Lost"))
                .map((o) => <option key={o.id} value={o.id}>{o.title}</option>)}
            </select>
          </div>

          {error && (
            <p className="text-xs text-red-600 bg-red-50 border border-red-100 px-3 py-2 rounded-lg">{error}</p>
          )}

          <div className="flex justify-end gap-2 pt-1">
            <button type="button" onClick={onClose} className="px-4 py-2 rounded-xl text-sm font-medium text-gray-600 border border-gray-200 hover:bg-gray-50 transition-colors">
              {tr("Cancel")}
            </button>
            <button type="submit" disabled={loading} className="flex items-center gap-1.5 px-4 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-sm font-medium transition-colors disabled:opacity-60 disabled:cursor-not-allowed">
              {loading && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
              {loading ? (isEdit ? tr("Saving…") : tr("Creating…")) : (isEdit ? tr("Save Changes") : tr("Create Task"))}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
