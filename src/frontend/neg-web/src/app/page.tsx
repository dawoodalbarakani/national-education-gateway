import { publicEnvironment } from "@/config/env";

export default function HomePage() {
  return (
    <main className="page">
      <section className="hero" aria-labelledby="page-title">
        <p className="eyebrow" lang="en">National Education Gateway</p>
        <h1 id="page-title">{publicEnvironment.appName}</h1>
        <p className="description">
          منصة وطنية موحدة تدعم استقلال المؤسسات التعليمية وتكاملها.
        </p>
        <span className="status" role="status">
          المنصة قيد التأسيس
        </span>
      </section>
    </main>
  );
}
