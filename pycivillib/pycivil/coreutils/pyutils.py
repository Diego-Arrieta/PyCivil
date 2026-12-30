"""General-purpose collection and formatting helpers (IronPython 3.4 compatible)."""


def flatten(iterable):
    """Recursively flattens nested lists/tuples into a single list."""
    result = []
    for item in iterable:
        if isinstance(item, (list, tuple)):
            result.extend(flatten(item))
        else:
            result.append(item)
    return result


def chunks(seq, size):
    """Yields consecutive chunks of at most ``size`` items."""
    if size <= 0:
        raise ValueError("size must be positive")
    data = list(seq)
    for i in range(0, len(data), size):
        yield data[i:i + size]


def safe_float(value, default=0.0):
    """Parses a value to float returning ``default`` on failure."""
    try:
        return float(value)
    except Exception:
        return default


def safe_int(value, default=0):
    """Parses a value to int returning ``default`` on failure."""
    try:
        return int(value)
    except Exception:
        return default


def format_station(value):
    """Formats a station/chainage value as ``0+000.00``."""
    val = safe_float(value, 0.0)
    sign = "-" if val < 0 else ""
    abs_val = abs(val)
    km = int(abs_val // 1000)
    rem = abs_val - (km * 1000)
    return "{0}{1}+{2:06.2f}".format(sign, km, rem)
