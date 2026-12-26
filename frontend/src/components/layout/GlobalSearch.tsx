"use client";

import { useState, useEffect, useRef, useCallback } from "react";
import { useRouter } from "next/navigation";
import { Search, Users, Briefcase, CheckSquare, ArrowRight, X } from "lucide-react";
import { tr, trNodes, useLang } from "@/lib/i18n";
import { leadsService } from "@/services/leads.service";
import { projectsService } from "@/services/projects.service";
import { tasksService } from "@/services/tasks.service";
import { statusText } from "@/components/ui/StatusBadge";
import { statusLabel } from "@/features/projects/constants";
import type { Lead, ProjectSummary, Task } from "@/types";

interface SearchResult {
  type: "lead" | "order" | "task";
  id: string;
  title: string;
  subtitle: string;
  href: string;
}

function useDebounce<T>(value: T, delay: number): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const t = setTimeout(() => setDebounced(value), delay);
    return () => clearTimeout(t);
  }, [value, delay]);
  return debounced;
}

interface Props {
  open: boolean;
  onClose: () => void;
}

export function GlobalSearch({ open, onClose }: Props) {
  useLang();
  const router = useRouter();
  const [query, setQuery] = useState("");
  // Results with the query they belong to: "loading" is simply "the latest query has no results yet".
  const [found, setFound] = useState<{ query: string; items: SearchResult[] }>({ query: "", items: [] });
  const [selected, setSelected] = useState(0);
  const inputRef = useRef<HTMLInputElement>(null);
  const debouncedQuery = useDebounce(query, 250);

  const searching = debouncedQuery.trim() !== "";
  const results = searching && found.query === debouncedQuery ? found.items : [];
  const loading = searching && found.query !== debouncedQuery;

  // Focus input when opened (the Header mounts this only while open, so state starts fresh)
  useEffect(() => {
    if (open) setTimeout(() => inputRef.current?.focus(), 50);
  }, [open]);

  // Close on Escape
  useEffect(() => {
    if (!open) return;
    function onKey(e: KeyboardEvent) {
      if (e.key === "Escape") onClose();
    }
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [open, onClose]);

  // Search when query changes
  useEffect(() => {
    if (!debouncedQuery.trim()) return;
    const q = debouncedQuery.toLowerCase();

    Promise.allSettled([
      leadsService.getAll({ search: debouncedQuery }),
      projectsService.getAll({ search: debouncedQuery }),
      tasksService.getAll(),
    ]).then(([leadsRes, ordersRes, tasksRes]) => {
      const out: SearchResult[] = [];

      if (leadsRes.status === "fulfilled") {
        leadsRes.value.slice(0, 4).forEach((l: Lead) => {
          out.push({
            type: "lead",
            id: l.id,
            title: l.name,
            subtitle: [l.company, l.email].filter(Boolean).join(" · "),
            href: `/leads/${l.id}`,
          });
        });
      }

      if (ordersRes.status === "fulfilled") {
        ordersRes.value.slice(0, 4).forEach((o: ProjectSummary) => {
          out.push({
            type: "order",
            id: o.id,
            title: o.title,
            subtitle: [statusLabel(o.status), o.lead?.name].filter(Boolean).join(" · "),
            href: `/projects/${o.id}`,
          });
        });
      }

      if (tasksRes.status === "fulfilled") {
        tasksRes.value
          .filter((t: Task) => t.title.toLowerCase().includes(q))
          .slice(0, 3)
          .forEach((t: Task) => {
            out.push({
              type: "task",
              id: t.id,
              title: t.title,
              subtitle: tr("{priority} priority · {status}", { priority: tr(t.priority), status: statusText(t.status) }),
              href: t.relatedProject ? `/projects/${t.relatedProject.id}` : "/tasks",
            });
          });
      }

      setFound({ query: debouncedQuery, items: out });
      setSelected(0);
    });
  }, [debouncedQuery]);

  const navigate = useCallback((href: string) => {
    router.push(href);
    onClose();
  }, [router, onClose]);

  // Keyboard navigation
  function onKeyDown(e: React.KeyboardEvent) {
    if (e.key === "ArrowDown") {
      e.preventDefault();
      setSelected((s) => Math.min(s + 1, results.length - 1));
    } else if (e.key === "ArrowUp") {
      e.preventDefault();
      setSelected((s) => Math.max(s - 1, 0));
    } else if (e.key === "Enter" && results[selected]) {
      navigate(results[selected].href);
    }
  }

  const ICONS = {
    lead: <Users className="w-3.5 h-3.5" />,
    order: <Briefcase className="w-3.5 h-3.5" />,
    task: <CheckSquare className="w-3.5 h-3.5" />,
  };
  const COLORS = {
    lead: "bg-indigo-100 text-indigo-600",
    order: "bg-emerald-100 text-emerald-600",
    task: "bg-amber-100 text-amber-600",
  };
  const TYPE_LABELS = { lead: tr("Client"), order: tr("Order"), task: tr("Task") };

  if (!open) return null;

  return (
    <div
      className="fixed inset-0 z-50 flex items-start justify-center pt-[15vh] px-4 bg-black/40 backdrop-blur-sm"
      onClick={(e) => { if (e.target === e.currentTarget) onClose(); }}
    >
      <div className="bg-white rounded-2xl shadow-2xl w-full max-w-lg overflow-hidden">
        {/* Input */}
        <div className="flex items-center gap-3 px-4 py-3.5 border-b border-gray-100">
          <Search className="w-4 h-4 text-gray-400 shrink-0" />
          <input
            ref={inputRef}
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            onKeyDown={onKeyDown}
            placeholder={tr("Search orders, clients, tasks…")}
            className="flex-1 text-sm text-gray-900 placeholder-gray-400 outline-none bg-transparent"
          />
          {query && (
            <button onClick={() => setQuery("")} className="text-gray-400 hover:text-gray-600">
              <X className="w-4 h-4" />
            </button>
          )}
          <kbd className="hidden sm:inline-flex items-center px-1.5 py-0.5 rounded border border-gray-200 text-[10px] font-medium text-gray-400">
            ESC
          </kbd>
        </div>

        {/* Results */}
        {query.trim() && (
          <div className="max-h-80 overflow-y-auto py-2">
            {loading && (
              <div className="px-4 py-8 text-center text-sm text-gray-400">{tr("Searching…")}</div>
            )}
            {!loading && results.length === 0 && (
              <div className="px-4 py-8 text-center text-sm text-gray-400">
                {trNodes("No results for {query}", { query: <span className="font-medium text-gray-600">&ldquo;{query}&rdquo;</span> })}
              </div>
            )}
            {!loading && results.map((r, i) => (
              <button
                key={`${r.type}-${r.id}`}
                onClick={() => navigate(r.href)}
                onMouseEnter={() => setSelected(i)}
                className={`w-full flex items-center gap-3 px-4 py-2.5 text-start transition-colors ${
                  selected === i ? "bg-indigo-50" : "hover:bg-gray-50"
                }`}
              >
                <div className={`p-1.5 rounded-lg shrink-0 ${COLORS[r.type]}`}>
                  {ICONS[r.type]}
                </div>
                <div className="flex-1 min-w-0">
                  <p className="text-sm font-medium text-gray-900 truncate">{r.title}</p>
                  <p className="text-xs text-gray-400 truncate">{r.subtitle}</p>
                </div>
                <div className="flex items-center gap-2 shrink-0">
                  <span className="text-[10px] text-gray-400 bg-gray-100 px-1.5 py-0.5 rounded-full">
                    {tr(TYPE_LABELS[r.type])}
                  </span>
                  <ArrowRight className="rtl:-scale-x-100 w-3.5 h-3.5 text-gray-300" />
                </div>
              </button>
            ))}
          </div>
        )}

        {/* Empty state hint */}
        {!query.trim() && (
          <div className="px-4 py-6 text-center">
            <p className="text-xs text-gray-400">
              {tr("Type to search across orders, clients and tasks")}
            </p>
          </div>
        )}
      </div>
    </div>
  );
}
