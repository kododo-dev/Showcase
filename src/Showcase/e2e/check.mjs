// Browser scenarios against a running showcase (fresh database):
//   node check.mjs http://localhost:5095 [chrome|msedge|firefox|webkit]
// Needs the playwright package (npm i --no-save playwright); firefox and webkit need `npx playwright install`.
import { chromium, firefox, webkit } from 'playwright';

const base = process.argv[2].replace(/\/$/, '');
const which = process.argv[3] ?? 'chrome';
const browser = which === 'firefox' ? await firefox.launch() : which === 'webkit' ? await webkit.launch() : await chromium.launch({ channel: which });

const results = [];
const record = (name, ok, detail = '') => results.push({ name, ok, detail });
const visible = (locator) => locator.first().waitFor({ timeout: 10000 }).then(() => true, () => false);
const hash = (page) => new URL(page.url()).hash;

async function open(contextOptions = {}) {
  const context = await browser.newContext({ locale: 'en-US', colorScheme: 'light', ...contextOptions });
  const page = await context.newPage();
  const errors = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => { if (m.type() === 'error' && !m.text().startsWith('Failed to load resource')) errors.push(m.text()); });
  page.on('response', (r) => { if (r.status() >= 400 && !r.url().endsWith('/favicon.ico')) errors.push(`${r.status()} ${r.url()}`); });
  return { context, page, errors };
}

async function signIn(page) {
  await page.getByTestId('demo-account').getByRole('button', { name: 'Fill in' }).click();
  await page.getByRole('button', { name: 'Sign in', exact: true }).click();
}

async function fieldWithValue(page, value) {
  const fields = page.locator('main input:not([type=checkbox]):not([type=hidden]), main textarea');
  await fields.first().waitFor();
  const index = await fields.evaluateAll((els, v) => els.findIndex((e) => e.value === v), value);
  return index >= 0 ? fields.nth(index) : null;
}

async function save(page, api) {
  const [response] = await Promise.all([
    page.waitForResponse((r) => r.url().endsWith(api) && r.request().method() === 'POST'),
    page.getByRole('button', { name: /^(Save|Zapisz)$/ }).last().click(),
  ]);
  return response.status();
}

async function change(page, url, api, from, to) {
  await page.goto(url);
  const field = await fieldWithValue(page, from).catch(() => null);
  if (!field) return;
  await field.fill(to);
  await save(page, api);
}

// A request of the panel's API with the cookies of the context, as Way.Shell's createApi sends it.
const panelApi = (context, name, data = {}) =>
  context.request.post(`${base}/auth/api/${name}`, { data, headers: { 'X-Requested-With': 'XMLHttpRequest' } });

const APP = 'Demo App';
const TITLE = 'Hello from {0}';
const menuTexts = (page) => page.locator('nav .MuiListItemText-primary').allTextContents();
const hints = (page) => page.locator('nav .MuiListItemText-secondary').allTextContents();

