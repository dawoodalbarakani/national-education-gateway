"use client";

import { FormEvent, useCallback, useEffect, useState } from "react";
import styles from "./page.module.css";

type Institution = {
  id: string;
  code: string;
  officialName: string;
  displayName: string;
  institutionTypeId: string;
  ministryAuthorityId: string;
  administrativeUnitId?: string | null;
  ownershipType: string;
  ownerName: string;
  status: string;
  validFrom: string;
  validTo?: string | null;
  updatedAt: string;
  version: string;
};

type AuditEvent = {
  id: string;
  action: string;
  actorUserId: string;
  previousStatus?: string | null;
  newStatus?: string | null;
  reasonCode?: string | null;
  reason?: string | null;
  correlationId?: string | null;
  occurredAt: string;
};

type SearchResult = {
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  items: Institution[];
};

type Dashboard = {
  generatedAt: string;
  countryProfileConfigured: boolean;
  ministries: { total: number; active: number };
  administrativeUnits: { total: number; active: number };
  educationalInstitutions: { total: number; active: number };
  recentRegistryChanges: number;
};

async function api<T>(path: string): Promise<T> {
  const response = await fetch(path, {
    method: "GET",
    credentials: "include",
    headers: { Accept: "application/json" },
    cache: "no-store",
  });
  if (!response.ok) {
    if (response.status === 401) throw new Error("يلزم تسجيل الدخول بحساب مخوّل للوصول إلى الإدارة الوطنية.");
    if (response.status === 403) throw new Error("لا تملك صلاحية الإدارة الوطنية أو أن إعداد المصادقة متعددة العوامل غير مكتمل.");
    if (response.status === 404) throw new Error("الخدمة المطلوبة غير متاحة على الخادم الحالي.");
    throw new Error(`تعذر إكمال الطلب (HTTP ${response.status}). حاول مجدداً.`);
  }
  return response.json() as Promise<T>;
}

function formatDate(value?: string | null) {
  if (!value) return "—";
  const date = new Date(value);
  return Number.isNaN(date.getTime())
    ? "—"
    : new Intl.DateTimeFormat("ar", { dateStyle: "medium", timeStyle: "short" }).format(date);
}

function statusLabel(status: string) {
  const labels: Record<string, string> = {
    Draft: "مسودة",
    Active: "نشطة",
    Suspended: "موقوفة",
    Archived: "مؤرشفة",
    Retired: "منتهية",
  };
  return labels[status] ?? status;
}

