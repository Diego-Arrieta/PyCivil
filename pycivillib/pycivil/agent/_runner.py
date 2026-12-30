"""In-engine runner for MCP agent scripts on IronPython 3.4.3.

Invariant:
    Must stay strictly compatible with Python 3.4 syntax (no f-strings, no
    variable annotations, no PEP 572/604 syntax).
"""

import ast
import io
import json
import os
import re
import sys
import threading
import time
import tokenize
import traceback

SOURCE_NAME = "<agent-script>"
_MAX_HEAD_CHARS = 32768
_MAX_TAIL_CHARS = 32768
_TRUNCATION_MARKER = "\n... [output truncated] ...\n"
_MAX_SERIALIZE_DEPTH = 12
_MAX_SERIALIZE_ITEMS = 5000

_clock = getattr(time, "perf_counter", None) or getattr(time, "clock", None) or time.time

_LAYOUT_TOKENS = (
    tokenize.NL,
    tokenize.NEWLINE,
    tokenize.COMMENT,
    tokenize.INDENT,
    tokenize.DEDENT,
)


class RunTimedOut(BaseException):
    """Raised inside an agent script once its time limit has passed."""


class _CappedOutput(object):
    """Captures stdout/stderr keeping head and tail bounded in memory."""

    def __init__(self, head=_MAX_HEAD_CHARS, tail=_MAX_TAIL_CHARS):
        self._head_limit = head
        self._tail_limit = tail
        self._head = []
        self._head_len = 0
        self._tail = []
        self._tail_len = 0
        self._dropped = False
        self._lock = threading.RLock()

    def write(self, text):
        if text is None:
            return 0
        if not isinstance(text, str):
            text = str(text)
        with self._lock:
            remaining = text
            if self._head_len < self._head_limit:
                room = self._head_limit - self._head_len
                kept = remaining[:room]
                self._head.append(kept)
                self._head_len += len(kept)
                remaining = remaining[len(kept):]
            if remaining:
                self._keep_tail(remaining)
        return len(text)

    def _keep_tail(self, text):
        if len(text) > self._tail_limit:
            self._dropped = True
            text = text[-self._tail_limit:]
        self._tail.append(text)
        self._tail_len += len(text)
        while self._tail_len > self._tail_limit and len(self._tail) > 1:
            first = self._tail[0]
            excess = self._tail_len - self._tail_limit
            if len(first) <= excess:
                self._tail.pop(0)
                self._tail_len -= len(first)
                self._dropped = True
            else:
                self._tail[0] = first[excess:]
                self._tail_len -= excess
                self._dropped = True
        if self._tail_len > self._tail_limit and len(self._tail) == 1:
            excess = self._tail_len - self._tail_limit
            self._tail[0] = self._tail[0][excess:]
            self._tail_len -= excess
            self._dropped = True

    def writelines(self, lines):
        for line in lines:
            self.write(line)

    def flush(self):
        pass

    @property
    def truncated(self):
        with self._lock:
            return self._dropped

    def getvalue(self):
        with self._lock:
            head_text = "".join(self._head)
            if not self._tail:
                return head_text
            tail_text = "".join(self._tail)
            if self._dropped:
                return head_text + _TRUNCATION_MARKER + tail_text
            return head_text + tail_text


class _NarrowBroadHandlers(ast.NodeTransformer):
    """Rewrites bare ``except:`` and ``except BaseException:`` to ``except Exception:``."""

    def __init__(self):
        ast.NodeTransformer.__init__(self)
        self.narrowed = []

    def visit_ExceptHandler(self, node):
        self.generic_visit(node)
        if _catches_base_exception(node.type):
            original_type = node.type
            node.type = ast.copy_location(
                ast.Name(id="Exception", ctx=ast.Load()),
                original_type or node,
            )
            self.narrowed.append(node)
        return node


def _catches_base_exception(handler_type):
    if handler_type is None:
        return True
    if isinstance(handler_type, ast.Name):
        return handler_type.id == "BaseException"
    if isinstance(handler_type, ast.Attribute):
        return handler_type.attr == "BaseException"
    if isinstance(handler_type, ast.Tuple):
        return any(_catches_base_exception(item) for item in handler_type.elts)
    return False


