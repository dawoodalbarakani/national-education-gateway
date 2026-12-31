"use client";

import { useState } from "react";
import type { FormEvent } from "react";
import Link from "next/link";
import styles from "./institution.module.css";
import { InstitutionReports } from "./reports";

type InstitutionSummary = {
  institution: { id: string; code: string; displayName: string; officialName: string; status: string };
  membership: { clearanceLevel: number; departmentId?: string | null; validFrom: string; expiresAt?: string | null };
  workforce: { activeMemberships: number };
  canViewReports: boolean;
  generatedAt: string;
};

export default function InstitutionPortalPage() {
  const [code, setCode] = useState("");
  const [summary, setSummary] = useState<InstitutionSummary | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  async function openWorkspace(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setBusy(true);
    setError("");
    setSummary(null);
    try {
      const response = await fetch(`/api/v1/portal/institutions/${encodeURIComponent(code.trim())}/summary`, {
        credentials: "include",
        headers: { Accept: "application/json" },
        cache: "no-store",
      });
      if (response.status === 401) throw new Error("انتهت الجلسة أو لم تسجل الدخول بعد.");
      if (response.status === 404) throw new Error("لم يتم العثور على مؤسسة متاحة لهذا الحساب. تحقق من الرمز أو اطلب تفعيل عضويتك من مسؤول المؤسسة.");
      if (!response.ok) throw new Error(`تعذر تحميل مساحة المؤسسة (HTTP ${response.status}).`);
      setSummary(await response.json() as InstitutionSummary);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "تعذر تحميل مساحة المؤسسة.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <main className={styles.shell}>
      <header className={styles.header}>
        <Link className={styles.brand} href="/">بوابة التعليم الوطنية</Link>
        <span>مساحة المؤسسة التعليمية</span>
      </header>
      <section className={styles.intro} aria-labelledby="portal-title">
        <p className={styles.eyebrow}>الاستقلال المؤسسي</p>
        <h1 id="portal-title">مساحة العمل المؤسسية</h1>
        <p>اختر مؤسستك باستخدام الرمز الوطني. يتحقق الخادم من العضوية النشطة ويطبق عزل المؤسسة قبل إرجاع أي بيانات.</p>
      </section>
      <section className={styles.panel} aria-labelledby="institution-access-title">
        <h2 id="institution-access-title">الوصول إلى المؤسسة</h2>
        <form onSubmit={openWorkspace} className={styles.form}>
          <label htmlFor="institution-code">الرمز الوطني للمؤسسة</label>
          <div className={styles.formRow}>
            <input id="institution-code" value={code} onChange={(event) => setCode(event.target.value.toUpperCase())} minLength={2} maxLength={32} autoComplete="off" required placeholder="مثال: SCH-001" />
            <button type="submit" disabled={busy || code.trim().length < 2}>{busy ? "جارٍ التحقق…" : "فتح المساحة"}</button>
          </div>
        </form>
        {error && <p className={styles.error} role="alert">{error} <Link href="/login">تسجيل الدخول</Link></p>}
      </section>
      {summary && (
        <section className={styles.workspace} aria-labelledby="workspace-title">
          <div className={styles.workspaceHeader}>
            <div><p className={styles.eyebrow}>تم التحقق من العضوية</p><h2 id="workspace-title">{summary.institution.displayName || summary.institution.officialName}</h2></div>
            <span className={styles.status}>عضوية نشطة</span>
          </div>
          <p className={styles.officialName}>{summary.institution.officialName}</p>
          <dl className={styles.details}>
            <div><dt>الرمز الوطني</dt><dd dir="ltr">{summary.institution.code}</dd></div>
            <div><dt>مستوى التصريح</dt><dd>{summary.membership.clearanceLevel}</dd></div>
            <div><dt>الأعضاء النشطون</dt><dd>{summary.workforce.activeMemberships.toLocaleString("ar")}</dd></div>
            <div><dt>القسم</dt><dd>{summary.membership.departmentId || "غير محدد"}</dd></div>
          </dl>
          <p className={styles.notice}>تعرض هذه الصفحة بيانات تعريفية ومؤشرات عضوية فقط. تخضع بيانات المتعلمين والموظفين والعمليات لصلاحيات منفصلة وسياسات عزل على مستوى قاعدة البيانات.</p>
        </section>
      )}
      {summary?.canViewReports && <InstitutionReports institutionId={summary.institution.id} />}
      <footer className={styles.footer}>بيانات المؤسسة تبقى ضمن نطاقها المؤسسي المستقل.</footer>
    </main>
  );
}
