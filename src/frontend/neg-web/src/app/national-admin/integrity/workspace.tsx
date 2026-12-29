"use client";

import { useCallback, useEffect, useState } from "react";
import styles from "./workspace.module.css";

type IntegrityCheck = { key: string; count: number };
type IntegrityReport = { generatedAt: string; totalFindings: number; checks: IntegrityCheck[] };

const labels: Record<string, string> = {
  institution_missing_ministry: "مؤسسة مرتبطة بجهة وزارية غير موجودة",
  institution_invalid_validity: "فترة سريان مؤسسة غير صحيحة",
  institution_self_merge: "مؤسسة مدمجة في نفسها",
  ministry_invalid_validity: "فترة سريان جهة وزارية غير صحيحة",
  ministry_self_merge: "جهة وزارية مدمجة في نفسها",
  administrative_unit_missing_parent: "وحدة إدارية تشير إلى وحدة أب غير موجودة",
  administrative_unit_invalid_validity: "فترة سريان وحدة إدارية غير صحيحة",
  administrative_unit_parent_type_mismatch: "عدم تطابق نوع الوحدة مع نوع الوحدة الأب",
};

export default function RegistryIntegrityWorkspace() {
  const [report, setReport] = useState<IntegrityReport | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    setLoading(true);
    setError("");
    try {
      const response = await fetch("/api/v1/admin/registry/integrity", {
        credentials: "include",
        cache: "no-store",
        headers: { Accept: "application/json" },
      });
      if (!response.ok) {
        if (response.status === 401 || response.status === 403)
          throw new Error("لا تملك صلاحية الوصول إلى تقرير سلامة السجل الوطني.");
        throw new Error("تعذر تحميل تقرير سلامة السجل (HTTP " + response.status + ").");
      }
      const payload = await response.json() as IntegrityReport;
      if (!Array.isArray(payload.checks) || typeof payload.totalFindings !== "number")
        throw new Error("استجابة تقرير سلامة السجل غير مكتملة.");
      setReport(payload);
    } catch (caught) {
      setReport(null);
      setError(caught instanceof Error ? caught.message : "تعذر تحميل تقرير سلامة السجل الوطني.");
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    const timer = window.setTimeout(() => { void load(); }, 0);
    return () => window.clearTimeout(timer);
  }, [load]);

  function dateLabel(value: string) {
    const date = new Date(value);
    return Number.isNaN(date.getTime()) ? value
      : new Intl.DateTimeFormat("ar", { dateStyle: "medium", timeStyle: "short" }).format(date);
  }

  const findings = report?.checks.filter((check) => check.count > 0) ?? [];

  return (
    <main className={styles.shell} dir="rtl">
      <header className={styles.header}>
        <div>
          <a href="/national-admin" className={styles.back}>العودة إلى مركز الإدارة الوطنية</a>
          <p className={styles.eyebrow}>NEG-021 · جودة السجل والحوكمة</p>
          <h1>سلامة السجل الوطني</h1>
          <p className={styles.intro}>تقرير تشخيصي للاتساق المرجعي في المؤسسات التعليمية والجهات الوزارية والتسلسل الإداري. التقرير للقراءة فقط ولا ينفذ أي إصلاح تلقائي.</p>
        </div>
        <button className={styles.secondary} type="button" onClick={() => void load()} disabled={loading}>تحديث التقرير</button>
      </header>

      {error && <p className={styles.error} role="alert">{error}</p>}
      {loading ? <p className={styles.empty} role="status">جارٍ فحص اتساق السجل الوطني...</p>
        : report && (
          <>
            <section className={styles.summary} aria-label="ملخص التقرير">
              <div><span>إجمالي الملاحظات</span><strong>{report.totalFindings.toLocaleString("ar")}</strong></div>
              <div><span>أنواع الفحوصات</span><strong>{report.checks.length.toLocaleString("ar")}</strong></div>
              <div><span>فحوصات بها ملاحظات</span><strong>{findings.length.toLocaleString("ar")}</strong></div>
              <p>آخر فحص: {dateLabel(report.generatedAt)}</p>
            </section>
            {report.totalFindings === 0
              ? <section className={styles.clean}><strong>لم تُسجل ملاحظات في الفحوصات الحالية.</strong><p>هذه النتيجة تعكس قواعد الفحص المدرجة فقط، ولا تمثل شهادة امتثال شاملة.</p></section>
              : <section className={styles.results} aria-labelledby="findings-title">
                <div className={styles.sectionHeading}><h2 id="findings-title">الملاحظات التي تتطلب مراجعة</h2><span>{findings.length.toLocaleString("ar")} نوع</span></div>
                <ul className={styles.list}>{findings.map((check) => <li key={check.key}>
                  <div><strong>{labels[check.key] || check.key}</strong><small dir="ltr">{check.key}</small></div>
                  <b>{check.count.toLocaleString("ar")}</b>
                </li>)}</ul>
              </section>}
            <section className={styles.allChecks} aria-labelledby="checks-title">
              <h2 id="checks-title">نطاق الفحوصات</h2>
              <ul>{report.checks.map((check) => <li key={check.key}><span>{labels[check.key] || check.key}</span><b>{check.count.toLocaleString("ar")}</b></li>)}</ul>
            </section>
          </>
        )}
      <aside className={styles.notice}><strong>حدود التقرير</strong><p>يعرض هذا التقرير أعداداً إجمالية فقط ولا يكشف أسماء المؤسسات أو معرّفاتها أو بيانات المتعلمين والموظفين أو بيانات التشغيل المؤسسي. لا تعدّل النتائج السجلات؛ استخدم مساحات إدارة السجل وسجل التدقيق للتحقق والمعالجة وفق الصلاحيات والإجراءات المعتمدة.</p></aside>
      <footer className={styles.footer}>بوابة التعليم الوطنية · فحص مرجعي للقراءة فقط</footer>
    </main>
  );
}
