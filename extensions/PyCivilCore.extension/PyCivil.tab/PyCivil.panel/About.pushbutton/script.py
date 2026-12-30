"""Displays basic information about the active pyCivil session."""

import sys

print("=== pyCivil Core ===")
print("Python: " + sys.version.split()[0])
if "__pycivil_version__" in globals():
    print("pyCivil: " + __pycivil_version__)
if "__acad_doc__" in globals() and __acad_doc__ is not None:
    print("Document: " + __acad_doc__.Name)
else:
    print("Document: (none)")
