"use client";

import { memo, useCallback, useEffect, useMemo, useRef, useState } from "react";
import Link from "next/link";
import {
  Background, ConnectionMode, Controls, Handle, MarkerType, MiniMap, Panel, Position, ReactFlow, ReactFlowProvider,
  addEdge, useEdgesState, useNodesInitialized, useNodesState, useReactFlow,
  type Connection, type Edge, type Node, type NodeProps,
} from "@xyflow/react";
import "@xyflow/react/style.css";
import { ArrowLeft, Check, ClipboardCopy, Loader2, MessageSquare, Plus, Store, Tag, Trash2 } from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import { flowLabels } from "@/lib/flowLabels";
import {
  boardOutline, boardsService, type BlockTone, type Board, type BoardData,
} from "@/services/boards.service";
import { apiError } from "@/services/projects.service";
import { DiscussPanel } from "./DiscussPanel";

type BlockData = { label: string; tone?: BlockTone };
type Block = Node<BlockData, "block">;

export const TONES: { tone: BlockTone; label: string; style: string; dot: string }[] = [
  { tone: "plain", label: msg("Step"), style: "bg-white border-gray-300 text-gray-800", dot: "bg-gray-300" },
  { tone: "problem", label: msg("Problem"), style: "bg-red-50 border-red-300 text-red-900", dot: "bg-red-400" },
  { tone: "idea", label: msg("Idea"), style: "bg-emerald-50 border-emerald-300 text-emerald-900", dot: "bg-emerald-400" },
  { tone: "question", label: msg("Question"), style: "bg-amber-50 border-amber-300 text-amber-900", dot: "bg-amber-400" },
  { tone: "title", label: msg("Heading"), style: "bg-indigo-600 border-indigo-600 text-white font-semibold", dot: "bg-indigo-600" },
];
const toneOf = (t?: BlockTone) => TONES.find((x) => x.tone === (t ?? "plain")) ?? TONES[0];

const handle = "!w-2 !h-2 !bg-gray-400 !border-white opacity-0 group-hover:opacity-100";

/** A block: double-click to write in it. Arrows start from any side. */
const BlockNode = memo(function BlockNode({ id, data, selected }: NodeProps<Block>) {
  useLang();
  const { updateNodeData } = useReactFlow<Block, Edge>();
  const [editing, setEditing] = useState(false);
  const [text, setText] = useState(data.label);
  const tone = toneOf(data.tone);

  function commit() {
    setEditing(false);
    if (text !== data.label) updateNodeData(id, { label: text });
  }

  return (
    <div onDoubleClick={() => { setText(data.label); setEditing(true); }}
      className={`group rounded-lg border-2 px-3 py-2 text-sm w-[200px] shadow-sm ${tone.style} ${selected ? "ring-2 ring-indigo-400 ring-offset-1" : ""}`}>
      {(["Top", "Right", "Bottom", "Left"] as const).map((side) => (
        <Handle key={side} id={side.toLowerCase()} type="source" position={Position[side]} className={handle} />
      ))}
      {editing ? (
        <textarea autoFocus rows={3} value={text} onChange={(e) => setText(e.target.value)} onBlur={commit}
          onKeyDown={(e) => {
            if (e.key === "Escape") { setText(data.label); setEditing(false); }
            if (e.key === "Enter" && (e.ctrlKey || e.metaKey)) commit();
          }}
          className="nodrag nowheel w-full bg-white/80 text-gray-900 rounded border border-gray-200 px-1 py-0.5 text-sm focus:outline-none" />
      ) : (
        <p dir="auto" className="whitespace-pre-line break-words leading-snug">{data.label || <span className="opacity-50">{tr("Double-click to write")}</span>}</p>
      )}
    </div>
  );
});

const nodeTypes = { block: BlockNode };
const edgeDefaults = { type: "smoothstep", markerEnd: { type: MarkerType.ArrowClosed, width: 18, height: 18 } };
const fitOptions = { padding: "8%" as const, maxZoom: 1.2 };
const deleteKeys = ["Delete", "Backspace"];
const sameSet = (a: Set<string>, b: string[]) => a.size === b.length && b.every((x) => a.has(x));

// A new block goes to the nearest place to the centre where it does not cover another block
const SPOTS = (() => {
  const spots: { x: number; y: number }[] = [];
  for (let row = -6; row <= 6; row++) for (let col = -3; col <= 3; col++) spots.push({ x: col * 240, y: row * 80 });
  // nearest first; on a tie below before above, right before left
  return spots.sort((a, b) => Math.hypot(a.x, a.y) - Math.hypot(b.x, b.y) || b.y - a.y || b.x - a.x);
})();

