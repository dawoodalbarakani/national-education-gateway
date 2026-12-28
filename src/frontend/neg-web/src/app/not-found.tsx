import Link from "next/link";

export default function NotFound() {
  return (
    <main className="page">
      <section className="hero" aria-labelledby="not-found-title">
        <p className="eyebrow">404</p>
        <h1 id="not-found-title">الصفحة غير موجودة</h1>
        <p className="description">
          قد يكون الرابط غير صحيح أو أن الصفحة لم تعد متاحة.
        </p>
        <Link className="home-link" href="/">
          العودة إلى الصفحة الرئيسية
        </Link>
      </section>
    </main>
  );
}
