import { NextResponse } from "next/server";
import { env } from "@/lib/env";
import { REFRESH_TOKEN_COOKIE, refreshTokenCookieOptions } from "@/lib/auth/cookies";
import { AuthTokens } from "@/types/auth";

// Asked at request time, never baked in at build time - whether the demo exists is the backend's
// setting and can change without a Storefront deploy.
export const dynamic = "force-dynamic";

export async function GET() {
  // Any failure (backend down, or one that predates the demo) just means "don't offer it".
  const upstream = await fetch(`${env.apiBaseUrl}/api/auth/demo`, { cache: "no-store" }).catch(() => undefined);
  const body = upstream?.ok ? await upstream.json().catch(() => undefined) : undefined;
  return NextResponse.json({ enabled: body?.enabled === true });
}

/** Same shape as the login route, minus credentials: the backend decides which account this is. */
export async function POST() {
  const upstream = await fetch(`${env.apiBaseUrl}/api/auth/demo`, { method: "POST" });

  if (!upstream.ok) {
    return NextResponse.json({ error: "The demo is not available right now." }, { status: upstream.status });
  }

  const tokens = (await upstream.json()) as AuthTokens;

  const response = NextResponse.json({
    accessToken: tokens.accessToken,
    accessTokenExpiresAt: tokens.accessTokenExpiresAt,
  });
  response.cookies.set(REFRESH_TOKEN_COOKIE, tokens.refreshToken, refreshTokenCookieOptions());
  return response;
}