def _source_lines(source):
    lines = []
    start = 0
    for match in re.finditer(r"\r\n|\r|\n", source):
        lines.append(source[start:match.end()])
        start = match.end()
    if start < len(source):
        lines.append(source[start:])
    return lines


def _significant_tokens(source):
    token_source = source.replace("\r\n", "\n").replace("\r", "\n")
    for token in tokenize.generate_tokens(io.StringIO(token_source).readline):
        if token[0] not in _LAYOUT_TOKENS:
            yield token


def _narrow_source_handlers(source, handlers):
    positions = set((node.lineno, node.col_offset) for node in handlers)
    lines = _source_lines(source)
    offsets = [0]
    for line in lines:
        offsets.append(offsets[-1] + len(line))

    replacements = []
    header_start = None
    depth = 0
    for token in tokenize.generate_tokens(io.StringIO(source.replace("\r\n", "\n").replace("\r", "\n")).readline):
        token_type, text, start, end, _ = token
        if header_start is None:
            if text == "except" and start in positions:
                header_start = end
                depth = 0
            continue
        if depth == 0 and text in (":", "as", ","):
            first = offsets[header_start[0] - 1] + header_start[1]
            last = offsets[start[0] - 1] + start[1]
            newlines = "".join(re.findall(r"\r\n|\r|\n", source[first:last]))
            replacement = " (Exception" + newlines + ") "
            replacements.append((first, last, replacement))
            header_start = None
        elif token_type == tokenize.OP:
            if text in ("(", "[", "{"):
                depth += 1
            elif text in (")", "]", "}"):
                depth -= 1

    if len(replacements) != len(positions):
        raise ValueError(
            "rewrote {0} of {1} handler headers".format(len(replacements), len(positions))
        )

    for first, last, replacement in reversed(replacements):
        source = source[:first] + replacement + source[last:]
    return source


def _ends_loop_header(header, token, depth):
    if not header["iterating"] or depth != header["depth"]:
        return False
    token_type, text = token[0], token[1]
    if header["depth"] == 0:
        return token_type == tokenize.OP and text == ":"
    if token_type == tokenize.NAME:
        return text in ("for", "if", "async")
    return token_type == tokenize.OP and text in (")", "]", "}")


def _guard_loop_headers(source):
    lines = _source_lines(source)
    offsets = [0]
    for line in lines:
        offsets.append(offsets[-1] + len(line))

    def offset_of(pos):
        return offsets[pos[0] - 1] + pos[1]

    insertions = []
    open_headers = []
    depth = 0
    last_end = None
    previous = None
    for token in _significant_tokens(source):
        token_type, text, start, end, _ = token
        while open_headers and _ends_loop_header(open_headers[-1], token, depth):
            header = open_headers.pop()
            if header["guarded"]:
                insertions.append((offset_of(last_end), header["close"]))
        last_end = end
        if token_type == tokenize.NAME:
            if text == "while":
                insertions.append((offset_of(end), " __agent_tick__() and ("))
                open_headers.append(
                    {"depth": depth, "close": ")", "iterating": True, "guarded": True}
                )
            elif text == "for":
                open_headers.append(
                    {
                        "depth": depth,
                        "close": "))",
                        "iterating": False,
                        "guarded": previous != "async",
                    }
                )
            elif (
                text == "in"
                and open_headers
                and not open_headers[-1]["iterating"]
                and open_headers[-1]["depth"] == depth
            ):
                open_headers[-1]["iterating"] = True
                if open_headers[-1]["guarded"]:
                    insertions.append((offset_of(end), " __agent_loop__(("))
        elif token_type == tokenize.OP:
            if text in ("(", "[", "{"):
                depth += 1
            elif text in (")", "]", "}"):
                depth -= 1
        previous = text

    if open_headers:
        raise SyntaxError("unterminated loop header")

    for pos, text in sorted(insertions, key=lambda item: item[0], reverse=True):
        source = source[:pos] + text + source[pos:]
    return source


