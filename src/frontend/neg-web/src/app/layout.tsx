import type { Metadata } from "next";
import { publicEnvironment } from "@/config/env";
import "./globals.css";

export const metadata: Metadata = {
  title: {
    default: publicEnvironment.appName,
    template: `%s | ${publicEnvironment.appName}`,
  },
  description: "منصة وطنية موحدة تدعم استقلال المؤسسات التعليمية وتكاملها.",
  applicationName: publicEnvironment.appName,
};

export default function RootLayout({
  children,
}: Readonly<{
  children: React.ReactNode;
}>) {
  return (
    <html lang="ar" dir="rtl">
      <body>{children}</body>
    </html>
  );
}
