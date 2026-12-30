# PyCivilCore.extension

Starter extension package for **PyCivil**.

The upcoming extension loader will follow the pyRevit-style folder convention:

```text
PyCivilCore.extension/
└── MyTab.tab/
    └── MyPanel.panel/
        └── MyButton.pushbutton/
            ├── script.py
            └── icon.png (optional)
```

Each `*.pushbutton` directory maps to a Civil 3D ribbon button that executes `script.py` using the embedded **IronPython 3** engine.
