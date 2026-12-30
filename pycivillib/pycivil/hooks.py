"""Event hook helpers for pyCivil hook scripts (IronPython 3.4.3 compatible)."""

from pycivil import get_builtin


def get_event_args():
    """Returns the HookEventContext payload injected as ``__eventargs__``."""
    return get_builtin("__eventargs__", None)


def get_raw_event_args():
    """Returns the raw .NET EventArgs object injected as ``__raw_eventargs__``."""
    return get_builtin("__raw_eventargs__", None)


def get_event_sender():
    """Returns the .NET sender object injected as ``__eventsender__``."""
    return get_builtin("__eventsender__", None)


def get_hook_info():
    """Returns the ParsedHook metadata injected as ``__hook__``."""
    return get_builtin("__hook__", None)


def cancel_event(reason=None):
    """Requests cancellation of a cancellable host event (for example ``doc-closing``)."""
    args = get_event_args()
    if args is None:
        return False

    if hasattr(args, "RequestCancel"):
        args.RequestCancel(reason)
        return True

    if hasattr(args, "Cancel"):
        args.Cancel = True
        if reason is not None and hasattr(args, "CancelReason"):
            args.CancelReason = str(reason)
        return True

    return False
