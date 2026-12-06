# Kododo Ways showcase

[![Demo](https://img.shields.io/badge/demo-live-brightgreen)](https://kododo.dev/showcase)

Demo App, a minimal sample app, and its admin panel at `/admin`, built from five Kododo libraries. It is not a product, only a way to show the libraries in one place.

| In the panel | Library | What the app does with it |
|---|---|---|
| Users | AuthWay | sign-in for users and administrators, roles and permissions, the account pages |
| Configuration | ConfigWay | the app's name and email, settings of the jobs and the `Banner` flag |
| Translations | CultureWay | every text of the home page in English, Polish and German |
| Scheduler | RunWay | background jobs, which read the settings, and recurring jobs |
| Monitor | MonitorWay | logs, traces, errors and metrics of the app |

The home page shows a few values that come from the panel. Below it a guide in five steps goes through the panel, each step with the few lines of code behind it. The panel is only for administrators; the sign-in page shows the demo account.

It runs live at [kododo.dev/showcase](https://kododo.dev/showcase). Every push to `main` deploys it.

## Running

```bash
docker run -d --name showcase-pg -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=showcase -p 5432:5432 postgres:17
dotnet run --project src/Showcase   # http://localhost:5095
```

| Setting | What it does |
|---|---|
| `ConnectionStrings__ShowcaseDB` | another database |
| `PathBase` | serves it under a prefix, e.g. `/showcase` |
| `Demo__Traffic` | a visit to the home page and a job now and then, so the scheduler and the monitor are not empty; on in `appsettings.json` |
| `Demo__Reset` | drops every schema of the database when it starts and stops at every full hour, for the public demo; the container's restart policy starts it again |

Sign in to the panel with `admin@demo.example` and `Demo-Passw0rd-2026`. `user@demo.example` has the same password and opens none of the Ways in the panel.

## Browser scenarios

```bash
npm i --no-save playwright
node src/Showcase/e2e/check.mjs http://localhost:5095 chrome   # chrome | msedge | firefox | webkit
```
