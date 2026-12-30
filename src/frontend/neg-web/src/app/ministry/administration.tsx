"use client";

import { useCallback, useState } from "react";

type Membership = {
  id: string;
  userId: string;
  username: string | null;
  role: "MinistryViewer" | "MinistryDataSteward" | "MinistryAdministrator";
  status: "Pending" | "Active" | "Suspended" | "Revoked";
  validFrom: string;
  expiresAt: string | null;
};

type Institution = {
  id: string;
  code: string;
  displayName: string;
  officialName: string;
  status: string;
  ownershipType: string;
  administrativeUnitId: string | null;
};

const roleValues = { MinistryViewer: 1, MinistryDataSteward: 2 } as const;
const statusValues = { Active: 1, Suspended: 2, Revoked: 3 } as const;

export function MinistryAdministration({ code }: { code: string }) {
  const [members, setMembers] = useState<Membership[]>([]);
  const [institutions, setInstitutions] = useState<Institution[]>([]);
  const [loading, setLoading] = useState(false);
  const [loaded, setLoaded] = useState(false);
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    setLoading(true); setError(""); setMessage("");
    try {
      const [membersResponse, institutionsResponse] = await Promise.all([
        fetch(`/api/v1/portal/ministries/${encodeURIComponent(code)}/administration/memberships`, { credentials: "include", cache: "no-store" }),
        fetch(`/api/v1/portal/ministries/${encodeURIComponent(code)}/administration/institutions`, { credentials: "include", cache: "no-store" }),
      ]);
      if (membersResponse.status === 403 || institutionsResponse.status === 403) throw new Error("هذه المساحة مخصصة للمسؤولين الوزاريين.");
      if (!membersResponse.ok || !institutionsResponse.ok) throw new Error("تعذر تحميل بيانات الإدارة.");
      const memberData = await membersResponse.json() as { memberships: Membership[] };
      const institutionData = await institutionsResponse.json() as { institutions: Institution[] };
      setMembers(memberData.memberships); setInstitutions(institutionData.institutions); setLoaded(true);
    } catch (cause) { setError(cause instanceof Error ? cause.message : "تعذر تحميل الإدارة."); }
    finally { setLoading(false); }
  }, [code]);

  async function update(member: Membership, change: { role?: keyof typeof roleValues; status?: keyof typeof statusValues }) {
    if (change.status === "Revoked" && !window.confirm(`تأكيد إلغاء عضوية ${member.username ?? "المستخدم"} نهائياً؟`)) return;
    setError(""); setMessage("");
    try {
      const response = await fetch(`/api/v1/portal/ministries/${encodeURIComponent(code)}/administration/memberships/${member.id}`, {
        method: "PATCH", credentials: "include", headers: { "Content-Type": "application/json", Accept: "application/json" },
        body: JSON.stringify({ role: change.role ? roleValues[change.role] : null, status: change.status ? statusValues[change.status] : null, reason: "Ministry administrator action" }),
      });
      if (response.status === 403) throw new Error("لا تملك صلاحية تنفيذ هذا التغيير.");
      if (response.status === 409) throw new Error("تعذر تنفيذ التغيير بسبب حالة العضوية أو تعارض في البيانات.");
      if (!response.ok) throw new Error("تعذر تحديث العضوية.");
      setMessage("تم تحديث العضوية وتسجيل العملية في سجل التدقيق.");
      await load();
    } catch (cause) { setError(cause instanceof Error ? cause.message : "تعذر تحديث العضوية."); }
  }

  return (
    <section className="hero" aria-labelledby="ministry-admin-title">
      <div className="home-actions">
        <div><p className="eyebrow">إدارة الصلاحيات والسجل</p><h2 id="ministry-admin-title">إدارة الوزارة</h2></div>
        <button type="button" onClick={() => void load()} disabled={loading}>{loading ? "جارٍ التحميل…" : loaded ? "تحديث البيانات" : "تحميل البيانات"}</button>
      </div>
      {error && <p role="alert">{error}</p>}
      {message && <p role="status">{message}</p>}
      <h3>أعضاء الوزارة</h3>
      {members.length === 0 && <p className="description">حمّل بيانات الإدارة لعرض العضويات.</p>}
      <div style={{ overflowX: "auto" }}>
        <table>
          <thead><tr><th>اسم المستخدم</th><th>الدور</th><th>الحالة</th><th>الإجراءات</th></tr></thead>
          <tbody>{members.map(member => <tr key={member.id}>
            <td><bdi>{member.username ?? member.userId}</bdi></td>
            <td>{member.role}</td><td>{member.status}</td>
            <td>
              {member.role !== "MinistryAdministrator" && member.status !== "Revoked" && <div className="home-actions">
                <button type="button" onClick={() => void update(member, { role: member.role === "MinistryViewer" ? "MinistryDataSteward" : "MinistryViewer" })}>
                  {member.role === "MinistryViewer" ? "ترقية إلى أمين بيانات" : "إرجاع إلى قارئ"}
                </button>
                {member.status === "Active"
                  ? <button type="button" onClick={() => void update(member, { status: "Suspended" })}>تعليق</button>
                  : member.status === "Suspended"
                    ? <button type="button" onClick={() => void update(member, { status: "Active" })}>استئناف</button>
                    : null}
                <button type="button" onClick={() => void update(member, { status: "Revoked" })}>إلغاء العضوية</button>
              </div>}
            </td>
          </tr>)}</tbody>
        </table>
      </div>
      <h3>المؤسسات التابعة ({institutions.length.toLocaleString("ar")})</h3>
      <div style={{ overflowX: "auto" }}>
        <table><thead><tr><th>الرمز</th><th>اسم المؤسسة</th><th>الملكية</th><th>الحالة</th></tr></thead>
          <tbody>{institutions.map(institution => <tr key={institution.id}>
            <td><bdi>{institution.code}</bdi></td><td>{institution.displayName || institution.officialName}</td>
            <td>{institution.ownershipType}</td><td>{institution.status}</td>
          </tr>)}</tbody>
        </table>
      </div>
      <p className="description">إدارة الربط القانوني للمؤسسات وتغيير السلطة المختصة تبقى ضمن صلاحيات سجل المنصة الوطنية، ولا يمكن للمسؤول الوزاري نقل مؤسسة إلى سلطة أخرى.</p>
    </section>
  );
}
