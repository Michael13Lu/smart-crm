import { type ClassValue, clsx } from 'clsx';
import { locale, tr } from './i18n';

export function cn(...inputs: ClassValue[]) {
  return clsx(inputs);
}

export function formatCurrency(value: number): string {
  return new Intl.NumberFormat(locale('en-US'), {
    style: 'currency',
    currency: 'USD',
    maximumFractionDigits: 0,
  }).format(value);
}

export function formatDate(dateString: string): string {
  return new Intl.DateTimeFormat(locale('en-US'), {
    month: 'short',
    day: 'numeric',
    year: 'numeric',
  }).format(new Date(dateString));
}

export function formatRelativeTime(dateString: string): string {
  const date = new Date(dateString);
  const now = new Date();
  const diffMs = now.getTime() - date.getTime();
  const diffMins = Math.floor(diffMs / 60000);
  const diffHours = Math.floor(diffMs / 3600000);
  const diffDays = Math.floor(diffMs / 86400000);

  if (diffMins < 1) return tr('just now');
  if (diffMins < 60) return tr('{n}m ago', { n: diffMins });
  if (diffHours < 24) return tr('{n}h ago', { n: diffHours });
  if (diffDays < 7) return tr('{n}d ago', { n: diffDays });
  return formatDate(dateString);
}

export function getInitials(name: string): string {
  return name
    .split(' ')
    .map((n) => n[0])
    .join('')
    .toUpperCase()
    .slice(0, 2);
}

/** Money in the project's own currency (ILS by default). */
export function formatMoney(value: number | null | undefined, currency = 'ILS'): string {
  if (value === null || value === undefined) return '—';
  try {
    return new Intl.NumberFormat(locale('en-IL'), { style: 'currency', currency, maximumFractionDigits: 0 }).format(value);
  } catch {
    return `${Math.round(value)} ${currency}`;
  }
}

export function formatHours(value: number): string {
  return tr('{x} h', { x: Number.isInteger(value) ? value : value.toFixed(1) });
}

/** yyyy-mm-dd for <input type="date"> */
export function toDateInput(value?: string | null): string {
  return value ? value.split('T')[0] : '';
}
