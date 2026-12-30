"use client";

import { useState } from "react";
import type { FormEvent } from "react";
import { useRouter } from "next/navigation";

export default function LoginPage() {
  const router = useRouter();
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError("");
    setBusy(true);
    try {
      const response = await fetch("/api/v1/auth/login", {
        method: "POST",
        credentials: "include",
        headers: { "Content-Type": "application/json", Accept: "application/json" },
        body: JSON.stringify({ username: username.trim(), password }),
      });
      if (response.status === 204) {
        router.replace("/institution");
        router.refresh();
        return;
      }
      const payload = await response.json().catch(() => ({})) as { error?: string; requiresTwoFactor?: boolean; requiresMfaEnrollment?: boolean };
      if (response.status === 202 && (payload.requiresTwoFactor || payload.requiresMfaEnrollment)) {
        throw new Error("يتطلب الحساب الإداري إكمال المصادقة متعددة العوامل قبل المتابعة. استخدم مسار إعداد المصادقة المعتمد للمسؤول.");
      }
      throw new Error(response.status === 401
        ? "اسم المستخدم أو كلمة المرور غير صحيحة."
        : payload.error || `تعذر تسجيل الدخول (HTTP ${response.status}).`);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "تعذر إكمال تسجيل الدخول.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <main className="page">
      <section className="hero" aria-labelledby="login-title">
        <p className="eyebrow" lang="en">National Education Gateway</p>
        <h1 id="login-title">تسجيل الدخول</h1>
        <p className="description">استخدم اسم المستخدم وكلمة المرور للوصول إلى مساحة مؤسستك التعليمية.</p>
        <form className="setup-form" onSubmit={submit}>
          <label htmlFor="login-username">اسم المستخدم</label>
          <input id="login-username" name="username" autoComplete="username" required minLength={3} maxLength={64} value={username} onChange={(event) => setUsername(event.target.value)} />
          <label htmlFor="login-password">كلمة المرور</label>
          <input id="login-password" name="password" type="password" autoComplete="current-password" required value={password} onChange={(event) => setPassword(event.target.value)} />
          {error && <p role="alert">{error}</p>}
          <button type="submit" disabled={busy}>{busy ? "جارٍ التحقق…" : "دخول آمن"}</button>
        </form>
      </section>
    </main>
  );
}
