import { Lightbulb, Play, Quote } from "lucide-react";
import type { DemoArt } from "./types";

/** The drawing of a post, in the page's own colors (--a accent, --a-soft its light shade, --ink dark). No photos: the business is invented. */
export function PostArt({ art, icon: Icon, before, after }: {
  art: DemoArt; icon: React.ComponentType<{ className?: string }>; before: string; after: string;
}) {
  const dark = { background: "radial-gradient(circle at 70% 20%, color-mix(in srgb, var(--a) 35%, var(--ink)), var(--ink) 65%)" };
  if (art === "before_after") {
    return (
      <div className="grid h-full grid-cols-2" aria-hidden>
        <div className="relative bg-stone-300">
          <Panel messy />
          <span className="absolute bottom-3 inset-x-0 mx-auto w-fit rounded-full bg-black/60 px-3 py-1 text-xs font-medium text-white">{before}</span>
        </div>
        <div className="relative" style={{ background: "var(--a-soft)" }}>
          <Panel />
          <span className="absolute bottom-3 inset-x-0 mx-auto w-fit rounded-full px-3 py-1 text-xs font-semibold" style={{ background: "var(--a)", color: "var(--ink)" }}>{after}</span>
        </div>
      </div>
    );
  }
  if (art === "person") {
    return (
      <div className="h-full" style={dark} aria-hidden>
        <svg viewBox="0 0 400 300" className="h-full w-full" preserveAspectRatio="xMidYMax slice">
          <circle cx="200" cy="160" r="118" fill="var(--a)" opacity=".18" />
          <circle cx="200" cy="160" r="88" fill="var(--a)" opacity=".25" />
          <path d="M92 300c4-62 48-88 108-88s104 26 108 88z" fill="#334155" />
          <path d="M160 214l14 86h52l14-86c-12-4-68-4-80 0z" fill="var(--a)" />
          <path d="M180 190h40v26c0 24-40 24-40 0z" fill="#d9a27c" />
          <ellipse cx="200" cy="152" rx="42" ry="48" fill="#e8b48f" />
          <path d="M152 138c0-34 20-54 48-54s48 20 48 54z" fill="var(--a)" />
          <rect x="142" y="134" width="116" height="10" rx="5" fill="var(--a)" />
          <rect x="194" y="84" width="12" height="50" rx="6" fill="#fff" opacity=".45" />
          <circle cx="185" cy="158" r="4" fill="#1e293b" /><circle cx="215" cy="158" r="4" fill="#1e293b" />
          <path d="M184 176c8 9 24 9 32 0" stroke="#1e293b" strokeWidth="4" strokeLinecap="round" fill="none" />
        </svg>
      </div>
    );
  }
  if (art === "review") {
    return (
      <div className="flex h-full items-center justify-center" style={{ background: "var(--a-soft)" }} aria-hidden>
        <div className="w-3/4 rounded-3xl bg-white p-6 shadow-xl">
          <Quote className="h-9 w-9" style={{ color: "var(--a)" }} />
          <div className="mt-4 space-y-2.5">
            <div className="h-2.5 rounded-full bg-slate-200" /><div className="h-2.5 rounded-full bg-slate-200" /><div className="h-2.5 w-2/3 rounded-full bg-slate-200" />
          </div>
        </div>
      </div>
    );
  }
  if (art === "steps") {
    return (
      <div className="flex h-full items-center justify-center gap-3" style={{ background: "var(--a)" }} aria-hidden>
        {[1, 2, 3].map((n) => (
          <div key={n} className="flex h-20 w-20 items-center justify-center rounded-3xl bg-white text-3xl font-bold shadow-lg" style={{ color: "var(--ink)", transform: `translateY(${(n - 2) * -14}px)` }}>{n}</div>
        ))}
      </div>
    );
  }
  const Big = art === "tip" ? Lightbulb : Icon;
  return (
    <div className="relative flex h-full items-center justify-center overflow-hidden" style={dark} aria-hidden>
      <div className="absolute h-56 w-56 rounded-full opacity-25" style={{ background: "var(--a)", filter: "blur(40px)" }} />
      <span className="relative" style={{ color: "var(--a)" }}><Big className="h-28 w-28" /></span>
      {art === "video" && (
        <span className="absolute flex h-16 w-16 items-center justify-center rounded-full bg-white/90 text-slate-900 shadow-xl"><Play className="h-7 w-7 fill-current" /></span>
      )}
    </div>
  );
}

/** A box with two rows of switches: tangled wires before, tidy and labelled after. */
function Panel({ messy }: { messy?: boolean }) {
  const cells = [0, 1, 2, 3, 4, 5, 6, 7];
  return (
    <svg viewBox="0 0 200 300" className="h-full w-full" preserveAspectRatio="xMidYMid slice">
      <rect x="26" y="40" width="148" height="200" rx={messy ? 4 : 14} fill={messy ? "#a8a29e" : "#fff"} stroke={messy ? "#78716c" : "#e2e8f0"} strokeWidth="3" />
      {cells.map((i) => {
        const x = 40 + (i % 4) * 31, y = i < 4 ? 74 : 156;
        return (
          <g key={i} transform={messy ? `rotate(${[-4, 3, -2, 5, 2, -5, 4, -3][i]} ${x + 12} ${y + 24})` : undefined}>
            <rect x={x} y={y} width="26" height="48" rx="4" fill={messy ? "#d6d3d1" : "#f1f5f9"} stroke={messy ? "#78716c" : "#cbd5e1"} />
            <rect x={x + 8} y={y + (messy && i % 3 === 0 ? 26 : 10)} width="10" height="14" rx="2" fill={messy ? "#57534e" : "var(--a)"} />
            {!messy && <rect x={x + 3} y={y + 54} width="20" height="5" rx="2.5" fill="#94a3b8" />}
          </g>
        );
      })}
      {messy && (
        <g fill="none" strokeWidth="4" strokeLinecap="round">
          <path d="M48 124c30 40 60-30 92 26" stroke="#b91c1c" /><path d="M150 122c-20 50-70 0-96 40" stroke="#1d4ed8" /><path d="M84 204c10 50 60 10 76 60" stroke="#a16207" />
        </g>
      )}
    </svg>
  );
}
