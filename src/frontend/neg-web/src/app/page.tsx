import { redirect } from "next/navigation";
import { publicEnvironment } from "@/config/env";
import Link from "next/link";

type SetupStatus = { setupRequired: boolean };

async function getSetupRequired(): Promise<boolean | null> {
  const apiOrigin = process.env.NEG_API_ORIGIN ?? "https://apineg.momken.com";
  try {
    const response = await fetch(`${apiOrigin}/api/v1/system/setup/status`, {
      cache: "no-store",
      signal: AbortSignal.timeout(4000),
    });
    if (!response.ok) return null;
    const status = (await response.json()) as SetupStatus;
    return status.setupRequired;
  } catch {
    return null;
  }
}

export default async function HomePage() {
  const setupRequired = await getSetupRequired();
  if (setupRequired === true) redirect("/setup");

  return (
    <main className="page">
      <section className="hero" aria-labelledby="page-title">
        <p className="eyebrow" lang="en">National Education Gateway</p>
        <h1 id="page-title">{publicEnvironment.appName}</h1>
        <p className="description">
          منصة وطنية موحدة تدعم استقلال المؤسسات التعليمية وتكاملها.
        </p>
        <span className="status" role="status">
          {setupRequired === null ? "تعذر التحقق من حالة التهيئة حالياً" : "المنصة جاهزة"}
        </span>
        <nav aria-label="بوابات المنصة" className="home-actions">
          <Link className="home-link" href="/login">تسجيل الدخول</Link>
          <Link className="home-link" href="/institution">مساحة المؤسسة</Link>
          <Link className="home-link" href="/ministry">مساحة الوزارة</Link>
          <Link className="home-link" href="/national-admin">الإدارة الوطنية</Link>
        </nav>
      </section>
    </main>
  );
}
