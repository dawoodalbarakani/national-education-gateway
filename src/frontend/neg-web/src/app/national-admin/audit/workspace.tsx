"use client";

import { useCallback, useEffect, useState } from "react";
import type { FormEvent } from "react";
import styles from "./workspace.module.css";

type AuditEvent = {
  id: string;
  recordType: string;
  recordId: string;
  action: string;
  actorUserId: string;
  previousStatus?: string | number | null;
  newStatus?: string | number | null;
  previousParentId?: string | null;
  newParentId?: string | null;
  relatedRecordId?: string | null;
  reasonCode: string;
  reason?: string | null;
  correlationId?: string | null;
  occurredAt: string;
};

type AuditResponse = {
  count: number;
  limit: number;
  hasMore: boolean;
  nextCursor: string | null;
  items: AuditEvent[];
};
type Filters = { recordType: string; action: string; from: string; to: string };

const recordLabels: Record<string, string> = {
  EducationalInstitution: "مؤسسة تعليمية",
  MinistryAuthority: "جهة وزارية",
  AdministrativeUnit: "وحدة إدارية",
  CountryDeploymentProfile: "ملف الدولة",
};
const actionLabels: Record<string, string> = {
  Created: "إنشاء",
  Submitted: "إرسال للاعتماد",
  Approved: "اعتماد",
  Activated: "تفعيل",
  Suspended: "إيقاف",
  Merged: "دمج",
  Closed: "إغلاق",
  Archived: "أرشفة",
  Moved: "نقل",
  Updated: "تحديث",
};

