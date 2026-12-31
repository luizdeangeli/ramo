import locale
import os
import shutil

from gi.repository import Gio, GObject, Nautilus


class RamoMenuProvider(GObject.GObject, Nautilus.MenuProvider):
    def get_file_items(self, files):
        if len(files) != 1 or not files[0].is_directory():
            return []
        return self._items(files[0], "Ramo::OpenSelectedFolder")

    def get_background_items(self, folder):
        return self._items(folder, "Ramo::OpenCurrentFolder")

    def _items(self, folder, action_name):
        location = folder.get_location()
        path = location.get_path() if location is not None else None
        executable = shutil.which("ramo")
        if not path or not os.path.isabs(path) or not executable:
            return []

        language, _ = locale.getlocale()
        label = "Abrir no Ramo" if (language or "").startswith("pt") else "Open in Ramo"
        item = Nautilus.MenuItem(name=action_name, label=label)
        item.connect("activate", self._open, executable, path)
        return [item]

    @staticmethod
    def _open(_item, executable, path):
        Gio.Subprocess.new([executable, path], Gio.SubprocessFlags.NONE)
