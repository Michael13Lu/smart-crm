"use client";

import { memo, useCallback, useEffect, useMemo, useRef, useState } from "react";
import Link from "next/link";
import {
  Background, Controls, MiniMap, Panel, ReactFlow, ReactFlowProvider, useNodesInitialized, useNodesState, useReactFlow,
  type Node, type NodeProps,
} from "@xyflow/react";
import "@xyflow/react/style.css";
import { ArrowLeft, Bot, Check, Loader2, MessageSquare, Plus, RefreshCw, Search, ThumbsDown, ThumbsUp } from "lucide-react";
import { tr, useLang } from "@/lib/i18n";
import { flowLabels } from "@/lib/flowLabels";
import { useAuth } from "@/lib/auth-context";
import { TRAIT_KIND_LABEL } from "@/services/prospects.service";
import {
  TRAIT_IDEA_STATUS_LABEL, traitIdeasService, type Brainstorm, type SaveTraitIdea, type TraitIdea, type TraitIdeaStatus,
} from "@/services/traitIdeas.service";
import { apiError } from "@/services/projects.service";
import { pointsText } from "../PointsFields";
import { IdeaPanel } from "./IdeaPanel";
import { BrainstormChat } from "./BrainstormChat";
import { STATUS_STYLE } from "./styles";

type CardData = { idea: TraitIdea };
type Card = Node<CardData, "idea">;

const CARD_W = 240, CARD_H = 150, GAP = 24;

/** A card on the board: the candidate characteristic, why it matters, how to check it and how the argument goes. */
const IdeaCard = memo(function IdeaCard({ data, selected }: NodeProps<Card>) {
  useLang();
  const i = data.idea;
  const style = STATUS_STYLE[i.status];
  const pros = i.comments.filter((c) => c.stance === "for").length;
  const cons = i.comments.filter((c) => c.stance === "against").length;
  const notes = i.comments.length - pros - cons;
  return (
    <div className={`rounded-xl border-2 px-3 py-2 text-sm w-[240px] shadow-sm space-y-1 ${style.card} ${selected ? "ring-2 ring-indigo-400 ring-offset-1" : ""}`}>
      <div className="flex items-start gap-2">
        <p className={`flex-1 font-semibold text-gray-900 leading-snug break-words ${i.status === "rejected" ? "line-through" : ""}`}>{i.name}</p>
        <span className={`shrink-0 text-[10px] px-1.5 py-0.5 rounded-full ${style.badge}`}>
          {i.status === "accepted" && !i.traitDeleted && <Check className="inline w-3 h-3 -mt-0.5 me-0.5" />}
          {i.traitDeleted ? tr("Deleted since") : tr(TRAIT_IDEA_STATUS_LABEL[i.status])}
        </span>
      </div>
      <p className="text-[11px] text-gray-500">
        {tr(TRAIT_KIND_LABEL[i.kind])}{i.kind === "choice" && i.options.length > 0 ? `: ${i.options.join(" · ")}` : ""}
        {i.weight > 0 && <span className="ms-1 px-1.5 rounded-full bg-amber-100 text-amber-900">{pointsText(i.weight, i.pointsFor)}</span>}
      </p>
      {i.status === "rejected" && i.reason && <p className="text-xs text-red-700 line-clamp-2">✕ {i.reason}</p>}
      {i.why && i.status !== "rejected" && <p className="text-xs text-gray-700 line-clamp-3">{i.why}</p>}
      {i.howToCheck && i.status !== "rejected" && (
        <p className="text-[11px] text-gray-500 line-clamp-2"><Search className="inline w-3 h-3 -mt-0.5 me-0.5" />{i.howToCheck}</p>
      )}
      <div className="flex items-center gap-2 pt-0.5 text-[11px] text-gray-500">
        <span className="truncate flex-1" title={i.proposedBy}>
          {i.byAssistant && <Bot className="inline w-3 h-3 -mt-0.5 me-0.5" />}{i.proposedBy}
        </span>
        {pros > 0 && <span className="inline-flex items-center gap-0.5 text-emerald-700"><ThumbsUp className="w-3 h-3" />{pros}</span>}
        {cons > 0 && <span className="inline-flex items-center gap-0.5 text-red-600"><ThumbsDown className="w-3 h-3" />{cons}</span>}
        {notes > 0 && <span className="inline-flex items-center gap-0.5"><MessageSquare className="w-3 h-3" />{notes}</span>}
      </div>
    </div>
  );
});

