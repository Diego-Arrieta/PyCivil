namespace PyCivil.UI.Output;

/// <summary>
/// Built-in dark and light CSS themes for the pyCivil interactive output console.
/// </summary>
public static class OutputTheme
{
    /// <summary>
    /// Returns the CSS stylesheet matching the requested theme.
    /// </summary>
    public static string GetStylesheet(bool darkTheme) => darkTheme ? DarkCss : LightCss;

    private const string SharedCss = """
        * { box-sizing: border-box; }
        body {
            font-family: "Segoe UI", -apple-system, BlinkMacSystemFont, sans-serif;
            font-size: 13px;
            line-height: 1.5;
            margin: 0;
            padding: 16px 20px;
            color: var(--fg);
            background: var(--bg);
        }
        h1, h2, h3, h4 {
            margin: 14px 0 6px 0;
            font-weight: 600;
            line-height: 1.25;
        }
        h1 { font-size: 1.55em; border-bottom: 1px solid var(--border); padding-bottom: 6px; }
        h2 { font-size: 1.25em; }
        h3 { font-size: 1.08em; }
        p { margin: 6px 0; }
        pre {
            background: var(--surface);
            border: 1px solid var(--border);
            border-radius: 6px;
            padding: 10px 12px;
            overflow-x: auto;
            font-family: Consolas, "Cascadia Mono", monospace;
            font-size: 12px;
            margin: 8px 0;
        }
        code {
            font-family: Consolas, "Cascadia Mono", monospace;
            font-size: 0.94em;
            background: var(--surface);
            padding: 1px 4px;
            border-radius: 3px;
        }
        pre code { background: transparent; padding: 0; }
        .table-wrap { margin: 10px 0; overflow-x: auto; }
        .table-title { font-weight: 600; margin-bottom: 4px; color: var(--fg); }
        table {
            border-collapse: collapse;
            width: 100%;
            font-size: 12.5px;
            background: var(--surface);
            border: 1px solid var(--border);
            border-radius: 6px;
            overflow: hidden;
        }
        th, td {
            padding: 6px 10px;
            text-align: left;
            border-bottom: 1px solid var(--border);
        }
        th {
            background: var(--header-bg);
            font-weight: 600;
        }
        tr:last-child td { border-bottom: none; }
        tr:hover td { background: var(--hover); }
        a { color: var(--link); text-decoration: none; }
        a:hover { text-decoration: underline; }
        a.pycivil-link {
            display: inline-block;
            padding: 1px 7px;
            border-radius: 10px;
            background: var(--pill-bg);
            color: var(--link);
            border: 1px solid var(--pill-border);
            font-family: Consolas, "Cascadia Mono", monospace;
            font-size: 11.5px;
            text-decoration: none;
        }
        a.pycivil-link:hover {
            background: var(--pill-hover);
            text-decoration: none;
        }
        .divider {
            display: flex;
            align-items: center;
            margin: 14px 0;
            color: var(--muted);
            font-size: 11.5px;
            text-transform: uppercase;
            letter-spacing: 0.05em;
        }
        .divider::before, .divider::after {
            content: "";
            flex: 1;
            border-bottom: 1px solid var(--border);
        }
        .divider:not(:empty)::before { margin-right: 10px; }
        .divider:not(:empty)::after { margin-left: 10px; }
        .plain-output {
            margin: 2px 0;
            white-space: pre-wrap;
            font-family: Consolas, "Cascadia Mono", monospace;
            font-size: 12px;
        }
        .chart-card {
            background: var(--surface);
            border: 1px solid var(--border);
            border-radius: 6px;
            padding: 12px;
            margin: 10px 0;
        }
        .chart-card svg text { fill: var(--fg); font-family: "Segoe UI", sans-serif; }
        img { max-width: 100%; height: auto; border-radius: 4px; margin: 6px 0; }
        """;

    private const string DarkCss = """
        :root {
            --bg: #1e1e1e;
            --fg: #d4d4d4;
            --surface: #252526;
            --header-bg: #2d2d30;
            --border: #3c3c3c;
            --hover: #2f3338;
            --link: #4fc1ff;
            --muted: #9a9a9a;
            --pill-bg: #1f3447;
            --pill-border: #34658c;
            --pill-hover: #284660;
        }
        """ + SharedCss;

    private const string LightCss = """
        :root {
            --bg: #ffffff;
            --fg: #1e1e1e;
            --surface: #f7f7f8;
            --header-bg: #ececef;
            --border: #d5d5da;
            --hover: #eef2f6;
            --link: #0066b8;
            --muted: #66666e;
            --pill-bg: #e6f2fb;
            --pill-border: #9bc4e6;
            --pill-hover: #d2e7f7;
        }
        """ + SharedCss;
}
