"use client";

import { useEffect, useState } from "react";\nimport type { FormEvent } from "react";
import { useRouter } from "next/navigation";

type SetupState = "checking" | "available" | "completed" | "unavailable";

export default function SetupPage() {
  const router = useRouter();
  const [state, setState] = useState<SetupState>("checking");
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [confirmation, setConfirmation] = useState("");
  const [error, setError] = useState("");
  const [submitting, setSubmitting] = useState(false);

  useEffect(() => {
    let active = true;
    fetch("/api/v1/system/setup/status", { cache: "no-store" })
      .then(async (response) => {
        if (!response.ok) throw new Error("تعذر التحقق من حالة التهيئة.");
        return (await response.json()) as { setupRequired: boolean };
      })
      .then((status) => {
        if (!active) return;
        if (status.setupRequired) setState("available");
        else {
          setState("completed");
          router.replace("/");
        }
      })
      .catch(() => {
        if (active) setState("unavailable");
      });
    return () => { active = false; };
  }, [router]);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError("");
    if (password !== confirmation) {
      setError("كلمتا المرور غير متطابقتين.");
      return;
    }
    setSubmitting(true);
    try {
      const response = await fetch("/api/v1/system/setup", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ username, password }),
      });
      const payload = await response.json().catch(() => ({})) as {
        error?: string;
        title?: string;
        errors?: Record<string, string[]>;
      };
      if (response.status === 409) {
        setState("completed");
        router.replace("/");
        return;
      }
      if (!response.ok) {
        const validation = payload.errors
          ? Object.values(payload.errors).flat().join(" ")
          : "";
        throw new Error(validation || payload.title || payload.error || "تعذر إنشاء حساب المدير.");
      }
      setState("completed");
      setPassword("");
      setConfirmation("");
      setError("تم إنشاء حساب مدير المنصة. يلزم إكمال إعداد المصادقة متعددة العوامل قبل استخدام الصلاحيات الإدارية.");
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "حدث خطأ غير متوقع.");
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <main className="page">
      <section className="hero" aria-labelledby="setup-title">
        <p className="eyebrow" lang="en">National Education Gateway</p>
        <h1 id="setup-title">التهيئة الأولية للبوابة</h1>
        <p className="description">
          أنشئ حساب مدير المنصة الأول. تبقى هذه الصفحة متاحة حتى إنشاء أول حساب إداري فقط، ولا تنتهي بمرور الوقت.
        </p>
        {state === "checking" && <p role="status">جارٍ التحقق من حالة التهيئة…</p>}
        {state === "unavailable" && (
          <p role="alert">تعذر الاتصال بخدمة التهيئة. حدّث الصفحة بعد التأكد من جاهزية واجهة API.</p>
        )}
        {state === "completed" && (
          <p role="status">اكتملت التهيئة الأولية أو يجري تحويلك إلى الصفحة الرئيسية.</p>
        )}
        {state === "available" && (
          <form onSubmit={handleSubmit} className="setup-form">
            <label htmlFor="setup-username">اسم المستخدم</label>
            <input
              id="setup-username"
              name="username"
              autoComplete="username"
              minLength={3}
              maxLength={64}
              pattern="[A-Za-z0-9._-]+"
              required
              value={username}
              onChange={(event) => setUsername(event.target.value)}
            />
            <label htmlFor="setup-password">كلمة المرور</label>
            <input
              id="setup-password"
              name="password"
              type="password"
              autoComplete="new-password"
              minLength={12}
              required
              value={password}
              onChange={(event) => setPassword(event.target.value)}
            />
            <label htmlFor="setup-confirmation">تأكيد كلمة المرور</label>
            <input
              id="setup-confirmation"
              name="confirmation"
              type="password"
              autoComplete="new-password"
              minLength={12}
              required
              value={confirmation}
              onChange={(event) => setConfirmation(event.target.value)}
            />
            {error && <p role="alert">{error}</p>}
            <button type="submit" disabled={submitting}>
              {submitting ? "جارٍ إنشاء الحساب…" : "إنشاء حساب مدير المنصة"}
            </button>
          </form>
        )}
      </section>
    </main>
  );
}