const nodeTypes = { idea: IdeaCard };
const fitOptions = { padding: "10%" as const, maxZoom: 1.1 };

const toNode = (idea: TraitIdea, selectedId: string | null, draggable: boolean): Card => ({
  id: idea.id, type: "idea", position: { x: idea.x, y: idea.y }, data: { idea }, selected: idea.id === selectedId, draggable,
});

/** The nearest place to the start where a new card covers no other card. */
function freeSpot(ideas: TraitIdea[], start: { x: number; y: number }) {
  const busy = (x: number, y: number) => ideas.some((i) =>
    x < i.x + CARD_W + GAP && x + CARD_W + GAP > i.x && y < i.y + CARD_H + GAP && y + CARD_H + GAP > i.y);
  const spots: { x: number; y: number }[] = [];
  for (let row = -5; row <= 5; row++) for (let col = -4; col <= 4; col++) spots.push({ x: col * (CARD_W + GAP), y: row * (CARD_H + GAP) });
  spots.sort((a, b) => Math.hypot(a.x, a.y) - Math.hypot(b.x, b.y));
  for (const s of spots) if (!busy(start.x + s.x, start.y + s.y)) return { x: Math.round(start.x + s.x), y: Math.round(start.y + s.y) };
  return { x: Math.round(start.x), y: Math.round(start.y + (CARD_H + GAP) * 6) };
}

/** The brainstorm page of one group (groupId) or of all businesses ("all"). */
export function BrainstormBoard({ group }: { group: string }) {
  useLang();
  const groupId = group === "all" ? null : group;
  const [board, setBoard] = useState<Brainstorm | null>(null);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    try {
      setBoard(await traitIdeasService.board(groupId));
      setError("");
    } catch (e) {
      setError(apiError(e, tr("Could not open the board.")));
    }
  }, [groupId]);

  useEffect(() => {
    let cancelled = false;
    traitIdeasService.board(groupId)
      .then((b) => { if (!cancelled) setBoard(b); })
      .catch((e) => { if (!cancelled) setError(apiError(e, tr("Could not open the board."))); });
    return () => { cancelled = true; };
  }, [groupId]);

  if (error && !board) return <p className="m-6 text-sm text-red-700 bg-red-50 rounded-lg px-3 py-2">{error}</p>;
  if (!board) return <div className="flex justify-center py-12"><Loader2 className="w-6 h-6 animate-spin text-gray-400" /></div>;
  return (
    <ReactFlowProvider>
      <Canvas board={board} groupId={groupId} reload={load} replace={(idea) => setBoard((b) => b && ({
        ...b, ideas: b.ideas.some((x) => x.id === idea.id) ? b.ideas.map((x) => (x.id === idea.id ? idea : x)) : [...b.ideas, idea],
      }))} remove={(id) => setBoard((b) => b && ({ ...b, ideas: b.ideas.filter((x) => x.id !== id) }))} />
    </ReactFlowProvider>
  );
}

type Side = { kind: "chat"; focusId?: string } | { kind: "card"; id: string } | { kind: "new" } | null;

