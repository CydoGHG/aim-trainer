"""Tests the online leaderboard: server/ (the real Worker code) and src/Online (the client in the app).

    python toolbox/server_test.py                  everything
    python toolbox/server_test.py --only server    only the Worker, or "client"
    python toolbox/server_test.py --app dist/AimTrainer.exe    the self test of the app itself against the Worker
    python toolbox/server_test.py --write-drills   writes server/src/drills.js again after drills were changed

Node is not needed. The Worker runs in an invisible Edge or Chrome with a temporary profile, and its database calls go to
a real SQLite in this program. Everything listens on 127.0.0.1 only. Exit code 0 = all passed, 1 = something failed.
"""
import argparse
import base64
import json
import os
import queue
import re
import shutil
import sqlite3
import subprocess
import sys
import tempfile
import threading
import time
import traceback
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SERVER = ROOT / "server"
DRILLS = SERVER / "src" / "drills.js"
OUT = ROOT / "build" / "online"
CSC = Path(os.environ.get("WINDIR", r"C:\Windows")) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
ADMIN = "test-admin-secret-0123456789"
HIDDEN = {"stdin": subprocess.DEVNULL, "creationflags": subprocess.CREATE_NO_WINDOW}

# The page plays the Cloudflare runtime: env.DB, the rate limiters, and a fresh copy of the Worker on demand.
PAGE = r"""<!doctype html><meta charset="utf-8"><script type="module">
const post = (url, body) => fetch(url, {method: "POST", body: JSON.stringify(body)}).then((r) => r.json());
class Statement {
  constructor(sql, args = []) { this.sql = sql; this.args = args; }
  bind(...args) {
    for (const a of args) if (a !== null && !["string", "number", "boolean"].includes(typeof a)) throw new Error("D1_TYPE_ERROR");
    return new Statement(this.sql, args.map((a) => (typeof a === "boolean" ? +a : a)));
  }
  async all() { return (await run([this]))[0]; }
  run() { return this.all(); }
  async first() { return (await this.all()).results[0] ?? null; }
}
async function run(list) {
  const r = await post("/sql", list.map((s) => [s.sql, s.args]));
  if (r.error) throw new Error("D1_ERROR: " + r.error);
  return r;
}
const DB = {prepare: (sql) => new Statement(sql), batch: run};
let counts, shift = 0, worker, copy = 0, env;
const realNow = Date.now.bind(Date);
Date.now = () => realNow() + shift;
const limiter = (name, max) => ({limit: async ({key}) => {
  counts[name + key] = (counts[name + key] || 0) + 1;
  return {success: counts[name + key] <= max};
}});
const logged = [];
for (const k of ["log", "info", "warn", "error", "debug"]) console[k] = (...a) => logged.push(a.join(" "));
async function handle(job) {
  if (job.cron) { await worker.scheduled({}, env, {}); return {status: 200, headers: {}, body: "", logged}; }
  if (job.later !== undefined) { shift = job.later * 1000; return {status: 200, headers: {}, body: "", logged}; }
  if (job.reset) {
    const o = job.reset;
    counts = {}; shift = 0;
    worker = (await import("/src/index.js?copy=" + ++copy)).default;
    env = {DB};
    if (o.admin) env.ADMIN_SECRET = o.admin;
    for (const k in o.limits || {}) env[k] = limiter(k, o.limits[k]);
    return {status: 200, headers: {}, body: "", logged};
  }
  const body = job.body === null ? undefined : Uint8Array.from(atob(job.body), (c) => c.charCodeAt(0));
  const r = await worker.fetch(new Request("https://board.test" + job.path, {method: job.method, headers: job.headers, body}), env, {});
  return {status: r.status, headers: Object.fromEntries(r.headers), body: await r.text(), logged};
}
for (;;) {
  const job = await fetch("/next").then((r) => r.json());
  if (job.idle) continue;
  handle(job).catch((e) => ({status: 0, headers: {}, body: "page: " + e.stack, logged})).then((r) => post("/done", {id: job.id, ...r}));
}
</script>"""


def find_browser():
    for base in ("ProgramFiles(x86)", "ProgramFiles", "LOCALAPPDATA"):
        for exe in (r"Microsoft\Edge\Application\msedge.exe", r"Google\Chrome\Application\chrome.exe"):
            p = Path(os.environ.get(base, "C:\\none")) / exe
            if p.is_file():
                return p
    return None


def config():
    text = re.sub(r"^\s*//.*$", "", (SERVER / "wrangler.jsonc").read_text(encoding="utf-8"), flags=re.M)
    return json.loads(text)


class Answer:
    def __init__(self, status, headers, body):
        self.status, self.headers, self.body = status, headers, body

    @property
    def json(self):
        return json.loads(self.body)


