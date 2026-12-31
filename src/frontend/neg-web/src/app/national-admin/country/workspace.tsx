"use client";

import { useEffect, useState } from "react";
import styles from "./country.module.css";

type CountryAuditEvent = {
  id: string;
  action: string;
  actorUserId: string;
  reasonCode: string;
  reason?: string | null;
  correlationId?: string | null;
  occurredAt: string;
};

type CountryRuntimeProfile = {
  countryCode: string;
  countryName: string;
  publicOrigin: string;
  apiOrigin: string;
  defaultCulture: string;
  timeZoneId: string;
};

type CountryProfile = {
  countryCode: string;
  countryName: string;
  timeZoneId: string;
  status: string | number;
  createdAt: string;
  updatedAt: string;
  version: string;
};

const timeZones = [
  "Asia/Aden", "Asia/Riyadh", "Asia/Dubai", "Asia/Amman", "Asia/Baghdad",
  "Africa/Cairo", "Africa/Casablanca", "Europe/London", "Europe/Paris",
  "Asia/Kolkata", "Asia/Singapore", "Asia/Tokyo", "Australia/Sydney",
  "America/New_York", "America/Chicago", "America/Denver", "America/Los_Angeles",
  "UTC",
];

async function request<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, {
    ...init,
    credentials: "include",
    cache: "no-store",
    headers: { Accept: "application/json", ...(init?.body ? { "Content-Type": "application/json" } : {}), ...init?.headers },
  });
  if (!response.ok) {
    if (response.status === 401 || response.status === 403) {
      throw new Error("تتطلب هذه الصفحة جلسة إدارية وطنية مصرحاً بها.");
    }
    const payload = await response.json().catch(() => null) as { error?: string } | null;
    const errors: Record<string, string> = {
      invalid_country_profile: "رمز الدولة والاسم والمنطقة الزمنية مطلوبة وبصيغة صحيحة.",
      unknown_time_zone: "المنطقة الزمنية المحددة غير معروفة للخادم.",
      invalid_time_zone: "تعريف المنطقة الزمنية غير صالح.",
      country_profile_already_initialized: "تم تهيئة ملف الدولة مسبقاً. لا يمكن استبداله من مسار التهيئة.",
    };
    throw new Error((payload?.error && errors[payload.error]) || `تعذر إكمال الطلب (HTTP ${response.status}).`);
  }
  if (response.status === 204) return undefined as T;
  return response.json() as Promise<T>;
}

function dateLabel(value: string) {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : new Intl.DateTimeFormat("ar", { dateStyle: "medium", timeStyle: "short" }).format(date);
}

