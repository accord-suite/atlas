using System.Globalization;
using System.Net;
using System.Text;
using Accord.Shared.Inventory;

namespace Accord.Worker.PublicStatus;

public sealed class PublicStatusHtmlRenderer
{
    public PublicStatusArtifact Render(PublicStatusPreviewResponse snapshot)
    {
        var generatedAt = snapshot.GeneratedAt.ToUniversalTime();
        var timestamp = generatedAt.ToString("O", CultureInfo.InvariantCulture);
        var readableTimestamp = generatedAt.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
        var html = new StringBuilder("""
            <!doctype html>
            <html lang="en">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <meta name="color-scheme" content="dark">
              <title>Service status</title>
              <style>
                :root { font: 1rem/1.5 system-ui, sans-serif; color: #edf2f7; background: #15171a; }
                main { max-width: 860px; margin: 2rem auto; padding: 0 1rem; overflow-wrap: anywhere; }
                h1, h2 { margin: .2rem 0 .9rem; }
                p { color: #b7c0cc; }
                .component-status-banner, li { display: flex; flex-wrap: wrap; justify-content: space-between; gap: .5rem 1rem; padding: .85rem 1rem; }
                .component-status-banner { border: 1px solid currentColor; border-radius: .5rem; }
                .operational { color: #b9f4ce; --fill: #173a2b; }
                .degraded { color: #ffe3a3; --fill: #473719; }
                .outage { color: #ffd1ce; --fill: #4a2529; }
                .unknown { color: #e2e8f0; --fill: #303842; }
                .component-status-banner { background: var(--fill); }
                section { margin: 1.3rem 0; padding: 1rem; background: #1d2025; border: 1px solid #414750; border-radius: .65rem; }
                ul { padding: 0; margin: 0; border: 1px solid #525a65; border-radius: .45rem; }
                li + li { border-top: 1px solid #525a65; }
                .component-status-label { font-weight: 650; }
              </style>
            </head>
            <body>
              <main>
                <p>Accord</p>
                <h1>Service status</h1>
                <p class="updated">Last updated: <time datetime="
            """);
        html.Append(WebUtility.HtmlEncode(timestamp));
        html.Append("\">");
        html.Append(WebUtility.HtmlEncode(readableTimestamp));
        html.Append("</time></p>");

        if (snapshot.Services.Count == 0)
        {
            html.Append("<p>No public production services are currently listed.</p>");
        }
        else
        {
            var summary = PublicStatusPresentation.Summary(snapshot);
            html.Append($"<div class=\"component-status-banner {summary.ClassName}\"><strong>{summary.Heading}</strong><span>{summary.Count}</span></div>");
            html.Append("<section><h2>Production services</h2><ul class=\"component-status-list\">");
            foreach (var service in PublicStatusPresentation.Ordered(snapshot))
            {
                var status = PublicStatusPresentation.Describe(service.Status);
                html.Append("<li>");
                html.Append(WebUtility.HtmlEncode(service.Name));
                html.Append($" <span class=\"component-status-label {status.ClassName}\">{status.Label}</span></li>");
            }
            html.Append("</ul></section>");
        }

        html.Append("""
              </main>
            </body>
            </html>
            """);
        return new(html.ToString());
    }
}