def _compile_source(source, guard_loops=False, filename=SOURCE_NAME):
    tree = ast.parse(source, filename, "exec")
    narrower = _NarrowBroadHandlers()
    narrower.visit(tree)
    narrowed_source = source
    if narrower.narrowed:
        try:
            narrowed_source = _narrow_source_handlers(source, narrower.narrowed)
            compile(narrowed_source, filename, "exec")
        except Exception:
            return compile(ast.fix_missing_locations(tree), filename, "exec")
    if guard_loops:
        try:
            guarded_source = _guard_loop_headers(narrowed_source)
            return compile(guarded_source, filename, "exec")
        except Exception:
            return compile(narrowed_source, filename, "exec")
    return compile(narrowed_source, filename, "exec")


def _safe_text(value):
    try:
        return str(value)
    except Exception:
        return "<unprintable {0}>".format(type(value).__name__)


def _to_json_value(value, seen=None, depth=0):
    if seen is None:
        seen = set()
    if depth > _MAX_SERIALIZE_DEPTH:
        return _safe_text(value)
    if value is None or isinstance(value, (bool, int, float, str)):
        return value
    if isinstance(value, bytes):
        try:
            return value.decode("utf-8", "replace")
        except Exception:
            return repr(value)

    # Check common .NET numeric types without hard-importing AutoCAD assemblies.
    type_name = type(value).__name__
    module_name = getattr(type(value), "__module__", "") or ""
    if module_name == "System":
        if type_name in ("Int16", "Int32", "Int64", "UInt16", "UInt32", "UInt64", "Byte", "SByte"):
            return int(value)
        if type_name in ("Single", "Double", "Decimal"):
            return float(value)
        if type_name == "Boolean":
            return bool(value)

    # AutoCAD / Civil 3D common geometry and id types.
    if type_name == "ObjectId":
        try:
            return str(value.Handle)
        except Exception:
            return _safe_text(value)
    if type_name == "Handle":
        return _safe_text(value)
    if type_name in ("Point3d", "Vector3d"):
        try:
            return [float(value.X), float(value.Y), float(value.Z)]
        except Exception:
            return _safe_text(value)
    if type_name in ("Point2d", "Vector2d"):
        try:
            return [float(value.X), float(value.Y)]
        except Exception:
            return _safe_text(value)

    if isinstance(value, dict):
        obj_id = id(value)
        if obj_id in seen:
            return "<cycle>"
        seen.add(obj_id)
        try:
            out = {}
            count = 0
            for k, v in value.items():
                if count >= _MAX_SERIALIZE_ITEMS:
                    out["..."] = "<truncated>"
                    break
                out[_safe_text(k)] = _to_json_value(v, seen, depth + 1)
                count += 1
            return out
        finally:
            seen.discard(obj_id)

    if isinstance(value, (list, tuple, set)):
        obj_id = id(value)
        if obj_id in seen:
            return "<cycle>"
        seen.add(obj_id)
        try:
            out = []
            for idx, item in enumerate(value):
                if idx >= _MAX_SERIALIZE_ITEMS:
                    out.append("<truncated>")
                    break
                out.append(_to_json_value(item, seen, depth + 1))
            return out
        finally:
            seen.discard(obj_id)

    # Generic .NET IEnumerable / Python iterables (excluding strings/bytes handled above).
    try:
        from System.Collections import IEnumerable
        if isinstance(value, IEnumerable):
            out = []
            for idx, item in enumerate(value):
                if idx >= _MAX_SERIALIZE_ITEMS:
                    out.append("<truncated>")
                    break
                out.append(_to_json_value(item, seen, depth + 1))
            return out
    except Exception:
        pass

    return _safe_text(value)


def _normalize_dir(path):
    try:
        norm = os.path.normcase(os.path.abspath(path))
        if not norm.endswith(os.sep):
            norm += os.sep
        return norm
    except Exception:
        return ""


def _is_under(path, root_prefix):
    if not path or not root_prefix:
        return False
    try:
        norm = os.path.normcase(os.path.abspath(path))
        return norm.startswith(root_prefix)
    except Exception:
        return False


def _drop_workspace_modules(root_prefix):
    if not root_prefix:
        return
    to_drop = []
    for name, mod in list(sys.modules.items()):
        mod_file = getattr(mod, "__file__", None)
        if mod_file and _is_under(mod_file, root_prefix):
            to_drop.append(name)
    for name in to_drop:
        sys.modules.pop(name, None)