{
  const { context, page, errors } = await open();
  try {
    await page.goto(`${base}/`);
    record('home page: name from ConfigWay', await visible(page.getByTestId('app-name').filter({ hasText: APP })));
    record('home page: text from CultureWay', await visible(page.getByTestId('title').filter({ hasText: `Hello from ${APP}` })));
    record('home page: banner behind a ConfigWay feature flag', await visible(page.getByTestId('banner')));
    record('home page: the demo bar says it is not a product', await visible(page.getByText('Demo App is not a product')));
    record('home page: guide in 5 steps', (await page.locator('.steps > li').count()) === 5);
    const links = await page.locator('a').evaluateAll((as) => as.map((a) => a.getAttribute('href')));
    record('home page: no links to the Ways on their own pages', !links.some((h) => /^(config|translations|scheduler|monitor)\//.test(h ?? '')), links.join(' '));
    await page.getByRole('link', { name: 'pl', exact: true }).click();
    record('home page in Polish', await visible(page.getByTestId('title').filter({ hasText: 'Witaj w' })));
    await page.getByRole('link', { name: 'en', exact: true }).click();

    await page.getByRole('link', { name: 'Open the panel' }).click();
    record('panel asks to sign in first', await visible(page.getByRole('heading', { name: 'Sign in' })), page.url());
    record('sign-in page with the name of the app', await visible(page.getByText(APP).first()));
    await signIn(page);
    record('panel opens after signing in', (await visible(page.getByRole('heading', { name: 'Overview' }))) && hash(page) === '#/auth/', page.url());
    record('title of the app', (await page.title()).includes(APP), await page.title());
    const ways = (await menuTexts(page)).filter((t) => ['Users', 'Configuration', 'Translations', 'Scheduler', 'Monitor'].includes(t));
    record('panel lists the five Ways', ways.join(',') === 'Users,Configuration,Translations,Scheduler,Monitor', ways.join(','));
    record('menu says which library makes which page', (await hints(page)).join(',') === 'AuthWay,ConfigWay,CultureWay,RunWay,MonitorWay', (await hints(page)).join(','));
    record('notice of the public demo', await visible(page.getByTestId('shell-notice')));
    record('signed-in user at the bottom of the menu', await visible(page.getByText('admin@demo.example')));

    await page.goto(`${base}/admin/#/config/section/App`);
    const name = await fieldWithValue(page, APP);
    record('ConfigWay field in the panel', !!name);
    if (name) {
      await name.fill('My Demo');
      record('ConfigWay saves from the panel', (await save(page, '/config/api/UpdateConfiguration')) < 300);
    }

    await page.goto(`${base}/admin/#/translations/ns/HomePage`);
    const title = await fieldWithValue(page, TITLE);
    record('CultureWay translation in the panel', !!title);
    if (title) {
      await title.fill('Welcome to {0}');
      record('CultureWay saves from the panel', (await save(page, '/translations/api/UpdateTranslations')) < 300);
    }

    await page.goto(`${base}/?culture=en`);
    record('home page shows the name saved in ConfigWay', await visible(page.getByTestId('app-name').filter({ hasText: 'My Demo' })));
    record('home page shows the text saved in CultureWay', await visible(page.getByTestId('title').filter({ hasText: 'Welcome to My Demo' })));
    record('home page shows who is signed in (AuthWay)', await visible(page.getByTestId('signed-in').filter({ hasText: 'admin@demo.example' })));
    await page.getByRole('button', { name: 'Send a report' }).click();
    record('home page schedules a RunWay job', await visible(page.getByRole('status').filter({ hasText: 'Scheduled' })));

    await page.goto(`${base}/admin/#/scheduler/`);
    record('RunWay in the panel', await visible(page.getByRole('heading', { name: 'Overview' })));
    await page.getByTestId('way-menu').getByText('Recurring jobs').click();
    record('recurrences registered by the app', (await visible(page.getByText('cleanup'))) && (await visible(page.getByText('sync', { exact: true }))), page.url());

    await page.goto(`${base}/admin/#/monitor/logs`);
    record("MonitorWay shows the job's log", await visible(page.getByText(/Report sent|Report: part|Report not sent/).first()));
    await page.goto(`${base}/admin/#/monitor/traces`);
    record('MonitorWay shows the trace of the home page', await visible(page.getByText('GET /', { exact: true })));
    const panelTraces = await page.getByText(/GET \/admin|POST \/config\/api|POST \/auth\/api/).count();
    record('MonitorWay leaves out the requests of the panel', panelTraces === 0, `${panelTraces}`);
    record('no errors', errors.length === 0, errors.join(' | '));
  } finally {
    // Put the demo back as it was.
    await change(page, `${base}/admin/#/config/section/App`, '/config/api/UpdateConfiguration', 'My Demo', APP).catch(() => {});
    await change(page, `${base}/admin/#/translations/ns/HomePage`, '/translations/api/UpdateTranslations', 'Welcome to {0}', TITLE).catch(() => {});
  }

  await page.goto(`${base}/admin/`);
  await page.getByRole('button', { name: /Sign out|Wyloguj/ }).click();
  await page.waitForURL((url) => !url.pathname.includes('/admin'));
  await page.goto(`${base}/admin/`);
  record('signing out closes the panel', await visible(page.getByRole('heading', { name: 'Sign in' })), page.url());
  await context.close();
}

{
  // Registration is off in the demo: the seeded user account stands for someone without the Admin role.
  const { context, page } = await open();
  await page.goto(`${base}/`);
  await page.getByRole('link', { name: 'Sign in' }).click();
  record('registration is off', !(await page.getByRole('link', { name: 'Create an account' }).count()), page.url());
  await page.getByLabel('Email').fill('user@demo.example');
  await page.getByLabel('Password', { exact: true }).fill('Demo-Passw0rd-2026');
  await page.getByRole('button', { name: 'Sign in', exact: true }).click();
  await page.goto(`${base}/`);
  record('user account: signed in on the home page', await visible(page.getByTestId('user')), page.url());
  await page.getByRole('button', { name: 'Send a report' }).click();
  record('user account: cannot send a report', await visible(page.getByRole('status').filter({ hasText: 'Sign in as the administrator first' })));
  // A POST, as the panel sends it: the API takes no GET.
  const panel = await panelApi(context, 'GetUsers');
  record('user account: no access to the panel', panel.status() === 403, `${panel.status()}`);
  await context.close();
}

{
  // The demo administrator's password is public, so the panel's API leaves the demo accounts, their roles and the
  // settings of signing in as they are. Reading stays.
  const { context, page } = await open();
  await page.goto(`${base}/admin/`);
  await signIn(page);
  await visible(page.getByRole('heading', { name: 'Overview' }));
  const users = await (await panelApi(context, 'GetUsers', { search: 'demo.example' })).json().catch(() => ({ items: [] }));
  const id = (email) => users.items?.find((u) => u.email === email)?.id;
  const admin = id('admin@demo.example');
  const user = id('user@demo.example');
  const roles = await (await panelApi(context, 'GetRoles')).json().catch(() => []);
  const adminRole = roles.find?.((r) => r.name === 'Admin')?.id;
  record('panel API: finds the demo accounts and the Admin role', !!admin && !!user && !!adminRole, `${admin} ${user} ${adminRole}`);
  // The panel asks for the password before an important change (428). The password is public, so the guard has to
  // refuse after the confirmation too.
  const confirm = await panelApi(context, 'Confirm', { password: 'Demo-Passw0rd-2026' });
  record('panel API: the administrator confirms the password', confirm.ok(), `${confirm.status()}`);
  for (const [name, data] of [
    ['CreatePasswordLink', { id: admin }],
    ['SendPasswordLink', { id: user }],
    ['SetUserRoles', { id: admin, roles: [] }],
    ['UpdateUser', { id: user, userName: 'someone@demo.example', email: 'someone@demo.example', emailConfirmed: true }],
    ['LockUser', { id: user }],
    ['ResetTwoFactor', { id: user }],
    ['SignOutEverywhere', { id: admin }],
    ['CreateUser', { userName: 'someone', email: 'admin@demo.example', emailConfirmed: true }],
    ['RenameRole', { id: adminRole, name: 'Root' }],
    ['DeleteRole', { id: adminRole }],
    ['SaveLoginSettings', { allowRegistration: true, requireConfirmedEmail: false, passwordLength: 8, maxFailedAttempts: 5, lockoutMinutes: 5, reauthenticationMinutes: 10 }],
    ['DeleteUser', { id: user }],
  ]) {
    const response = await panelApi(context, name, data);
    record(`panel API: ${name} is refused`, response.status() === 403, `${response.status()} ${(await response.text()).slice(0, 120)}`);
  }
  const read = await panelApi(context, 'GetUser', { id: user });
  record('panel API: a demo account can still be read', read.ok(), `${read.status()}`);
  await context.close();
}

{
  // Everyone shares the demo accounts, so they cannot change how they sign in.
  const { context, page } = await open();
  await page.goto(`${base}/account/password`);
  await signIn(page);
  await page.goto(`${base}/account/password`);
  for (const field of await page.locator('input[type=password]').all()) await field.fill('Changed-Passw0rd-2026');
  const [response] = await Promise.all([
    page.waitForResponse((r) => r.request().method() === 'POST'),
    page.getByRole('button', { name: 'Change the password' }).click(),
  ]);
  record('demo account: password stays', response.status() === 403 && (await visible(page.getByRole('heading', { name: 'Not in the demo' }))), `${response.status()}`);
  await context.close();

  const head = await fetch(`${base}/`, { method: 'HEAD' });
  record('HEAD / answers 200', head.status === 200, `${head.status}`);
  record('security headers', head.headers.get('x-content-type-options') === 'nosniff' && head.headers.get('x-frame-options') === 'SAMEORIGIN'
    && (head.headers.get('content-security-policy') ?? '').includes('frame-ancestors'), [...head.headers.keys()].join(' '));
}

{
  const { context, page } = await open({ viewport: { width: 390, height: 800 } });
  await page.goto(`${base}/admin/`);
  await signIn(page);
  await visible(page.getByRole('heading', { name: 'Overview' }));
  await page.getByRole('button', { name: 'Open menu' }).click();
  await page.locator('nav').getByText('Scheduler').click();
  const closed = await page.locator('nav').waitFor({ state: 'hidden', timeout: 5000 }).then(() => true, () => false);
  record('phone: choosing a Way closes the menu', closed && hash(page).startsWith('#/scheduler/'), page.url());
  const wide = await page.evaluate(() => document.documentElement.scrollWidth);
  record('phone: nothing wider than the screen', wide <= 390, `${wide}`);
  await page.goto(`${base}/`);
  const app = await page.evaluate(() => document.documentElement.scrollWidth);
  record('phone: the home page fits the screen', app <= 390, `${app}`);
  await context.close();
}

await browser.close();
const failed = results.filter((r) => !r.ok);
for (const r of results) console.log(`${r.ok ? 'ok  ' : 'FAIL'} ${r.name}${r.detail ? `: ${r.detail}` : ''}`);
console.log(`\n${which} ${base}: ${results.length - failed.length}/${results.length} ok`);
process.exit(failed.length ? 1 : 0);