export default function NationalAuditWorkspace() {
  const [filters, setFilters] = useState<Filters>({ recordType: "", action: "", from: "", to: "" });
  const [data, setData] = useState<AuditResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");

  const load = useCallback(async (next: Filters, cursor?: string | null) => {
    setLoading(true);
    setError("");
    const params = new URLSearchParams({ limit: "100" });
    if (next.recordType) params.set("recordType", next.recordType);
    if (next.action.trim()) params.set("action", next.action.trim());
    if (next.from) params.set("from", new Date(next.from).toISOString());
    if (next.to) params.set("to", new Date(next.to).toISOString());
    if (cursor) params.set("cursor", cursor);
    try {
      const response = await fetch("/api/v1/admin/audit/registry?" + params.toString(), {
        credentials: "include",
        cache: "no-store",
        headers: { Accept: "application/json" },
      });
      if (!response.ok) {
        if (response.status === 401 || response.status === 403)
          throw new Error("لا تملك صلاحية الوصول إلى سجل التدقيق الوطني.");
        const payload = await response.json().catch(() => null) as { error?: string } | null;
        throw new Error(payload?.error === "invalid_audit_date_range"
          ? "تاريخ البداية يجب ألا يتجاوز تاريخ النهاية."
          : payload?.error === "invalid_audit_cursor"
            ? "مؤشر الانتقال غير صالح. أعد تحميل سجل التدقيق."
            : "تعذر تحميل سجل التدقيق (HTTP " + response.status + ").");
      }
      setData(await response.json() as AuditResponse);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "تعذر تحميل سجل التدقيق الوطني.");
      setData(null);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    const timer = window.setTimeout(() => { void load(filters); }, 0);
    return () => window.clearTimeout(timer);
  }, [load, filters]);

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    void load(filters);
  }

  function dateLabel(value: string) {
    const date = new Date(value);
    return Number.isNaN(date.getTime()) ? value
      : new Intl.DateTimeFormat("ar", { dateStyle: "medium", timeStyle: "short" }).format(date);
  }

  return (
    <main className={styles.shell} dir="rtl">
      <header className={styles.header}>
        <div>
          <a href="/national-admin" className={styles.back}>العودة إلى مركز الإدارة الوطنية</a>
          <p className={styles.eyebrow}>NEG-021 · الحوكمة والتتبع</p>
          <h1>سجل التدقيق الوطني</h1>
          <p className={styles.intro}>خط زمني موحد لتغييرات السجل المرجعي الوطني، يتيح التصفية حسب نوع السجل والإجراء والفترة الزمنية. العرض للقراءة فقط.</p>
        </div>
        <button className={styles.secondary} type="button" onClick={() => void load(filters)} disabled={loading}>تحديث</button>
      </header>

      <form className={styles.filters} onSubmit={submit}>
        <label>نوع السجل
          <select value={filters.recordType} onChange={(event) => setFilters({ ...filters, recordType: event.target.value })}>
            <option value="">كل السجلات</option>
            <option value="EducationalInstitution">المؤسسات التعليمية</option>
            <option value="MinistryAuthority">الجهات الوزارية</option>
            <option value="AdministrativeUnit">الوحدات الإدارية</option>
            <option value="CountryDeploymentProfile">ملف الدولة</option>
          </select>
        </label>
        <label>الإجراء
          <input maxLength={64} value={filters.action} onChange={(event) => setFilters({ ...filters, action: event.target.value })} placeholder="مثال: Activated" />
        </label>
        <label>من تاريخ
          <input type="datetime-local" value={filters.from} onChange={(event) => setFilters({ ...filters, from: event.target.value })} />
        </label>
        <label>إلى تاريخ
          <input type="datetime-local" value={filters.to} onChange={(event) => setFilters({ ...filters, to: event.target.value })} />
        </label>
        <button className={styles.primary} type="submit" disabled={loading}>تطبيق التصفية</button>
      </form>

      {error && <p className={styles.error} role="alert">{error}</p>}
      <section className={styles.results} aria-label="أحداث التدقيق">
        <div className={styles.resultHeading}>
          <h2>الأحداث المسجلة</h2>
          <span>{data ? data.count.toLocaleString("ar") + " حدث في هذه الصفحة · " + (data.hasMore ? "توجد صفحات أقدم" : "نهاية النتائج") : "—"}</span>
        </div>
        {loading ? <p className={styles.empty} role="status">جارٍ تحميل سجل التدقيق...</p>
          : !data || data.items.length === 0 ? <p className={styles.empty}>لا توجد أحداث مطابقة لمعايير التصفية.</p>
          : <ol className={styles.timeline}>
            {data.items.map((item) => (
              <li key={item.id}>
                <div className={styles.eventTop}>
                  <strong>{actionLabels[item.action] || item.action}</strong>
                  <time>{dateLabel(item.occurredAt)}</time>
                </div>
                <p className={styles.record}>{recordLabels[item.recordType] || item.recordType} · <bdi>{item.recordId}</bdi></p>
                <p className={styles.actor}>معرّف المنفذ: <bdi>{item.actorUserId}</bdi></p>
                <p className={styles.reason}>{item.reason || item.reasonCode}</p>
                {item.previousStatus != null || item.newStatus != null ? <small>الحالة: {item.previousStatus ?? "—"} ← {item.newStatus ?? "—"}</small> : null}
                {item.previousParentId !== item.newParentId ? <small>الوحدة الأب: <bdi>{item.previousParentId || "جذر"}</bdi> ← <bdi>{item.newParentId || "جذر"}</bdi></small> : null}
                {item.relatedRecordId && <small>السجل المرتبط: <bdi>{item.relatedRecordId}</bdi></small>}
                {item.correlationId && <small>معرّف التتبع: <bdi>{item.correlationId}</bdi></small>}
              </li>
            ))}
          </ol>}
        {data?.hasMore && data.nextCursor && (
          <div className={styles.resultHeading}>
            <button className={styles.secondary} type="button" onClick={() => void load(filters, data.nextCursor)} disabled={loading}>
              عرض الأحداث الأقدم
            </button>
          </div>
        )}
      </section>
      <footer className={styles.footer}>بوابة التعليم الوطنية · بيانات السجل المرجعي فقط · لا يتضمن العرض بيانات تشغيل المؤسسات أو المتعلمين</footer>
    </main>
  );
}
