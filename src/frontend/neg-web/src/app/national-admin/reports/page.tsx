"use client";

import { useState } from "react";
import styles from "../page.module.css";

type NationalReport = {
  generatedAt: string;
  period: { from: string; to: string };
  registry: {
    ministries: { total: number; active: number };
    administrativeUnits: { total: number; active: number };
    educationalInstitutions: { total: number; active: number };
  };
  changes: {
    total: number;
    byRecordType: Array<{ recordType: string; count: number }>;
    byDay: Array<{ date: string; count: number }>;
  };
};

export default function NationalReportsPage() {
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [report, setReport] = useState<NationalReport | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  async function loadReport() {
    setBusy(true);
    setError("");
    const query = new URLSearchParams();
    if (from) query.set("from", from);
    if (to) query.set("to", to);
    try {
      const response = await fetch(`/api/v1/reports/national/registry${query.size ? `?${query}` : ""}`, {
        credentials: "include", headers: { Accept: "application/json" }, cache: "no-store",
      });
      if (response.status === 401 || response.status === 403) throw new Error("تتطلب التقارير صلاحية مسؤول وطني وجلسة موثقة بعاملين.");
      if (response.status === 400) throw new Error("الفترة غير صالحة. الحد الأقصى للتقرير 90 يوماً.");
      if (!response.ok) throw new Error(`تعذر إنشاء التقرير (HTTP ${response.status}).`);
      setReport(await response.json() as NationalReport);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "تعذر إنشاء التقرير.");
    } finally {
      setBusy(false);
    }
  }

  const number = (value: number) => value.toLocaleString("ar");
  const date = (value: string) => new Intl.DateTimeFormat("ar", { dateStyle: "medium" }).format(new Date(value));

  return (
    <main className={styles.shell} dir="rtl">
      <aside className={styles.sidebar} aria-label="التنقل الرئيسي">
        <a className={styles.brand} href="/national-admin"><span className={styles.brandMark}>ن</span><span><strong>بوابة التعليم الوطنية</strong><small>الإدارة الوطنية</small></span></a>
        <nav className={styles.navigation}>
          <p className={styles.navHeading}>مساحة العمل</p>
          <a className={styles.navLink} href="/national-admin">نظرة عامة</a>
          <a className={styles.navLink} href="/national-admin/hierarchy">التسلسل الإداري</a>
          <a className={styles.navLink} href="/national-admin/ministries">الجهات الوزارية</a>
          <a className={styles.navLinkActive} href="/national-admin/reports" aria-current="page">التقارير والمؤشرات</a>
          <a className={styles.navLink} href="/national-admin/audit">سجل التدقيق</a>
        </nav>
        <div className={styles.sidebarFooter}><span className={styles.environmentDot} />تقارير مجمعة فقط</div>
      </aside>
      <section className={styles.content}>
        <header className={styles.topbar}><div><p className={styles.breadcrumb}>الإدارة الوطنية / التقارير</p><h1>التقارير والمؤشرات الوطنية</h1></div><span className={styles.phase}>NEG-025</span></header>
        <section className={styles.welcome}>
          <div><p className={styles.eyebrow}>حوكمة البيانات</p><h2>مؤشرات السجل الوطني</h2><p>تعرض التقارير أعداداً ومجاميع واتجاهات تشغيلية فقط، دون أسماء المستخدمين أو معرفات السجلات أو تفاصيل أسباب التدقيق.</p></div>
          <div className={styles.welcomeSeal}>تقارير<br />مؤمنة</div>
        </section>
        <section className={styles.section}>
          <div className={styles.sectionHeading}><div><p className={styles.eyebrow}>الفترة الزمنية</p><h2>إنشاء تقرير</h2></div></div>
          <div className={styles.moduleCard}>
            <div className={`${styles.grid} ${styles.reportFilters}`}>
              <label>من تاريخ<input type="date" value={from} onChange={event => setFrom(event.target.value)} /></label>
              <label>إلى تاريخ<input type="date" value={to} onChange={event => setTo(event.target.value)} /></label>
            </div>
            <button className={styles.reportButton} type="button" onClick={() => void loadReport()} disabled={busy}>{busy ? "جارٍ إنشاء التقرير…" : "إنشاء التقرير"}</button>
            {error && <p className={styles.reportError} role="alert">{error}</p>}
          </div>
        </section>
        {report && <>
          <section className={styles.section} aria-live="polite">
            <div className={styles.sectionHeading}><div><p className={styles.eyebrow}>ملخص السجل</p><h2>المؤشرات الأساسية</h2></div><span className={styles.sectionCount}>{date(report.period.from)} – {date(report.period.to)}</span></div>
            <div className={styles.metrics}>
              <article className={styles.metric}><span>الجهات الوزارية</span><strong>{number(report.registry.ministries.total)}</strong><small>{number(report.registry.ministries.active)} نشطة</small></article>
              <article className={styles.metric}><span>الوحدات الإدارية</span><strong>{number(report.registry.administrativeUnits.total)}</strong><small>{number(report.registry.administrativeUnits.active)} نشطة</small></article>
              <article className={styles.metric}><span>المؤسسات التعليمية</span><strong>{number(report.registry.educationalInstitutions.total)}</strong><small>{number(report.registry.educationalInstitutions.active)} نشطة</small></article>
              <article className={styles.metric}><span>تغييرات السجل</span><strong>{number(report.changes.total)}</strong><small>خلال الفترة المحددة</small></article>
            </div>
          </section>
          <section className={styles.section}><div className={styles.sectionHeading}><h2>التغييرات حسب نوع السجل</h2></div>
            <div className={styles.tableWrap}><table><thead><tr><th>نوع السجل</th><th>عدد التغييرات</th></tr></thead><tbody>
              {report.changes.byRecordType.map(item => <tr key={item.recordType}><td>{item.recordType}</td><td>{number(item.count)}</td></tr>)}
            </tbody></table></div>
          </section>
          <section className={styles.section}><div className={styles.sectionHeading}><h2>الاتجاه اليومي</h2></div>
            <div className={styles.tableWrap}><table><thead><tr><th>اليوم</th><th>التغييرات</th></tr></thead><tbody>
              {report.changes.byDay.map(item => <tr key={item.date}><td>{date(item.date)}</td><td>{number(item.count)}</td></tr>)}
            </tbody></table></div>
          </section>
          <p className={styles.eyebrow}>آخر إنشاء: {new Intl.DateTimeFormat("ar", { dateStyle: "medium", timeStyle: "short" }).format(new Date(report.generatedAt))}</p>
        </>}
      </section>
    </main>
  );
}
