// Genera un HTML + un TXT + un DM por cada postulación de data/applications.json
// y arma el sitio (composer + assets) en dist/ para GitHub Pages.
// Cada postulación puede tener "lang": "en" (default) o "es".
import { readFileSync, writeFileSync, mkdirSync, cpSync, rmSync } from "node:fs";

const LANGS = ["en", "es"];
const sfx = (l) => (l === "en" ? "" : `.${l}`);
const esc = (s = "") => String(s).replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
const hello = (name, lang) => (lang === "es" ? `Hola${name ? " " + name : ""}` : `Hi ${name || "there"}`);
const fill = (tpl, d, lang, escape) => tpl
  .replaceAll("{{HELLO}}", escape(hello(d.first_name, lang)))
  .replaceAll("{{COMPANY}}", escape(d.company))
  .replaceAll("{{ROLE}}", escape(d.role))
  .replaceAll("{{FIRST_NAME}}", escape(d.first_name || ""))
  .replaceAll("{{STACK}}", escape(d.stack))
  .replaceAll("{{WHY_YOU}}", escape(d.why_you));

const tpl = {};
for (const l of LANGS) {
  tpl[l] = {
    html: readFileSync(`templates/email${sfx(l)}.html`, "utf8"),
    txt: readFileSync(`templates/email${sfx(l)}.txt`, "utf8"),
    dm: readFileSync(`templates/dm${sfx(l)}.txt`, "utf8"),
  };
}
const apps = JSON.parse(readFileSync("data/applications.json", "utf8"));

rmSync("dist", { recursive: true, force: true });
mkdirSync("dist/emails", { recursive: true });
for (const f of ["index.html", "tracker.html", "startups.html"]) cpSync(`site/${f}`, `dist/${f}`);
cpSync("data/startups.json", "dist/startups.json");
for (const l of LANGS) {
  writeFileSync(`dist/template${sfx(l)}.html`, tpl[l].html);
  writeFileSync(`dist/template${sfx(l)}.txt`, tpl[l].txt);
  writeFileSync(`dist/dm${sfx(l)}.txt`, tpl[l].dm);
}

const rows = [];
for (const a of apps) {
  const l = LANGS.includes(a.lang) ? a.lang : "en";
  writeFileSync(`dist/emails/${a.slug}.html`, fill(tpl[l].html, a, l, esc));
  writeFileSync(`dist/emails/${a.slug}.txt`, fill(tpl[l].txt, a, l, (s) => s || ""));
  writeFileSync(`dist/emails/${a.slug}.dm.txt`, fill(tpl[l].dm, a, l, (s) => s || ""));
  rows.push(`<li><a href="${a.slug}.html">${esc(a.company)} — ${esc(a.role)}</a> · <a href="${a.slug}.txt">txt</a> · <a href="${a.slug}.dm.txt">dm</a>${a.to ? ` · ${esc(a.to)}` : ""}</li>`);
}
writeFileSync("dist/emails/index.html", `<!doctype html><meta charset="utf-8"><body style="font-family:sans-serif;background:#0a0a0a;color:#efe9df;padding:24px"><h1>Emails generados</h1><ul>${rows.join("")}</ul>`);
console.log(`OK: ${apps.length} email(s) en dist/emails`);