function Canvas({ board, groupId, reload, replace, remove }: {
  board: Brainstorm;
  groupId: string | null;
  reload: () => Promise<void>;
  replace: (idea: TraitIdea) => void;
  remove: (id: string) => void;
}) {
  useLang();
  const { isManager } = useAuth();
  const [side, setSide] = useState<Side>(() => (typeof window !== "undefined" && window.innerWidth >= 1280 ? { kind: "chat" } : null));
  const [showRejected, setShowRejected] = useState(true);
  const [error, setError] = useState("");
  const [refreshing, setRefreshing] = useState(false);
  const wrapper = useRef<HTMLDivElement>(null);
  const flow = useReactFlow<Card>();

  const selectedId = side?.kind === "card" ? side.id : null;
  const [chatMounted, setChatMounted] = useState(side?.kind === "chat");
  if (side?.kind === "chat" && !chatMounted) setChatMounted(true);
  const visible = useMemo(() => board.ideas.filter((i) => showRejected || i.status !== "rejected"), [board.ideas, showRejected]);
  const [nodes, setNodes, onNodesChange] = useNodesState<Card>(visible.map((i) => toNode(i, selectedId, isManager)));
  useEffect(() => { setNodes(visible.map((i) => toNode(i, selectedId, isManager))); }, [visible, selectedId, isManager, setNodes]);

  // Cards others (or the assistant) added show up when you come back to the page
  useEffect(() => {
    const onFocus = () => { void reload(); };
    window.addEventListener("focus", onFocus);
    return () => window.removeEventListener("focus", onFocus);
  }, [reload]);

  const measured = useNodesInitialized();
  const fitted = useRef(false);
  useEffect(() => {
    if (!measured || fitted.current) return;
    fitted.current = true;
    const t = setTimeout(() => flow.fitView(fitOptions), 50);
    return () => clearTimeout(t);
  }, [measured, flow]);

  async function moved(_: unknown, node: Card) {
    const x = Math.round(node.position.x), y = Math.round(node.position.y);
    const idea = board.ideas.find((i) => i.id === node.id);
    if (!idea || (idea.x === x && idea.y === y)) return;
    replace({ ...idea, x, y });
    try {
      await traitIdeasService.move(node.id, x, y);
    } catch (e) {
      setError(apiError(e, tr("Could not move the card.")));
    }
  }

  /** Where a new card goes: near the middle of what is on screen, where it covers nothing. */
  function spot() {
    const box = wrapper.current?.getBoundingClientRect();
    const center = box ? flow.screenToFlowPosition({ x: box.left + box.width / 2, y: box.top + box.height / 2 }) : { x: 0, y: 0 };
    return freeSpot(board.ideas, { x: center.x - CARD_W / 2, y: center.y - CARD_H / 2 });
  }

  async function add(body: SaveTraitIdea): Promise<TraitIdea> {
    const idea = await traitIdeasService.create({ ...body, groupId, ...spot() });
    replace(idea);
    // Show where it went
    void flow.setCenter(idea.x + CARD_W / 2, idea.y + CARD_H / 2, { zoom: flow.getZoom(), duration: 300 });
    return idea;
  }

  const counts = board.ideas.reduce<Record<TraitIdeaStatus, number>>((c, i) => ({ ...c, [i.status]: c[i.status] + 1 }),
    { proposed: 0, discussing: 0, accepted: 0, rejected: 0 });
  const tool = "inline-flex items-center gap-1 px-2 py-1.5 text-xs rounded-lg border border-gray-200 bg-white text-gray-700 hover:border-indigo-300 hover:text-indigo-700 disabled:opacity-50";
  const selected = selectedId ? board.ideas.find((i) => i.id === selectedId) ?? null : null;

  return (
    <div className="flex-1 min-h-0 flex flex-col">
      <div className="px-3 sm:px-6 py-2 border-b border-gray-100 bg-white space-y-1.5">
        <div className="flex flex-wrap items-center gap-2">
          <Link href="/prospects/brainstorm" className="text-gray-400 hover:text-indigo-600" title={tr("All boards")}><ArrowLeft className="rtl:-scale-x-100 w-4 h-4" /></Link>
          <h2 className="text-sm font-semibold text-gray-900">
            {tr("Brainstorm: {x}", { x: groupId ? board.title : tr("all businesses") })}
          </h2>
          <span className="text-xs text-gray-500">{tr("{n} business|{n} businesses", { n: board.businesses })}</span>
          <span className="text-xs text-gray-400">
            {tr("· {proposed} open · {accepted} accepted · {rejected} rejected", { proposed: counts.proposed + counts.discussing, accepted: counts.accepted, rejected: counts.rejected })}
          </span>
          {error && <span className="text-xs text-red-700">{error}</span>}
          <div className="ms-auto flex flex-wrap gap-1.5">
            <button className={tool} disabled={refreshing} title={tr("Show cards added since the page opened (by others or the assistant)")}
              onClick={async () => { setRefreshing(true); await reload(); setRefreshing(false); }}>
              <RefreshCw className={`w-3.5 h-3.5 ${refreshing ? "animate-spin" : ""}`} /> {tr("Refresh")}
            </button>
            <button onClick={() => setSide((s) => (s?.kind === "chat" ? null : { kind: "chat" }))}
              className={`${tool} ${side?.kind === "chat" ? "!border-indigo-300 !text-indigo-700" : ""}`}>
              <MessageSquare className="w-3.5 h-3.5" /> {tr("Discuss with the model")}
            </button>
          </div>
        </div>
        <p className="text-xs text-gray-500">
          {board.characteristics.length === 0 ? tr("These businesses have no characteristics yet.") : (
            <>{tr("Already described by:")} {board.characteristics.map((t) => (
              <span key={t.id} className="inline-block me-1 mb-0.5 px-1.5 py-0.5 rounded bg-emerald-50 text-emerald-800">
                {t.name}{t.groupId ? "" : ` ${tr("(all)")}`}{t.weight > 0 ? ` ${pointsText(t.weight, t.pointsFor)}` : ""}
              </span>
            ))}</>
          )}
        </p>
      </div>

      <div className="flex-1 min-h-0 flex relative">
        <div ref={wrapper} className="flex-1 min-w-0 relative">
          <ReactFlow<Card> dir="ltr" ariaLabelConfig={flowLabels()}
            nodes={nodes} edges={[]} nodeTypes={nodeTypes} onNodesChange={onNodesChange}
            onNodeClick={(_, n) => setSide({ kind: "card", id: n.id })} onPaneClick={() => setSide((s) => (s?.kind === "card" ? null : s))}
            onNodeDragStop={moved} nodesConnectable={false} deleteKeyCode={null}
            fitView fitViewOptions={fitOptions} minZoom={0.2}
          >
            <Background gap={20} />
            <Controls showInteractive={false} />
            {/* Beside an open panel the map would cover the cards */}
            <MiniMap pannable zoomable className={side ? "!hidden 2xl:!block" : "!hidden md:!block"} />
            <Panel dir="auto" position="top-left" className="flex flex-wrap items-center gap-1.5">
              {isManager && (
                <button onClick={() => setSide({ kind: "new" })} className={tool}><Plus className="w-3.5 h-3.5" /> {tr("Card")}</button>
              )}
              {counts.rejected > 0 && (
                <label className={`${tool} cursor-pointer`}>
                  <input type="checkbox" checked={showRejected} onChange={(e) => setShowRejected(e.target.checked)} className="w-3 h-3" />
                  {tr("Show rejected")}
                </label>
              )}
            </Panel>
            {board.ideas.length === 0 && (
              <Panel dir="auto" position="top-center" className="!top-16 max-w-md text-sm text-gray-600 bg-white/95 rounded-lg px-3 py-2 border border-gray-100">
                {tr("No cards yet. Add one with “+ Card”, or ask the model on the right what matters for these businesses: its suggestions come as buttons you can put on the board.")}
              </Panel>
            )}
          </ReactFlow>
          <p className="absolute bottom-1 left-14 text-[11px] text-gray-400 pointer-events-none hidden md:block">
            {tr("Click a card to argue and decide · drag to arrange")}
          </p>
        </div>
        {/* Once opened, the conversation stays (hidden) while a card is open beside the board */}
        {chatMounted && (
          <div className={side?.kind === "chat" ? "contents" : "hidden"}>
            <BrainstormChat groupId={groupId} focus={side?.kind === "chat" ? board.ideas.find((i) => i.id === side.focusId) ?? null : null}
              canEdit={isManager} onAdd={add} onClearFocus={() => setSide({ kind: "chat" })} onClose={() => setSide(null)} />
          </div>
        )}
        {side?.kind === "new" && (
          <IdeaPanel idea={null} canEdit={isManager} groupTitle={groupId ? board.title : null}
            onCreate={async (body) => { const idea = await add(body); setSide({ kind: "card", id: idea.id }); }}
            onChanged={replace} onRemoved={remove} onAccepted={reload} onAsk={() => setSide({ kind: "chat" })} onClose={() => setSide(null)} />
        )}
        {side?.kind === "card" && selected && (
          <IdeaPanel key={selected.id} idea={selected} canEdit={isManager} groupTitle={groupId ? board.title : null}
            onChanged={replace} onRemoved={(id) => { remove(id); setSide(null); }} onAccepted={reload}
            onAsk={() => setSide({ kind: "chat", focusId: selected.id })} onClose={() => setSide(null)} />
        )}
      </div>
    </div>
  );
}
