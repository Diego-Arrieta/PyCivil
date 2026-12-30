"""Builds pycivil:// interactive hyperlinks for AutoCAD and Civil 3D entities."""

try:
    from urllib.parse import quote as _url_quote
except ImportError:
    from urllib import quote as _url_quote

try:
    from html import escape as _html_escape
except ImportError:
    import cgi
    _html_escape = cgi.escape


def extract_handle(obj):
    """Extracts a hexadecimal AutoCAD handle string from an Entity, ObjectId, Handle, or str."""
    if obj is None:
        return None

    if isinstance(obj, str):
        value = obj.strip()
        return value if value else None

    # AutoCAD ObjectId exposes .Handle
    if hasattr(obj, "Handle"):
        try:
            return str(obj.Handle)
        except Exception:
            pass

    # Fallback for Handle objects or numeric values
    text = str(obj).strip()
    return text if text else None


def make_link(obj_or_list, title=None, zoom=True):
    """Returns an HTML pill anchor pointing to pycivil://select for one or more entities."""
    if isinstance(obj_or_list, (list, tuple, set)):
        items = list(obj_or_list)
    else:
        items = [obj_or_list]

    handles = []
    for item in items:
        h = extract_handle(item)
        if h:
            handles.append(h)

    if not handles:
        return _html_escape(str(title) if title is not None else "")

    label = title
    if label is None:
        if len(handles) == 1:
            label = handles[0]
        else:
            label = "{0} objetos".format(len(handles))

    joined = ",".join([_url_quote(h) for h in handles])
    zoom_flag = "1" if zoom else "0"
    href = "pycivil://select?handles={0}&zoom={1}".format(joined, zoom_flag)
    return '<a class="pycivil-link" href="{0}">{1}</a>'.format(href, _html_escape(str(label)))
