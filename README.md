# portfolio-email-kit

Plantilla de email (estética del portfolio) + generador + hosting de imágenes en GitHub Pages.

## Cómo funciona
- `templates/email.html` / `email.txt` (inglés) y `email.es.html` / `email.es.txt` (español): email completo con resumen, proyectos (Orbita Eventos, CompliA, Tuenti) y cómo trabajo.
- `templates/dm.txt` / `dm.es.txt`: mensaje privado corto para LinkedIn, para la recruiter de la búsqueda o cualquier otra.
- Variables: `{{HELLO}}` ("Hi Sarah" / "Hola Sarah", o "Hi there" / "Hola" si no hay nombre), `{{COMPANY}}`, `{{AT_COMPANY}}` (" en Empresa", o nada si no se sabe la empresa), `{{ROLE}}`, `{{STACK}}`, `{{WHY_YOU}}`, `{{SALARY}}` (pretensión, opcional), `{{KEYWORD}}` (palabra clave que pide la recruiter en el DM, opcional), `{{CV_LINE}}` ("te envié el CV por mail" o "te adjunto el CV acá").
- La lógica de variables está en `site/vars.js` y la usan el composer y el build.
- `data/applications.json`: una entrada por postulación (`"lang": "en"` o `"es"`, y opcionales `"to"`, `"salary"`, `"keyword"`, `"cv_by_email"`) → `npm run build` genera `dist/emails/<slug>.html`, `.txt` y `.dm.txt`.
- `site/index.html`: **composer** web. Elegís idioma, completás los campos, ves la vista previa y copiás el email (rico, HTML o texto), el asunto y el DM. Acepta los campos por URL (`?lang=es&company=...`) o una postulación entera con el link corto `?app=<slug>` (carga los datos de `applications.json` y muestra a quién mandarlo).

- `site/tracker.html`: **tracker** de postulaciones (contador diario vs meta de 15, follow-ups a los 6 días, exportar CSV / `applications.json`, backup). Cada fila tiene un botón *Email* que abre el composer con los datos ya cargados.

- `site/startups.html` + `data/startups.json`: lista de startups contratando (remoto, abiertas a Argentina), con botón *Cargar en tracker*.

## Uso diario
1. Abrí `https://toti-gauna.github.io/portfolio-email-kit/`.
2. Completá empresa, puesto, nombre, stack y una frase de por qué ellos.
3. `Copy email (rich)` → pegalo en el redactor de Gmail, poné el asunto y adjuntá el CV en PDF.

## Generar en lote
```bash
# agregá entradas a data/applications.json
npm run build
```

## Deploy
Cada push a `main` ejecuta `.github/workflows/pages.yml` y publica `dist/`.
Requiere Settings → Pages → Source: **GitHub Actions**.