class Rig:
    """Runs the Worker. Requests come from ask(), or over http://127.0.0.1:<port>/v1/... like from the app."""

    def __init__(self):
        browser = find_browser()
        if not browser:
            raise SystemExit("Neither Edge nor Chrome was found; the Worker cannot be tested here.")
        self.jobs, self.waiting, self.lock = queue.Queue(), {}, threading.Lock()
        self.logged, self.statements, self.number = [], set(), 0
        self.db = None
        self.broken = False
        self.meanwhile = None       # SQL of "another request" that comes in just before the next batch
        rig = self

        class Handler(BaseHTTPRequestHandler):
            protocol_version = "HTTP/1.1"

            def log_message(self, *args):
                pass

            def send(self, status, body, kind="application/json", headers=()):
                self.send_response(status)
                self.send_header("Content-Type", kind)
                self.send_header("Content-Length", str(len(body)))
                for k, v in headers:
                    self.send_header(k, v)
                self.end_headers()
                self.wfile.write(body)

            def body(self):
                return self.rfile.read(int(self.headers.get("Content-Length") or 0))

            def worker(self):
                body = self.body()
                a = rig.ask(self.command, self.path, dict(self.headers.items()), body or None)
                self.send(a.status or 500, a.body.encode(), headers=[(k, v) for k, v in a.headers.items() if k != "content-type"])

            def do_GET(self):
                path = self.path.split("?")[0]
                if path == "/":
                    self.send(200, PAGE.encode(), "text/html")
                elif path == "/next":
                    try:
                        job = rig.jobs.get(timeout=10)
                    except queue.Empty:
                        job = {"idle": True}
                    self.send(200, json.dumps(job).encode())
                elif re.fullmatch(r"/src/[a-z]+\.js", path) and (SERVER / path[1:]).is_file():
                    self.send(200, (SERVER / path[1:]).read_bytes(), "text/javascript")
                elif path.startswith("/v1/"):
                    self.worker()
                else:
                    self.send(404, b"{}")

            def do_POST(self):
                if self.path == "/sql":
                    self.send(200, json.dumps(rig.sql(json.loads(self.body()))).encode())
                elif self.path == "/done":
                    r = json.loads(self.body())
                    rig.logged = r["logged"]
                    self.send(200, b"{}")
                    rig.waiting.pop(r["id"]).put(Answer(r["status"], r["headers"], r["body"]))
                else:
                    self.worker()

            do_DELETE = worker

        self.http = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.http.daemon_threads = True
        self.http.handle_error = lambda *a: None if isinstance(sys.exc_info()[1], ConnectionError) else traceback.print_exc()
        self.url = "http://127.0.0.1:%d" % self.http.server_address[1]
        threading.Thread(target=self.http.serve_forever, daemon=True).start()
        self.profile = tempfile.mkdtemp(prefix="board-test-")
        self.browser = subprocess.Popen(
            [str(browser), "--headless=new", "--user-data-dir=" + self.profile, "--no-first-run", "--no-default-browser-check",
             "--disable-extensions", "--disable-sync", "--disable-background-networking", "--disable-component-update",
             "--disable-gpu", "--mute-audio", "--no-proxy-server", self.url + "/"],
            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, **HIDDEN)

    def sql(self, batch):
        """D1's rules: one transaction, at most 100 values, foreign keys on. Any error undoes the whole batch."""
        with self.lock:
            if self.broken:
                return {"error": "INTERNAL DETAIL"}
            out = []
            try:
                if self.meanwhile and len(batch) > 1:
                    self.db.execute(self.meanwhile)
                    self.meanwhile = None
                self.db.execute("BEGIN")
                for text, args in batch:
                    self.statements.add(text)
                    if len(args) > 100:
                        raise sqlite3.Error("too many values")
                    cur = self.db.execute(text, args)
                    rows = [dict(r) for r in cur.fetchall()]
                    out.append({"success": True, "results": rows, "meta": {"changes": max(0, cur.rowcount)}})
                self.db.execute("COMMIT")
                return out
            except sqlite3.Error as e:
                self.db.execute("ROLLBACK")
                return {"error": str(e)}

    def query(self, text, args=()):
        with self.lock:
            return [tuple(r) for r in self.db.execute(text, args).fetchall()]

    def reset(self, limits=None, admin=ADMIN, keep=False):
        """A new copy of the Worker, and an empty database unless keep is set."""
        if not keep:
            with self.lock:
                self.db = sqlite3.connect(":memory:", isolation_level=None, check_same_thread=False)
                self.db.row_factory = sqlite3.Row
                self.db.execute("PRAGMA foreign_keys = ON")
                for f in sorted((SERVER / "migrations").glob("*.sql")):
                    self.db.executescript(f.read_text(encoding="utf-8"))
        self.broken = False
        a = self._send({"reset": {"limits": limits, "admin": admin}})
        if a.status != 200:
            raise AssertionError(a.body)

    def later(self, seconds):
        """Moves the Worker's clock to this many seconds from now."""
        self._send({"later": seconds})

    def cron(self):
        """What Cloudflare starts once a day."""
        a = self._send({"cron": True})
        if a.status != 200:
            raise AssertionError(a.body)

    def _send(self, job):
        with self.lock:
            self.number += 1
            job["id"] = self.number
            box = self.waiting[job["id"]] = queue.Queue()
        self.jobs.put(job)
        try:
            return box.get(timeout=40)
        except queue.Empty:
            raise AssertionError("the browser page does not answer")

    def ask(self, method, path, headers=None, body=None):
        if body is not None and not isinstance(body, bytes):
            body = json.dumps(body).encode()
        return self._send({"method": method, "path": path, "headers": headers or {},
                           "body": None if body is None else base64.b64encode(body).decode()})

    def close(self):
        # Only the process tree started above
        subprocess.run(["taskkill", "/PID", str(self.browser.pid), "/T", "/F"], stdout=subprocess.DEVNULL,
                       stderr=subprocess.DEVNULL, **HIDDEN)
        self.browser.wait(timeout=20)
        self.http.shutdown()
        self.http.server_close()
        for _ in range(40):
            shutil.rmtree(self.profile, ignore_errors=True)
            if not os.path.exists(self.profile):
                return
            time.sleep(0.25)
        print("Could not remove %s" % self.profile)


