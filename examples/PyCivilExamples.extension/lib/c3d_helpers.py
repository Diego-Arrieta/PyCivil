"""Funciones auxiliares compartidas por los comandos de PyCivilExamples.extension."""


def print_header(title):
    print("=== {0} ===".format(title))


def format_station(value):
    """Formatea una progresiva/estacion como 0+000.00."""
    km = int(value // 1000)
    rem = value - (km * 1000)
    return "{0}+{1:06.2f}".format(km, rem)


def safe_count(collection):
    try:
        return collection.Count
    except Exception:
        count = 0
        for _ in collection:
            count += 1
        return count
