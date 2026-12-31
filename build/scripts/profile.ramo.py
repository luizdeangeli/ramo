"""Measure the packaged app in Xvfb. Run with an output directory and the executable."""
import json
import os
import platform
import shutil
import signal
import statistics
import subprocess as sp
import sys
import tempfile
import time
from pathlib import Path


def run(*args, **kwargs):
    return sp.check_output(args, timeout=90, text=True, **kwargs).strip()


def fixture(repo):
    run("git", "init", "-q", "-b", "main", repo)
    with tempfile.TemporaryFile() as stream:
        for i in range(100000):
            stream.write(f"commit refs/heads/main\ncommitter Test <test@example.org> {1600000000+i} +0000\ndata 12\nCommit {i:05}\n".encode())
            if i == 99999:
                for j in range(1, 10000):
                    stream.write(f"M 100644 inline file{j:05}.txt\ndata 1\nx\n".encode())
            stream.write(b"M 100644 inline file00000.txt\ndata 5\n%05d\n\n" % i)
        stream.seek(0)
        run("git", "fast-import", "--quiet", cwd=repo, stdin=stream)
    run("git", "reset", "--hard", cwd=repo)
    assert run("git", "rev-list", "--count", "HEAD", cwd=repo) == "100000"
    assert len(list(repo.glob("*.txt"))) == 10000


def capture(window, path, marker):
    deadline = time.monotonic() + 60
    while time.monotonic() < deadline:
        run("import", "-window", window, path)
        captured = time.monotonic()
        pixels = sp.check_output(["convert", path, "-crop", "700x300+250+165", "+repage",
                                  "-colorspace", "Gray", "-resize", "200%", "png:-"], timeout=10)
        text = sp.check_output(["tesseract", "stdin", "stdout", "--psm", "11"], input=pixels, timeout=15).decode()
        if marker in text:
            return captured
        time.sleep(.2)
    raise RuntimeError(f"{marker} missing in {path}: {text}")


def measure(app, repo, output):
    start = time.monotonic()
    proc = sp.Popen([app, repo], start_new_session=True, stdout=sp.DEVNULL)
    try:
        window = run("xdotool", "search", "--sync", "--onlyvisible", "--limit", "1", "--name", "^repositorio-de-teste - ")
        opened = capture(window, output / "history.png", "Commit 99999")
        run("xdotool", "windowfocus", window)
        run("xdotool", "mousemove", "0", "799")
        run("xdotool", "key", "ctrl+1")
        capture(window, output / "status.png", "sample.txt")
        marker = repo / "refresh.txt"
        marker.write_text("refresh")
        refresh = time.monotonic()
        run("xdotool", "key", "F5")
        updated = capture(window, output / "refresh.png", marker.name)
        run("xdotool", "key", "ctrl+2")
        capture(window, output / "return.png", "Commit 99999")
        peak = Path(f"/proc/{proc.pid}/status").read_text().split("VmHWM:")[1].split()[0]
        return [round((opened-start)*1000), round((updated-refresh)*1000), int(peak)]
    finally:
        if proc.poll() is None:
            os.killpg(proc.pid, signal.SIGKILL)
        proc.wait()
        (repo / "refresh.txt").unlink(missing_ok=True)


def main():
    output = Path(sys.argv[1]).resolve()
    output.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        for key in list(os.environ):
            if key.startswith(("GIT_", "XDG_")) or key == "WAYLAND_DISPLAY":
                del os.environ[key]
        os.environ.update(HOME=tmp, XDG_RUNTIME_DIR=tmp, GIT_CONFIG_NOSYSTEM="1",
                          LC_ALL="C.UTF-8", TZ="UTC", OMP_THREAD_LIMIT="1", AVALONIA_SCREEN_SCALE_FACTORS="1")
        repo = root / "repositorio-de-teste"
        fixture(repo)
        (repo / "sample.txt").write_text("test")
        rows = []
        for i in range(5):
            home = root / str(i)
            home.mkdir(mode=0o700)
            os.environ.update(HOME=str(home), XDG_RUNTIME_DIR=str(home))
            rows.append(measure(sys.argv[2], repo, output))
            print(rows[-1], flush=True)
            if i == 0:
                for page in ("history", "status"):
                    shutil.copyfile(output / f"{page}.png", output / f"first-{page}.png")
        report = dict(system=platform.platform(), git=run("git", "--version"),
                      cpu=run("uname", "-m"), cores=os.cpu_count(), font=run("fc-match", "sans"),
                      version=os.getenv("GITHUB_SHA", "local"),
                      columns=["open_ms", "refresh_ms", "peak_app_kib"], runs=rows,
                      median=list(map(statistics.median, zip(*rows))))
        (output / "profile.json").write_text(json.dumps(report, indent=2) + "\n")


if __name__ == "__main__":
    main()