# ---- C# ----

def compile_cs(sources, exe):
    exe.parent.mkdir(parents=True, exist_ok=True)
    done = subprocess.run([str(CSC), "/nologo", "/utf8output", "/codepage:65001", "/langversion:5", "/warnaserror+", "/warn:4",
                           "/platform:x64", "/target:exe", "/out:" + str(exe), "/r:System.Web.Extensions.dll",
                           "/r:System.Security.dll"] + [str(s) for s in sources],
                          stdout=subprocess.PIPE, stderr=subprocess.STDOUT, **HIDDEN)
    if done.returncode:
        raise SystemExit("Compiling %s failed:\n%s" % (exe.name, done.stdout.decode("utf-8", "replace")))


def core():
    return sorted((ROOT / "src" / "Core").glob("*.cs"))


def drills_from_core():
    exe = OUT / "DrillList.exe"
    compile_cs(core() + [ROOT / "src/Online/Daily.cs", ROOT / "tests/online/DrillList.cs"], exe)
    return subprocess.run([str(exe)], stdout=subprocess.PIPE, check=True, **HIDDEN).stdout.decode("utf-8")


def client_tests(url):
    exe = OUT / "OnlineTests.exe"
    compile_cs(core() + sorted((ROOT / "src" / "Online").glob("*.cs")) + [ROOT / "tests" / "online" / "OnlineTests.cs"], exe)
    return subprocess.run([str(exe), str(OUT / "data"), url], **HIDDEN).returncode


def app_tests(exe, url):
    """The exe has no console, so its output is caught here."""
    done = subprocess.run([str(Path(exe).resolve()), "--selftest", url], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, **HIDDEN)
    print(done.stdout.decode("utf-8", "replace"))
    return done.returncode


def server_tests():
    import unittest
    sys.path.insert(0, str(ROOT / "toolbox" / "tests"))
    import test_server_test
    suite = unittest.defaultTestLoader.loadTestsFromModule(test_server_test)
    return 0 if unittest.TextTestRunner(verbosity=2, stream=sys.stdout).run(suite).wasSuccessful() else 1


def main(argv=None):
    p = argparse.ArgumentParser(description="Test the online leaderboard.")
    p.add_argument("--only", choices=["server", "client"])
    p.add_argument("--write-drills", action="store_true", help="write server/src/drills.js from src/Core")
    p.add_argument("--app", metavar="EXE", help="run the app's self test against the Worker, nothing else")
    a = p.parse_args(argv)
    if a.app:
        rig = Rig()
        try:
            rig.reset()
            return 1 if app_tests(a.app, rig.url) else 0
        finally:
            rig.close()
    if a.write_drills:
        DRILLS.write_text(drills_from_core(), encoding="utf-8", newline="\n")
        print("Wrote %s. A server that is already running needs the new file too." % DRILLS.relative_to(ROOT))
        return 0
    failed = 0
    if a.only != "client":
        failed |= server_tests()
    if a.only != "server":
        rig = Rig()
        try:
            rig.reset()
            failed |= client_tests(rig.url)
        finally:
            rig.close()
    print("SOMETHING FAILED" if failed else "ALL PASSED")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.modules["server_test"] = sys.modules["__main__"]
    sys.exit(main())
