import styles from "./page.module.css";

const sections = [
  { id: "overview", label: "نظرة عامة", description: "ملخص مؤشرات المنظومة الوطنية" },
  { id: "institutions", label: "المؤسسات التعليمية", description: "السجل الوطني للمؤسسات وحالاتها" },
  { id: "hierarchy", label: "الهيكل الإداري", description: "الجهات والمناطق والوحدات الإدارية" },
  { id: "governance", label: "الحوكمة والصلاحيات", description: "السياسات والأدوار ونطاقات الوصول" },
];

export const metadata = {
  title: "الإدارة الوطنية",
  description: "واجهة الإدارة الوطنية لبوابة التعليم الوطنية.",
};

export default function NationalAdminPage() {
  return (
    <main className={styles.shell} aria-labelledby="admin-title">
      <aside className={styles.sidebar} aria-label="التنقل الرئيسي">
        <a className={styles.brand} href="#overview">
          <span className={styles.brandMark} aria-hidden="true">ن</span>
          <span>
            <strong>بوابة التعليم الوطنية</strong>
            <small>الإدارة الوطنية</small>
          </span>
        </a>
        <nav className={styles.navigation}>
          <p className={styles.navHeading}>مساحة العمل</p>
          {sections.map((section, index) => (
            <a
              className={index === 0 ? styles.navLinkActive : styles.navLink}
              href={`#${section.id}`}
              key={section.id}
              aria-current={index === 0 ? "page" : undefined}
            >
              <span className={styles.navNumber}>{String(index + 1).padStart(2, "0")}</span>
              {section.label}
            </a>
          ))}
        </nav>
        <div className={styles.sidebarFooter}>
          <span className={styles.environmentDot} aria-hidden="true" />
          <span>بيئة وطنية مستقلة</span>
        </div>
      </aside>

      <section className={styles.content} id="overview">
        <header className={styles.topbar}>
          <div>
            <p className={styles.breadcrumb}>بوابة التعليم الوطنية / الإدارة</p>
            <h1 id="admin-title">مركز الإدارة الوطنية</h1>
          </div>
          <span className={styles.phase}>NEG-021 · قيد التطوير</span>
        </header>

        <section className={styles.welcome} aria-labelledby="welcome-title">
          <div>
            <p className={styles.eyebrow}>مساحة الإشراف الوطني</p>
            <h2 id="welcome-title">إدارة المنظومة التعليمية من نقطة مركزية</h2>
            <p>
              واجهة موحدة للحوكمة والمتابعة، مع الحفاظ على ملكية المؤسسات لبياناتها
              وتطبيق الصلاحيات على مستوى واجهات الخدمات.
            </p>
          </div>
          <div className={styles.welcomeSeal} aria-hidden="true">تعليم<br />وطن</div>
        </section>

        <section className={styles.section} aria-labelledby="sections-title">
          <div className={styles.sectionHeading}>
            <div>
              <p className={styles.eyebrow}>الوحدات الإدارية</p>
              <h2 id="sections-title">مساحات العمل</h2>
            </div>
            <span className={styles.sectionCount}>04 وحدات مخططة</span>
          </div>
          <div className={styles.grid}>
            {sections.map((section, index) => (
              <article
                className={styles.moduleCard}
                id={section.id === "overview" ? undefined : section.id}
                key={section.id}
              >
                <span className={styles.cardIndex}>{String(index + 1).padStart(2, "0")}</span>
                <h3>{section.label}</h3>
                <p>{section.description}</p>
                <span className={styles.pending}>سيتم تفعيل الوحدة بعد ربط الصلاحيات والواجهات</span>
              </article>
            ))}
          </div>
        </section>

        <footer className={styles.footer}>
          <span>بوابة التعليم الوطنية</span>
          <span>الاستقلال المؤسسي · الحوكمة · التكامل الآمن</span>
        </footer>
      </section>
    </main>
  );
}
