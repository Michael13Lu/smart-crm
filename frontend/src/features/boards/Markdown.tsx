import { Fragment, type ReactNode } from "react";

/**
 * The simple Markdown a language model writes (headings, "-" and "1." lists, **bold**, *italic*, `code`) as React
 * elements. No HTML is ever inserted, so an answer cannot put anything into the page; anything else stays plain text.
 */
export function Markdown({ text }: { text: string }) {
  const blocks: ReactNode[] = [];
  let list: { ordered: boolean; items: string[] } | null = null;
  let para: string[] = [];

  const flushPara = () => {
    if (para.length) blocks.push(<p key={blocks.length}>{inline(para.join("\n"))}</p>);
    para = [];
  };
  const flushList = () => {
    if (!list) return;
    const items = list.items.map((it, i) => <li key={i}>{inline(it)}</li>);
    blocks.push(list.ordered
      ? <ol key={blocks.length} className="list-decimal pl-5 space-y-1">{items}</ol>
      : <ul key={blocks.length} className="list-disc pl-5 space-y-1">{items}</ul>);
    list = null;
  };

  for (const raw of text.replace(/\r\n/g, "\n").split("\n")) {
    const line = raw.trimEnd();
    const heading = /^#{1,6}\s+(.*)$/.exec(line.trim());
    const bullet = /^\s*[-*•]\s+(.*)$/.exec(line);
    const numbered = /^\s*\d+[.)]\s+(.*)$/.exec(line);
    if (!line.trim()) { flushPara(); flushList(); continue; }
    if (heading) {
      flushPara(); flushList();
      blocks.push(<p key={blocks.length} className="font-semibold text-gray-900">{inline(heading[1])}</p>);
    } else if (bullet || numbered) {
      flushPara();
      const ordered = !!numbered;
      if (list && list.ordered !== ordered) flushList();
      if (!list) list = { ordered, items: [] };
      list.items.push((bullet ?? numbered)![1]);
    } else if (list && /^\s{2,}\S/.test(raw)) {
      list.items[list.items.length - 1] += " " + line.trim(); // a list item continued on the next line
    } else {
      flushList();
      para.push(line);
    }
  }
  flushPara();
  flushList();
  return <div className="space-y-2">{blocks}</div>;
}

/** **bold**, *italic* / _italic_ and `code` inside one line or paragraph. */
function inline(text: string): ReactNode {
  const parts: ReactNode[] = [];
  const re = /\*\*(.+?)\*\*|__(.+?)__|`([^`]+)`|\*(?!\s)(.+?)\*|(?<![\p{L}\d])_(?!\s)(.+?)_(?![\p{L}\d])/gu;
  let last = 0;
  for (const m of text.matchAll(re)) {
    const at = m.index ?? 0;
    if (at > last) parts.push(text.slice(last, at));
    const key = parts.length;
    if (m[1] ?? m[2]) parts.push(<strong key={key} className="font-semibold text-gray-900">{m[1] ?? m[2]}</strong>);
    else if (m[3]) parts.push(<code key={key} className="px-1 rounded bg-gray-100 text-[0.92em]">{m[3]}</code>);
    else parts.push(<em key={key}>{m[4] ?? m[5]}</em>);
    last = at + m[0].length;
  }
  if (last < text.length) parts.push(text.slice(last));
  return parts.map((p, i) => <Fragment key={i}>{p}</Fragment>);
}

/** The same text without the Markdown marks, for a plain note. */
export function plainText(text: string) {
  return text
    .replace(/^#{1,6}\s+/gm, "")
    .replace(/\*\*(.+?)\*\*|__(.+?)__/g, "$1$2")
    .replace(/`([^`]+)`/g, "$1")
    .replace(/(^|[^\p{L}\d*])\*(?!\s)(.+?)\*/gmu, "$1$2");
}
