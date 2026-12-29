import type { Metadata } from "next";
import NationalAdminWorkspace from "./workspace";

export const metadata: Metadata = {
  title: "الإدارة الوطنية",
  description: "واجهة الإدارة الوطنية والسجل الوطني للمؤسسات التعليمية.",
};

export default function NationalAdminPage() {
  return <NationalAdminWorkspace />;
}
