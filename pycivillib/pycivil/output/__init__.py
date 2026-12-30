"""Interactive HTML/Markdown output console wrapper (pyRevit-style API)."""

try:
    from html import escape as _html_escape
except ImportError:
    import cgi
    _html_escape = cgi.escape

from pycivil import get_builtin
from pycivil.output import linkmaker


class PyCivilOutputWindow(object):
    """Pythonic facade over the injected .NET IOutputHost instance."""

    def __init__(self, host):
        self._host = host

    def print_md(self, md_str):
        """Renders Markdown text (headings, lists, tables, code) as HTML."""
        if self._host is not None:
            self._host.PrintMarkdown(str(md_str))
        else:
            print(str(md_str))

    def print_html(self, html_str):
        """Appends raw HTML directly to the output console."""
        if self._host is not None:
            self._host.PrintHtml(str(html_str))
        else:
            print(str(html_str))

    def print_text(self, text):
        """Appends plain text preserving whitespace."""
        if self._host is not None:
            self._host.PrintText(str(text))
        else:
            print(str(text))

    def print_code(self, code_str, lang=""):
        """Appends a formatted code block."""
        if self._host is not None:
            self._host.PrintCode(str(code_str), str(lang))
        else:
            print(str(code_str))

    def print_table(self, table_data, columns=None, title=None, formats=None):
        """Renders a styled HTML table. Cells may contain HTML from linkify()."""
        rows = []
        for raw_row in table_data:
            formatted = []
            for idx, cell in enumerate(raw_row):
                if formats and idx < len(formats) and formats[idx]:
                    try:
                        formatted.append(formats[idx].format(cell))
                        continue
                    except Exception:
                        pass
                formatted.append("" if cell is None else str(cell))
            rows.append(formatted)

        headers = list(columns) if columns else None
        if self._host is not None:
            self._host.PrintTable(rows, headers, title)
        else:
            if title:
                print("=== {0} ===".format(title))
            if headers:
                print(" | ".join([str(h) for h in headers]))
            for row in rows:
                print(" | ".join(row))

    def print_image(self, image_path, alt="", width=None):
        """Embeds a local image file, HTTP URL, or data URI."""
        if self._host is not None:
            self._host.PrintImage(str(image_path), alt, width)

    def print_bar_chart(self, labels, values, title=None, unit=""):
        """Renders an offline inline SVG horizontal bar chart (no external CDN needed)."""
        labels_list = [str(x) for x in labels]
        values_list = [float(v) for v in values]
        if not labels_list or not values_list:
            return

        count = min(len(labels_list), len(values_list))
        max_val = max(values_list[:count]) if max(values_list[:count]) > 0 else 1.0
        row_h = 28
        top_pad = 30 if title else 10
        label_w = 180
        bar_area_w = 340
        svg_w = label_w + bar_area_w + 90
        svg_h = top_pad + count * row_h + 10

        parts = [
            '<div class="chart-card">',
            '<svg viewBox="0 0 {0} {1}" width="100%" xmlns="http://www.w3.org/2000/svg">'.format(svg_w, svg_h),
        ]
        if title:
            parts.append(
                '<text x="8" y="18" font-size="13" font-weight="600">{0}</text>'.format(
                    _html_escape(str(title))
                )
            )

        for i in range(count):
            y = top_pad + i * row_h
            val = values_list[i]
            bar_w = max(2.0, (val / max_val) * bar_area_w)
            lbl = _html_escape(labels_list[i])
            val_text = "{0:g}{1}".format(val, (" " + unit) if unit else "")

            parts.append(
                '<text x="{0}" y="{1}" font-size="12" text-anchor="end">{2}</text>'.format(
                    label_w - 10, y + 16, lbl
                )
            )
            parts.append(
                '<rect x="{0}" y="{1}" width="{2:.1f}" height="18" rx="3" fill="#2b88d8" />'.format(
                    label_w, y + 3, bar_w
                )
            )
            parts.append(
                '<text x="{0:.1f}" y="{1}" font-size="11.5">{2}</text>'.format(
                    label_w + bar_w + 8, y + 16, _html_escape(val_text)
                )
            )

        parts.append("</svg></div>")
        self.print_html("\n".join(parts))

    def linkify(self, obj_or_list, title=None, zoom=True):
        """Returns a clickable pycivil://select HTML pill link for one or more drawing entities."""
        return linkmaker.make_link(obj_or_list, title=title, zoom=zoom)

    def insert_divider(self, label=None):
        """Inserts a horizontal section divider."""
        if self._host is not None:
            self._host.InsertDivider(label)

    def next_page(self):
        """Creates a new page in the output console history."""
        if self._host is not None:
            self._host.NextPage()

    def clear(self):
        """Clears the active page."""
        if self._host is not None:
            self._host.Clear()

    def reset(self):
        """Alias for clear()."""
        self.clear()

    def freeze(self):
        """Defers UI updates until unfreeze() is called."""
        if self._host is not None:
            self._host.Freeze()

    def unfreeze(self):
        """Flushes deferred output and refreshes the console."""
        if self._host is not None:
            self._host.Unfreeze()

    def update_progress(self, current, max_value):
        """Updates the console progress bar."""
        if self._host is not None:
            self._host.UpdateProgress(float(current), float(max_value))

    def set_title(self, title):
        """Sets the output window title."""
        if self._host is not None:
            self._host.Title = str(title)

    def set_width(self, width):
        """Sets the output window width."""
        if self._host is not None:
            self._host.SetSize(float(width), 560.0)

    def set_height(self, height):
        """Sets the output window height."""
        if self._host is not None:
            self._host.SetSize(820.0, float(height))

    def show(self):
        """Displays and activates the output window."""
        if self._host is not None:
            self._host.Show()

    def close(self):
        """Hides/closes the output window."""
        if self._host is not None:
            self._host.Close()

    def save_html(self, file_path):
        """Saves the rendered HTML document to disk."""
        if self._host is not None:
            self._host.SaveHtml(str(file_path))

    def get_html(self):
        """Returns the full rendered HTML document string."""
        if self._host is not None:
            return self._host.GetHtml()
        return ""


def get_output():
    """Returns a PyCivilOutputWindow bound to the current script execution."""
    return PyCivilOutputWindow(get_builtin("__output__", None))
