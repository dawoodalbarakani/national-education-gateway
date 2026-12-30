"use client";

import { useCallback, useEffect, useState } from "react";
import type { FormEvent } from "react";
import {
  ArrowDown,
  ArrowLeft,
  ArrowRight,
  CalendarClock,
  Clock3,
  FilterX,
  History,
  RefreshCw,
  ShieldCheck,
} from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Select } from "@/components/ui/select";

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

const emptyFilters: Filters = { recordType: "", action: "", from: "", to: "" };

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
  const [filters, setFilters] = useState<Filters>(emptyFilters);
  const [appliedFilters, setAppliedFilters] = useState<Filters>(emptyFilters);
  const filtersDirty = filters.recordType !== appliedFilters.recordType || filters.action !== appliedFilters.action || filters.from !== appliedFilters.from || filters.to !== appliedFilters.to;
  const [data, setData] = useState<AuditResponse | null>(null);
  const [pageStack, setPageStack] = useState<AuditResponse[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");

  const load = useCallback(async (next: Filters, cursor?: string | null) => {
    setLoading(true);
    setError("");
    const params = new URLSearchParams({ limit: "100" });
    if (next.recordType) params.set("recordType", next.recordType);
    if (next.action.trim()) params.set("action", next.action.trim());

    try {
      if (next.from) params.set("from", new Date(next.from).toISOString());
      if (next.to) params.set("to", new Date(next.to).toISOString());
      if (cursor) params.set("cursor", cursor);

      const response = await fetch("/api/v1/admin/audit/registry?" + params.toString(), {
        credentials: "include",
        cache: "no-store",
        headers: { Accept: "application/json" },
      });

      if (!response.ok) {
        if (response.status === 401 || response.status === 403) {
          throw new Error("لا تملك صلاحية الوصول إلى سجل التدقيق الوطني.");
        }
        const payload = await response.json().catch(() => null) as { error?: string } | null;
        throw new Error(payload?.error === "invalid_audit_date_range"
          ? "تاريخ البداية يجب ألا يتجاوز تاريخ النهاية."
          : payload?.error === "invalid_audit_cursor"
            ? "انتهى مؤشر الانتقال أو أصبح غير صالح. أعد تحميل السجل."
            : "تعذر تحميل سجل التدقيق (HTTP " + response.status + ").");
      }

      const result = await response.json() as AuditResponse;
      setData(result);
      return result;
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "تعذر تحميل سجل التدقيق الوطني.");
      if (!cursor) setData(null);
      return null;
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    const timer = window.setTimeout(() => { void load(emptyFilters); }, 0);
    return () => window.clearTimeout(timer);
  }, [load]);

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setAppliedFilters(filters);
    setPageStack([]);
    void load(filters);
  }

  function clearFilters() {
    setFilters(emptyFilters);
    setAppliedFilters(emptyFilters);
    setPageStack([]);
    void load(emptyFilters);
  }

  async function loadOlderPage() {
    if (!data?.nextCursor || loading) return;
    const currentPage = data;
    const nextPage = await load(appliedFilters, currentPage.nextCursor);
    if (nextPage) setPageStack((pages) => [...pages, currentPage]);
  }

  function loadNewerPage() {
    if (loading || pageStack.length === 0) return;
    const previousPage = pageStack[pageStack.length - 1];
    setData(previousPage);
    setPageStack((pages) => pages.slice(0, -1));
  }

  function dateLabel(value: string) {
    const date = new Date(value);
    return Number.isNaN(date.getTime()) ? value
      : new Intl.DateTimeFormat("ar", { dateStyle: "medium", timeStyle: "short" }).format(date);
  }

  return (
    <main dir="rtl" style={{ colorScheme: "light" }} className="min-h-screen bg-background text-foreground">
      <div className="mx-auto flex w-full max-w-7xl flex-col gap-7 px-4 py-6 sm:px-6 sm:py-9 lg:px-8">
        <header className="flex flex-col justify-between gap-5 border-b border-border pb-6 sm:flex-row sm:items-end">
          <div className="flex items-start gap-4">
            <div className="grid size-12 shrink-0 place-items-center rounded-2xl bg-primary text-primary-foreground shadow-sm">
              <History aria-hidden="true" className="size-6" />
            </div>
            <div className="min-w-0">
              <a href="/national-admin" className="text-sm font-semibold text-primary underline-offset-4 hover:underline">
                العودة إلى مركز الإدارة الوطنية
              </a>
              <p className="mt-3 text-xs font-bold tracking-[0.16em] text-muted-foreground">NEG-021 · الحوكمة والتتبع</p>
              <h1 className="mt-1 text-3xl font-bold tracking-tight sm:text-4xl">سجل التدقيق الوطني</h1>
              <p className="mt-2 max-w-3xl text-sm leading-7 text-muted-foreground sm:text-base">
                خط زمني موحد لتغييرات السجل المرجعي الوطني، مع تصفية دقيقة وتسلسل صفحات ثابت. العرض للقراءة فقط.
              </p>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2 sm:shrink-0">
            <Badge variant="success" className="gap-1.5 px-3 py-1.5">
              <ShieldCheck aria-hidden="true" className="size-3.5" />
              وصول إداري محمي
            </Badge>
            <Button variant="outline" onClick={() => { setPageStack([]); void load(appliedFilters); }} disabled={loading}>
              <RefreshCw aria-hidden="true" className={loading ? "size-4 animate-spin" : "size-4"} />
              تحديث
            </Button>
          </div>
        </header>

        <section className="grid gap-5 lg:grid-cols-[minmax(0,1fr)_18rem]">
          <Card>
            <CardHeader className="pb-4">
              <div className="flex items-center gap-2 text-primary">
                <CalendarClock aria-hidden="true" className="size-4" />
                <span className="text-xs font-bold tracking-wide">بحث متقدم</span>
              </div>
              <CardTitle className="text-lg">تصفية أحداث السجل</CardTitle>
              <CardDescription>حدد نوع السجل أو الإجراء أو الفترة الزمنية، ثم طبّق التصفية.</CardDescription>
            </CardHeader>
            <CardContent>
              <form onSubmit={submit} className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
                <div className="grid gap-2">
                  <Label htmlFor="audit-record-type">نوع السجل</Label>
                  <Select id="audit-record-type" value={filters.recordType} onChange={(event) => setFilters((current) => ({ ...current, recordType: event.target.value }))}>
                    <option value="">كل السجلات</option>
                    <option value="EducationalInstitution">المؤسسات التعليمية</option>
                    <option value="MinistryAuthority">الجهات الوزارية</option>
                    <option value="AdministrativeUnit">الوحدات الإدارية</option>
                    <option value="CountryDeploymentProfile">ملف الدولة</option>
                  </Select>
                </div>
                <div className="grid gap-2">
                  <Label htmlFor="audit-action">الإجراء</Label>
                  <Input id="audit-action" maxLength={64} value={filters.action} onChange={(event) => setFilters((current) => ({ ...current, action: event.target.value }))} placeholder="مثال: Activated" />
                </div>
                <div className="grid gap-2">
                  <Label htmlFor="audit-from">من تاريخ</Label>
                  <Input id="audit-from" type="datetime-local" value={filters.from} onChange={(event) => setFilters((current) => ({ ...current, from: event.target.value }))} />
                </div>
                <div className="grid gap-2">
                  <Label htmlFor="audit-to">إلى تاريخ</Label>
                  <Input id="audit-to" type="datetime-local" value={filters.to} onChange={(event) => setFilters((current) => ({ ...current, to: event.target.value }))} />
                </div>
                <div className="flex flex-wrap items-center gap-2 sm:col-span-2 xl:col-span-4">
                  <Button type="submit" disabled={loading}>
                    <History aria-hidden="true" className="size-4" />
                    تطبيق التصفية
                  </Button>
                  <Button type="button" variant="ghost" onClick={clearFilters} disabled={loading}>
                    <FilterX aria-hidden="true" className="size-4" />
                    مسح المرشحات
                  </Button>
                </div>
              </form>
            </CardContent>
          </Card>

          <Card className="border-primary/15 bg-primary/[0.035]">
            <CardHeader className="pb-3">
              <div className="grid size-10 place-items-center rounded-xl bg-primary/10 text-primary">
                <ShieldCheck aria-hidden="true" className="size-5" />
              </div>
              <CardTitle className="text-base">حدود الوصول والبيانات</CardTitle>
              <CardDescription>نطاق السجل الوطني</CardDescription>
            </CardHeader>
            <CardContent className="space-y-3 text-sm leading-6 text-muted-foreground">
              <p>يقتصر العرض على بيانات السجل المرجعي وأحداث الحوكمة.</p>
              <div className="flex items-start gap-2 text-foreground">
                <span className="mt-2 size-1.5 shrink-0 rounded-full bg-primary" />
                لا يعرض بيانات تشغيل المؤسسات أو المتعلمين.
              </div>
              <div className="flex items-start gap-2 text-foreground">
                <span className="mt-2 size-1.5 shrink-0 rounded-full bg-primary" />
                لا يعرض أسرار الموصلات أو حمولات الاستيراد.
              </div>
              <Badge variant="outline">قراءة فقط · 100 حدث كحد أقصى للصفحة</Badge>
            </CardContent>
          </Card>
        </section>

        <section aria-labelledby="audit-events-title" aria-busy={loading} className="space-y-4">
          <div className="flex flex-col justify-between gap-2 sm:flex-row sm:items-end">
            <div>
              <p className="text-xs font-bold tracking-[0.14em] text-muted-foreground">التسلسل الزمني</p>
              <h2 id="audit-events-title" className="mt-1 text-xl font-bold">الأحداث المسجلة</h2>
            </div>
            <div className="flex items-center gap-2 text-sm text-muted-foreground">
              <Clock3 aria-hidden="true" className="size-4" />
              {data ? data.count.toLocaleString("ar") + " حدث في الصفحة الحالية" : "بانتظار البيانات"}
              {pageStack.length > 0 && <Badge variant="secondary">صفحة أقدم</Badge>}
            </div>
          </div>

          {error && (
            <Card className="border-destructive/30 bg-destructive/5">
              <CardContent className="flex items-start gap-3 p-4 text-sm text-destructive" role="alert">
                <ShieldCheck aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
                <p>{error}</p>
              </CardContent>
            </Card>
          )}

          {loading ? (
            <Card>
              <CardContent className="space-y-4 p-6" role="status">
                <span className="text-sm text-muted-foreground">جارٍ تحميل سجل التدقيق...</span>
                <div className="h-4 w-1/3 animate-pulse rounded bg-muted motion-reduce:animate-none" />
                <div className="h-4 w-2/3 animate-pulse rounded bg-muted motion-reduce:animate-none" />
                <div className="h-4 w-1/2 animate-pulse rounded bg-muted motion-reduce:animate-none" />
              </CardContent>
            </Card>
          ) : !data || data.items.length === 0 ? (
            <Card>
              <CardContent className="flex flex-col items-center gap-3 px-6 py-12 text-center">
                <div className="grid size-12 place-items-center rounded-full bg-muted text-muted-foreground">
                  <History aria-hidden="true" className="size-5" />
                </div>
                <h3 className="font-semibold">لا توجد أحداث مطابقة</h3>
                <p className="max-w-md text-sm leading-6 text-muted-foreground">غيّر المرشحات أو امسحها لعرض أحداث أخرى من السجل الوطني.</p>
                <Button variant="outline" onClick={clearFilters}>مسح المرشحات</Button>
              </CardContent>
            </Card>
          ) : (
            <Card>
              <CardContent className="p-0">
                <ol className="divide-y divide-border">
                  {data.items.map((item) => (
                    <li key={item.id} className="grid gap-3 p-4 sm:grid-cols-[minmax(0,1fr)_13rem] sm:gap-6 sm:p-5">
                      <div className="min-w-0 space-y-2">
                        <div className="flex flex-wrap items-center gap-2">
                          <Badge variant="secondary">{actionLabels[item.action] || item.action}</Badge>
                          <Badge variant="outline">{recordLabels[item.recordType] || item.recordType}</Badge>
                        </div>
                        <p className="break-all text-sm font-semibold text-foreground" dir="ltr">{item.recordId}</p>
                        <p className="text-sm leading-6 text-muted-foreground">{item.reason || item.reasonCode}</p>
                        {(item.previousStatus != null || item.newStatus != null) && (
                          <p className="text-xs text-muted-foreground">الحالة: {item.previousStatus ?? "—"} ← {item.newStatus ?? "—"}</p>
                        )}
                        {item.previousParentId !== item.newParentId && (
                          <p className="break-all text-xs text-muted-foreground">الوحدة الأب: <bdi>{item.previousParentId || "جذر"}</bdi> ← <bdi>{item.newParentId || "جذر"}</bdi></p>
                        )}
                        {item.relatedRecordId && <p className="break-all text-xs text-muted-foreground">السجل المرتبط: <bdi>{item.relatedRecordId}</bdi></p>}
                        {item.correlationId && <p className="break-all text-xs text-muted-foreground">معرّف التتبع: <bdi>{item.correlationId}</bdi></p>}
                      </div>
                      <div className="flex flex-row flex-wrap justify-between gap-3 border-t border-border pt-3 text-xs text-muted-foreground sm:flex-col sm:justify-start sm:border-s-2 sm:border-t-0 sm:ps-4 sm:pt-0">
                        <time className="font-semibold text-foreground">{dateLabel(item.occurredAt)}</time>
                        <span className="break-all">المنفذ: <bdi>{item.actorUserId}</bdi></span>
                      </div>
                    </li>
                  ))}
                </ol>
              </CardContent>
            </Card>
          )}

          {data && data.items.length > 0 && (
            <div className="flex flex-col justify-between gap-3 rounded-xl border border-border bg-card px-4 py-3 sm:flex-row sm:items-center">
              <p className="text-xs text-muted-foreground">
                {data.hasMore ? "توجد أحداث أقدم من الصفحة الحالية." : "وصلت إلى نهاية النتائج المتاحة."}
                {" "}الحد الأقصى للعرض في الطلب الواحد {data.limit.toLocaleString("ar")}.
              </p>
              <div className="flex flex-wrap items-center gap-2">
                <Button variant="outline" size="sm" onClick={loadNewerPage} disabled={loading || filtersDirty || pageStack.length === 0}>
                  <ArrowRight aria-hidden="true" className="size-4" />
                  الأحدث
                </Button>
                <Button size="sm" onClick={() => void loadOlderPage()} disabled={loading || filtersDirty || !data.hasMore || !data.nextCursor}>
                  عرض الأحداث الأقدم
                  <ArrowLeft aria-hidden="true" className="size-4" />
                  <ArrowDown aria-hidden="true" className="size-3" />
                </Button>
              </div>
            </div>
          )}
        </section>

        <footer className="flex flex-col gap-2 border-t border-border pt-5 text-xs text-muted-foreground sm:flex-row sm:items-center sm:justify-between">
          <span>بوابة التعليم الوطنية · الإدارة الوطنية</span>
          <span>استقلال المؤسسات · الحوكمة · التكامل الآمن</span>
        </footer>
      </div>
    </main>
  );
}
