import { NextRequest, NextResponse } from "next/server";

type SetupStatus = { setupRequired: boolean };

export async function proxy(request: NextRequest) {
  const apiOrigin = process.env.NEG_API_ORIGIN ?? "https://apineg.momken.com";
  try {
    const response = await fetch(`${apiOrigin}/api/v1/system/setup/status`, {
      cache: "no-store",
      signal: AbortSignal.timeout(4000),
    });
    if (!response.ok) return NextResponse.next();

    const status = (await response.json()) as SetupStatus;
    const isSetupPage = request.nextUrl.pathname === "/setup"
      || request.nextUrl.pathname.startsWith("/setup/");

    if (status.setupRequired && !isSetupPage) {
      return NextResponse.redirect(new URL("/setup", request.url));
    }

    if (!status.setupRequired && isSetupPage) {
      return NextResponse.redirect(new URL("/", request.url));
    }
  } catch {
    // Keep the application reachable for diagnostics when the API is unavailable.
  }

  return NextResponse.next();
}

export const config = {
  matcher: ["/((?!api|_next/static|_next/image|favicon.ico|robots.txt|sitemap.xml).*)"],
};
