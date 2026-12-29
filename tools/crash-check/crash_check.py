"""Crashes an exported build on purpose and reads what it reports: python crash_check.py <game executable> [game arguments...]

A crash report must have the crash's stack, and nothing that says who the player is: no home folder, no computer name, no
memory dump, nothing from the environment. CI runs this on the builds before publishing them (.github/workflows/dev-build.yml).

The build has to sit inside the home folder, as an installed one does, or the paths prove nothing. Needs a display: Sentry's
helper uploads by itself without one. On Windows, starting an exported build points riffover:// links at it, so don't run
this there on a computer with Riffover installed.
"""
import gzip, http.server, json, os, re, secrets, socket, subprocess, sys, tempfile, threading, time
from pathlib import Path

got = []
stopped = set()  # runs that were still going at the end


class Sink(http.server.BaseHTTPRequestHandler):
    """Stands in for Sentry."""

    def do_POST(self):
        if self.headers.get("Transfer-Encoding", "") == "chunked":
            body = b""
            while n := int(self.rfile.readline().strip() or b"0", 16):
                body += self.rfile.read(n)
                self.rfile.readline()
            self.rfile.readline()
        else:
            body = self.rfile.read(int(self.headers.get("Content-Length", 0)))
        got.append((run, self.path, gzip.decompress(body) if body[:2] == b"\x1f\x8b" else body))
        self.send_response(200)
        self.send_header("Content-Length", "2")
        self.end_headers()
        self.wfile.write(b"{}")

    def log_message(self, *args):
        pass


def crash_event(after=0):
    for r, _, body in got[after:]:
        for line in body.split(b"\n"):
            if b'"fatal"' in line and b'"exception"' in line:
                return r, json.loads(line)
    return None


def play(name, seconds, until, *extra, opened=False):
    """Runs the game. Opened: as Finder would, which on a Mac gives it the environment in its Info.plist."""
    global run
    run = name
    log = data / f"{name}.log"
    with open(log, "wb") as out:
        command = [str(exe), *args, "--", *extra]
        if opened:
            passed = [f"--env={k}={env[k]}" for k in ("RIFFOVER_SENTRY", "SENTRY_DSN", "CRASH_CHECK_MARK")]
            command = ["open", "-n", "-W", *passed, f"--stdout={log}", f"--stderr={log}", str(exe.parents[2]), "--args", *command[1:]]
        p = subprocess.Popen(command, env=env, stdout=out, stderr=subprocess.STDOUT)
        end = time.time() + seconds
        while time.time() < end and p.poll() is None and not until():
            time.sleep(0.5)
        time.sleep(3)  # what's on its way still arrives
        if p.poll() is None:
            stopped.add(name)
            if opened:
                subprocess.run(["pkill", "-9", "-f", str(exe)])
            p.kill()
        p.wait()
    text = log.read_text(errors="replace")
    print(f"--- {name}: exit {p.returncode}\n" + "\n".join([l for l in text.splitlines() if re.search(r"\[crash\]|\[smoke\]|smoke-song|[Ss]entry", l)][:40]))
    return text


exe, args = Path(sys.argv[1]).resolve(), sys.argv[2:]
home = Path.home()
assert home in exe.parents, f"put the build inside {home}: installed ones are"
data = Path(tempfile.mkdtemp(prefix="crash-check-"))
server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Sink)
threading.Thread(target=server.serve_forever, daemon=True).start()
mark = "leak" + secrets.token_hex(8)
env = {**os.environ, "RIFFOVER_SENTRY": "1", "SENTRY_DSN": f"http://abc@127.0.0.1:{server.server_port}/1", "CRASH_CHECK_MARK": mark,
       "APPDATA": str(data / "user"), "XDG_DATA_HOME": str(data / "user")}
run = ""

first = play("crash", 150, lambda: False, "--smoke-crash")
if sys.platform != "darwin":  # Sentry's helper is still writing: on Windows it waits for Windows Error Reporting first
    started = time.time()
    while time.time() < started + 60 and not (left := list(data.rglob("external/*.envelope"))):
        time.sleep(0.5)
    print(f"the helper left {len(left)} report(s), {time.time() - started:.0f} s after the crash")
    if not left:
        print("in the user folder:", *(f"  {p.relative_to(data)} {p.stat().st_size}" for p in data.rglob("*") if p.is_file()), sep="\n")
        for p in data.rglob("sentry-daemon.log"):
            print(f"--- {p.relative_to(data)}\n" + p.read_text(errors="replace")[-8000:])
