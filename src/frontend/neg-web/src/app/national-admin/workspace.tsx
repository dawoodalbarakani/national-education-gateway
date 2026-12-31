"use client";

import { useCallback, useEffect, useState } from "react";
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
  status: string | number;
  validFrom: string;
  validTo?: string | null;
  updatedAt: string;
  version: string;
};

type AuditEvent = {
  id: string;
  action: string;
  actorUserId: string;
  previousStatus?: string | number | null;
  newStatus?: string | number | null;
  reasonCode?: string | null;
  reason?: string | null;
  correlationId?: string | null;
  occurredAt: string;
};

type SearchResponse = {
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  items: Institution[];
};

type DashboardSummary = {
  countryProfileConfigured: boolean;
  ministries: { total: number; active: number };
  administrativeUnits: { total: number; active: number };
  educationalInstitutions: { total: number; active: number };
  recentRegistryChanges: number;
};

const statusNames: Record<number, string> = {
  1: "Active", 2: "Suspended", 3: "Archived", 4: "Draft",
  5: "PendingApproval", 6: "Approved", 7: "Merged", 8: "Closed",
};
const statusLabels: Record<string, string> = {
  Draft: "مسودة", Active: "نشطة", Suspended: "موقوفة", Archived: "مؤرشفة",
  PendingApproval: "بانتظار الاعتماد", Approved: "معتمدة",
  Merged: "مدمجة", Closed: "مغلقة",
};
function statusName(value: string | number) {
  return typeof value === "number" ? statusNames[value] ?? String(value) : value;
}
function statusLabel(value: string | number) {
  const name = statusName(value);
  return statusLabels[name] ?? name;
}

const actionLabels: Record<string, string> = {
  created: "إنشاء",
  updated: "تحديث",
  activated: "تفعيل",
  suspended: "إيقاف",
  retired: "إنهاء",
  submitted: "إرسال للاعتماد",
  approved: "اعتماد",
  merged: "دمج",
  closed: "إغلاق",
};

async function api<T>(url: string): Promise<T> {
  const response = await fetch(url, {
    credentials: "include",
    headers: { Accept: "application/json" },
    cache: "no-store",
  });
  if (!response.ok) {
    if (response.status === 401 || response.status === 403) {
      throw new Error("لا تملك جلسة أو صلاحية الإدارة الوطنية للوصول إلى هذه البيانات.");
    }
    if (response.status === 404) throw new Error("السجل المطلوب غير موجود.");
    throw new Error(`تعذر إكمال الطلب (HTTP ${response.status}).`);
  }
  return response.json() as Promise<T>;
}

