"""Safe context-managed AutoCAD transactions."""

from pycivil import get_builtin


class Transaction(object):
    """Context manager wrapping an AutoCAD Database transaction.

    Example::

        with civil.WriteTransaction("Create line") as tr:
            tr.add(Line(p1, p2), layer="0")
    """

    def __init__(self, name="", db=None, commit=True, read_only=False):
        self.name = name or "pyCivil Transaction"
        self.db = db if db is not None else get_builtin("__db__", None)
        self.auto_commit = commit and (not read_only)
        self.read_only = read_only
        self.tr = None
        self._done = False
        self._modelspace_write = None

    def __enter__(self):
        if self.db is None:
            raise RuntimeError("No active AutoCAD Database is available.")
        self.tr = self.db.TransactionManager.StartTransaction()
        return self

    def __exit__(self, exc_type, exc_val, exc_tb):
        try:
            if self.tr is not None and not self._done:
                if exc_type is None and self.auto_commit:
                    self.tr.Commit()
                else:
                    self.tr.Abort()
                self._done = True
        finally:
            if self.tr is not None:
                self.tr.Dispose()
                self.tr = None
            self._modelspace_write = None
        return False

    def get(self, obj_id, for_write=False):
        """Opens an ObjectId inside this transaction."""
        from Autodesk.AutoCAD.DatabaseServices import OpenMode
        mode = OpenMode.ForWrite if for_write else OpenMode.ForRead
        return self.tr.GetObject(obj_id, mode)

    def modelspace(self, for_write=False):
        """Returns the ModelSpace BlockTableRecord."""
        from Autodesk.AutoCAD.DatabaseServices import BlockTableRecord, OpenMode
        if for_write and self._modelspace_write is not None:
            return self._modelspace_write
        bt = self.tr.GetObject(self.db.BlockTableId, OpenMode.ForRead)
        ms = self.tr.GetObject(
            bt[BlockTableRecord.ModelSpace],
            OpenMode.ForWrite if for_write else OpenMode.ForRead,
        )
        if for_write:
            self._modelspace_write = ms
        return ms

    def add(self, entity, layer=None):
        """Appends a new entity to ModelSpace and registers it with this transaction."""
        if layer:
            entity.Layer = layer
        ms = self.modelspace(for_write=True)
        obj_id = ms.AppendEntity(entity)
        self.tr.AddNewlyCreatedDBObject(entity, True)
        return obj_id

    def commit(self):
        """Commits the transaction early."""
        if self.tr is not None and not self._done:
            self.tr.Commit()
            self._done = True

    def abort(self):
        """Aborts the transaction early."""
        if self.tr is not None and not self._done:
            self.tr.Abort()
            self._done = True


def ReadTransaction(db=None):
    """Creates a read-only transaction context manager (auto-aborts cleanly)."""
    return Transaction(name="Read", db=db, commit=False, read_only=True)


def WriteTransaction(name="", db=None):
    """Creates a write transaction context manager (auto-commits on success)."""
    return Transaction(name=name or "Write", db=db, commit=True, read_only=False)
