// Reemplazo de variables compartido por el composer (navegador) y scripts/build.mjs (Node).
export const LANGS = ["en", "es"];
export const esc = (s = "") => String(s).replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
const BOLD = (s) => `<span style="color:#efe9df;font-weight:bold;">${s}</span>`;

// d: { company, role, first_name, stack, why_you, salary?, keyword?, to?, cv_by_email? }
export function fill(tpl, d, lang, html) {
  const es = lang === "es", t = (s) => String(s ?? "").trim(), e = html ? esc : (s) => s;
  const name = t(d.first_name), co = t(d.company), sal = t(d.salary), kw = t(d.keyword);
  const cvByEmail = d.cv_by_email ?? Boolean(t(d.to));
  const v = {
    HELLO: es ? "Hola" + (name ? " " + name : "") : "Hi " + (name || "there"),
    COMPANY: co, ROLE: t(d.role), FIRST_NAME: name, STACK: t(d.stack), WHY_YOU: t(d.why_you),
    SALARY: sal ? (es ? `Mi pretensión es de ${sal}. ` : `My expected compensation is ${sal}. `) : "",
    CV_LINE: cvByEmail ? (es ? "Te envié el CV por mail también." : "I've also sent my CV by email.")
                       : (es ? "Te adjunto el CV acá." : "I'm attaching my CV here."),
    KEYWORD: kw ? kw + "\n\n" : "",
  };
  let out = tpl.replaceAll("{{AT_COMPANY}}", co ? (es ? " en " : " at ") + (html ? BOLD(esc(co)) : co) : "");
  for (const [k, val] of Object.entries(v)) out = out.replaceAll(`{{${k}}}`, e(val));
  return out;
}
