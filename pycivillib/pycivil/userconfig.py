"""JSON-backed per-script configuration store (pyRevit userconfig equivalent)."""

import json
import os


def default_config_path():
    appdata = os.environ.get("APPDATA", "") or os.path.expanduser("~")
    return os.path.join(appdata, "PyCivil", "script_configs.json")


class ConfigSection(object):
    """Attribute- and dict-accessible configuration section."""

    def __init__(self, name, data=None):
        object.__setattr__(self, "_name", str(name))
        object.__setattr__(self, "_data", dict(data) if data else {})

    def get_option(self, key, default=None):
        return self._data.get(key, default)

    def set_option(self, key, value):
        self._data[key] = value

    def has_option(self, key):
        return key in self._data

    def to_dict(self):
        return dict(self._data)

    def __getattr__(self, key):
        if key in self._data:
            return self._data[key]
        raise AttributeError("Config section '{0}' has no option '{1}'".format(self._name, key))

    def __setattr__(self, key, value):
        self._data[key] = value

    def __getitem__(self, key):
        return self._data[key]

    def __setitem__(self, key, value):
        self._data[key] = value


class ScriptConfigStore(object):
    """Loads and saves script configuration sections in a JSON file."""

    def __init__(self, config_path=None):
        self.config_path = config_path or default_config_path()
        self._sections = {}
        self.reload()

    def reload(self):
        self._sections = {}
        if not os.path.isfile(self.config_path):
            return
        try:
            with open(self.config_path, "r") as handle:
                raw = json.load(handle)
            if isinstance(raw, dict):
                for section_name, section_data in raw.items():
                    if isinstance(section_data, dict):
                        self._sections[section_name] = ConfigSection(section_name, section_data)
        except Exception:
            self._sections = {}

    def get_section(self, name):
        key = str(name)
        if key not in self._sections:
            self._sections[key] = ConfigSection(key)
        return self._sections[key]

    def save_changes(self):
        folder = os.path.dirname(self.config_path)
        if folder and not os.path.isdir(folder):
            os.makedirs(folder)

        payload = {}
        for name, section in self._sections.items():
            payload[name] = section.to_dict()

        tmp_path = self.config_path + ".tmp"
        with open(tmp_path, "w") as handle:
            json.dump(payload, handle, indent=2, sort_keys=True)
        if os.path.isfile(self.config_path):
            os.remove(self.config_path)
        os.rename(tmp_path, self.config_path)


user_config = ScriptConfigStore()