function freeSpot(nodes: { position: { x: number; y: number }; measured?: { width?: number; height?: number } }[], start: { x: number; y: number }) {
  const W = 200, H = 50, GAP = 20;
  const busy = (p: { x: number; y: number }) => nodes.some((n) => {
    const w = n.measured?.width ?? W, h = n.measured?.height ?? H;
    return p.x < n.position.x + w + GAP && p.x + W + GAP > n.position.x && p.y < n.position.y + h + GAP && p.y + H + GAP > n.position.y;
  });
  for (const s of SPOTS) {
    const p = { x: start.x + s.x, y: start.y + s.y };
    if (!busy(p)) return p;
  }
  return { x: start.x + Math.round(Math.random() * 120 - 60), y: start.y + Math.round(Math.random() * 120 - 60) };
}

/** An arrow without chosen sides (from a template) goes from the side that faces the other block. */
function sides(from?: { x: number; y: number }, to?: { x: number; y: number }): [string, string] {
  if (!from || !to) return ["right", "left"];
  const dx = to.x - from.x, dy = to.y - from.y;
  if (Math.abs(dx) >= Math.abs(dy)) return dx >= 0 ? ["right", "left"] : ["left", "right"];
  return dy >= 0 ? ["bottom", "top"] : ["top", "bottom"];
}

function toFlow(data: BoardData): { nodes: Block[]; edges: Edge[] } {
  const at = new Map(data.nodes.map((n) => [n.id, n.position]));
  return {
    nodes: data.nodes.map((n) => ({ id: n.id, type: "block", position: n.position, data: { label: n.data.label, tone: n.data.tone } })),
    edges: data.edges.map((e) => {
      const [s, t] = sides(at.get(e.source), at.get(e.target));
      return { ...edgeDefaults, id: e.id, source: e.source, target: e.target, sourceHandle: e.sourceHandle ?? s, targetHandle: e.targetHandle ?? t, label: e.label };
    }),
  };
}

function fromFlow(nodes: Block[], edges: Edge[]): BoardData {
  return {
    nodes: nodes.map((n) => ({
      id: n.id,
      position: { x: Math.round(n.position.x), y: Math.round(n.position.y) },
      data: { label: n.data.label ?? "", ...(n.data.tone && n.data.tone !== "plain" ? { tone: n.data.tone } : {}) },
    })),
    edges: edges.map((e) => ({
      id: e.id, source: e.source, target: e.target,
      ...(e.sourceHandle ? { sourceHandle: e.sourceHandle } : {}),
      ...(e.targetHandle ? { targetHandle: e.targetHandle } : {}),
      ...(typeof e.label === "string" && e.label ? { label: e.label } : {}),
    })),
  };
}

const newId = () => Math.random().toString(36).slice(2, 10);

/** The board page: the drawing (saved a moment after each change) and the conversation about the selected part. */
export function BoardEditor({ id }: { id: string }) {
  useLang();
  const [board, setBoard] = useState<Board | null>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    let cancelled = false;
    boardsService.get(id)
      .then((b) => { if (!cancelled) setBoard(b); })
      .catch((e) => { if (!cancelled) setError(apiError(e, tr("Could not open the diagram."))); });
    return () => { cancelled = true; };
  }, [id]);

  if (error) return <p className="m-6 text-sm text-red-700 bg-red-50 rounded-lg px-3 py-2">{error}</p>;
  if (!board) return <div className="flex justify-center py-12"><Loader2 className="w-6 h-6 animate-spin text-gray-400" /></div>;
  return (
    <ReactFlowProvider>
      <Canvas board={board} />
    </ReactFlowProvider>
  );
}

