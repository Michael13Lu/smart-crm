"use client";

import { useId, useState, type InputHTMLAttributes } from "react";

export interface Suggestion { value: string; hint?: string }

type Props = Omit<InputHTMLAttributes<HTMLInputElement>, "value" | "onChange" | "list" | "autoComplete"> & {
  value: string;
  onChange: (value: string) => void;
  suggestions: Suggestion[];
};

/**
 * A text field with its own dropdown of suggestions. Unlike a <datalist>, it shows suggestions that arrive from the server
 * after the last key press. Arrows move, Enter picks, Escape closes; a mouse click picks too.
 */
export function SuggestInput({ value, onChange, suggestions, onFocus, onBlur, onKeyDown, ...rest }: Props) {
  const listId = useId();
  const [open, setOpen] = useState(false);
  const [active, setActive] = useState(-1);
  // What was just picked: the list stays closed until the text changes again.
  const [picked, setPicked] = useState<string | null>(null);

  const shown = open && picked !== value && suggestions.length > 0;
  const current = active < suggestions.length ? active : -1;

  function pick(s: Suggestion) {
    onChange(s.value);
    setPicked(s.value);
    setOpen(false);
    setActive(-1);
  }

  function keys(e: React.KeyboardEvent<HTMLInputElement>) {
    onKeyDown?.(e);
    if (e.defaultPrevented) return;
    const n = suggestions.length;
    if ((e.key === "ArrowDown" || e.key === "ArrowUp") && n > 0) {
      e.preventDefault();
      if (!shown) { setOpen(true); setPicked(null); }
      setActive(e.key === "ArrowDown" ? (current + 1) % n : current <= 0 ? n - 1 : current - 1);
    } else if (e.key === "Enter" && shown && current >= 0) {
      e.preventDefault(); // pick, don't submit the form
      pick(suggestions[current]);
    } else if (e.key === "Escape" && shown) {
      e.preventDefault();
      setOpen(false);
    }
  }

  return (
    <div className="relative">
      <input {...rest} value={value} autoComplete="off"
        role="combobox" aria-expanded={shown} aria-controls={listId} aria-autocomplete="list"
        aria-activedescendant={shown && current >= 0 ? `${listId}-${current}` : undefined}
        onChange={(e) => { onChange(e.target.value); setOpen(true); setActive(-1); setPicked(null); }}
        onFocus={(e) => { setOpen(true); onFocus?.(e); }}
        onBlur={(e) => { setOpen(false); onBlur?.(e); }}
        onKeyDown={keys} />
      {shown && (
        <ul id={listId} role="listbox"
          className="absolute z-30 mt-1 w-full max-h-64 overflow-auto rounded-lg border border-gray-200 bg-white py-1 text-sm shadow-lg">
          {suggestions.map((s, i) => (
            <li key={`${s.value}|${s.hint ?? ""}`} id={`${listId}-${i}`} role="option" aria-selected={i === current}
              // mousedown, not click: the field must not lose focus (and close the list) first
              onMouseDown={(e) => { e.preventDefault(); pick(s); }}
              onMouseEnter={() => setActive(i)}
              className={`flex cursor-pointer items-baseline justify-between gap-3 px-3 py-1.5 ${i === current ? "bg-indigo-50 text-indigo-700" : "text-gray-800"}`}>
              <span dir="auto">{s.value}</span>
              {s.hint && <span dir="auto" className="shrink-0 text-xs text-gray-400">{s.hint}</span>}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