def _make_deadline_guards(deadline):
    state = {"timed_out": False}

    def tick():
        if deadline is not None and _clock() >= deadline:
            state["timed_out"] = True
            raise RunTimedOut("Script exceeded its timeout limit.")
        return True

    def loop_wrap(iterable):
        for item in iterable:
            tick()
            yield item

    return tick, loop_wrap, state


def run(bridge):
    """Executes an agent script described by ``bridge`` and writes results back onto it."""
    source = getattr(bridge, "Source", "") or ""
    inputs_json = getattr(bridge, "InputsJson", None) or "{}"
    timeout_s = float(getattr(bridge, "TimeoutSeconds", 300.0) or 300.0)
    reckless = bool(getattr(bridge, "Reckless", False))
    workspace = getattr(bridge, "Workspace", None)
    doc = getattr(bridge, "Document", None)
    db = getattr(bridge, "Database", None)
    ed = getattr(bridge, "Editor", None)
    civil_doc = getattr(bridge, "CivilDocument", None)

    try:
        parsed_inputs = json.loads(inputs_json)
        if not isinstance(parsed_inputs, dict):
            parsed_inputs = {"value": parsed_inputs}
    except Exception:
        parsed_inputs = {}

    captured = _CappedOutput()
    old_stdout = sys.stdout
    old_stderr = sys.stderr
    old_sys_path = list(sys.path)
    workspace_prefix = ""

    deadline = None if reckless else (_clock() + max(0.001, timeout_s))
    tick, loop_wrap, timeout_state = _make_deadline_guards(deadline)

    if workspace and os.path.isdir(workspace):
        workspace_abs = os.path.abspath(workspace)
        workspace_prefix = _normalize_dir(workspace_abs)
        _drop_workspace_modules(workspace_prefix)
        # Ensure workspace is appended last so it cannot shadow stdlib or pycivil.
        sys.path = [p for p in sys.path if _normalize_dir(p) != workspace_prefix]
        sys.path.append(workspace_abs)

    namespace = {
        "__name__": "__main__",
        "__file__": SOURCE_NAME,
        "inputs": parsed_inputs,
        "doc": doc,
        "db": db,
        "ed": ed,
        "civil_doc": civil_doc,
        "result": None,
        "__agent_tick__": tick,
        "__agent_loop__": loop_wrap,
    }

    bridge.ErrorType = None
    bridge.ErrorMessage = None
    bridge.Traceback = None
    bridge.TimedOut = False
    bridge.ResultJson = None
    bridge.Output = ""
    bridge.OutputTruncated = False

    sys.stdout = captured
    sys.stderr = captured
    try:
        code = compile(source, SOURCE_NAME, "exec") if reckless else _compile_source(source, guard_loops=True, filename=SOURCE_NAME)
        exec(code, namespace)
        if timeout_state["timed_out"]:
            raise RunTimedOut("Script exceeded its timeout limit.")
        raw_result = namespace.get("result", None)
        if raw_result is not None:
            normalized = _to_json_value(raw_result)
            bridge.ResultJson = json.dumps(normalized, ensure_ascii=False)
    except RunTimedOut as ex:
        bridge.TimedOut = True
        bridge.ErrorType = "timeout"
        bridge.ErrorMessage = _safe_text(ex)
        bridge.Traceback = traceback.format_exc()
    except SyntaxError as ex:
        bridge.ErrorType = "SyntaxError"
        bridge.ErrorMessage = _safe_text(ex)
        bridge.Traceback = traceback.format_exc()
    except Exception as ex:
        if timeout_state["timed_out"]:
            bridge.TimedOut = True
            bridge.ErrorType = "timeout"
            bridge.ErrorMessage = "Script exceeded its timeout limit."
        else:
            bridge.ErrorType = type(ex).__name__
            bridge.ErrorMessage = _safe_text(ex)
        bridge.Traceback = traceback.format_exc()
    finally:
        sys.stdout = old_stdout
        sys.stderr = old_stderr
        if workspace_prefix:
            _drop_workspace_modules(workspace_prefix)
        sys.path[:] = old_sys_path
        bridge.Output = captured.getvalue()
        bridge.OutputTruncated = captured.truncated
