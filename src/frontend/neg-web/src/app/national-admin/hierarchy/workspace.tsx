"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import styles from "./hierarchy.module.css";

type UnitType = {
  id: string;
  key: string;
  name: string;
  levelOrder: number;
  parentTypeId?: string | null;
};

type Unit = {
  id: string;
  typeId: string;
  parentId?: string | null;
  code: string;
  name: string;
  status: string;
  validFrom: string;
  validTo?: string | null;
};

type Hierarchy = { types: UnitType[]; units: Unit[] };
type UnitAuditEvent = {
  id: string;
  action: string;
  actorUserId: string;
  previousStatus?: string | number | null;
  newStatus?: string | number | null;
  previousParentId?: string | null;
  newParentId?: string | null;
  reasonCode: string;
  reason?: string | null;
  correlationId?: string | null;
  occurredAt: string;
};

const endpoint = "/api/v1/registry/administrative";

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(`${path.startsWith("/api/v1/admin/") ? "" : endpoint}${path}`, {
    ...init,
    credentials: "include",
    cache: "no-store",
    headers: { Accept: "application/json", ...(init?.body ? { "Content-Type": "application/json" } : {}), ...init?.headers },
  });
  if (!response.ok) {
    if (response.status === 401 || response.status === 403) {
      throw new Error("انتهت الجلسة أو لا تملك صلاحية الإدارة الوطنية. يلزم حساب إداري مخوّل مع تفعيل المصادقة متعددة العوامل.");
    }
    const payload = await response.json().catch(() => null) as { error?: string } | null;
    const messages: Record<string, string> = {
      administrative_unit_type_key_or_level_exists: "مفتاح نوع الوحدة مستخدم مسبقاً.",
      administrative_unit_code_exists: "رمز الوحدة مستخدم ضمن هذا النوع.",
      parent_unit_type_mismatch: "الوحدة الأب لا تطابق المستوى الإداري المطلوب.",
      parent_unit_not_active: "لا يمكن ربط الوحدة بوحدة أب غير نشطة.",
      administrative_hierarchy_cycle: "النقل سيؤدي إلى إنشاء حلقة في التسلسل الإداري.",
      parent_unchanged: "الوحدة مرتبطة بالفعل بالوحدة الأب المحددة.",
      move_reason_required: "سبب النقل مطلوب ولا يتجاوز 256 حرفاً.",
    };
    throw new Error((payload?.error && messages[payload.error]) || `تعذر تنفيذ العملية (HTTP ${response.status}).`);
  }
  if (response.status === 204) return undefined as T;
  return response.json() as Promise<T>;
}

