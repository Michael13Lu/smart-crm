"use client";

import { useEffect, useState } from "react";
import { MonitorSmartphone } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { demosService, type Demo } from "@/services/demos.service";
import { DemoLinks } from "./DemosView";

/** On a business's page: the published examples that can be shown to it. */
export function GroupDemos({ groupId }: { groupId?: string | null }) {
  useLang();
  const [demos, setDemos] = useState<Demo[]>([]);

  useEffect(() => {
    let cancelled = false;
    demosService.list(groupId ?? undefined)
      .then((d) => { if (!cancelled) setDemos(d.filter((x) => x.isPublished && (!x.groupId || x.groupId === groupId))); })
      .catch(() => { /* an extra: the page works without it */ });
    return () => { cancelled = true; };
  }, [groupId]);

  if (demos.length === 0) return null;
  return (
    <div className="flex flex-wrap items-center gap-x-4 gap-y-1 rounded-xl border border-gray-100 bg-white px-4 py-3 text-sm">
      <span className="inline-flex items-center gap-1.5 font-medium text-gray-900"><MonitorSmartphone className="h-4 w-4 text-indigo-500" /> {tr("Demos to show")}</span>
      {demos.map((d) => (
        <span key={d.id} className="inline-flex items-center gap-1">
          <span dir="auto" className="text-gray-700">{d.title}</span>
          <DemoLinks slug={d.slug} className="inline-flex items-center gap-1 rounded-lg px-2 py-1 text-xs text-indigo-700 hover:bg-indigo-50" />
        </span>
      ))}
    </div>
  );
}
