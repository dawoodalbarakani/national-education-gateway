"use client";

import { useCallback, useEffect, useState } from "react";
import styles from "./ministries.module.css";

type MinistryAuditEvent = {
  id: string;
  action: string;
  actorUserId: string;
  previousStatus?: string | number | null;
  newStatus?: string | number | null;
  relatedRecordId?: string | null;
  reasonCode: string;
  reason?: string | null;
  correlationId?: string | null;
  occurredAt: string;
};

type SupervisedInstitution = {
  id: string;
  code: string;
  officialName: string;
  displayName: string;
  status: string | number;
  administrativeUnitId?: string | null;
  validFrom: string;
  validTo?: string | null;
};

type Ministry = {
  id: string;
  code: string;
  name: string;
  status: string | number;
  validFrom: string;
  validTo?: string | null;
  createdAt: string;
  updatedAt: string;
  version: string;
};

const statusNames: Record<number, string> = {
  1: "Active", 2: "Suspended", 3: "Archived", 4: "Draft",
  5: "PendingApproval", 6: "Approved", 7: "Merged", 8: "Closed",
};
const statusLabels: Record<string, string> = {
  Active: "نشطة", Suspended: "موقوفة", Archived: "مؤرشفة", Draft: "مسودة",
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
function dateLabel(value?: string | null) {
  if (!value) return "—";
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : new Intl.DateTimeFormat("ar", { dateStyle: "medium" }).format(date);
}

async function request<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, {
    ...init,
    credentials: "include",
    cache: "no-store",
    headers: { Accept: "application/json", ...(init?.body ? { "Content-Type": "application/json" } : {}), ...init?.headers },
  });
  if (!response.ok) {
    if (response.status === 401 || response.status === 403) {
      throw new Error("لا تملك جلسة أو صلاحية الإدارة الوطنية للوصول إلى سجل الجهات الوزارية.");
    }
    const payload = await response.json().catch(() => null) as { error?: string } | null;
    const messages: Record<string, string> = {
      invalid_ministry_authority: "تحقق من الرمز والاسم وتواريخ السريان.",
      ministry_code_already_exists: "رمز الجهة الوزارية مستخدم مسبقاً.",
      invalid_registry_state_transition: "الإجراء غير مسموح به في الحالة الحالية.",
      transition_reason_required_or_invalid: "سبب الإجراء مطلوب ويجب ألا يتجاوز 256 حرفاً.",
      registry_record_changed: "تغير السجل بالتزامن. حدّث البيانات ثم أعد المحاولة.",
    };
    throw new Error((payload?.error && messages[payload.error]) || `تعذر إكمال الطلب (HTTP ${response.status}).`);
  }
  if (response.status === 204) return undefined as T;
  return response.json() as Promise<T>;
}

