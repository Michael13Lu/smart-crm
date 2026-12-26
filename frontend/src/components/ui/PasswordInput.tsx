"use client";

import { tr, useLang } from "@/lib/i18n";
import { useState, type InputHTMLAttributes } from "react";
import { Eye, EyeOff } from "lucide-react";

/**
 * A password field with an eye button to see what was typed.
 * It always starts hidden, and switching never sends or stores anything.
 */
export function PasswordInput({ className = "", ...props }: Omit<InputHTMLAttributes<HTMLInputElement>, "type">) {
  useLang();
  const [shown, setShown] = useState(false);
  return (
    <div className="relative">
      <input dir="ltr" {...props} type={shown ? "text" : "password"} className={`${className} !pr-10`}
        autoComplete={props.autoComplete ?? "current-password"} />
      <button type="button" onClick={() => setShown((v) => !v)}
        aria-label={shown ? tr("Hide password") : tr("Show password")} aria-pressed={shown}
        title={shown ? tr("Hide password") : tr("Show password")}
        className="absolute inset-y-0 right-0 flex items-center px-3 text-gray-400 hover:text-gray-600">
        {shown ? <EyeOff className="w-4 h-4" /> : <Eye className="w-4 h-4" />}
      </button>
    </div>
  );
}