export default function NationalAdminWorkspace() {
  const [dashboard, setDashboard] = useState<Dashboard | null>(null);
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState("");
  const [result, setResult] = useState<SearchResult | null>(null);
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<Institution | null>(null);
  const [detail, setDetail] = useState<Institution | null>(null);
  const [audit, setAudit] = useState<AuditEvent[]>([]);
  const [loading, setLoading] = useState(true);
  const [detailLoading, setDetailLoading] = useState(false);
  const [error, setError] = useState("");
  const [detailError, setDetailError] = useState("");

  const loadDashboard = useCallback(async () => {
    try {
      const data = await api<Dashboard>("/api/v1/admin/dashboard/summary");
      setDashboard(data);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "تعذر تحميل ملخص الإدارة.");
    }
  }, []);

  const loadInstitutions = useCallback(async (nextPage: number, term: string, nextStatus: string) => {
    setLoading(true);
    setError("");
    const params = new URLSearchParams({ page: String(nextPage), pageSize: "25" });
    if (term.trim()) params.set("query", term.trim());
    if (nextStatus) params.set("status", nextStatus);
    try {
      const data = await api<SearchResult>(`/api/v1/admin/institutions/search?${params.toString()}`);
      setResult(data);
      setPage(data.page);
    } catch (cause) {
      setResult(null);
      setError(cause instanceof Error ? cause.message : "تعذر تحميل سجل المؤسسات.");
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadDashboard();
    void loadInstitutions(1, "", "");
  }, [loadDashboard, loadInstitutions]);

  const openInstitution = async (institution: Institution) => {
    setSelected(institution);
    setDetail(null);
    setAudit([]);
    setDetailError("");
    setDetailLoading(true);
    try {
      const [record, history] = await Promise.all([
        api<Institution>(`/api/v1/registry/institutions/${institution.id}`),
        api<{ items: AuditEvent[] }>(`/api/v1/admin/institutions/${institution.id}/audit?limit=50`),
      ]);
      setDetail(record);
      setAudit(history.items ?? []);
    } catch (cause) {
      setDetailError(cause instanceof Error ? cause.message : "تعذر تحميل تفاصيل المؤسسة وسجل التدقيق.");
    } finally {
      setDetailLoading(false);
    }
  };

  const submitSearch = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setSelected(null);
    void loadInstitutions(1, search, status);
  };

  const changePage = (nextPage: number) => {
    setSelected(null);
    void loadInstitutions(nextPage, search, status);
  };

  return (
    <main className={styles.shell} aria-labelledby="admin-title">
      <aside className={styles.sidebar} aria-label="التنقل الرئيسي">
        <a className={styles.brand} href="#overview">
          <span className={styles.brandMark} aria-hidden="true">ن</span>
          <span><strong>بوابة التعليم الوطنية</strong><small>الإدارة الوطنية</small></span>
        </a>
        <nav className={styles.navigation} aria-label="مساحات العمل">
          <p className={styles.navHeading}>مساحة العمل</p>
          <a className={styles.navLinkActive} href="#overview"><span className={styles.navNumber}>01</span>نظرة عامة</a>
          <a className={styles.navLink} href="#institutions"><span className={styles.navNumber}>02</span>المؤسسات التعليمية</a>
        </nav>
        <div className={styles.sidebarFooter}>
          <span className={styles.environmentDot} aria-hidden="true" />
          <span>بيئة وطنية مستقلة</span>
        </div>
      </aside>

      <section className={styles.content} id="overview">
        <header className={styles.topbar}>
          <div>
            <p className={styles.breadcrumb}>بوابة التعليم الوطنية / الإدارة</p>
            <h1 id="admin-title">مركز الإدارة الوطنية</h1>
          </div>
          <span className={styles.phase}>إدارة السجل الوطني</span>
        </header>

        <section className={styles.welcome} aria-labelledby="welcome-title">
          <div>
            <p className={styles.eyebrow}>مساحة الإشراف الوطني</p>
            <h2 id="welcome-title">مؤشرات المنظومة التعليمية</h2>
            <p>متابعة بيانات السجل الوطني للمؤسسات والجهات والوحدات الإدارية، دون الوصول إلى البيانات التشغيلية الداخلية للمؤسسات.</p>
          </div>
          <div className={styles.welcomeSeal} aria-hidden="true">تعليم<br />وطن</div>
        </section>

        {error && <div className={styles.alert} role="alert">{error}</div>}

        <section className={styles.stats} aria-label="مؤشرات وطنية">
          <article className={styles.statCard}><span>المؤسسات التعليمية</span><strong>{dashboard?.educationalInstitutions.total ?? "—"}</strong><small>{dashboard ? `${dashboard.educationalInstitutions.active} نشطة` : "بانتظار بيانات الخادم"}</small></article>
          <article className={styles.statCard}><span>الجهات الوزارية</span><strong>{dashboard?.ministries.total ?? "—"}</strong><small>{dashboard ? `${dashboard.ministries.active} نشطة` : "بانتظار بيانات الخادم"}</small></article>
          <article className={styles.statCard}><span>الوحدات الإدارية</span><strong>{dashboard?.administrativeUnits.total ?? "—"}</strong><small>{dashboard ? `${dashboard.administrativeUnits.active} نشطة` : "بانتظار بيانات الخادم"}</small></article>
          <article className={styles.statCard}><span>تغييرات السجل خلال 7 أيام</span><strong>{dashboard?.recentRegistryChanges ?? "—"}</strong><small>{dashboard ? `آخر تحديث: ${formatDate(dashboard.generatedAt)}` : "بانتظار بيانات الخادم"}</small></article>
        </section>

        <section className={styles.section} id="institutions" aria-labelledby="institutions-title">
          <div className={styles.sectionHeading}>
            <div><p className={styles.eyebrow}>السجل الوطني</p><h2 id="institutions-title">المؤسسات التعليمية</h2></div>
            <span className={styles.sectionCount}>{result ? `${result.totalCount} مؤسسة` : "بيانات مباشرة"}</span>
          </div>
          <form className={styles.filters} onSubmit={submitSearch}>
            <label className={styles.searchField}>
              <span>بحث بالاسم أو الرمز أو المالك</span>
              <input value={search} onChange={(event) => setSearch(event.target.value)} maxLength={120} placeholder="اكتب اسم المؤسسة أو رمزها..." />
            </label>
            <label className={styles.statusField}>
              <span>حالة المؤسسة</span>
              <select value={status} onChange={(event) => setStatus(event.target.value)}>
                <option value="">كل الحالات</option>
                <option value="Draft">مسودة</option>
                <option value="Active">نشطة</option>
                <option value="Suspended">موقوفة</option>
                <option value="Archived">مؤرشفة</option>
              </select>
            </label>
            <button className={styles.primaryButton} type="submit" disabled={loading}>بحث</button>
            <button className={styles.secondaryButton} type="button" onClick={() => { setSearch(""); setStatus(""); setSelected(null); void loadInstitutions(1, "", ""); }} disabled={loading}>إعادة ضبط</button>
          </form>

          <div className={styles.tableWrap}>
            <table className={styles.table}>
              <thead><tr><th>رمز المؤسسة</th><th>الاسم الرسمي</th><th>المالك</th><th>الحالة</th><th>آخر تحديث</th><th>التفاصيل</th></tr></thead>
              <tbody>
                {loading ? <tr><td colSpan={6} className={styles.empty}>جارٍ تحميل السجل الوطني...</td></tr> :
                  result?.items.length ? result.items.map((item) => (
                    <tr key={item.id} className={selected?.id === item.id ? styles.selectedRow : undefined}>
                      <td><strong>{item.code}</strong></td><td>{item.displayName || item.officialName}</td><td>{item.ownerName}</td>
                      <td><span className={styles.statusPill}>{statusLabel(item.status)}</span></td><td>{formatDate(item.updatedAt)}</td>
                      <td><button className={styles.textButton} type="button" onClick={() => void openInstitution(item)}>عرض السجل</button></td>
                    </tr>
                  )) : <tr><td colSpan={6} className={styles.empty}>{error ? "تعذر جلب النتائج." : "لا توجد مؤسسات مطابقة لمعايير البحث."}</td></tr>}
              </tbody>
            </table>
          </div>

          {result && result.totalPages > 1 && (
            <div className={styles.pagination}>
              <button type="button" className={styles.secondaryButton} onClick={() => changePage(page - 1)} disabled={page <= 1 || loading}>السابق</button>
              <span>صفحة {page} من {result.totalPages}</span>
              <button type="button" className={styles.secondaryButton} onClick={() => changePage(page + 1)} disabled={page >= result.totalPages || loading}>التالي</button>
            </div>
          )}
        </section>

        {selected && (
          <section className={styles.detailPanel} aria-labelledby="detail-title">
            <div className={styles.sectionHeading}>
              <div><p className={styles.eyebrow}>ملف المؤسسة وسجل الحوكمة</p><h2 id="detail-title">تفاصيل المؤسسة</h2></div>
              <button type="button" className={styles.textButton} onClick={() => setSelected(null)}>إغلاق التفاصيل</button>
            </div>
            {detailLoading ? <p className={styles.empty}>جارٍ تحميل التفاصيل وسجل التدقيق...</p> :
              detailError ? <div className={styles.alert} role="alert">{detailError}</div> :
              detail && <>
                <dl className={styles.detailGrid}>
                  <div><dt>الاسم الرسمي</dt><dd>{detail.officialName}</dd></div>
                  <div><dt>الاسم المتداول</dt><dd>{detail.displayName}</dd></div>
                  <div><dt>رمز السجل</dt><dd>{detail.code}</dd></div>
                  <div><dt>المالك</dt><dd>{detail.ownerName}</dd></div>
                  <div><dt>نوع الملكية</dt><dd>{detail.ownershipType}</dd></div>
                  <div><dt>الحالة</dt><dd>{statusLabel(detail.status)}</dd></div>
                  <div><dt>معرّف الجهة الوزارية</dt><dd dir="ltr">{detail.ministryAuthorityId}</dd></div>
                  <div><dt>معرّف الوحدة الإدارية</dt><dd dir="ltr">{detail.administrativeUnitId ?? "—"}</dd></div>
                </dl>
                <h3 className={styles.auditTitle}>سجل التدقيق</h3>
                {audit.length ? <ol className={styles.auditList}>{audit.map((entry) => (
                  <li key={entry.id}>
                    <div><strong>{entry.action}</strong><time>{formatDate(entry.occurredAt)}</time></div>
                    <p>{entry.reason || entry.reasonCode || "لم يسجل سبب لهذا الإجراء."}</p>
                    <small>المنفذ: {entry.actorUserId} · {entry.previousStatus ? statusLabel(entry.previousStatus) : "—"} ← {entry.newStatus ? statusLabel(entry.newStatus) : "—"}</small>
                  </li>
                ))}</ol> : <p className={styles.empty}>لا توجد أحداث تدقيق مسجلة لهذه المؤسسة.</p>}
              </>}
          </section>
        )}

        <footer className={styles.footer}>
          <span>بوابة التعليم الوطنية</span>
          <span>الاستقلال المؤسسي · الحوكمة · التكامل الآمن</span>
        </footer>
      </section>
    </main>
  );
}
