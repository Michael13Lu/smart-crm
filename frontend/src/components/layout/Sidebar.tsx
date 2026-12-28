"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import {
  LayoutDashboard,
  Users,
  Briefcase,
  CheckSquare,
  Settings,
  Zap,
  LogOut,
  CalendarCheck,
  X,
  UserCog,
  BarChart3,
  Search,
  Store,
  MonitorSmartphone,
  Inbox,
  Workflow,
  MessagesSquare,
  Tags,
  UserSearch,
} from "lucide-react";
import { msg, tr, useLang } from "@/lib/i18n";
import { useAuth } from "@/lib/auth-context";
import { useReplies } from "@/components/layout/replies-context";
import { useSidebar } from "@/components/layout/sidebar-context";

const navItems = [
  { href: "/today", label: msg("Today"), icon: CalendarCheck },
  { href: "/inbox", label: msg("Inbox"), icon: Inbox },
  { href: "/boards", label: msg("Diagrams"), icon: Workflow },
  { href: "/dashboard", label: msg("Dashboard"), icon: LayoutDashboard },
  { href: "/projects", label: msg("Orders"), icon: Briefcase },
  { href: "/leads", label: msg("Clients"), icon: Users },
  { href: "/find-work", label: msg("Find work"), icon: Search },
  { href: "/find-job", label: msg("Find job"), icon: UserSearch },
  { href: "/prospects", label: msg("Prospects"), icon: Store },
  { href: "/prospects/demos", label: msg("Demos"), icon: MonitorSmartphone },
  { href: "/prices", label: msg("Price list"), icon: Tags },
  { href: "/discussions", label: msg("Discussions"), icon: MessagesSquare },
  { href: "/tasks", label: msg("Tasks"), icon: CheckSquare },
  { href: "/reports", label: msg("Income"), icon: BarChart3 },
  { href: "/users", label: msg("Users"), icon: UserCog, adminOnly: true },
  { href: "/settings", label: msg("Settings"), icon: Settings },
];

export function Sidebar() {
  useLang();
  const pathname = usePathname();
  const router = useRouter();
  const { user, logout, isAdmin } = useAuth();
  const { open, setOpen } = useSidebar();
  const { count: replies } = useReplies();
  const close = () => setOpen(false);

  function handleLogout() {
    close();
    logout();
    router.push("/login");
  }

  return (
    <>
    {/* Mobile backdrop */}
    {open && <div className="fixed inset-0 z-40 bg-black/40 md:hidden" onClick={close} aria-hidden />}
    <aside className={`fixed inset-y-0 start-0 z-50 flex flex-col w-64 md:w-60 shrink-0 h-full bg-slate-900 text-slate-300 transition-transform duration-200 md:static md:translate-x-0 ${
      open ? "translate-x-0" : "max-md:-translate-x-full max-md:rtl:translate-x-full"
    }`}>
      {/* Logo */}
      <div className="flex items-center gap-2.5 px-5 h-16 border-b border-slate-800">
        <Link href="/today" onClick={close} title={tr("Go to Today")}
          className="flex items-center gap-2.5 -mx-1.5 px-1.5 py-1 rounded-lg hover:bg-slate-800 transition-colors">
          <span className="flex items-center justify-center w-8 h-8 rounded-lg bg-indigo-500">
            <Zap className="w-4 h-4 text-white" />
          </span>
          <span className="text-white font-semibold text-[15px] tracking-tight">Smart CRM</span>
        </Link>
        <button onClick={close} aria-label={tr("Close menu")} className="md:hidden ms-auto p-1.5 rounded-lg text-slate-400 hover:bg-slate-800">
          <X className="w-4 h-4" />
        </button>
      </div>

      {/* Nav */}
      <nav className="flex-1 px-3 py-4 space-y-0.5 overflow-y-auto">
        {navItems.filter((item) => !item.adminOnly || isAdmin).map(({ href, label, icon: Icon }) => {
          // A page with its own item (Demos) does not light up its parent too
          const under = (h: string) => pathname === h || pathname.startsWith(h + "/");
          const active = under(href) && !navItems.some((x) => x.href.startsWith(href + "/") && under(x.href));
          return (
            <Link
              key={href}
              href={href}
              onClick={close}
              className={`flex items-center gap-3 px-3 py-2.5 rounded-lg text-sm font-medium transition-colors ${
                active
                  ? "bg-slate-800 text-white"
                  : "text-slate-400 hover:bg-slate-800 hover:text-slate-200"
              }`}
            >
              <Icon className="w-4 h-4 shrink-0" />
              {tr(label)}
              {href === "/discussions" && replies > 0 && (
                <span aria-label={tr("{n} new reply|{n} new replies", { n: replies })} className="ms-auto min-w-5 rounded-full bg-indigo-500 px-1.5 text-center text-[11px] font-semibold leading-5 text-white">
                  {replies > 99 ? "99+" : replies}
                </span>
              )}
            </Link>
          );
        })}
      </nav>

      {/* User + Sign out */}
      <div className="px-3 py-4 border-t border-slate-800 space-y-1">
        {user && (
          <div className="flex items-center gap-3 px-3 py-2">
            <div className="w-7 h-7 rounded-full bg-indigo-500/30 flex items-center justify-center text-xs font-semibold text-indigo-300 shrink-0">
              {user.fullName
                .split(" ")
                .map((n) => n[0])
                .join("")
                .slice(0, 2)
                .toUpperCase()}
            </div>
            <div className="overflow-hidden">
              <p className="text-xs font-medium text-slate-200 truncate">{user.fullName}</p>
              <p className="text-[11px] text-slate-500 truncate">{tr(user.role)}</p>
            </div>
          </div>
        )}
        <button
          onClick={handleLogout}
          className="flex items-center gap-3 px-3 py-2.5 w-full rounded-lg text-sm font-medium text-slate-400 hover:bg-slate-800 hover:text-slate-200 transition-colors"
        >
          <LogOut className="w-4 h-4" />
          {tr("Sign out")}
        </button>
      </div>
    </aside>
    </>
  );
}
