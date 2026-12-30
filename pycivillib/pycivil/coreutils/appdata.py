"""User data directory and per-script persistent file helpers."""

import os


def get_data_dir(base_dir=None):
    """Returns the PyCivil script data directory, creating it if needed."""
    if base_dir:
        root = base_dir
    else:
        appdata = os.environ.get("APPDATA", "") or os.path.expanduser("~")
        root = os.path.join(appdata, "PyCivil", "data")

    if not os.path.isdir(root):
        os.makedirs(root)
    return root


def get_data_file(file_id, file_ext="json", base_dir=None):
    """Builds a path inside the PyCivil data directory for ``file_id``."""
    ext = (file_ext or "").lstrip(".")
    file_name = "{0}.{1}".format(file_id, ext) if ext else str(file_id)
    return os.path.join(get_data_dir(base_dir), file_name)


def list_data_files(file_ext=None, base_dir=None):
    """Lists existing files inside the PyCivil data directory."""
    folder = get_data_dir(base_dir)
    suffix = ("." + file_ext.lstrip(".")).lower() if file_ext else None
    files = []
    for entry in os.listdir(folder):
        full = os.path.join(folder, entry)
        if not os.path.isfile(full):
            continue
        if suffix and not entry.lower().endswith(suffix):
            continue
        files.append(full)
    files.sort()
    return files