function Canvas({ board }: { board: Board }) {
  useLang();
  const initial = useMemo(() => toFlow(board.data), [board]);
  const [nodes, setNodes, onNodesChange] = useNodesState<Block>(initial.nodes);
  const [edges, setEdges, onEdgesChange] = useEdgesState<Edge>(initial.edges);
  const [title, setTitle] = useState(board.title);
  const [saving, setSaving] = useState<"saved" | "saving" | "error">("saved");
  const [saveError, setSaveError] = useState("");
  const [selected, setSelected] = useState<{ nodes: Set<string>; edges: Set<string> }>({ nodes: new Set(), edges: new Set() });
  // Open beside the board on a wide screen; on a phone it would hide the board, so it opens on request
  const [discussOpen, setDiscussOpen] = useState(() => typeof window !== "undefined" && window.innerWidth >= 1280);
  const [copied, setCopied] = useState(false);
  const wrapper = useRef<HTMLDivElement>(null);
  const flow = useReactFlow<Block, Edge>();

  // Save a moment after the drawing or the name changed (moving the selection alone changes nothing saved)
  const data = useMemo(() => fromFlow(nodes, edges), [nodes, edges]);
  const snapshot = JSON.stringify(data) + "\u0000" + title.trim();
  const lastSaved = useRef(JSON.stringify(fromFlow(initial.nodes, initial.edges)) + "\u0000" + board.title);
  useEffect(() => {
    if (snapshot === lastSaved.current || !title.trim()) return;
    const t = setTimeout(async () => {
      setSaving("saving");
      try {
        await boardsService.save(board.id, { title: title.trim(), data, prospectId: board.prospectId, topic: board.topic });
        lastSaved.current = snapshot;
        setSaving("saved");
        setSaveError("");
      } catch (e) {
        setSaving("error");
        setSaveError(apiError(e, tr("Could not save.")));
      }
    }, 800);
    return () => clearTimeout(t);
  }, [snapshot, data, title, board.id, board.prospectId, board.topic]);

  // Fit the drawing once its blocks are measured and the page has its final width (the first fit comes too early)
  const measured = useNodesInitialized();
  const fitted = useRef(false);
  useEffect(() => {
    if (!measured || fitted.current) return;
    fitted.current = true;
    const t = setTimeout(() => flow.fitView(fitOptions), 50);
    return () => clearTimeout(t);
  }, [measured, flow]);

  // React Flow calls this on every selection change: it must stay the same function, and nothing changes when the selection is the same
  const onSelectionChange = useCallback(({ nodes: ns, edges: es }: { nodes: Block[]; edges: Edge[] }) => {
    setSelected((cur) => {
      const n = ns.map((x) => x.id), e = es.map((x) => x.id);
      return sameSet(cur.nodes, n) && sameSet(cur.edges, e) ? cur : { nodes: new Set(n), edges: new Set(e) };
    });
  }, []);

  const onConnect = useCallback((c: Connection) => setEdges((es) => addEdge({ ...c, ...edgeDefaults, id: `e${newId()}` }, es)), [setEdges]);

  function addBlock(tone: BlockTone) {
    const box = wrapper.current?.getBoundingClientRect();
    const center = box ? flow.screenToFlowPosition({ x: box.left + box.width / 2, y: box.top + box.height / 2 }) : { x: 0, y: 0 };
    const id = newId();
    setNodes((ns) => {
      const position = freeSpot(ns, { x: Math.round(center.x - 100), y: Math.round(center.y - 25) });
      const block: Block = { id, type: "block", selected: true, position, data: { label: tone === "title" ? tr("Heading") : "", tone } };
      return [...ns.map((n) => ({ ...n, selected: false })), block];
    });
  }

  function setTone(tone: BlockTone) {
    setNodes((ns) => ns.map((n) => (n.selected ? { ...n, data: { ...n.data, tone } } : n)));
  }

  function removeSelected() {
    setNodes((ns) => ns.filter((n) => !n.selected));
    setEdges((es) => es.filter((e) => !e.selected && !selected.nodes.has(e.source) && !selected.nodes.has(e.target)));
  }

  const selectionText = selected.nodes.size + selected.edges.size > 0 ? boardOutline(data, selected) : "";
  const about = board.prospectName ? `the business “${board.prospectName}”` : board.topic ? `the topic “${board.topic}”` : "a business";

  async function copyForClaude() {
    const text = [
      `Diagram “${title.trim()}” about ${about} (from my Smart CRM).`,
      "", boardOutline(data) || "(empty)",
      ...(selectionText ? ["", "Selected part to discuss:", selectionText] : []),
      "", "Let's discuss it: what am I missing, what should I ask the owner, where may they lose clients or money?",
    ].join("\n");
    await navigator.clipboard.writeText(text);
    setCopied(true);
    setTimeout(() => setCopied(false), 2000);
  }

  const tool = "inline-flex items-center gap-1 px-2 py-1.5 text-xs rounded-lg border border-gray-200 bg-white text-gray-700 hover:border-indigo-300 hover:text-indigo-700 disabled:opacity-50";

  return (
    <div className="flex-1 min-h-0 flex flex-col">
      <div className="flex flex-wrap items-center gap-2 px-3 sm:px-6 py-2 border-b border-gray-100 bg-white">
        <Link href={board.prospectId ? `/prospects/${board.prospectId}` : "/boards"} className="text-gray-400 hover:text-indigo-600" title={tr("Back")}>
          <ArrowLeft className="rtl:-scale-x-100 w-4 h-4" />
        </Link>
        <input value={title} onChange={(e) => setTitle(e.target.value)} maxLength={150}
          className="min-w-0 flex-1 sm:flex-none sm:w-72 px-2 py-1 text-sm font-semibold text-gray-900 rounded-lg border border-transparent hover:border-gray-200 focus:border-indigo-300 focus:outline-none" />
        {board.prospectId && (
          <Link href={`/prospects/${board.prospectId}`} className="inline-flex items-center gap-0.5 text-xs px-1.5 py-0.5 rounded bg-emerald-50 text-emerald-700">
            <Store className="w-3 h-3" /> {board.prospectName}
          </Link>
        )}
        {board.topic && <span className="inline-flex items-center gap-0.5 text-xs px-1.5 py-0.5 rounded bg-indigo-50 text-indigo-700"><Tag className="w-3 h-3" /> {board.topic}</span>}
        <span className={`text-xs ${saving === "error" ? "text-red-700" : "text-gray-400"}`}>
          {saving === "saving" ? tr("Saving…") : saving === "error" ? saveError : tr("Saved")}
        </span>
        <div className="ms-auto flex flex-wrap gap-1.5">
          <button onClick={copyForClaude} className={tool} title={tr("Copy the diagram (and the selected part) as text, to discuss with Claude")}>
            {copied ? <Check className="w-3.5 h-3.5 text-emerald-600" /> : <ClipboardCopy className="w-3.5 h-3.5" />} {copied ? tr("Copied") : tr("Copy for Claude")}
          </button>
          <button onClick={() => setDiscussOpen((o) => !o)} className={`${tool} ${discussOpen ? "!border-indigo-300 !text-indigo-700" : ""}`}>
            <MessageSquare className="w-3.5 h-3.5" /> {tr("Discuss")}
          </button>
        </div>
      </div>

      <div className="flex-1 min-h-0 flex relative">
        <div ref={wrapper} className="flex-1 min-w-0 relative">
          <ReactFlow<Block, Edge> dir="ltr" ariaLabelConfig={flowLabels()}
            nodes={nodes} edges={edges} nodeTypes={nodeTypes}
            onNodesChange={onNodesChange} onEdgesChange={onEdgesChange} onConnect={onConnect}
            onSelectionChange={onSelectionChange}
            onEdgeDoubleClick={(_, edge) => {
              const label = window.prompt(tr("Arrow text (empty = none)"), typeof edge.label === "string" ? edge.label : "");
              if (label !== null) setEdges((es) => es.map((e) => (e.id === edge.id ? { ...e, label: label.trim() || undefined } : e)));
            }}
            connectionMode={ConnectionMode.Loose} defaultEdgeOptions={edgeDefaults}
            deleteKeyCode={deleteKeys} fitView fitViewOptions={fitOptions} minZoom={0.2}
          >
            <Background gap={20} />
            <Controls showInteractive={false} />
            <MiniMap pannable zoomable className="!hidden md:!block" />
            <Panel dir="auto" position="top-left" className="flex flex-wrap gap-1.5 max-w-[calc(100%-1rem)]">
              {TONES.map((t) => (
                <button key={t.tone} onClick={() => addBlock(t.tone)} className={tool} title={tr("Add a {label} block", { label: tr(t.label).toLowerCase() })}>
                  <Plus className="w-3 h-3" /><span className={`w-2.5 h-2.5 rounded-sm ${t.dot}`} /> {tr(t.label)}
                </button>
              ))}
              {selected.nodes.size > 0 && (
                <>
                  <span className="w-px bg-gray-200 mx-0.5" />
                  {TONES.map((t) => (
                    <button key={t.tone} onClick={() => setTone(t.tone)} className={`${tool} !px-1.5`} title={tr("Make the selected blocks: {label}", { label: tr(t.label) })}>
                      <span className={`w-3 h-3 rounded-sm ${t.dot}`} />
                    </button>
                  ))}
                  <button onClick={removeSelected} className={`${tool} hover:!text-red-700 hover:!border-red-300`} title={tr("Delete the selected blocks and arrows")}>
                    <Trash2 className="w-3.5 h-3.5" />
                  </button>
                </>
              )}
            </Panel>
            {nodes.length === 0 && (
              <Panel dir="auto" position="top-center" className="!top-16 text-sm text-gray-500 bg-white/90 rounded-lg px-3 py-2 border border-gray-100">
                {tr("Add a block above, then drag from its edge to another block to draw an arrow.")}
              </Panel>
            )}
          </ReactFlow>
          <p className="absolute bottom-1 left-14 text-[11px] text-gray-400 pointer-events-none hidden md:block">
            {tr("Double-click a block or an arrow to write · Shift+drag to select several · Delete removes")}
          </p>
        </div>
        {discussOpen && (
          <DiscussPanel boardId={board.id} selection={selectionText} prospectId={board.prospectId ?? null} topic={board.topic ?? null}
            boardTitle={title} onClose={() => setDiscussOpen(false)} />
        )}
      </div>
    </div>
  );
}
