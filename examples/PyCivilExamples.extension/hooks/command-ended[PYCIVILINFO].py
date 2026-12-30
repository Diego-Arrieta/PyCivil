"""Example PyCivil event hook triggered whenever PYCIVILINFO finishes."""

from pycivil import hooks, script


def main():
    args = hooks.get_event_args()
    target = getattr(args, "Target", "PYCIVILINFO") if args is not None else "PYCIVILINFO"
    doc_name = getattr(args, "DocumentName", None) if args is not None else None
    script.get_logger("ExampleHook").info(
        "Hook command-ended disparado para '{0}' (doc={1})".format(target, doc_name or "n/a")
    )


if __name__ == "__main__":
    main()
