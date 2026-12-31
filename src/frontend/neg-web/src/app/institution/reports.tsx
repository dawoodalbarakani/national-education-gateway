"use client";

import { useState } from "react";
import styles from "./institution.module.css";

type WorkforceReport = {
  generatedAt: string;
  period: { from: string; to: string };
  workforce: {
    totalMemberships: number;
    activeMemberships: number;
    pendingMemberships: number;
    suspendedMemberships: number;
    revokedMemberships: number;
  };
  onboarding: { daily: Array<{ date: string; count: number }>; suppressedDays: number };
};

export function InstitutionReports({ institutionId }: { institutionId: string }) {
  const [report, setReport] = useState<WorkforceReport | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  async function load() {
    setBusy(true);
    setError("");
    try {
      const response = await fetch(`/api/v1/institutions/${institutionId}/reports/workforce`, {
        credentials: "include", headers: { Accept: "application/json" }, cache: "no-store",
      });
      if (response.status === 401 || response.status === 403) throw new Error("يتطلب التقرير صلاحية مسؤول المؤسسة ومصادقة متعددة العوامل.");
      if (response.status === 404) throw new Error("تعذر التحقق من عضوية المؤسسة الحالية.");
      if (!response.ok) throw new Error(`تعذر تحميل التقرير (HTTP ${response.status}).`);
      setReport(await response.json() as WorkforceReport);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "تعذر تحميل التقرير.");
    } finally {
      setBusy(false);
    }
  }

  const number = (value: number) => value.toLocaleString("ar");
  const date = (value: string) => new Intl.DateTimeFormat("ar", { dateStyle: "medium" }).format(new Date(value));

  return (
    <section className={styles.workspace} aria-labelledby="institution-report-title">
      <div className={styles.workspaceHeader}>
        <div><p className={styles.eyebrow}>مؤشرات مجمعة داخل نطاق المؤسسة</p><h2 id="institution-report-title">تقرير القوى العاملة</h2></div>
        <button type="button" onClick={() => void load()} disabled={busy}>{busy ? "جارٍ التحميل…" : "تحميل التقرير"}</button>
      </div>
      {error && <p className={styles.error} role="alert">{error}</p>}
      {report && <>
        <dl className={styles.details}>
          <div><dt>إجمالي العضويات</dt><dd>{number(report.workforce.totalMemberships)}</dd></div>
          <div><dt>النشطة</dt><dd>{number(report.workforce.activeMemberships)}</dd></div>
          <div><dt>بانتظار التفعيل</dt><dd>{number(report.workforce.pendingMemberships)}</dd></div>
          <div><dt>المعلقة</dt><dd>{number(report.workforce.suspendedMemberships)}</dd></div>
          <div><dt>الملغاة</dt><dd>{number(report.workforce.revokedMemberships)}</dd></div>
        </dl>
        <h3>الانضمام اليومي</h3>
        <div className={styles.details}>
          {report.onboarding.daily.map(item => <div key={item.date}><dt>{date(item.date)}</dt><dd>{number(item.count)}</dd></div>)}
          {report.onboarding.suppressedDays > 0 && <p className={styles.notice}>تم إخفاء {number(report.onboarding.suppressedDays)} أيام لحماية المجموعات ذات الأعداد الصغيرة.</p>}
        </div>
        <p className={styles.notice}>هذا التقرير إحصائي فقط؛ لا يعرض أسماء أو معرفات أعضاء، ويُتاح لمسؤول المؤسسة ضمن نطاقها المعزول.</p>
      </>}
    </section>
  );
}