export default function CountryProfileWorkspace() {
  const [profile, setProfile] = useState<CountryProfile | null>(null);
  const [runtimeProfile, setRuntimeProfile] = useState<CountryRuntimeProfile | null>(null);
  const [audit, setAudit] = useState<CountryAuditEvent[]>([]);
  const [auditError, setAuditError] = useState("");
  const [notConfigured, setNotConfigured] = useState(false);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [form, setForm] = useState({ countryCode: "", countryName: "", timeZoneId: "Asia/Aden" });

  async function load() {
    setLoading(true); setError("");
    try {
      try {
        const systemInfo = await request<{ countryDeployment: CountryRuntimeProfile | null }>("/api/v1/system/info");
        setRuntimeProfile(systemInfo.countryDeployment);
      } catch {
        setRuntimeProfile(null);
      }
      const result = await request<CountryProfile>("/api/v1/registry/country");
      setProfile(result); setNotConfigured(false);
      setForm({ countryCode: result.countryCode, countryName: result.countryName, timeZoneId: result.timeZoneId });
      try {
        const history = await request<{ items: CountryAuditEvent[] }>("/api/v1/admin/country/audit?limit=50");
        setAudit(history.items);
        setAuditError("");
      } catch (caught) {
        setAudit([]);
        setAuditError(caught instanceof Error ? caught.message : "تعذر تحميل سجل التدقيق.");
      }
    } catch (caught) {
      if (caught instanceof Error && caught.message.includes("HTTP 404")) {
        setProfile(null); setNotConfigured(true);
      } else {
        setError(caught instanceof Error ? caught.message : "تعذر تحميل ملف الدولة.");
      }
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => { queueMicrotask(() => { void load(); }); }, []);

  async function initialize(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault(); setBusy(true); setError(""); setNotice("");
    try {
      const created = await request<CountryProfile>("/api/v1/registry/country", {
        method: "PUT",
        body: JSON.stringify({
          countryCode: form.countryCode.trim().toUpperCase(),
          countryName: form.countryName.trim(),
          timeZoneId: form.timeZoneId,
        }),
      });
      setProfile(created); setNotConfigured(false);
      const history = await request<{ items: CountryAuditEvent[] }>("/api/v1/admin/country/audit?limit=50");
      setAudit(history.items);
      setAuditError("");
      setNotice("تم تهيئة ملف الدولة وتسجيل حدث الإنشاء في سجل التدقيق.");
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "تعذر تهيئة ملف الدولة.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <main className={styles.shell} dir="rtl">
      <header className={styles.header}>
        <div>
          <a className={styles.back} href="/national-admin">العودة إلى مركز الإدارة الوطنية</a>
          <p className={styles.eyebrow}>NEG-026 · إعداد النشر الوطني</p>
          <h1>ملف الدولة والنشر</h1>
          <p className={styles.intro}>تعريف هوية الدولة وسياق النشر المعزول. تُدار النطاقات واللغة ومراجع التكامل والهوية والتشفير والبنية التحتية من إعدادات النشر ومخزن الأسرار، ولا تُعرض قيم الأسرار أو تُعدل من واجهة التطبيق.</p>
        </div>
        <button className={styles.secondary} type="button" onClick={() => void load()} disabled={loading || busy}>تحديث الحالة</button>
      </header>

      {error && <p className={styles.error} role="alert">{error}</p>}
      {notice && <p className={styles.notice} role="status">{notice}</p>}

      <section className={styles.panel} aria-labelledby="country-runtime-title">
        <div className={styles.panelHeading}><div><p className={styles.eyebrow}>ملف البيئة المعزولة</p><h2 id="country-runtime-title">إعدادات النشر الفعلية</h2></div><span className={runtimeProfile ? styles.status : styles.pending}>{runtimeProfile ? "مفعّل" : "غير مفعّل"}</span></div>
        {runtimeProfile ? <dl className={styles.details}>
          <div><dt>الدولة</dt><dd><bdi>{runtimeProfile.countryCode}</bdi> · {runtimeProfile.countryName}</dd></div>
          <div><dt>اللغة الافتراضية</dt><dd><bdi>{runtimeProfile.defaultCulture}</bdi></dd></div>
          <div><dt>النطاق العام</dt><dd><bdi>{runtimeProfile.publicOrigin}</bdi></dd></div>
          <div><dt>نطاق API</dt><dd><bdi>{runtimeProfile.apiOrigin}</bdi></dd></div>
          <div><dt>المنطقة الزمنية</dt><dd><bdi>{runtimeProfile.timeZoneId}</bdi></dd></div>
        </dl> : <p className={styles.muted}>لم يتم تفعيل CountryDeployment في إعدادات هذا النشر. تعمل المنصة حالياً بوضع التوافق أحادي النشر، ويمكن تفعيل ملف الدولة بعد تجهيز قاعدة بيانات ومخزن مفاتيح وأسرار مستقلين.</p>}
        <p className={styles.hint}>مراجع الأسرار ومفاتيح التشفير لا تظهر في هذه الواجهة. تُحقن القيم الفعلية وقت التشغيل من مخزن الأسرار الخاص بهذا النشر.</p>
      </section>

      {loading ? <section className={styles.panel}><p className={styles.muted}>جارٍ التحقق من إعداد الدولة...</p></section> : profile ? (
        <section className={styles.panel}>
          <div className={styles.panelHeading}><div><p className={styles.eyebrow}>حالة التهيئة</p><h2>ملف الدولة مهيأ</h2></div><span className={styles.status}>نشط</span></div>
          <dl className={styles.details}>
            <div><dt>رمز الدولة</dt><dd><bdi>{profile.countryCode}</bdi></dd></div>
            <div><dt>اسم الدولة</dt><dd>{profile.countryName}</dd></div>
            <div><dt>المنطقة الزمنية المعتمدة</dt><dd><bdi>{profile.timeZoneId}</bdi></dd></div>
            <div><dt>حالة السجل</dt><dd>{typeof profile.status === "number" ? profile.status : profile.status}</dd></div>
            <div><dt>تاريخ التهيئة</dt><dd>{dateLabel(profile.createdAt)}</dd></div>
            <div><dt>آخر تحديث</dt><dd>{dateLabel(profile.updatedAt)}</dd></div>
          </dl>
          <p className={styles.hint}>التهيئة الحالية للقراءة فقط. لا توفر واجهة التهيئة عملية استبدال أو تعديل لملف دولة قائم، منعاً لتغيير هوية النشر دون مسار حوكمة مستقل.</p>
          <section aria-labelledby="country-audit-title">
            <div className={styles.panelHeading}><div><p className={styles.eyebrow}>المساءلة والحوكمة</p><h2 id="country-audit-title">سجل تدقيق ملف الدولة</h2></div></div>
            {auditError ? <p className={styles.error} role="alert">{auditError}</p> : audit.length === 0 ? <p className={styles.muted}>لا توجد أحداث تدقيق مسجلة.</p> : (
              <div className={styles.auditList}>
                {audit.map((item) => <article className={styles.auditItem} key={item.id}>
                  <div><strong>{item.action === "created" ? "إنشاء ملف الدولة" : item.action}</strong><span>{dateLabel(item.occurredAt)}</span></div>
                  <p>رمز السبب: <bdi>{item.reasonCode}</bdi></p>
                  <p>معرّف المنفذ: <bdi>{item.actorUserId}</bdi></p>
                  {item.reason && <p>{item.reason}</p>}
                  {item.correlationId && <small>معرّف التتبع: <bdi>{item.correlationId}</bdi></small>}
                </article>)}
              </div>
            )}
          </section>
        </section>
      ) : notConfigured ? (
        <section className={styles.panel}>
          <div className={styles.panelHeading}><div><p className={styles.eyebrow}>التهيئة الأولية</p><h2>تهيئة ملف الدولة</h2></div><span className={styles.pending}>غير مهيأ</span></div>
          <p className={styles.intro}>سيُنشأ سجل واحد للنشر الحالي. تأكد من رمز الدولة والمنطقة الزمنية قبل الحفظ؛ لا يمكن تكرار عملية التهيئة بعد نجاحها.</p>
          <form className={styles.form} onSubmit={initialize}>
            <label>رمز الدولة (ISO 3166-1 alpha-2)
              <input required minLength={2} maxLength={2} pattern="[A-Za-z]{2}" value={form.countryCode} onChange={(event) => setForm({ ...form, countryCode: event.target.value.toUpperCase() })} placeholder="YE" />
            </label>
            <label>اسم الدولة
              <input required maxLength={160} value={form.countryName} onChange={(event) => setForm({ ...form, countryName: event.target.value })} placeholder="الجمهورية اليمنية" />
            </label>
            <label className={styles.wide}>المنطقة الزمنية (IANA)
              <select required value={form.timeZoneId} onChange={(event) => setForm({ ...form, timeZoneId: event.target.value })}>
                {timeZones.map((zone) => <option key={zone} value={zone}>{zone}</option>)}
              </select>
            </label>
            <p className={styles.hint}>سيتم التحقق من المنطقة الزمنية على الخادم. لا تُخزن أي بيانات اعتماد أو أسرار ضمن ملف الدولة.</p>
            <button className={styles.primary} type="submit" disabled={busy || form.countryCode.trim().length !== 2 || !form.countryName.trim()}>{busy ? "جارٍ التهيئة..." : "تهيئة ملف الدولة"}</button>
          </form>
        </section>
      ) : null}

      <footer className={styles.footer}>بوابة التعليم الوطنية · استقلال النشر الوطني · إعدادات مرجعية محكومة</footer>
    </main>
  );
}
