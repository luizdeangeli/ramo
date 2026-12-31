"""Check the extension's argv and visibility without a running Nautilus session."""
import importlib.util
import sys
import types
from pathlib import Path
from unittest.mock import Mock, patch


class MenuItem:
    def __init__(self, **metadata):
        self.metadata = metadata

    def connect(self, event, action, *args):
        assert event == "activate"
        self.activate = lambda: action(self, *args)


repo = types.ModuleType("gi.repository")
spawn = Mock()
repo.Gio = types.SimpleNamespace(
    Subprocess=types.SimpleNamespace(new=spawn), SubprocessFlags=types.SimpleNamespace(NONE=0)
)
repo.GObject = types.SimpleNamespace(GObject=type("Object", (), {}))
repo.Nautilus = types.SimpleNamespace(MenuProvider=type("Provider", (), {}), MenuItem=MenuItem)
gi = types.ModuleType("gi")
gi.repository = repo
sys.modules["gi"] = gi
sys.modules["gi.repository"] = repo

path = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parents[1] / "resources/ramo/nautilus_extension.py"
spec = importlib.util.spec_from_file_location("ramo_extension", path)
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
provider = module.RamoMenuProvider()


def folder(location, is_directory=True):
    return types.SimpleNamespace(
        is_directory=lambda: is_directory,
        get_location=lambda: types.SimpleNamespace(get_path=lambda: location),
    )


with patch.object(module.shutil, "which", return_value="/usr/bin/ramo"):
    for name in ["/projeto com espaço", "/acentuação'aspas", '/repo/sub "pasta"', "/sem-git"]:
        item, = provider.get_file_items([folder(name)])
        item.activate()
        spawn.assert_called_with(["/usr/bin/ramo", name], 0)
    selected, = provider.get_file_items([folder("/repo/subpasta")])
    background, = provider.get_background_items(folder("/repo"))
    assert selected.metadata["name"] != background.metadata["name"]
    selected.activate()
    spawn.assert_called_with(["/usr/bin/ramo", "/repo/subpasta"], 0)
    background.activate()
    spawn.assert_called_with(["/usr/bin/ramo", "/repo"], 0)
    assert not provider.get_file_items([folder(None)])
    assert not provider.get_file_items([folder("/file", is_directory=False)])
    assert not provider.get_file_items([folder("/one"), folder("/two")])

with patch.object(module.shutil, "which", return_value=None):
    assert not provider.get_file_items([folder("/repo")])
