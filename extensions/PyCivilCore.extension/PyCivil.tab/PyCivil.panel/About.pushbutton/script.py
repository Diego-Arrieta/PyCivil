"""Displays basic information about the active PyCivil session."""

import sys

print("=== PyCivil Core ===")
print("Python: " + sys.version.split()[0])
if "__pycivil_version__" in globals():
    print("PyCivil: " + __pycivil_version__)
if "__acad_doc__" in globals() and __acad_doc__ is not None:
    print("Document: " + __acad_doc__.Name)
else:
    print("Document: (none)")
