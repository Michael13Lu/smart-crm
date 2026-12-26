import type { Metadata } from "next";
import "./globals.css";
import { LANG_SCRIPT } from "@/i18n/lang";
import { AuthProvider } from "@/lib/auth-context";
import { LanguageProvider } from "@/lib/i18n";

export const metadata: Metadata = {
  title: "Smart CRM",
  description: "Modern CRM for small and medium businesses",
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    // LANG_SCRIPT changes lang and dir before React looks at them
    <html lang="en" dir="ltr" className="h-full" suppressHydrationWarning>
      <head>
        <script dangerouslySetInnerHTML={{ __html: LANG_SCRIPT }} />
      </head>
      <body className="h-full">
        <LanguageProvider>
          <AuthProvider>{children}</AuthProvider>
        </LanguageProvider>
      </body>
    </html>
  );
}
