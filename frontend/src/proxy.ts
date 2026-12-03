import { NextRequest, NextResponse } from "next/server";

// Next.js 16 "proxy" (formerly middleware). The session lives in localStorage, which the server
// cannot read, so sign-in checks are done on the client by AuthGuard; here we only redirect the root.
export function proxy(request: NextRequest) {
  if (request.nextUrl.pathname === "/") {
    return NextResponse.redirect(new URL("/dashboard", request.url));
  }
  return NextResponse.next();
}

export const config = {
  matcher: ["/((?!_next/static|_next/image|favicon.ico|api).*)"],
};
