"use client";

import { Sidebar } from "@/components/layout/Sidebar";
import { AuthGuard } from "@/components/layout/AuthGuard";
import { SidebarProvider } from "@/components/layout/sidebar-context";

export default function DashboardLayout({ children }: { children: React.ReactNode }) {
  return (
    <AuthGuard>
      <SidebarProvider>
        <div className="flex h-full">
          <Sidebar />
          <main className="flex-1 min-w-0 flex flex-col overflow-hidden">{children}</main>
        </div>
      </SidebarProvider>
    </AuthGuard>
  );
}
