using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Localization;

namespace Kododo.Showcase;

internal sealed class HomePage
{
    public const string Accent = "#0f766e";

    public const string Logo = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="#0f766e" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="4.5" width="18" height="16" rx="3"/><path d="M3 9.5h18M8 2.5v4M16 2.5v4M8.5 15l2.5 2.5 4.5-4.5"/></svg>""";

    public static string Render(string basePath, AppOptions options, IStringLocalizer<HomePage> text, string culture, bool banner, string? user)
    {
        string T(string key, params object[] args) => WebUtility.HtmlEncode(Format(text, key, args));
        string Row(string label, string value, string library, string testId) =>
            $"""<div class="row"><dt>{T(label)}</dt><dd data-testid="{testId}">{value}</dd><dd class="from">{library}</dd></div>""";

        var languages = string.Concat(new[] { "en", "pl", "de" }.Select(c =>
            c == culture ? $"""<strong aria-current="true">{c}</strong>""" : $"""<a href="?culture={c}">{c}</a>"""));
        var account = user is null
            ? $"""<a class="account" href="account/login">{T("SignIn")}</a>"""
            : $"""<a class="account" href="account" data-testid="user">{T("MyAccount")}</a><form method="post" action="sign-out"><button>{T("SignOut")}</button></form>""";
        var rows = string.Concat(
            Row("Name", WebUtility.HtmlEncode(options.Name), "ConfigWay", "app-name"),
            Row("Language", WebUtility.HtmlEncode(CultureInfo.GetCultureInfo(culture).NativeName), "CultureWay", "language"),
            Row("SignedInAs", user is null ? T("Nobody") : WebUtility.HtmlEncode(user), "AuthWay", "signed-in"));
        var bannerHtml = banner ? $"""<p class="banner" data-testid="banner">{T("Banner")}</p>""" : "";

        string Step(int number, string library, string code, string extra = "") => $"""
                      <li class="step">
                        <span class="number" aria-hidden="true">{number}</span>
                        <div>
                          <h3>{T($"Step{number}Title")}</h3>
                          <p class="desc">{T($"Step{number}Text")}</p>
                          {extra}
                          <p class="lib"><code>Kododo.{library}</code> {T($"Lib{number}")}</p>
                        </div>
                        <pre><code>{WebUtility.HtmlEncode(code)}</code></pre>
                      </li>
            """;
        var jobs = $"""
                          <div class="jobs">
                            <button data-job="report">{T("Report")}</button>
                            <button data-job="sync">{T("Sync")}</button>
                          </div>
                          <p id="status" role="status"></p>
            """;
        var steps = string.Concat(
            Step(1, "AuthWay", "builder.AddAuthWay<AppUser, Guid>(x => x.AddAccountPages());\napp.UseWayShell(\"/admin\").RequireAuthorization();"),
            Step(2, "ConfigWay", "x.AddOptions<AppOptions>(\"App\");\nx.AddFeatureFlags();\n// then: IOptionsSnapshot<AppOptions>"),
            Step(3, "CultureWay", "x.AddEditor();\n// then: IStringLocalizer<HomePage>\ntext[\"Title\", options.Name]"),
            Step(4, "RunWay", "await runway.Job(new ReportJob())\n    .ScheduleAsync(ct);", jobs),
            Step(5, "MonitorWay", "builder.AddMonitorWay(x => x.AddUi());\n// an exporter of OpenTelemetry\nt.AddMonitorWay();"));

        return $$"""
            <!doctype html>
            <html lang="{{culture}}">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width,initial-scale=1">
              <base href="{{WebUtility.HtmlEncode(basePath)}}">
              <title>{{WebUtility.HtmlEncode(options.Name)}}</title>
              <link rel="icon" href="logo.svg" type="image/svg+xml">
              <style>
                :root{--bg:#f6f7f9;--card:#fff;--ink:#1c1f24;--muted:#565d68;--line:#e0e2e6;--accent:{{Accent}};--soft:#e3f1ef;--demo:#14262a}
                *{box-sizing:border-box}
                html{-webkit-text-size-adjust:100%}
                body{margin:0;font:16px/1.6 Inter,system-ui,-apple-system,'Segoe UI',Roboto,sans-serif;background:var(--bg);color:var(--ink)}
                a{color:inherit}
                .wrap{max-width:1120px;margin:0 auto;padding:0 20px}
                button{font:inherit;font-size:.875rem;padding:8px 14px;min-height:40px;border-radius:8px;border:1px solid #9aa1ab;background:var(--card);color:var(--ink);cursor:pointer}
                button:hover{border-color:var(--accent);color:var(--accent)}

                .demo-bar{background:var(--demo);color:#dce7e5;font-size:.875rem}
                .demo-bar .wrap{display:flex;align-items:center;gap:16px;padding-top:10px;padding-bottom:10px;flex-wrap:wrap}
                .demo-bar p{margin:0;flex:1 1 420px}
                .badge{display:inline-block;font-size:.7rem;font-weight:700;letter-spacing:.08em;text-transform:uppercase;background:#b9e3dc;color:var(--demo);border-radius:4px;padding:2px 6px;margin-right:8px}
                .panel{display:inline-flex;align-items:center;white-space:nowrap;background:#b9e3dc;color:var(--demo);font-weight:600;text-decoration:none;padding:7px 14px;border-radius:999px}
                .panel:hover{background:#fff}

                header.site{background:var(--card);border-bottom:1px solid var(--line)}
                header.site .wrap{display:flex;align-items:center;gap:16px;min-height:64px;flex-wrap:wrap}
                .brand{display:flex;align-items:center;gap:10px;margin:0;font-size:1.2rem;font-weight:700;flex:1}
                .brand svg{width:28px;height:28px}
                .languages{display:flex;gap:4px;font-size:.8rem;text-transform:uppercase;letter-spacing:.05em}
                .languages a,.languages strong{padding:4px 8px;border-radius:6px;text-decoration:none}
                .languages a{color:var(--muted)}
                .languages strong{background:var(--ink);color:#fff}
                .account{font-size:.875rem;font-weight:500;text-decoration:none;border:1px solid #9aa1ab;border-radius:8px;padding:8px 14px}
                header.site form{margin:0}

                main.app{padding:40px 0 56px}
                main.app h1{margin:0;font-size:2rem;line-height:1.2;letter-spacing:-.01em}
                .lead{margin:8px 0 24px;color:var(--muted);max-width:38em}
                .card{background:var(--card);border:1px solid var(--line);border-radius:12px}
                dl.values{margin:0;max-width:640px}
                .row{display:grid;grid-template-columns:140px minmax(0,1fr) auto;gap:12px;align-items:center;padding:12px 16px;border-top:1px solid var(--line)}
                .row:first-child{border-top:0}
                dt{color:var(--muted);font-size:.9rem}
                dd{margin:0;font-weight:500;overflow-wrap:anywhere}
                dd.from{font:.75rem ui-monospace,'Cascadia Mono',Consolas,monospace;color:var(--muted);font-weight:400}
                .banner{margin:0 0 20px;max-width:640px;background:var(--soft);color:#0b4f49;border-radius:10px;padding:12px 16px;font-size:.95rem}

                .guide{background:var(--demo);color:#dce7e5;padding:56px 0 64px}
                .guide .label{margin:0;font-size:.75rem;font-weight:700;letter-spacing:.08em;text-transform:uppercase;color:#b9e3dc}
                .guide h2{margin:6px 0 8px;font-size:1.75rem;font-weight:600;color:#fff}
                .guide .lead{margin:0 0 28px;max-width:42em;color:#a9bdb9}
                .steps{list-style:none;margin:0;padding:0;display:flex;flex-direction:column;gap:12px}
                .step{background:var(--card);color:var(--ink);border-radius:12px;padding:20px;display:grid;grid-template-columns:40px minmax(0,1fr) minmax(0,1fr);gap:20px;align-items:start}
                .step .number{width:32px;height:32px;border-radius:50%;background:var(--accent);color:#fff;display:flex;align-items:center;justify-content:center;font-weight:600}
                .step h3{margin:0 0 4px;font-size:1.05rem}
                .step .desc{margin:0 0 8px;color:var(--muted);font-size:.95rem}
                .step .lib{margin:0;font-size:.825rem}
                .step .lib code{font:.8rem ui-monospace,'Cascadia Mono',Consolas,monospace;background:var(--soft);padding:2px 6px;border-radius:4px}
                .step pre{margin:0;background:var(--demo);color:#dce7e5;border-radius:8px;padding:12px 14px;overflow-x:auto;font:.8rem/1.6 ui-monospace,'Cascadia Mono',Consolas,monospace}
                .jobs{display:flex;flex-wrap:wrap;gap:8px;margin-bottom:10px}
                #status:empty{display:none}
                #status{margin:0 0 8px;color:var(--accent);font-size:.875rem;font-weight:600}
                .guide .source{margin:24px 0 0;color:#a9bdb9;font-size:.875rem}
                .guide .source a{color:#b9e3dc}

                footer.site{padding:28px 0 40px;color:var(--muted);font-size:.875rem}
                footer.site p{margin:0}

                @media (max-width:820px){.step{grid-template-columns:1fr}.step .number{display:none}.row{grid-template-columns:1fr auto}.row dt{grid-column:1/-1} }
              </style>
            </head>
            <body>
              <div class="demo-bar">
                <div class="wrap">
                  <p><span class="badge">Demo</span>{{T("Intro")}}</p>
                  <a href="#guide" style="color:#dce7e5">{{T("Guide")}}</a>
                  <a class="panel" href="admin/">{{T("OpenPanel")}}</a>
                </div>
              </div>

              <header class="site">
                <div class="wrap">
                  <p class="brand">{{Logo}}<span data-testid="brand">{{WebUtility.HtmlEncode(options.Name)}}</span></p>
                  <nav class="languages" aria-label="Language">{{languages}}</nav>
                  {{account}}
                </div>
              </header>

              <main class="app">
                <div class="wrap">
                  {{bannerHtml}}
                  <h1 data-testid="title">{{T("Title", options.Name)}}</h1>
                  <p class="lead">{{T("Lead")}}</p>
                  <dl class="card values">{{rows}}</dl>
                </div>
              </main>

              <section class="guide" id="guide" aria-labelledby="guide-title">
                <div class="wrap">
                  <p class="label">{{T("GuideLabel")}}</p>
                  <h2 id="guide-title">{{T("Guide")}}</h2>
                  <p class="lead">{{T("GuideText")}}</p>
                  <ol class="steps">
            {{steps}}
                  </ol>
                  <p class="source">{{T("Source")}} <a href="https://github.com/kododo-dev/Showcase">github.com/kododo-dev/Showcase</a></p>
                </div>
              </section>

              <footer class="site">
                <div class="wrap">
                  <p data-testid="questions">{{T("Questions", options.SupportEmail)}}</p>
                </div>
              </footer>

              <script>
                for (const button of document.querySelectorAll('button[data-job]'))
                  button.addEventListener('click', async () => {
                    // The header makes the cookie answer 401 or 403 instead of redirecting to the sign-in page.
                    const response = await fetch('jobs/' + button.dataset.job, { method: 'POST', headers: { 'X-Requested-With': 'XMLHttpRequest' } });
                    document.getElementById('status').textContent =
                      response.ok ? {{JsonSerializer.Serialize(text["Scheduled"].Value)}}
                      : response.status === 401 || response.status === 403 ? {{JsonSerializer.Serialize(text["NotAllowed"].Value)}}
                      : response.status === 429 ? {{JsonSerializer.Serialize(text["TooMany"].Value)}}
                      : response.status + ' ' + response.statusText;
                  });
              </script>
            </body>
            </html>
            """;
    }

    // Visitors edit the translations, so a value can have placeholders the page does not fill.
    private static string Format(IStringLocalizer text, string key, object[] args)
    {
        if (args.Length == 0)
            return text[key].Value;
        try
        {
            return text[key, args].Value;
        }
        catch (FormatException)
        {
            return text[key].Value;
        }
    }
}