export default function AdministrativeHierarchyWorkspace() {
  const [data, setData] = useState<Hierarchy>({ types: [], units: [] });
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [auditUnit, setAuditUnit] = useState<Unit | null>(null);
  const [auditItems, setAuditItems] = useState<UnitAuditEvent[]>([]);
  const [auditLoading, setAuditLoading] = useState(false);
  const [auditError, setAuditError] = useState("");
  const [typeForm, setTypeForm] = useState({ key: "", name: "", levelOrder: "1", parentTypeId: "" });
  const [unitForm, setUnitForm] = useState({ typeId: "", parentId: "", code: "", name: "", validFrom: "", validTo: "" });
  const [moveForm, setMoveForm] = useState({ unitId: "", parentId: "", reason: "" });

  const load = useCallback(async () => {
    setLoading(true);
    setError("");
    try {
      setData(await request<Hierarchy>("/tree"));
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "تعذر تحميل التسلسل الإداري.");
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    const timer = window.setTimeout(() => { void load(); }, 0);
    return () => window.clearTimeout(timer);
  }, [load]);

  const selectedType = data.types.find((item) => item.id === unitForm.typeId);
  const parentType = data.types.find((item) => item.id === selectedType?.parentTypeId);
  const eligibleParents = useMemo(
    () => data.units.filter((unit) => unit.typeId === parentType?.id && unit.status === "Active"),
    [data.units, parentType?.id],
  );
  const selectedMoveUnit = data.units.find((item) => item.id === moveForm.unitId);
  const moveType = data.types.find((item) => item.id === selectedMoveUnit?.typeId);
  const moveParentType = data.types.find((item) => item.id === moveType?.parentTypeId);
  const moveParents = data.units.filter((unit) =>
    unit.typeId === moveParentType?.id && unit.status === "Active" && unit.id !== selectedMoveUnit?.id && unit.id !== selectedMoveUnit?.parentId,
  );

  async function submitType(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setBusy(true); setError(""); setNotice("");
    try {
      await request("/types", { method: "POST", body: JSON.stringify({
        key: typeForm.key.trim().toUpperCase(),
        name: typeForm.name.trim(),
        levelOrder: Number(typeForm.levelOrder),
        parentTypeId: typeForm.parentTypeId || null,
      }) });
      setTypeForm({ key: "", name: "", levelOrder: "1", parentTypeId: "" });
      setNotice("تم إنشاء نوع المستوى الإداري.");
      await load();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "تعذر إنشاء نوع المستوى.");
    } finally { setBusy(false); }
  }

  async function submitUnit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setBusy(true); setError(""); setNotice("");
    try {
      await request("/units", { method: "POST", body: JSON.stringify({
        typeId: unitForm.typeId,
        parentId: selectedType?.parentTypeId ? unitForm.parentId : null,
        code: unitForm.code.trim().toUpperCase(),
        name: unitForm.name.trim(),
        validFrom: unitForm.validFrom || null,
        validTo: unitForm.validTo || null,
      }) });
      setUnitForm({ typeId: "", parentId: "", code: "", name: "", validFrom: "", validTo: "" });
      setNotice("تم إنشاء الوحدة الإدارية وتسجيل العملية في سجل التدقيق.");
      await load();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "تعذر إنشاء الوحدة الإدارية.");
    } finally { setBusy(false); }
  }

  async function submitMove(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!selectedMoveUnit) return;
    setBusy(true); setError(""); setNotice("");
    try {
      await request(`/units/${selectedMoveUnit.id}/move`, {
        method: "POST",
        body: JSON.stringify({ parentId: moveForm.parentId || null, reason: moveForm.reason.trim() }),
      });
      setMoveForm({ unitId: "", parentId: "", reason: "" });
      setNotice("تم نقل الوحدة وتسجيل الوالد السابق والجديد وسبب النقل في سجل التدقيق.");
      await load();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "تعذر نقل الوحدة.");
    } finally { setBusy(false); }
  }

  async function openAudit(unit: Unit) {
    setAuditUnit(unit);
    setAuditItems([]);
    setAuditError("");
    setAuditLoading(true);
    try {
      const result = await request<{ items: UnitAuditEvent[] }>(
        "/api/v1/admin/administrative/units/" + unit.id + "/audit?limit=50",
      );
      setAuditItems(result.items);
    } catch (caught) {
      setAuditError(caught instanceof Error ? caught.message : "تعذر تحميل سجل تدقيق الوحدة.");
    } finally {
      setAuditLoading(false);
    }
  }

  function parentName(parentId?: string | null) {
    return data.units.find((unit) => unit.id === parentId)?.name ?? "مستوى جذري";
  }

  function dateTimeLabel(value: string) {
    const date = new Date(value);
    return Number.isNaN(date.getTime())
      ? value
      : new Intl.DateTimeFormat("ar", { dateStyle: "medium", timeStyle: "short" }).format(date);
  }

  return (
    <main className={styles.shell} dir="rtl">
      <header className={styles.header}>
        <div>
          <a className={styles.back} href="/national-admin">العودة إلى مركز الإدارة الوطنية</a>
          <p className={styles.eyebrow}>NEG-021 · السجل المرجعي</p>
          <h1>التسلسل الإداري الوطني</h1>
          <p className={styles.intro}>تعريف مستويات الدولة ووحداتها الإدارية وإدارة علاقات الأبوة. تُحفظ البيانات داخل نشر الدولة ولا تنشئ وحدات إدارية مستأجرين مؤسسيين.</p>
        </div>
        <button className={styles.secondary} type="button" onClick={() => void load()} disabled={loading || busy}>تحديث البيانات</button>
      </header>

      {error && <p className={styles.error} role="alert">{error}</p>}
      {notice && <p className={styles.notice} role="status">{notice}</p>}

      <section className={styles.stats} aria-label="ملخص التسلسل الإداري">
        <article><span>أنواع المستويات</span><strong>{data.types.length.toLocaleString("ar")}</strong></article>
        <article><span>الوحدات الإدارية</span><strong>{data.units.length.toLocaleString("ar")}</strong></article>
        <article><span>المستويات القصوى</span><strong>{Math.max(0, ...data.types.map((item) => item.levelOrder)).toLocaleString("ar")}</strong></article>
      </section>

      <section className={styles.panel}>
        <div className={styles.panelTitle}><div><p className={styles.eyebrow}>التعريف المرجعي</p><h2>مستويات التسلسل الإداري</h2></div></div>
        {loading ? <p className={styles.muted}>جارٍ تحميل البيانات...</p> : data.types.length === 0 ? <p className={styles.empty}>لم تُعرّف مستويات إدارية بعد. ابدأ بإنشاء مستوى جذري من المستوى الأول.</p> : (
          <ol className={styles.typeList}>
            {data.types.map((type) => (
              <li key={type.id}>
                <span className={styles.level}>المستوى {type.levelOrder.toLocaleString("ar")}</span>
                <strong>{type.name}</strong>
                <code>{type.key}</code>
                <small>{type.parentTypeId ? `يتبع: ${data.types.find((item) => item.id === type.parentTypeId)?.name ?? "نوع غير معروف"}` : "مستوى جذري"}</small>
              </li>
            ))}
          </ol>
        )}
        <form className={styles.form} onSubmit={submitType}>
          <h3>إضافة مستوى إداري</h3>
          <label>المفتاح الثابت<input required minLength={2} maxLength={48} pattern="[A-Za-z][A-Za-z0-9_]+" value={typeForm.key} onChange={(event) => setTypeForm({ ...typeForm, key: event.target.value })} placeholder="GOVERNORATE" /></label>
          <label>اسم المستوى<input required maxLength={120} value={typeForm.name} onChange={(event) => setTypeForm({ ...typeForm, name: event.target.value })} placeholder="المحافظة" /></label>
          <label>ترتيب المستوى<input required type="number" min="1" max="16" value={typeForm.levelOrder} onChange={(event) => setTypeForm({ ...typeForm, levelOrder: event.target.value, parentTypeId: "" })} /></label>
          <label>نوع المستوى الأب<select required={Number(typeForm.levelOrder) > 1} value={typeForm.parentTypeId} onChange={(event) => setTypeForm({ ...typeForm, parentTypeId: event.target.value })} disabled={Number(typeForm.levelOrder) === 1}><option value="">بدون (مستوى جذري)</option>{data.types.filter((item) => item.levelOrder === Number(typeForm.levelOrder) - 1).map((item) => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label>
          <button className={styles.primary} type="submit" disabled={busy || (Number(typeForm.levelOrder) > 1 && !typeForm.parentTypeId)}>{busy ? "جارٍ الحفظ..." : "إنشاء المستوى"}</button>
        </form>
      </section>

      <section className={styles.panel}>
        <div className={styles.panelTitle}><div><p className={styles.eyebrow}>الوحدات الجغرافية</p><h2>الوحدات الإدارية المسجلة</h2></div><span>{data.units.length.toLocaleString("ar")} وحدة</span></div>
        {loading ? <p className={styles.muted}>جارٍ تحميل الوحدات...</p> : data.units.length === 0 ? <p className={styles.empty}>لا توجد وحدات إدارية مسجلة.</p> : (
          <div className={styles.unitTableWrap}>
            <table className={styles.unitTable}>
              <thead><tr><th>الرمز</th><th>اسم الوحدة</th><th>نوع المستوى</th><th>الوحدة الأب</th><th>الحالة</th><th>الصلاحية</th><th>التدقيق</th></tr></thead>
              <tbody>{data.units.map((unit) => (
                <tr key={unit.id}>
                  <td><code>{unit.code}</code></td><td>{unit.name}</td>
                  <td>{data.types.find((item) => item.id === unit.typeId)?.name ?? "—"}</td>
                  <td>{parentName(unit.parentId)}</td><td>{unit.status === "Active" ? "نشطة" : unit.status}</td>
                  <td>{unit.validFrom}{unit.validTo ? ` — ${unit.validTo}` : " — مفتوحة"}</td>
                  <td><button className={styles.secondary} type="button" onClick={() => void openAudit(unit)}>سجل التدقيق</button></td>
                </tr>
              ))}</tbody>
            </table>
          </div>
        )}
        {auditUnit && (
          <section className={styles.panel} aria-labelledby="unit-audit-title">
            <div className={styles.panelTitle}>
              <div><p className={styles.eyebrow}>سجل تغييرات الوحدة</p><h2 id="unit-audit-title">{auditUnit.name} · {auditUnit.code}</h2></div>
              <button className={styles.secondary} type="button" onClick={() => setAuditUnit(null)}>إغلاق السجل</button>
            </div>
            <p className={styles.muted}>عرض آخر ٥٠ حدثاً من سجل التدقيق الوطني. البيانات للقراءة فقط ولا تتضمن بيانات تشغيل المؤسسات.</p>
            {auditError && <p className={styles.error} role="alert">{auditError}</p>}
            {auditLoading ? <p className={styles.muted} role="status">جارٍ تحميل سجل التدقيق...</p> :
              auditItems.length === 0 && !auditError ? <p className={styles.empty}>لا توجد أحداث تدقيق مسجلة لهذه الوحدة.</p> :
              <ol className={styles.typeList}>
                {auditItems.map((event) => (
                  <li key={event.id}>
                    <span className={styles.level}>{dateTimeLabel(event.occurredAt)}</span>
                    <strong>{event.action}</strong>
                    <small>المنفذ: <bdi>{event.actorUserId}</bdi></small>
                    <small>{event.reason || event.reasonCode}</small>
                    {event.previousParentId !== event.newParentId && <small>الوحدة الأب: <bdi>{event.previousParentId || "جذر"}</bdi> ← <bdi>{event.newParentId || "جذر"}</bdi></small>}
                    {event.correlationId && <small>التتبع: <bdi>{event.correlationId}</bdi></small>}
                  </li>
                ))}
              </ol>}
          </section>
        )}
        <form className={styles.form} onSubmit={submitUnit}>
          <h3>إضافة وحدة إدارية</h3>
          <label>نوع المستوى<select required value={unitForm.typeId} onChange={(event) => setUnitForm({ ...unitForm, typeId: event.target.value, parentId: "" })}><option value="">اختر المستوى</option>{data.types.map((type) => <option key={type.id} value={type.id}>{type.name} · المستوى {type.levelOrder}</option>)}</select></label>
          {selectedType?.parentTypeId && <label>الوحدة الأب<select required value={unitForm.parentId} onChange={(event) => setUnitForm({ ...unitForm, parentId: event.target.value })}><option value="">اختر الوحدة الأب</option>{eligibleParents.map((unit) => <option key={unit.id} value={unit.id}>{unit.name} ({unit.code})</option>)}</select></label>}
          <label>الرمز<input required minLength={2} maxLength={32} pattern="[A-Za-z0-9][A-Za-z0-9_-]+" value={unitForm.code} onChange={(event) => setUnitForm({ ...unitForm, code: event.target.value })} /></label>
          <label>اسم الوحدة<input required maxLength={160} value={unitForm.name} onChange={(event) => setUnitForm({ ...unitForm, name: event.target.value })} /></label>
          <label>ساري من<input type="date" value={unitForm.validFrom} onChange={(event) => setUnitForm({ ...unitForm, validFrom: event.target.value })} /></label>
          <label>ساري حتى (اختياري)<input type="date" min={unitForm.validFrom || undefined} value={unitForm.validTo} onChange={(event) => setUnitForm({ ...unitForm, validTo: event.target.value })} /></label>
          <button className={styles.primary} type="submit" disabled={busy || !unitForm.typeId || (!!selectedType?.parentTypeId && !unitForm.parentId)}>{busy ? "جارٍ الحفظ..." : "إنشاء الوحدة"}</button>
        </form>
      </section>

      <section className={styles.panel}>
        <div className={styles.panelTitle}><div><p className={styles.eyebrow}>إعادة تنظيم الحدود</p><h2>نقل وحدة إلى وحدة أب أخرى</h2></div></div>
        <form className={styles.form} onSubmit={submitMove}>
          <label>الوحدة المراد نقلها<select required value={moveForm.unitId} onChange={(event) => setMoveForm({ unitId: event.target.value, parentId: "", reason: moveForm.reason })}><option value="">اختر الوحدة</option>{data.units.map((unit) => <option key={unit.id} value={unit.id}>{unit.name} ({unit.code})</option>)}</select></label>
          {moveType?.parentTypeId && <label>الوحدة الأب الجديدة<select required value={moveForm.parentId} onChange={(event) => setMoveForm({ ...moveForm, parentId: event.target.value })}><option value="">اختر الوحدة الأب الجديدة</option>{moveParents.map((unit) => <option key={unit.id} value={unit.id}>{unit.name} ({unit.code})</option>)}</select></label>}
          {moveType && !moveType.parentTypeId && <p className={styles.muted}>هذه وحدة جذرية ولا تقبل وحدة أب.</p>}
          <label className={styles.wide}>سبب النقل (إلزامي)<textarea required maxLength={256} value={moveForm.reason} onChange={(event) => setMoveForm({ ...moveForm, reason: event.target.value })} /></label>
          <button className={styles.primary} type="submit" disabled={busy || !moveForm.unitId || !moveType?.parentTypeId || !moveForm.reason.trim() || !moveForm.parentId}>{busy ? "جارٍ النقل..." : "تنفيذ النقل وتسجيل التدقيق"}</button>
        </form>
      </section>
      <footer className={styles.footer}>بوابة التعليم الوطنية · إدارة وطنية مستقلة · التغييرات تسجل في سجل التدقيق</footer>
    </main>
  );
}