export default function MinistryAuthorityWorkspace() {
  const [items, setItems] = useState<Ministry[]>([]);
  const [statusFilter, setStatusFilter] = useState("");
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [form, setForm] = useState({ code: "", name: "", validFrom: "", validTo: "" });
  const [selectedId, setSelectedId] = useState("");
  const [action, setAction] = useState("");
  const [reason, setReason] = useState("");
  const [auditItems, setAuditItems] = useState<MinistryAuditEvent[]>([]);
  const [auditLoading, setAuditLoading] = useState(false);
  const [auditError, setAuditError] = useState("");
  const [institutions, setInstitutions] = useState<SupervisedInstitution[]>([]);
  const [institutionCount, setInstitutionCount] = useState(0);
  const [institutionsLoading, setInstitutionsLoading] = useState(false);
  const [institutionsError, setInstitutionsError] = useState("");

  const load = useCallback(async () => {
    setLoading(true);
    setError("");
    try {
      const query = statusFilter ? `?status=${encodeURIComponent(statusFilter)}` : "";
      setItems(await request<Ministry[]>(`/api/v1/registry/ministries${query}`));
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "تعذر تحميل الجهات الوزارية.");
    } finally {
      setLoading(false);
    }
  }, [statusFilter]);

  useEffect(() => {
    const timer = window.setTimeout(() => { void load(); }, 0);
    return () => window.clearTimeout(timer);
  }, [load]);

  useEffect(() => {
    let active = true;
    const timer = window.setTimeout(() => {
      if (!selectedId) {
        setAuditItems([]);
        setAuditError("");
        setAuditLoading(false);
        return;
      }
      setAuditLoading(true);
      setAuditError("");
      void request<{ items: MinistryAuditEvent[] }>(`/api/v1/admin/ministries/${selectedId}/audit`)
        .then((result) => { if (active) setAuditItems(result.items); })
        .catch((caught) => {
          if (active) setAuditError(caught instanceof Error ? caught.message : "تعذر تحميل سجل التدقيق.");
        })
        .finally(() => { if (active) setAuditLoading(false); });
    }, 0);
    return () => { active = false; window.clearTimeout(timer); };
  }, [selectedId]);

  useEffect(() => {
    let active = true;
    const timer = window.setTimeout(() => {
      if (!selectedId) {
        setInstitutions([]);
        setInstitutionCount(0);
        setInstitutionsError("");
        setInstitutionsLoading(false);
        return;
      }
      setInstitutionsLoading(true);
      setInstitutionsError("");
      const query = new URLSearchParams({ ministryAuthorityId: selectedId, page: "1", pageSize: "25" });
      void request<{ totalCount: number; items: SupervisedInstitution[] }>(`/api/v1/admin/institutions/search?${query.toString()}`)
        .then((result) => {
          if (active) {
            setInstitutions(result.items);
            setInstitutionCount(result.totalCount);
          }
        })
        .catch((caught) => {
          if (active) {
            setInstitutions([]);
            setInstitutionCount(0);
            setInstitutionsError(caught instanceof Error ? caught.message : "تعذر تحميل المؤسسات التابعة.");
          }
        })
        .finally(() => { if (active) setInstitutionsLoading(false); });
    }, 0);
    return () => { active = false; window.clearTimeout(timer); };
  }, [selectedId]);

  const selected = items.find((item) => item.id === selectedId) ?? null;
  const availableActions = selected ? (() => {
    const current = statusName(selected.status);
    if (current === "Draft") return [{ value: "submit", label: "إرسال للاعتماد" }];
    if (current === "PendingApproval") return [{ value: "approve", label: "اعتماد الجهة" }];
    if (current === "Approved") return [{ value: "activate", label: "تفعيل الجهة" }];
    if (current === "Active") return [{ value: "suspend", label: "إيقاف الجهة" }, { value: "archive", label: "أرشفة الجهة" }];
    if (current === "Suspended") return [{ value: "activate", label: "إعادة التفعيل" }, { value: "archive", label: "أرشفة الجهة" }];
    return [];
  })() : [];

  async function createMinistry(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setBusy(true); setError(""); setNotice("");
    try {
      const created = await request<Ministry>("/api/v1/registry/ministries", {
        method: "POST",
        body: JSON.stringify({
          code: form.code.trim().toUpperCase(),
          name: form.name.trim(),
          validFrom: form.validFrom || null,
          validTo: form.validTo || null,
        }),
      });
      setForm({ code: "", name: "", validFrom: "", validTo: "" });
      setSelectedId(created.id);
      setNotice("تم إنشاء الجهة الوزارية كمسودة وتسجيل الحدث في سجل التدقيق.");
      await load();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "تعذر إنشاء الجهة الوزارية.");
    } finally {
      setBusy(false);
    }
  }

  async function transition(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!selected || !action || reason.trim().length < 3) return;
    setBusy(true); setError(""); setNotice("");
    try {
      const lifecycleAction = ["submit", "approve", "activate", "suspend"].includes(action);
      const url = lifecycleAction
        ? `/api/v1/registry/lifecycle/ministries/${selected.id}`
        : `/api/v1/registry/ministries/${selected.id}/${action}`;
      const updated = await request<Ministry>(url, {
        method: "POST",
        body: JSON.stringify(lifecycleAction ? { action, reason: reason.trim() } : { reason: reason.trim() }),
      });
      setSelectedId(updated.id);
      setAction(""); setReason("");
      setNotice("تم تحديث حالة الجهة وتسجيل الإجراء وسببه في سجل التدقيق.");
      await load();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "تعذر تنفيذ إجراء الحوكمة.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <main className={styles.shell} dir="rtl">
      <header className={styles.header}>
        <div>
          <a className={styles.back} href="/national-admin">العودة إلى مركز الإدارة الوطنية</a>
          <p className={styles.eyebrow}>NEG-021 · السجل المرجعي</p>
          <h1>إدارة الجهات الوزارية</h1>
          <p className={styles.intro}>إدارة الجهات الحكومية المشرفة على المؤسسات التعليمية، مع حالات دورة حياة وتواريخ سريان موثقة. تظل صلاحيات الإدارة مفروضة من الخادم.</p>
        </div>
        <button className={styles.secondary} type="button" onClick={() => void load()} disabled={loading || busy}>تحديث السجل</button>
      </header>

      {error && <p className={styles.error} role="alert">{error}</p>}
      {notice && <p className={styles.notice} role="status">{notice}</p>}

      <section className={styles.stats} aria-label="ملخص الجهات الوزارية">
        <article><span>إجمالي الجهات المعروضة</span><strong>{items.length.toLocaleString("ar")}</strong></article>
        <article><span>جهات نشطة</span><strong>{items.filter((item) => statusName(item.status) === "Active").length.toLocaleString("ar")}</strong></article>
        <article><span>جهات موقوفة</span><strong>{items.filter((item) => statusName(item.status) === "Suspended").length.toLocaleString("ar")}</strong></article>
      </section>

      <section className={styles.panel}>
        <div className={styles.panelTitle}>
          <div><p className={styles.eyebrow}>السجل الوطني</p><h2>الجهات الوزارية المسجلة</h2></div>
          <label className={styles.filter}>تصفية الحالة
            <select value={statusFilter} onChange={(event) => setStatusFilter(event.target.value)}>
              <option value="">كل الحالات</option><option value="Draft">مسودة</option><option value="Active">نشطة</option><option value="Suspended">موقوفة</option><option value="Archived">مؤرشفة</option>
            </select>
          </label>
        </div>
        {loading ? <p className={styles.muted}>جارٍ تحميل السجل...</p> : items.length === 0 ? <p className={styles.empty}>لا توجد جهات وزارية مطابقة للتصفية الحالية.</p> : (
          <div className={styles.tableWrap}>
            <table>
              <thead><tr><th>الرمز</th><th>اسم الجهة</th><th>الحالة</th><th>ساري من</th><th>ساري حتى</th><th>آخر تحديث</th><th>التفاصيل</th></tr></thead>
              <tbody>{items.map((item) => (
                <tr key={item.id} className={selectedId === item.id ? styles.selected : undefined}>
                  <td><code dir="ltr">{item.code}</code></td><td>{item.name}</td><td><span className={styles.status}>{statusLabel(item.status)}</span></td>
                  <td>{dateLabel(item.validFrom)}</td><td>{dateLabel(item.validTo)}</td><td>{dateLabel(item.updatedAt)}</td>
                  <td><button className={styles.textButton} type="button" onClick={() => { setSelectedId(item.id); setAction(""); setReason(""); }}>إدارة</button></td>
                </tr>
              ))}</tbody>
            </table>
          </div>
        )}
      </section>

      {selected && (
        <section className={styles.panel}>
          <div className={styles.panelTitle}><div><p className={styles.eyebrow}>حوكمة دورة الحياة</p><h2>{selected.name}</h2></div><span className={styles.status}>{statusLabel(selected.status)}</span></div>
          <dl className={styles.details}>
            <div><dt>المعرف المرجعي</dt><dd><bdi>{selected.id}</bdi></dd></div>
            <div><dt>الرمز</dt><dd><bdi>{selected.code}</bdi></dd></div>
            <div><dt>تاريخ الإنشاء</dt><dd>{dateLabel(selected.createdAt)}</dd></div>
            <div><dt>آخر تحديث</dt><dd>{dateLabel(selected.updatedAt)}</dd></div>
          </dl>
          {availableActions.length > 0 ? (
            <form className={styles.form} onSubmit={transition}>
              <h3>تنفيذ إجراء إداري</h3>
              <label>الإجراء<select required value={action} onChange={(event) => setAction(event.target.value)}><option value="">اختر الإجراء</option>{availableActions.map((item) => <option key={item.value} value={item.value}>{item.label}</option>)}</select></label>
              <label className={styles.wide}>سبب الإجراء (إلزامي، 3–256 حرفاً)<textarea required minLength={3} maxLength={256} value={reason} onChange={(event) => setReason(event.target.value)} placeholder="وثّق المبرر الإداري..." /></label>
              <button className={styles.primary} type="submit" disabled={busy || !action || reason.trim().length < 3}>{busy ? "جارٍ التنفيذ..." : "تنفيذ الإجراء وتسجيل التدقيق"}</button>
            </form>
          ) : <p className={styles.muted}>لا توجد انتقالات متاحة لهذه الحالة. الجهات المنشأة حديثاً تبدأ كمسودة؛ وتخضع دورة اعتمادها لمسار الحوكمة المعرّف في الخادم.</p>}
        </section>
      )}

      {selected && (
        <section className={styles.panel}>
          <div className={styles.panelTitle}>
            <div><p className={styles.eyebrow}>نطاق الإشراف المؤسسي</p><h2>المؤسسات التعليمية التابعة</h2></div>
            <span className={styles.status}>{institutionCount.toLocaleString("ar")} مؤسسة</span>
          </div>
          <p className={styles.hint}>عرض مرجعي للارتباطات المسجلة بهذه الجهة الوزارية. لا تعرض هذه القائمة بيانات تشغيلية للمؤسسات أو بيانات المتعلمين والموظفين، ولا تغيّر جهة الإشراف.</p>
          {institutionsLoading ? <p className={styles.muted}>جارٍ تحميل المؤسسات التابعة...</p>
            : institutionsError ? <p className={styles.error} role="alert">{institutionsError}</p>
            : institutions.length === 0 ? <p className={styles.empty}>لا توجد مؤسسات مسجلة تحت إشراف هذه الجهة حالياً.</p>
            : <div className={styles.tableWrap}>
                <table>
                  <thead><tr><th>الرمز</th><th>الاسم الرسمي</th><th>الاسم المعروض</th><th>الحالة</th><th>ساري من</th><th>ساري حتى</th></tr></thead>
                  <tbody>{institutions.map((institution) => (
                    <tr key={institution.id}>
                      <td><code dir="ltr">{institution.code}</code></td>
                      <td>{institution.officialName}</td>
                      <td>{institution.displayName}</td>
                      <td><span className={styles.status}>{statusLabel(institution.status)}</span></td>
                      <td>{dateLabel(institution.validFrom)}</td>
                      <td>{dateLabel(institution.validTo)}</td>
                    </tr>
                  ))}</tbody>
                </table>
                {institutionCount > institutions.length && <p className={styles.hint}>يُعرض أول {institutions.length.toLocaleString("ar")} سجل من أصل {institutionCount.toLocaleString("ar")}؛ القائمة مقيدة بصفحة واحدة لحماية أداء مساحة العمل.</p>}
              </div>}
        </section>
      )}

      {selected && (
        <section className={styles.panel}>
          <div className={styles.panelTitle}>
            <div><p className={styles.eyebrow}>الشفافية والمساءلة</p><h2>سجل تدقيق الجهة الوزارية</h2></div>
            <span className={styles.status}>الأحدث أولاً · حتى 50 حدثاً</span>
          </div>
          {auditLoading ? <p className={styles.muted}>جارٍ تحميل سجل التدقيق...</p>
            : auditError ? <p className={styles.error} role="alert">{auditError}</p>
            : auditItems.length === 0 ? <p className={styles.empty}>لا توجد أحداث تدقيق مسجلة لهذه الجهة.</p>
            : <div className={styles.auditList}>
                {auditItems.map((entry) => (
                  <article className={styles.auditItem} key={entry.id}>
                    <div className={styles.auditHeading}><strong>{entry.action}</strong><time dateTime={entry.occurredAt}>{dateLabel(entry.occurredAt)}</time></div>
                    <p>{entry.reason || entry.reasonCode}</p>
                    <small>المنفذ: <bdi>{entry.actorUserId}</bdi></small>
                    {entry.previousStatus != null && <small>الحالة السابقة: {statusLabel(entry.previousStatus)}</small>}
                    {entry.newStatus != null && <small>الحالة الجديدة: {statusLabel(entry.newStatus)}</small>}
                    {entry.relatedRecordId && <small>السجل المرتبط: <bdi>{entry.relatedRecordId}</bdi></small>}
                    {entry.correlationId && <small>معرّف التتبع: <bdi>{entry.correlationId}</bdi></small>}
                  </article>
                ))}
              </div>}
        </section>
      )}

      <section className={styles.panel}>
        <div className={styles.panelTitle}><div><p className={styles.eyebrow}>إنشاء مرجع جديد</p><h2>إضافة جهة وزارية</h2></div></div>
        <form className={styles.form} onSubmit={createMinistry}>
          <label>رمز الجهة<input required minLength={3} maxLength={32} pattern="[A-Za-z0-9][A-Za-z0-9_-]{2,31}" value={form.code} onChange={(event) => setForm({ ...form, code: event.target.value })} placeholder="MOE-YE" /></label>
          <label>اسم الجهة<input required maxLength={160} value={form.name} onChange={(event) => setForm({ ...form, name: event.target.value })} placeholder="وزارة التربية والتعليم" /></label>
          <label>ساري من<input type="date" value={form.validFrom} onChange={(event) => setForm({ ...form, validFrom: event.target.value })} /></label>
          <label>ساري حتى (اختياري)<input type="date" min={form.validFrom || undefined} value={form.validTo} onChange={(event) => setForm({ ...form, validTo: event.target.value })} /></label>
          <p className={styles.hint}>ينشأ السجل بحالة «مسودة». لا يُفعّل تلقائياً، ولا يمكن استخدام جهة غير نشطة أو خارج فترة السريان لإسناد مؤسسة تعليمية.</p>
          <button className={styles.primary} type="submit" disabled={busy}>{busy ? "جارٍ الحفظ..." : "إنشاء الجهة الوزارية"}</button>
        </form>
      </section>
      <footer className={styles.footer}>بوابة التعليم الوطنية · السجل المرجعي للجهات الوزارية · سجل تدقيق إلزامي</footer>
    </main>
  );
}
