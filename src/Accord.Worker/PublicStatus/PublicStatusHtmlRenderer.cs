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
              <meta name="color-scheme" content="light">
              <title>Service status</title>
              <style>
                :root { color-scheme: light; font-family: system-ui, sans-serif; color: #17212b; background: #f5f7fa; }
                body { margin: 0; }
                a { color: #075985; }
                a:focus-visible { outline: 3px solid #0b63ce; outline-offset: 3px; }
                header, main { max-width: 52rem; margin: 0 auto; padding: 1rem; }
                header { background: #fff; border-bottom: 1px solid #cbd5e1; }
                main { padding-top: 1.5rem; }
                h1 { margin-top: 0; }
                .updated { color: #334155; }
                table { width: 100%; border-collapse: collapse; background: #fff; }
                th, td { padding: .8rem; border: 1px solid #cbd5e1; text-align: left; }
                th { background: #eaf0f6; }
                .status { font-weight: 700; }
                .operational { color: #14532d; }
                .degraded { color: #713f12; }
                .outage { color: #7f1d1d; }
                @media (max-width: 32rem) {
                  header, main { padding: .75rem; }
                  th, td { padding: .6rem; }
                }
              </style>
            </head>
            <body>
              <header><a href="/">Accord</a></header>
              <main>
                <h1>Service status</h1>
                <p>Current status of publicly listed production services.</p>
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
            html.Append("""
                <table>
                  <caption>Public production service status</caption>
                  <thead><tr><th scope="col">Service</th><th scope="col">Status</th></tr></thead>
                  <tbody>
                """);
            foreach (var service in snapshot.Services)
            {
                var (cssClass, icon, label) = service.Status switch
                {
                    "Healthy" => ("operational", "&#10003;", "Operational"),
                    "Degraded" => ("degraded", "&#9888;", "Degraded"),
                    "Outage" => ("outage", "&#10007;", "Outage"),
                    _ => ("", "&#63;", "Unknown")
                };
                html.Append("<tr><th scope=\"row\">");
                html.Append(WebUtility.HtmlEncode(service.Name));
                html.Append("</th><td><span class=\"status ");
                html.Append(cssClass);
                html.Append("\"><span aria-hidden=\"true\">");
                html.Append(icon);
                html.Append("</span> ");
                html.Append(label);
                html.Append("</span></td></tr>");
            }
            html.Append("</tbody></table>");
        }

        html.Append("""
                <footer><p>Status data is provided for information only.</p></footer>
              </main>
            </body>
            </html>
            """);
        return new(html.ToString());
    }
}