async function apiPost<T>(url: string, body: unknown): Promise<T> {
  const response = await fetch(url, {
    method: "POST",
    credentials: "include",
    cache: "no-store",
    headers: { Accept: "application/json", "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  if (!response.ok) {
    if (response.status === 401 || response.status === 403) throw new Error("لا تملك صلاحية تنفيذ إجراء الحوكمة هذا.");
    const payload = await response.json().catch(() => null) as { error?: string } | null;
    const messages: Record<string, string> = {
      invalid_lifecycle_request: "بيانات الإجراء غير مكتملة أو غير صالحة.",
      invalid_state_transition: "الإجراء غير مسموح به في الحالة الحالية.",
      merge_target_required: "اختر مؤسسة مستهدفة للدمج.",
      merge_target_must_be_active: "يجب أن تكون المؤسسة المستهدفة نشطة وسارية.",
      organization_record_changed: "تغير السجل بالتزامن. أعد تحميله قبل المحاولة.",
      organization_lifecycle_conflict: "تعارض تنفيذ الإجراء مع قيود السجل.",
    };
    throw new Error((payload?.error && messages[payload.error]) || `تعذر تنفيذ الإجراء (HTTP ${response.status}).`);
  }
  return response.json() as Promise<T>;
}

function dateLabel(value?: string | null) {
  if (!value) return "—";
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : new Intl.DateTimeFormat("ar", { dateStyle: "medium" }).format(date);
}

export default function NationalAdminWorkspace() {
  const [query, setQuery] = useState("");
  const [status, setStatus] = useState("");
  const [page, setPage] = useState(1);
  const [results, setResults] = useState<SearchResponse | null>(null);
  const [summary, setSummary] = useState<DashboardSummary | null>(null);
  const [selected, setSelected] = useState<Institution | null>(null);
  const [audit, setAudit] = useState<AuditEvent[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [detailError, setDetailError] = useState("");
  const [lifecycleAction, setLifecycleAction] = useState("");
  const [lifecycleReason, setLifecycleReason] = useState("");
  const [mergeTargetId, setMergeTargetId] = useState("");
  const [lifecycleBusy, setLifecycleBusy] = useState(false);

  const loadSummary = useCallback(async () => {
    try {
      setSummary(await api<DashboardSummary>("/api/v1/admin/dashboard/summary"));
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "تعذر تحميل المؤشرات الوطنية.");
    }
  }, []);

  const search = useCallback(async (nextPage: number, searchQuery: string, searchStatus: string) => {
    setBusy(true);
    setError("");
    const params = new URLSearchParams({ page: String(nextPage), pageSize: "25" });
    if (searchQuery.trim()) params.set("query", searchQuery.trim());
    if (searchStatus) params.set("status", searchStatus);
    try {
      const data = await api<SearchResponse>(`/api/v1/admin/institutions/search?${params.toString()}`);
      setResults(data);
      setPage(nextPage);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "تعذر البحث في السجل الوطني.");
      setResults(null);
    } finally {
      setBusy(false);
    }
  }, []);

  const availableActions = selected ? (() => {
    const current = statusName(selected.status);
    if (current === "Draft") return [{ value: "submit", label: "إرسال للاعتماد" }, { value: "close", label: "إغلاق السجل" }];
    if (current === "PendingApproval") return [{ value: "approve", label: "اعتماد المؤسسة" }, { value: "close", label: "إغلاق السجل" }];
    if (current === "Approved") return [{ value: "activate", label: "تفعيل المؤسسة" }, { value: "close", label: "إغلاق السجل" }];
    if (current === "Active") return [{ value: "suspend", label: "إيقاف مؤقت" }, { value: "merge", label: "دمج في مؤسسة أخرى" }, { value: "close", label: "إغلاق السجل" }];
    if (current === "Suspended") return [{ value: "activate", label: "إعادة التفعيل" }, { value: "merge", label: "دمج في مؤسسة أخرى" }, { value: "close", label: "إغلاق السجل" }];
    return [];
  })() : [];

  const openInstitution = useCallback(async (institution: Institution) => {
    setSelected(institution);
    setLifecycleAction("");
    setLifecycleReason("");
    setMergeTargetId("");
    setAudit([]);
    setDetailError("");
    try {
      const [detail, history] = await Promise.all([
        api<Institution>(`/api/v1/registry/institutions/${institution.id}`),
        api<{ items: AuditEvent[] }>(`/api/v1/admin/institutions/${institution.id}/audit?limit=50`),
      ]);
      setSelected(detail);
      setAudit(history.items);
    } catch (caught) {
      setDetailError(caught instanceof Error ? caught.message : "تعذر تحميل تفاصيل المؤسسة وسجل التدقيق.");
    }
  }, []);

  async function executeLifecycle(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!selected || !lifecycleAction || !lifecycleReason.trim()) return;
    if (lifecycleAction === "merge" && !mergeTargetId) {
      setDetailError("اختر المؤسسة المستهدفة قبل تنفيذ الدمج.");
      return;
    }
    setLifecycleBusy(true);
    setDetailError("");
    try {
      const updated = await apiPost<Institution>(
        `/api/v1/registry/lifecycle/institutions/${selected.id}`,
        { action: lifecycleAction, reason: lifecycleReason.trim(), targetId: lifecycleAction === "merge" ? mergeTargetId : null },
      );
      setSelected(updated);
      setLifecycleAction("");
      setLifecycleReason("");
      setMergeTargetId("");
      await openInstitution(updated);
      await search(page, query, status);
      await loadSummary();
    } catch (caught) {
      setDetailError(caught instanceof Error ? caught.message : "تعذر تنفيذ إجراء دورة الحياة.");
    } finally {
      setLifecycleBusy(false);
    }
  }

  useEffect(() => {
    const timer = window.setTimeout(() => {
      void loadSummary();
      void search(1, "", "");
    }, 0);
    return () => window.clearTimeout(timer);
  }, [loadSummary, search]);

  return (
    <main className={styles.shell} aria-labelledby="admin-title">
      <aside className={styles.sidebar} aria-label="التنقل الرئيسي">
        <a className={styles.brand} href="#overview">
          <span className={styles.brandMark} aria-hidden="true">ن</span>
          <span><strong>بوابة التعليم الوطنية</strong><small>الإدارة الوطنية</small></span>
        </a>
        <nav className={styles.navigation}>
          <p className={styles.navHeading}>مساحة العمل</p>
          <a className={styles.navLinkActive} href="#overview" aria-current="page"><span className={styles.navNumber}>01</span>نظرة عامة</a>
          <a className={styles.navLink} href="#institutions"><span className={styles.navNumber}>02</span>المؤسسات التعليمية</a>
          <a className={styles.navLink} href="/national-admin/hierarchy"><span className={styles.navNumber}>03</span>التسلسل الإداري</a>
          <a className={styles.navLink} href="/national-admin/ministries"><span className={styles.navNumber}>04</span>الجهات الوزارية</a>
          <a className={styles.navLink} href="/national-admin/country"><span className={styles.navNumber}>05</span>ملف الدولة</a>
          <a className={styles.navLink} href="/national-admin/reports"><span className={styles.navNumber}>06</span>التقارير والمؤشرات</a>
          <a className={styles.navLink} href="/national-admin/audit"><span className={styles.navNumber}>07</span>سجل التدقيق الوطني</a>
          <a className={styles.navLink} href="/national-admin/integrity"><span className={styles.navNumber}>08</span>سلامة السجل الوطني</a>
        </nav>
        <div className={styles.sidebarFooter}><span className={styles.environmentDot} aria-hidden="true" />بيئة وطنية مستقلة</div>
      </aside>

      <section className={styles.content} id="overview">
        <header className={styles.topbar}>
          <div><p className={styles.breadcrumb}>بوابة التعليم الوطنية / الإدارة</p><h1 id="admin-title">مركز الإدارة الوطنية</h1></div>
          <span className={styles.phase}>NEG-021 · السجل الوطني</span>
        </header>

        <section className={styles.welcome} aria-labelledby="welcome-title">
          <div>
            <p className={styles.eyebrow}>مساحة الإشراف الوطني</p>
            <h2 id="welcome-title">إدارة السجل الوطني للمؤسسات التعليمية</h2>
            <p>مؤشرات مجمعة وسجل مؤسسي قابل للبحث، مع إظهار سجل التدقيق لكل مؤسسة دون الوصول إلى بياناتها التشغيلية أو بيانات المتعلمين.</p>
          </div>
          <div className={styles.welcomeSeal} aria-hidden="true">تعليم<br />وطن</div>
        </section>

        <section className={styles.section} aria-labelledby="summary-title">
          <div className={styles.sectionHeading}><div><p className={styles.eyebrow}>مؤشرات السجل</p><h2 id="summary-title">ملخص المنظومة الوطنية</h2></div><button className={styles.secondaryButton} type="button" onClick={() => void loadSummary()}>تحديث المؤشرات</button></div>
          {summary ? (
            <div className={styles.metrics}>
              <article className={styles.metric}><span>المؤسسات التعليمية</span><strong>{summary.educationalInstitutions.total.toLocaleString("ar")}</strong><small>نشطة: {summary.educationalInstitutions.active.toLocaleString("ar")}</small></article>
              <article className={styles.metric}><span>الجهات الوزارية</span><strong>{summary.ministries.total.toLocaleString("ar")}</strong><small>نشطة: {summary.ministries.active.toLocaleString("ar")}</small></article>
              <article className={styles.metric}><span>الوحدات الإدارية</span><strong>{summary.administrativeUnits.total.toLocaleString("ar")}</strong><small>نشطة: {summary.administrativeUnits.active.toLocaleString("ar")}</small></article>
              <article className={styles.metric}><span>تغييرات آخر ٧ أيام</span><strong>{summary.recentRegistryChanges.toLocaleString("ar")}</strong><small>{summary.countryProfileConfigured ? "ملف الدولة مهيأ" : "ملف الدولة غير مهيأ"}</small></article>
            </div>
          ) : <p className={styles.muted}>جارٍ تحميل المؤشرات أو لا تتوفر صلاحية الوصول إليها.</p>}
        </section>

        <section className={styles.section} id="institutions" aria-labelledby="institutions-title">
          <div className={styles.sectionHeading}><div><p className={styles.eyebrow}>السجل المرجعي</p><h2 id="institutions-title">المؤسسات التعليمية</h2></div><span className={styles.sectionCount}>{results ? `${results.totalCount.toLocaleString("ar")} سجل` : "—"}</span></div>
          <form className={styles.searchForm} onSubmit={(event) => { event.preventDefault(); void search(1, query, status); }}>
            <label className={styles.searchField}><span>بحث بالاسم أو الرمز أو المالك</span><input value={query} onChange={(event) => setQuery(event.target.value)} maxLength={120} placeholder="اكتب اسم المؤسسة أو رمزها..." /></label>
            <label className={styles.filterField}><span>الحالة</span><select value={status} onChange={(event) => setStatus(event.target.value)}><option value="">كل الحالات</option><option value="Draft">مسودة</option><option value="Active">نشطة</option><option value="Suspended">موقوفة</option><option value="Archived">مؤرشفة</option></select></label>
            <button className={styles.primaryButton} type="submit" disabled={busy}>{busy ? "جارٍ البحث..." : "بحث"}</button>
          </form>

          {error && <p className={styles.error} role="alert">{error}</p>}
          {busy && <p className={styles.muted} role="status">جارٍ تحميل نتائج السجل...</p>}
          {!busy && results && results.items.length === 0 && <p className={styles.empty}>لا توجد مؤسسات مطابقة لمعايير البحث.</p>}
          {results && results.items.length > 0 && (
            <>
              <div className={styles.tableWrap}>
                <table className={styles.registryTable}>
                  <thead><tr><th>رمز المؤسسة</th><th>الاسم الرسمي</th><th>المالك</th><th>الحالة</th><th>آخر تحديث</th><th>التفاصيل</th></tr></thead>
                  <tbody>{results.items.map((item) => <tr key={item.id}>
                    <td dir="ltr">{item.code}</td><td>{item.displayName || item.officialName}</td><td>{item.ownerName}</td>
                    <td><span className={styles.statusTag}>{statusLabel(item.status)}</span></td><td>{dateLabel(item.updatedAt)}</td>
                    <td><button className={styles.textButton} type="button" onClick={() => void openInstitution(item)}>عرض السجل</button></td>
                  </tr>)}</tbody>
                </table>
              </div>
              <div className={styles.pagination}><span>الصفحة {page.toLocaleString("ar")} من {Math.max(results.totalPages, 1).toLocaleString("ar")}</span><div><button className={styles.secondaryButton} type="button" disabled={page <= 1 || busy} onClick={() => void search(page - 1, query, status)}>السابق</button><button className={styles.secondaryButton} type="button" disabled={page >= results.totalPages || busy} onClick={() => void search(page + 1, query, status)}>التالي</button></div></div>
            </>
          )}
        </section>

        {selected && (
          <section className={styles.detailPanel} aria-labelledby="detail-title">
            <div className={styles.sectionHeading}><div><p className={styles.eyebrow}>ملف المؤسسة</p><h2 id="detail-title">{selected.displayName || selected.officialName}</h2></div><button className={styles.secondaryButton} type="button" onClick={() => setSelected(null)}>إغلاق التفاصيل</button></div>
            {detailError && <p className={styles.error} role="alert">{detailError}</p>}
            <dl className={styles.detailGrid}>
              <div><dt>الرمز الوطني</dt><dd dir="ltr">{selected.code}</dd></div>
              <div><dt>الاسم الرسمي</dt><dd>{selected.officialName}</dd></div>
              <div><dt>الجهة الوزارية</dt><dd dir="ltr">{selected.ministryAuthorityId}</dd></div>
              <div><dt>الوحدة الإدارية</dt><dd dir="ltr">{selected.administrativeUnitId || "—"}</dd></div>
              <div><dt>نوع الملكية</dt><dd>{selected.ownershipType}</dd></div>
              <div><dt>تاريخ السريان</dt><dd>{dateLabel(selected.validFrom)}</dd></div>
              <div><dt>الحالة</dt><dd>{statusLabel(selected.status)}</dd></div>
              <div><dt>تاريخ آخر تحديث</dt><dd>{dateLabel(selected.updatedAt)}</dd></div>
            </dl>
            {availableActions.length > 0 && (
              <section className={styles.lifecyclePanel} aria-labelledby="lifecycle-title">
                <div className={styles.auditHeading}><h3 id="lifecycle-title">إجراءات الحوكمة ودورة الحياة</h3><span>كل إجراء يسجل في سجل التدقيق</span></div>
                <form className={styles.lifecycleForm} onSubmit={executeLifecycle}>
                  <label>الإجراء المتاح
                    <select required value={lifecycleAction} onChange={(event) => { setLifecycleAction(event.target.value); setMergeTargetId(""); }}>
                      <option value="">اختر الإجراء</option>
                      {availableActions.map((action) => <option key={action.value} value={action.value}>{action.label}</option>)}
                    </select>
                  </label>
                  {lifecycleAction === "merge" && (
                    <label>المؤسسة المستهدفة (يجب أن تكون نشطة)
                      <select required value={mergeTargetId} onChange={(event) => setMergeTargetId(event.target.value)}>
                        <option value="">اختر المؤسسة المستهدفة</option>
                        {(results?.items ?? []).filter((item) => item.id !== selected.id && statusName(item.status) === "Active").map((item) => (
                          <option key={item.id} value={item.id}>{item.displayName || item.officialName} · {item.code}</option>
                        ))}
                      </select>
                    </label>
                  )}
                  <label className={styles.lifecycleReason}>سبب الإجراء (إلزامي، حتى 256 حرفاً)
                    <textarea required minLength={3} maxLength={256} value={lifecycleReason} onChange={(event) => setLifecycleReason(event.target.value)} placeholder="وثّق المبرر النظامي والإداري للإجراء..." />
                  </label>
                  <p className={styles.lifecycleHint}>تُتحقق صلاحية الانتقال والحالة الفعلية للمؤسسة المستهدفة على الخادم. لا تمنح الواجهة صلاحيات إضافية.</p>
                  <button className={styles.primaryButton} type="submit" disabled={lifecycleBusy || !lifecycleAction || !lifecycleReason.trim() || (lifecycleAction === "merge" && !mergeTargetId)}>
                    {lifecycleBusy ? "جارٍ تنفيذ الإجراء..." : "تنفيذ الإجراء وتحديث سجل التدقيق"}
                  </button>
                </form>
              </section>
            )}
            {availableActions.length === 0 && <p className={styles.muted}>لا توجد إجراءات انتقال متاحة لهذه الحالة. السجل في حالة نهائية أو غير قابلة للتغيير.</p>}
            <div className={styles.auditHeading}><h3>سجل التدقيق</h3><span>{audit.length.toLocaleString("ar")} حدث</span></div>
            {audit.length === 0 ? <p className={styles.muted}>لا توجد أحداث تدقيق متاحة لهذا السجل.</p> : <ol className={styles.auditList}>{audit.map((event) => <li key={event.id}><div><strong>{actionLabels[event.action] ?? event.action}</strong><time>{dateLabel(event.occurredAt)}</time></div><p>{event.previousStatus != null || event.newStatus != null ? `${event.previousStatus == null ? "—" : statusLabel(event.previousStatus)} ← ${event.newStatus == null ? "—" : statusLabel(event.newStatus)}` : event.reasonCode ?? "تغيير في بيانات السجل"}</p>{event.reason && <small>السبب: {event.reason}</small>}<small>معرّف المنفذ: <bdi>{event.actorUserId}</bdi></small>{event.correlationId && <small>معرّف التتبع: <bdi>{event.correlationId}</bdi></small>}</li>)}</ol>}
          </section>
        )}

        <footer className={styles.footer}><span>بوابة التعليم الوطنية</span><span>الاستقلال المؤسسي · الحوكمة · التكامل الآمن</span></footer>
      </section>
    </main>
  );
}
