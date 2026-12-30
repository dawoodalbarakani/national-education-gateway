"use client";

import { useState } from "react";
import type { FormEvent } from "react";
import Link from "next/link";
import { MinistryAdministration } from "./administration";

type MinistrySummary = {
  ministry: { id: string; code: string; name: string; status: string };
  membership: { role: string; status: string; validFrom: string; expiresAt?: string | null };
  institutions: { total: number; active: number };
  generatedAt: string;
};

export default function MinistryPortalPage() {
  const [code, setCode] = useState("");
  const [summary, setSummary] = useState<MinistrySummary | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  async function openWorkspace(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); setBusy(true); setError(""); setSummary(null);
    try {
      const response = await fetch(`/api/v1/portal/ministries/${encodeURIComponent(code.trim())}/summary`, {
        credentials: "include", headers: { Accept: "application/json" }, cache: "no-store",
      });
      if (response.status === 401) throw new Error("يرجى تسجيل الدخول أولاً.");
      if (response.status === 404) throw new Error("لا توجد عضوية وزارية نشطة لهذا الحساب أو أن الرمز غير متاح.");
      if (!response.ok) throw new Error(`تعذر تحميل مساحة الوزارة (HTTP ${response.status}).`);
      setSummary(await response.json() as MinistrySummary);
    } catch (cause) { setError(cause instanceof Error ? cause.message : "تعذر تحميل مساحة الوزارة."); }
    finally { setBusy(false); }
  }

  return (
    <main className="page" dir="rtl">
      <header className="hero">
        <p className="eyebrow">بوابة التعليم الوطنية</p>
        <h1>مساحة عمل الوزارة</h1>
        <p className="description">مساحة مستقلة لكل سلطة وزارية. يتحقق الخادم من عضوية المستخدم ويطبق نطاق السلطة قبل إرجاع المؤشرات.</p>
        <form className="setup-form" onSubmit={openWorkspace}>
          <label htmlFor="ministry-code">رمز السلطة الوزارية</label>
          <input id="ministry-code" value={code} onChange={event => setCode(event.target.value.toUpperCase())} minLength={2} maxLength={32} required placeholder="MIN-001" />
          <button type="submit" disabled={busy || code.trim().length < 2}>{busy ? "جارٍ التحقق…" : "فتح مساحة الوزارة"}</button>
          {error && <p role="alert">{error} <Link href="/login">تسجيل الدخول</Link></p>}
        </form>
      </header>
      {summary && <section className="hero" aria-live="polite">
        <p className="eyebrow">تم التحقق من العضوية</p>
        <h2>{summary.ministry.name}</h2>
        <p>الرمز: <bdi>{summary.ministry.code}</bdi> · الدور: {summary.membership.role}</p>
        <div className="home-actions">
          <article><strong>{summary.institutions.total.toLocaleString("ar")}</strong><p>إجمالي المؤسسات التابعة</p></article>
          <article><strong>{summary.institutions.active.toLocaleString("ar")}</strong><p>المؤسسات النشطة</p></article>
        </div>
        <p className="description">تعرض هذه المرحلة مؤشرات سجل المؤسسات فقط. تتطلب بيانات المدارس والطلاب والموظفين صلاحيات مستقلة ومحددة.</p>
      </section>}
      {summary?.membership.role === "MinistryAdministrator" && <MinistryAdministration code={summary.ministry.code} />}
      <footer><Link href="/">العودة إلى البوابة الرئيسية</Link></footer>
    </main>
  );
}