early = crash_event()
play("next start", 90, crash_event)
found = crash_event()

problems = []
if sys.platform == "darwin":  # and on a background thread running C#, where .NET would take the crash for its debugger's
    sent = len(got)
    text = play("thread crash", 60, lambda: False, "--smoke-crash=thread", opened=True)
    play("start after", 60, lambda: crash_event(sent))
    if "[smoke] crashing on purpose" not in text:
        problems.append("the game didn't get as far as crashing on a thread")
    if "thread crash" in stopped:
        problems.append("the game hung instead of ending when a thread crashed")
    if not (threaded := crash_event(sent)):
        problems.append("no report arrived of the crash on a thread")
    elif sum(len((x.get("stacktrace") or {}).get("frames") or []) for x in threaded[1]["exception"]["values"]) < 3:
        problems.append("the report of the crash on a thread has no useful stack")
if "[smoke] survived a null reference" not in first:
    problems.append("the game didn't get as far as crashing on purpose, or a caught exception took it down")
if "crash" in stopped:
    problems.append("the game hung instead of ending when it crashed")
if sys.platform != "darwin" and early:
    problems.append("the crash was sent before the next start could clean it")
if not found:
    problems.append("no crash report arrived")
    for r, _, body in got:  # what did
        for line in body.split(b"\n"):
            if b'"event_id"' in line and b'"platform"' in line:
                e = json.loads(line)
                print(f"event ({r}): {e.get('level')}, {str(e.get('logentry') or e.get('message'))[:100]}, "
                      f"{[(x.get('type'), str(x.get('value'))[:120], x.get('mechanism')) for x in (e.get('exception') or {}).get('values', [])]}")
    if sys.platform == "darwin":
        print("Sentry's store:", *(p for p in (home / "Library/Caches").rglob("*") if "sentry" in str(p).lower() and p.is_file()), sep="\n  ")
        print(subprocess.run("cat $(ls -t ~/Library/Logs/DiagnosticReports/Riffover*.ips | head -1) | head -c 6000", shell=True, capture_output=True, text=True).stdout)
else:
    event = found[1]
    frames = sum(len((x.get("stacktrace") or {}).get("frames") or []) for x in event["exception"]["values"])
    images = [i.get("code_file", "") for i in event.get("debug_meta", {}).get("images", [])]
    print(f"crash: {frames} frames, {len(images)} libraries, release {event.get('release')}, e.g. {[i for i in images if '~' in i][:2]}")
    if "crashing on purpose" not in json.dumps(event.get("breadcrumbs", [])):
        problems.append("the crash reported isn't the one on purpose: a caught exception was taken for a crash")
    if frames < 3 or not images:
        problems.append("the crash report has no useful stack")
if not any(re.search(rb'"logentry":[^}]*~[\\/]+Music[\\/]+smoke-song', b) for _, _, b in got):
    problems.append("the engine error didn't arrive, or not cleaned")
folder = re.escape(home.name)
personal = {
    # Sentry's own build machine is a /home/runner too, and its source paths are in its library
    "the home folder": rb"(?i)(users|home)[\\/]+" + folder.encode() + rb"(?![\\/]+work[\\/]+sentry-)",
    "the computer's name": rb"(?i)(?<![\w-])" + re.escape(socket.gethostname()).encode() + rb"(?![\w-])",
    "the environment": mark.encode(),
    "a memory dump": rb"MDMP",
}
for r, path, body in got:
    print(f"sent ({r}): {path.split('?')[0]} {len(body)} bytes, {sorted(set(re.findall(rb'^{.*?\"type\":\"([a-z_]+)\"', body, re.M)))}")
    for what, pattern in personal.items():
        for text in (body, body.replace(b"\0", b"")):  # UTF-16 too, as Windows keeps it
            if m := re.search(pattern, text):
                problems.append(f"{what} is in what was sent ({r}): …{text[max(0, m.start() - 60):m.end() + 40]!r}")
                break
for p in problems:
    print("PROBLEM:", p)
print("crash check:", "FAIL" if problems else "PASS")
sys.exit(bool(problems))
