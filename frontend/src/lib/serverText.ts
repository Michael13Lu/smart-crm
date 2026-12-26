import { SERVER_TEXTS } from "@/i18n/server";
import { hasTranslation, tr } from "@/lib/i18n";

/**
 * The server writes its messages in English (some are kept in the database, and AI assistants read them),
 * so they are translated here, where they are shown. SERVER_TEXTS lists them; a message that is not there stays English.
 */
const NUMBER = String.raw`(-?\d[\d.,\u00a0]*?)`;
let patterns: { text: string; names: string[]; re: RegExp }[] | null = null;

function compile() {
  return SERVER_TEXTS.filter((t) => t.includes("{")).map((text) => {
    const names: string[] = [];
    const source = text.split(/\{(\w+)\}/).map((part, i) => {
      if (i % 2 === 0) return part.replace(/[.*+?^$()|[\]\\{}]/g, "\\$&");
      names.push(part);
      return part.startsWith("n") ? NUMBER : String.raw`([\s\S]+?)`;
    }).join("");
    return { text, names, re: new RegExp(`^${source}$`) };
  });
}

/** `between` splits a message made of several: "very few bids (3); posted 2 h ago". */
export function trServer(message: string, between?: string): string {
  if (hasTranslation(message)) return tr(message);
  if (between && message.includes(between)) return message.split(between).map((m) => trServer(m)).join(between);
  for (const { text, names, re } of (patterns ??= compile())) {
    const found = re.exec(message);
    if (!found || !hasTranslation(text)) continue;
    // {n…} is a number, {t…} is a text of the server itself, the rest are names and other data
    return tr(text, Object.fromEntries(names.map((name, i) => {
      const value = found[i + 1];
      return [name, name.startsWith("n") && /^\d+$/.test(value) ? Number(value) : name.startsWith("t") ? trServer(value, ", ") : value];
    })));
  }
  return message;
}
