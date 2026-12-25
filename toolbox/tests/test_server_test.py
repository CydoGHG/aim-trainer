"""Tests of the online leaderboard's server. They use the browser page from toolbox/server_test.py."""
import calendar
import hashlib
import hmac
import json
import pathlib
import re
import sys
import threading
import time
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent.parent))
import server_test as tool

NOW = int(time.time())
DAY = 86400
TODAY = NOW // DAY
DAILY = json.loads((tool.ROOT / "tests" / "online" / "daily.json").read_text(encoding="utf-8"))
OFF = {"WRITES": 10 ** 9, "READS": 10 ** 9, "ADMINS": 10 ** 9}


def ident(n):
    return "%032x" % n


def secret(n):
    return "%064x" % (n + 7)


def date(n):
    return time.strftime("%Y-%m-%d", time.gmtime(n * DAY))


def daily_drill(n):
    ids = re.findall(r'^\t"(\w+)",$', tool.DRILLS.read_text(encoding="utf-8"), re.M)
    return ids[n % len(ids)]


def keys(n):
    return {"X-Player": ident(n), "X-Player-Secret": secret(n), "Content-Type": "application/json"}


class FilesTest(unittest.TestCase):
    """No browser needed."""

    def test_drills_are_in_step_with_the_core(self):
        self.assertEqual(tool.DRILLS.read_text(encoding="utf-8"), tool.drills_from_core(),
                         "run: python toolbox/server_test.py --write-drills")

    def test_config(self):
        c = tool.config()
        self.assertEqual(c["d1_databases"][0]["binding"], "DB")
        self.assertEqual([r["name"] for r in c["ratelimits"]], ["WRITES", "READS", "ADMINS"])
        self.assertTrue(all(r["simple"]["period"] in (10, 60) for r in c["ratelimits"]))
        self.assertIs(c["observability"]["enabled"], False)
        self.assertEqual(len(c["triggers"]["crons"]), 1)
        p = json.loads((tool.SERVER / "package.json").read_text(encoding="utf-8"))
        self.assertIn("migrations apply DB --remote", p["scripts"]["deploy"])
        self.assertNotIn("dependencies", p)

    def test_no_secrets_paths_or_outside_imports(self):
        for f in tool.SERVER.rglob("*"):
            if not f.is_file() or "node_modules" in f.parts:
                continue
            text = f.read_text(encoding="utf-8")
            self.assertIsNone(re.search(r"[A-Z]:\\\\?Users|\b[A-Z]:\\Prog", text), f.name)
            self.assertIsNone(re.search(r"ADMIN_SECRET=\S", text), f.name)
            if f.suffix == ".js":
                self.assertTrue(all(i.startswith("./") for i in re.findall(r'from "([^"]+)"', text)), f.name)
                self.assertNotIn("console.", text)


class WorkerTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.rig = tool.Rig()

    @classmethod
    def tearDownClass(cls):
        cls.rig.close()

    def setUp(self):
        self.rig.reset(limits=OFF)

    # ---- short forms ----

    def submit(self, n, score=1000.0, drill="wide_flick", headers=None, **change):
        body = {"drill": drill, "score": score, "accuracy": 90.0, "achieved": NOW - 100, "name": "Player %d" % n}
        body.update(change)
        return self.rig.ask("POST", "/v1/scores", headers or keys(n), body)

    def board(self, drill="wide_flick", me=None):
        a = self.rig.ask("GET", "/v1/boards/" + drill, {"X-Player": ident(me)} if me is not None else {})
        self.assertEqual(a.status, 200, a.body)
        return a.json

    def fresh(self):
        """A copy of the Worker without anything cached."""
        self.rig.reset(limits=OFF, keep=True)

    def refused(self, a, status, code):
        self.assertEqual((a.status, a.json), (status, {"error": code}))

    # ---- scores and boards ----

    def test_submit_and_board(self):
        a = self.submit(1, 1234.5, name="Ada", accuracy=87.6)
        self.assertEqual((a.status, a.json), (200, {"best": True}))
        self.assertEqual(self.board(me=1), {"drill": "wide_flick", "rank": 1, "rank_limit": 1000, "rows": [
            {"id": ident(1), "name": "Ada", "score": 1234.5, "accuracy": 87.6, "achieved": NOW - 100, "course": False}]})
        self.assertEqual(self.board("micro", 1)["rows"], [])
        self.assertIsNone(self.board("micro", 1)["rank"])
        self.assertIsNone(self.board()["rank"])
        self.assertNotIn(secret(1), json.dumps(self.rig.query("SELECT * FROM players")))
        self.assertEqual(self.rig.query("SELECT hash FROM players")[0][0], hashlib.sha256(secret(1).encode()).hexdigest())

    def test_only_the_best_counts(self):
        self.submit(1, 1000)
        self.assertEqual(self.submit(1, 900).json, {"best": False})
        self.assertEqual(self.submit(1, 1000).json, {"best": False})
        self.assertEqual(self.board()["rows"][0]["score"], 1000)
        self.assertEqual(self.submit(1, 1100, name="New name").json, {"best": True})
        self.assertEqual([(r["score"], r["name"]) for r in self.board()["rows"]], [(1100, "New name")])
        self.assertEqual(self.rig.query("SELECT COUNT(*) FROM scores"), [(1,)])

    def test_ties_go_to_the_first(self):
        self.submit(3, 2000, achieved=NOW - 50)
        self.submit(2, 2000, achieved=NOW - 90)
        self.submit(5, 2000, achieved=NOW - 50)
        self.submit(4, 2000.1, achieved=NOW - 10)
        self.assertEqual([r["id"] for r in self.board()["rows"]], [ident(i) for i in (4, 2, 3, 5)])
        self.assertEqual([self.board(me=i)["rank"] for i in (4, 2, 3, 5)], [1, 2, 3, 4])

    def fill(self, count):
        with self.rig.lock:
            self.rig.db.executemany("INSERT INTO players (id, hash, name) VALUES (?, 'x', ?)",
                                    [(ident(i), "P%d" % i) for i in range(1, count + 1)])
            # many ties: five players share each score, and some of those the time
            self.rig.db.executemany("INSERT INTO scores VALUES (?, 'wide_flick', ?, 900, ?, NULL)",
                                    [(ident(i), 100000 - i // 5, 1700000000 + i % 2) for i in range(1, count + 1)])

    def test_rank_outside_the_top_100(self):
        self.fill(1300)
        order = [r[0] for r in self.rig.query("SELECT player FROM scores ORDER BY score DESC, achieved, player")]
        self.assertEqual([r["id"] for r in self.board()["rows"]], order[:100])
        for place in (1, 57, 100, 101, 102, 103, 517, 999, 1000):
            a = self.rig.ask("GET", "/v1/boards/wide_flick", {"X-Player": order[place - 1]})
            self.assertEqual(a.json["rank"], place)
        self.assertEqual(self.rig.ask("GET", "/v1/boards/wide_flick", {"X-Player": order[1200]}).json["rank"], 1000)
        self.assertIsNone(self.board(me=99999)["rank"])
        # one list serves everybody: asking for a place reads one row more, also after somebody's new best
        self.submit(5000, 9000)
        self.rig.statements.clear()
        self.assertEqual(self.rig.ask("GET", "/v1/boards/wide_flick", {"X-Player": order[516]}).json["rank"], 517)
        self.assertFalse([t for t in self.rig.statements if "LIMIT" in t and "JOIN" not in t])

    def test_queries_use_indexes(self):
        self.fill(150)
        self.assertEqual(self.rig.ask("GET", "/").status, 200)
        self.board(me=140)
        self.board("day-" + date(TODAY))
        self.course(140)
        self.rig.cron()
        self.submit(900)
        self.rig.ask("POST", "/v1/me/name", keys(900), {"name": "x"})
        self.rig.ask("DELETE", "/v1/me", keys(900))
        self.assertGreater(len(self.rig.statements), 8)
        for text in self.rig.statements:
            count = max([int(n) for n in re.findall(r"\?(\d+)", text)] or [0])
            plan = " | ".join(r[3] for r in self.rig.query("EXPLAIN QUERY PLAN " + text, [1] * count))
            self.assertNotRegex(plan, r"SCAN (s|p|scores|players|networks|days)\b", text)
            self.assertNotIn("TEMP B-TREE", plan, text)

    def test_board_is_cached_for_a_short_time(self):
        self.submit(1)
        self.board()
        with self.rig.lock:
            self.rig.db.execute("UPDATE players SET name = 'Changed'")
        self.assertEqual(self.board()["rows"][0]["name"], "Player 1")
        self.rig.later(31)
        self.assertEqual(self.board()["rows"][0]["name"], "Changed")

    # ---- checks ----

    def test_bad_values(self):
        for change, code in [
            ({"score": 22000.1}, "bad_score"), ({"score": 0}, "bad_score"), ({"score": -5}, "bad_score"),
            ({"score": "1000"}, "bad_score"), ({"score": None}, "bad_score"), ({"score": True}, "bad_score"),
            ({"score": [1000]}, "bad_score"), ({"score": 1e300}, "bad_score"),
            ({"accuracy": 100.1}, "bad_score"), ({"accuracy": -1}, "bad_score"), ({"accuracy": 0}, "bad_score"),
            ({"accuracy": 19}, "bad_score"), ({"score": 20000, "accuracy": 40}, "bad_score"),
            ({"achieved": 5}, "bad_time"), ({"achieved": NOW - 0.5}, "bad_time"), ({"achieved": "now"}, "bad_score"),
            ({"drill": "nope"}, "unknown_drill"), ({"drill": "warm_flick"}, "unknown_drill"), ({"drill": "sens_mix"}, "unknown_drill"),
            ({"drill": "constructor"}, "unknown_drill"), ({"drill": "__proto__"}, "unknown_drill"), ({"drill": 7}, "unknown_drill"),
            ({"extra": 1}, "bad_fields"), ({"rank": 1}, "bad_fields"),
        ]:
            with self.subTest(change):
                self.refused(self.submit(1, **change), 400, code)
        self.assertEqual(self.rig.query("SELECT COUNT(*) FROM players"), [(0,)])
        raw = b'{"drill":"wide_flick","score":1e999,"accuracy":90,"achieved":%d,"name":"a"}' % NOW
        self.refused(self.rig.ask("POST", "/v1/scores", keys(1), raw), 400, "bad_score")

    def test_own_drills(self):
        """Drills that players make themselves (src/Core/OwnDrills.cs) have no board, whatever a changed client sends."""
        self.at(TODAY)
        for own in ["own_AQEMGQAAAAQA", "own_AQMMGQEMDwQC", "own_wide_flick", "own_" + daily_drill(TODAY)]:
            with self.subTest(own):
                self.refused(self.submit(1, drill=own, name="Wide flicks"), 400, "unknown_drill")
                self.refused(self.submit(1, 500, own, accuracy=100, day=date(TODAY), achieved=TODAY * DAY + 5), 400, "unknown_drill")
                self.assertGreaterEqual(self.rig.ask("GET", "/v1/boards/" + own).status, 400)
        self.assertEqual(self.rig.query("SELECT COUNT(*) FROM players"), [(0,)])
        self.assertEqual(self.rig.query("SELECT COUNT(*) FROM scores"), [(0,)])

    def test_good_edges(self):
        self.assertEqual(self.submit(1, 22000, accuracy=100).status, 200)
        self.assertEqual(self.submit(1, 25, accuracy=20.0).status, 200)     # 100 hits, 399 misses, rounded
        self.assertEqual(self.submit(1, 6000, "track_smooth", accuracy=100).status, 200)
        self.assertEqual(self.submit(1, 300, "track_smooth", accuracy=5).status, 200)
        # drills that end by count: thirty of thirty with time points, a 180 ms median, and points for leaving targets alone
        self.assertEqual(self.submit(1, 3062.4, "range_hard", accuracy=71).status, 200)
        self.refused(self.submit(1, 3100.1, "range_hard"), 400, "bad_score")
        self.assertEqual(self.submit(1, 820, "react_simple", accuracy=100).status, 200)
        self.refused(self.submit(1, 901, "react_simple"), 400, "bad_score")
        self.assertEqual(self.submit(1, 400, "react_gonogo", accuracy=0).status, 200)
        self.assertEqual(self.submit(2, 500, achieved=NOW + 90000).status, 200)
        self.assertLessEqual(self.rig.query("SELECT achieved FROM scores WHERE player = ?", [ident(2)])[0][0], time.time() + 1)

    def test_names(self):
        for bad in ["", "   ", "a" * 33, "a\nb", "a\x00b", "a\u202eb", "a\u200bb", "\u3164", "a\ufeffb", "a\u2028b", "\u2800",
                    "a\ud800b", "\ue000", "a\u0301\u0302\u0303\u0304", "\u0301", "a\U000e0041", 5, None, ["a"], "x" * 500]:
            with self.subTest(ascii(bad)):
                self.refused(self.submit(1, name=bad), 400, "bad_name")
        for good, kept in [("  J\u00f6rg  B ", "J\u00f6rg B"), ("Jo\u0308rg", "J\u00f6rg"), ("a" * 32, "a" * 32), ("\u65e5\u672c", "\u65e5\u672c"),
                           ("a\u00a0b", "a b"), ("<b>x</b>", "<b>x</b>")]:
            with self.subTest(ascii(good)):
                self.fresh()
                self.assertEqual(self.submit(1, self.next_score(), name=good).status, 200)
                self.assertEqual(self.board()["rows"][0]["name"], kept)

    counter = 1000

    def next_score(self):
        WorkerTest.counter += 1
        return WorkerTest.counter

    def test_injection_strings_are_only_text(self):
        evil = "'); DROP TABLE scores; --"
        self.assertEqual(self.submit(1, name=evil).status, 200)
        self.assertEqual(self.submit(2, name="' OR '1'='1").status, 200)
        self.assertEqual([r["name"] for r in self.board()["rows"]], [evil, "' OR '1'='1"])
        for path in ("wide_flick'--", "wide_flick%27%20OR%201=1", "../me", "__proto__", "constructor", "x" * 65):
            self.assertIn(self.rig.ask("GET", "/v1/boards/" + path).status, (400, 404))
        self.refused(self.rig.ask("GET", "/v1/boards/wide_flick", {"X-Player": "' OR 1=1 --"}), 400, "bad_player")
        for field in ("player", "drill"):
            body = {"player": ident(1), "drill": "wide_flick"}
            body[field] = "' OR '1'='1"
            self.rig.ask("POST", "/v1/admin/remove", self.admin(), body)
        self.assertEqual(self.rig.query("SELECT COUNT(*) FROM scores"), [(2,)])

    def test_bodies(self):
        for body, status, code in [
            (b"{", 400, "bad_json"), (b"", 400, "bad_json"), (b"[]", 400, "bad_json"), (b"null", 400, "bad_json"),
            (b"\xff\xfe", 400, "bad_json"), (b"[" * 1000, 400, "bad_json"), (b"{}", 400, "bad_fields"),
            (b" " * 2049, 413, "too_large"), (b"x" * 5000000, 413, "too_large"),
        ]:
            with self.subTest(body[:9]):
                self.refused(self.rig.ask("POST", "/v1/scores", keys(1), body), status, code)
        self.refused(self.submit(1, headers=dict(keys(1), **{"Content-Type": "text/plain"})), 415, "not_json")

    def test_credentials(self):
        self.submit(1, 1000)
        wrong = dict(keys(1), **{"X-Player-Secret": secret(2)})
        self.refused(self.submit(1, 2000, headers=wrong), 403, "wrong_secret")
        self.refused(self.rig.ask("POST", "/v1/me/name", wrong, {"name": "Thief"}), 403, "wrong_secret")
        self.refused(self.rig.ask("DELETE", "/v1/me", wrong), 403, "wrong_secret")
        for h, code in [({"X-Player": "1"}, "bad_player"), ({"X-Player": ident(1).upper().replace("0", "A")}, "bad_player"),
                        ({"X-Player-Secret": ""}, "bad_secret"), ({"X-Player-Secret": "ab"}, "bad_secret")]:
            self.refused(self.submit(1, 2000, headers=dict(keys(1), **h)), 400, code)
        self.refused(self.submit(1, headers={"Content-Type": "application/json"}), 400, "bad_player")
        self.assertEqual([(r["name"], r["score"]) for r in self.board()["rows"]], [("Player 1", 1000)])

    def test_same_moment(self):
        """Many requests at once leave the best score, and only one owner."""
        def go(i):
            self.submit(1, 1000 + i, headers=dict(keys(1), **{"X-Player-Secret": secret(1 if i % 2 else 2)}))
        threads = [threading.Thread(target=go, args=(i,)) for i in range(20)]
        for t in threads:
            t.start()
        for t in threads:
            t.join()
        owner = self.rig.query("SELECT hash FROM players")
        self.assertEqual(len(owner), 1)
        odd = owner[0][0] == hashlib.sha256(secret(1).encode()).hexdigest()
        self.assertEqual(self.rig.query("SELECT score FROM scores"), [(10190 if odd else 10180,)])

    def test_change_between_reading_and_writing(self):
        self.submit(1, 1000)
        for change, kept in [("UPDATE scores SET score = 30000", [(30000,)]), ("UPDATE players SET hash = 'x'", [(30000,)]),
                             ("UPDATE players SET blocked = 1", [(30000,)])]:
            with self.subTest(change):
                self.rig.meanwhile = change
                self.submit(1, 2000 if change.startswith("UPDATE scores") else 4000)
                self.assertIsNone(self.rig.meanwhile)
                self.assertEqual(self.rig.query("SELECT score FROM scores"), kept)
                with self.rig.lock:
                    self.rig.db.execute("UPDATE players SET blocked = 0, hash = ?", [hashlib.sha256(secret(1).encode()).hexdigest()])

    # ---- the course of a run ----

    def course(self, n, board="wide_flick"):
        return self.rig.ask("GET", "/v1/courses/%s/%s" % (board, ident(n)))

    def test_course(self):
        points = [0, 100, 75, 275, 275, 0, 300, 20000, 19700, 19800]
        self.assertEqual(self.submit(1, 19800.0, course=points).status, 200)
        self.submit(2, 500)
        self.assertEqual([r["course"] for r in self.board()["rows"]], [True, False])
        self.assertEqual(self.course(1).json, {"drill": "wide_flick", "id": ident(1), "score": 19800, "course": points})
        self.refused(self.course(2), 404, "no_course")
        self.refused(self.course(3), 404, "no_course")
        # it goes with the best score only
        self.assertEqual(self.submit(1, 100, course=[100]).json, {"best": False})
        self.assertEqual(self.course(1).json["course"], points)
        self.submit(1, 19900.5, course=[0, 19901])
        self.assertEqual(self.course(1).json["course"], [0, 19901])
        self.submit(1, 20000)
        self.refused(self.course(1), 404, "no_course")

    def test_longest_course(self):
        """121 numbers with the longest name fit, come back unchanged and stay small."""
        points = [max(0, 50000 - (120 - i) * 416 + (-290 if i % 2 else 0)) for i in range(121)]
        a = self.submit(1, points[-1], "speed_grid", accuracy=100, name="\U0001f600" * 16, course=points)
        self.assertEqual(a.json, {"best": True})
        self.assertEqual(self.course(1, "speed_grid").json["course"], points)
        self.assertLess(self.rig.query("SELECT LENGTH(course) FROM scores")[0][0], 330)
        self.assertEqual(self.submit(2, 900, "react_peek", accuracy=100, course=[0, 0, 0, 0, 0, 850, 400, 900]).status, 200)

    def test_bad_courses(self):
        for c in [None, [], {}, "abc", 5, True, [[1000]], {"0": 1000, "length": 1}, ["1000"], [None, 1000], [0.5, 1000], [-1, 1000],
                  [True, 1000], [1000.5], [22001, 22000, 1000], [1e300, 1000], [2 ** 53, 1000], [999], [1001], [1000, 0],
                  [0, 1301, 1000], [1000] * 122]:
            with self.subTest(str(c)[:40]):
                self.refused(self.submit(1, 1000, course=c), 400, "bad_course")
        self.refused(self.submit(1, 1000, course=[1000] * 600), 413, "too_large")
        self.assertEqual(self.rig.query("SELECT COUNT(*) FROM players"), [(0,)])
        self.assertEqual(self.submit(1, 1000, course=[0, 1300, 1000]).status, 200)

    def test_course_addresses(self):
        for path, status in [("wide_flick/x", 404), ("wide_flick/" + ident(1) + "0", 404), ("nope/" + ident(1), 400), ("wide_flick", 404),
                             ("day-2020-01-01/" + ident(1), 400), ("constructor/" + ident(1), 400), ("wide_flick/%27%20OR%201=1", 404)]:
            self.assertEqual(self.rig.ask("GET", "/v1/courses/" + path).status, status, path)
        self.assertEqual(self.rig.ask("POST", "/v1/courses/micro/" + ident(1), {}, {}).status, 405)

    # ---- the daily challenge ----

    def at(self, day, seconds=43200):
        """Sets the Worker's clock."""
        self.rig.later(day * DAY + seconds - time.time())

    def play(self, n, number, score=500, **change):
        change = dict({"day": date(number), "achieved": number * DAY + 40000, "accuracy": 100}, **change)
        return self.submit(n, score, daily_drill(number), **change)

    def test_the_same_day_as_in_the_app(self):
        self.assertGreater(len(DAILY), 5)
        for want in DAILY:
            self.at(calendar.timegm(time.strptime(want["day"], "%Y-%m-%d")) // DAY)
            self.assertEqual(self.rig.ask("GET", "/v1/daily").json,
                             {"board": "day-" + want["day"], "drill": want["drill"], "seed": want["seed"]})

    def test_daily(self):
        self.at(TODAY)
        board, drill = "day-" + date(TODAY), daily_drill(TODAY)
        self.assertEqual(self.play(1, TODAY, 500, course=[0, 500]).json, {"best": True})
        self.assertEqual(self.play(2, TODAY, 600).json, {"best": True})
        self.assertEqual(self.play(1, TODAY, 400).json, {"best": False})
        b = self.board(board, 1)
        self.assertEqual((b["drill"], b["rank"], [(r["id"], r["score"], r["course"]) for r in b["rows"]]),
                         (board, 2, [(ident(2), 600, False), (ident(1), 500, True)]))
        self.assertEqual(self.course(1, board).json["course"], [0, 500])
        # a ranking of its own, in both directions
        self.assertEqual(self.board(drill)["rows"], [])
        self.submit(3, 700, drill, accuracy=100)
        self.assertEqual(len(self.board(board)["rows"]), 2)
        # the next day starts empty and leaves this one alone
        self.at(TODAY + 1)
        self.assertEqual(self.play(1, TODAY + 1, 100).json, {"best": True})
        self.assertEqual([len(self.board("day-" + date(TODAY + i))["rows"]) for i in (0, 1)], [2, 1])

    def test_daily_only_on_its_day(self):
        d = TODAY + 3
        late = d * DAY + DAY - 1
        for clock, day, start, want in [
            ((d, 0), d, d * DAY, None), ((d, DAY - 2), d, late, None), ((d + 1, 200), d, late, None), ((d + 1, 298), d, late, None),
            ((d + 1, 301), d, late, "day_over"), ((d + 2, 5), d, late, "day_over"), ((d - 1, DAY - 5), d, d * DAY, "day_not_yet"),
            ((d - 2, 5), d, d * DAY, "unknown_day"), ((d, 100), d, late + 1, "bad_time"), ((d, 100), d, d * DAY - 1, "bad_time"),
        ]:
            with self.subTest((clock[0] - d, clock[1], start - d * DAY)):
                self.rig.reset(limits=OFF)
                self.at(*clock)
                a = self.play(1, day, achieved=start)
                self.assertEqual((a.status, a.json.get("error")), (400 if want else 200, want))
                self.assertEqual(self.rig.query("SELECT COUNT(*) FROM scores"), [(0 if want else 1,)])

    def test_bad_days(self):
        self.at(TODAY)
        for bad in [None, 5, "", "today", "2026-02-30", "2026-13-01", date(TODAY) + " ", "day-" + date(TODAY), "1999-01-01", [date(TODAY)],
                    "' OR 1=1", date(TODAY) + "\n", "\u0662\u0660\u0662\u0666-01-01"]:
            with self.subTest(ascii(bad)):
                self.refused(self.play(1, TODAY, day=bad), 400, "unknown_day")
        other = self.submit(1, 500, daily_drill(TODAY + 1), accuracy=100, day=date(TODAY), achieved=TODAY * DAY + 5)
        self.refused(other, 400, "wrong_drill")
        self.refused(self.play(1, TODAY, 1e6), 400, "bad_score")
        for name in ("day-" + date(TODAY + 1), "day-" + date(TODAY - 31), "day-2026-02-30", "day-", "day-x", "day-99999-01-01"):
            self.refused(self.rig.ask("GET", "/v1/boards/" + name), 400, "unknown_day")
        self.refused(self.submit(1, drill="day-" + date(TODAY)), 400, "unknown_drill")
        self.assertEqual(self.rig.query("SELECT COUNT(*) FROM players"), [(0,)])

    def test_old_days_are_deleted(self):
        self.at(TODAY)
        self.play(1, TODAY, course=[0, 500])
        self.submit(1)
        self.at(TODAY + 30)
        self.rig.cron()
        self.assertEqual(len(self.board("day-" + date(TODAY))["rows"]), 1)
        self.at(TODAY + 31, 300)
        self.refused(self.rig.ask("GET", "/v1/boards/day-" + date(TODAY)), 400, "unknown_day")
        self.rig.cron()
        self.assertEqual(self.rig.query("SELECT drill FROM scores"), [("wide_flick",)])

    def test_deleting_covers_days_and_courses(self):
        self.at(TODAY)
        board = "day-" + date(TODAY)

        def both(n):
            self.assertEqual(self.play(n, TODAY, course=[500]).status, 200)
            self.assertEqual(self.submit(n, 1000, course=[1000]).status, 200)
            self.assertEqual(len(self.board(board)["rows"]), 1)

        def gone(n):
            self.assertEqual(self.board(board)["rows"], [])
            self.refused(self.course(n, board), 404, "no_course")
            self.refused(self.course(n), 404, "no_course")
            self.assertEqual(self.rig.query("SELECT * FROM scores"), [])

        both(1)
        self.rig.ask("DELETE", "/v1/me", keys(1))
        gone(1)
        both(2)
        self.rig.ask("POST", "/v1/admin/block", self.admin(), {"player": ident(2), "blocked": True})
        gone(2)
        self.refused(self.play(2, TODAY, 900), 403, "blocked")
        both(3)
        self.rig.ask("POST", "/v1/admin/remove", self.admin(), {"player": ident(3), "drill": board})
        self.assertEqual(self.rig.query("SELECT drill FROM scores"), [("wide_flick",)])

    # ---- rename and delete ----

    def test_rename(self):
        self.submit(1)
        self.submit(1, drill="micro")
        self.board()
        self.assertEqual(self.rig.ask("POST", "/v1/me/name", keys(1), {"name": " Zoe "}).json, {"name": "Zoe"})
        self.assertEqual([self.board(d)["rows"][0]["name"] for d in ("wide_flick", "micro")], ["Zoe", "Zoe"])
        self.refused(self.rig.ask("POST", "/v1/me/name", keys(1), {"name": "a\tb"}), 400, "bad_name")
        self.refused(self.rig.ask("POST", "/v1/me/name", keys(9), {"name": "Nobody"}), 404, "unknown_player")

    def test_delete_removes_everything(self):
        self.submit(1)
        self.submit(1, drill="micro")
        self.submit(2)
        with self.rig.lock:
            self.rig.db.execute("INSERT INTO scores VALUES (?, 'old_drill', 1, 1, 1, NULL)", [ident(1)])
        self.board()
        self.assertEqual(self.rig.ask("DELETE", "/v1/me", keys(1)).json, {"deleted": True})
        for table in ("players", "scores"):
            self.assertNotIn(ident(1), json.dumps(self.rig.query("SELECT * FROM " + table)))
        self.assertEqual([r["id"] for r in self.board()["rows"]], [ident(2)])
        self.assertEqual(self.rig.ask("DELETE", "/v1/me", keys(1)).json, {"deleted": True})

    # ---- limits ----

    def test_rate_limits(self):
        limits = {r["name"]: r["simple"]["limit"] for r in tool.config()["ratelimits"]}
        self.rig.reset(limits=limits)

        def count(ask, ip):
            n = 0
            while n < 200:
                a = ask({"CF-Connecting-IP": ip() if callable(ip) else ip})
                if a.status == 429:
                    self.assertEqual((a.json, a.headers["retry-after"]), ({"error": "too_many"}, "60"))
                    return n
                n += 1
            return n

        write = lambda h: self.submit(1, headers=dict(keys(1), **h))
        read = lambda h: self.rig.ask("GET", "/v1/boards/micro", h)
        admin = lambda h: self.rig.ask("POST", "/v1/admin/block", dict(h, **{"X-Admin-Secret": "guess"}), {})
        self.assertEqual(count(write, "192.0.2.1"), limits["WRITES"])
        self.assertEqual(count(write, "192.0.2.2"), limits["WRITES"])
        self.assertEqual(count(read, "192.0.2.1"), limits["READS"])
        self.assertEqual(count(admin, "192.0.2.1"), limits["ADMINS"])
        # one household's IPv6 addresses are one caller, however they are written
        many = iter(["2001:db8::%x" % i if i % 2 else "2001:db8:0:0:1::%x" % i for i in range(1, 300)])
        self.assertEqual(count(write, lambda: next(many)), limits["WRITES"])
        self.assertEqual(write({"CF-Connecting-IP": "2001:db8:0:1::1"}).status, 200)
        self.assertNotIn("192.0.2", "\n".join(self.rig.db.iterdump()))

    def test_works_without_the_binding(self):
        self.rig.reset(limits=None)
        self.assertEqual(self.submit(1).status, 200)

    def test_changes_per_day(self):
        self.submit(1, 1000)
        with self.rig.lock:
            self.rig.db.execute("UPDATE players SET changes = 199")
        self.assertEqual(self.submit(1, 1001).status, 200)
        self.refused(self.submit(1, 1002), 429, "too_many")
        self.refused(self.rig.ask("POST", "/v1/me/name", keys(1), {"name": "More"}), 429, "too_many")
        self.assertEqual(self.submit(2, 1002).status, 200)
        self.rig.later(86400)
        self.assertEqual(self.submit(1, 1003).status, 200)
        self.assertEqual(self.rig.query("SELECT changes FROM players WHERE id = ?", [ident(1)]), [(1,)])

    def test_new_players_per_day(self):
        self.submit(1)
        with self.rig.lock:
            self.rig.db.execute("UPDATE days SET players = 2000")
        nonce = self.rig.query("SELECT nonce FROM days")
        self.refused(self.submit(2), 503, "busy")
        self.assertEqual(self.submit(1, 1500).status, 200)
        self.rig.later(86400)
        self.assertEqual(self.submit(2).status, 200)
        self.assertEqual(self.rig.query("SELECT players FROM days"), [(1,)])
        self.assertNotEqual(self.rig.query("SELECT nonce FROM days"), nonce)

    def come(self, n, ip):
        return self.submit(n, headers=dict(keys(n), **{"CF-Connecting-IP": ip}))

    def test_new_players_per_network(self):
        for n in range(20):
            self.assertEqual(self.come(n, "192.0.2.1").status, 200)
        a = self.come(20, "192.0.2.1")
        self.refused(a, 429, "too_many")
        self.assertEqual(a.headers["retry-after"], "3600")
        self.assertEqual(self.rig.query("SELECT players FROM days"), [(20,)])       # a flood does not use up the places
        self.assertEqual(self.come(20, "192.0.2.2").status, 200)                    # others still get in
        self.assertEqual(self.submit(3, 5000, headers=dict(keys(3), **{"CF-Connecting-IP": "192.0.2.1"})).status, 200)
        # one rented IPv6 block, a new /64 each time
        got = [self.come(100 + i, "2001:db8:7:%x::1" % i).status for i in range(25)]
        self.assertEqual(got, [200] * 20 + [429] * 5)
        self.rig.later(86400)
        self.assertEqual(self.come(21, "192.0.2.1").status, 200)

    def test_network_limit_at_the_same_moment(self):
        threads = [threading.Thread(target=self.come, args=(n, "192.0.2.1")) for n in range(40)]
        for t in threads:
            t.start()
        for t in threads:
            t.join()
        self.assertEqual(self.rig.query("SELECT COUNT(*) FROM players"), [(20,)])
        self.assertEqual(self.rig.query("SELECT COUNT(*) FROM scores"), [(20,)])

    def test_network_limit_between_reading_and_writing(self):
        self.come(1, "192.0.2.1")
        self.rig.meanwhile = "UPDATE networks SET players = 20"
        self.refused(self.come(2, "192.0.2.1"), 429, "too_many")
        self.assertEqual(self.rig.query("SELECT COUNT(*) FROM players"), [(1,)])

    def test_addresses_are_not_stored(self):
        self.come(1, "192.0.2.1")
        dump = "\n".join(self.rig.db.iterdump())
        first = self.rig.query("SELECT day, network FROM networks")[0]
        nonce = self.rig.query("SELECT nonce FROM days")[0][0]
        self.assertNotIn("192.0.2", dump)
        self.assertRegex(first[1], "^[0-9a-f]{64}$")
        # not a plain hash, and the database alone does not lead to the address
        self.assertNotEqual(first[1], hashlib.sha256(b"192.0.2.1").hexdigest())
        self.assertNotEqual(first[1], hmac.new(nonce.encode(), b"192.0.2.1", "sha256").hexdigest())
        self.assertEqual(first[1], hmac.new((nonce + tool.ADMIN).encode(), b"192.0.2.1", "sha256").hexdigest())
        self.rig.cron()
        self.assertEqual(self.rig.query("SELECT COUNT(*) FROM networks"), [(1,)])
        self.rig.later(86400)
        self.come(2, "192.0.2.1")
        self.assertNotIn(first[1], "\n".join(self.rig.db.iterdump()))
        self.rig.later(2 * 86400)
        self.rig.cron()                             # also gone when nobody new comes
        self.assertEqual(self.rig.query("SELECT * FROM networks") + self.rig.query("SELECT * FROM days"), [])

    # ---- the owner ----

    def admin(self, s=tool.ADMIN):
        return {"X-Admin-Secret": s, "Content-Type": "application/json"}

    def test_admin(self):
        for n in (1, 2):
            self.submit(n)
            self.submit(n, drill="micro")
        self.board()
        a = self.rig.ask("POST", "/v1/admin/remove", self.admin(), {"player": ident(1), "drill": "micro"})
        self.assertEqual(a.json, {"removed": True})
        self.assertEqual(len(self.board("micro")["rows"]), 1)
        self.assertEqual(len(self.board()["rows"]), 2)
        a = self.rig.ask("POST", "/v1/admin/remove", self.admin(), {"player": ident(1), "drill": "all"})
        self.assertEqual(len(self.board()["rows"]), 1)
        a = self.rig.ask("POST", "/v1/admin/remove", self.admin(), {"player": ident(1), "drill": "all"})
        self.assertEqual(a.json, {"removed": False})

        self.assertEqual(self.rig.ask("POST", "/v1/admin/block", self.admin(), {"player": ident(2), "blocked": True}).status, 200)
        self.assertEqual(self.board()["rows"], [])
        self.refused(self.submit(2, 5000), 403, "blocked")
        self.refused(self.rig.ask("POST", "/v1/me/name", keys(2), {"name": "x"}), 403, "blocked")
        self.rig.ask("POST", "/v1/admin/block", self.admin(), {"player": ident(2), "blocked": False})
        self.assertEqual(self.submit(2, 5000).status, 200)
        self.refused(self.rig.ask("POST", "/v1/admin/block", self.admin(), {"player": ident(77), "blocked": True}), 404, "unknown_player")
        # blocked players can still have their data deleted
        self.rig.ask("POST", "/v1/admin/block", self.admin(), {"player": ident(2), "blocked": True})
        self.assertEqual(self.rig.ask("DELETE", "/v1/me", keys(2)).status, 200)
        self.assertEqual(self.rig.query("SELECT COUNT(*) FROM players WHERE id = ?", [ident(2)]), [(0,)])

    def test_admin_needs_the_secret(self):
        self.submit(1)
        body = {"player": ident(1), "drill": "all"}
        for h in (self.admin("wrong"), self.admin(tool.ADMIN + "x"), self.admin("x" * 300), {"Content-Type": "application/json"}):
            self.refused(self.rig.ask("POST", "/v1/admin/remove", h, body), 403, "forbidden")
        for unset in (None, "short"):
            self.rig.reset(limits=OFF, admin=unset, keep=True)
            for s in ("undefined", "", "short"):
                self.refused(self.rig.ask("POST", "/v1/admin/remove", self.admin(s), body), 403, "forbidden")
        self.assertEqual(len(self.board()["rows"]), 1)

    # ---- public read-only leaderboard ----

    def test_public_page(self):
        empty = self.rig.ask("GET", "/")
        self.assertEqual(empty.status, 200)
        self.assertIn("text/html", empty.headers["content-type"])
        self.assertEqual(empty.headers["cache-control"], "no-store")
        self.assertIn("No scores yet", empty.body)
        self.assertIn("Wide flicks", empty.body)
        self.assertIn('href="?drill=flash"', empty.body)
        self.assertIn('href="/online.json" download="online.json"', empty.body)
        self.assertEqual(self.rig.query("SELECT COUNT(*) FROM players"), [(0,)])
        head = self.rig.ask("HEAD", "/")
        self.assertEqual((head.status, head.body), (200, ""))
        nonce = re.search(r'<script nonce="([a-f0-9]+)">', empty.body)[1]
        self.assertIn("'nonce-" + nonce + "'", empty.headers["content-security-policy"])
        self.assertNotIn(nonce, head.headers["content-security-policy"])
        self.assertEqual(self.submit(1, 960, "flash", name="<b>One & two</b>").status, 200)
        self.assertEqual(self.submit(2, 1200, "flash", name="Faster").status, 200)
        page = self.rig.ask("GET", "/").body
        self.assertIn('<h2 id="name">Flash dodge</h2>', page)
        self.fresh()
        self.assertIn('<h2 id="name">Flash dodge</h2>', self.rig.ask("GET", "/").body)
        self.assertNotIn("<b>One", page)
        self.assertLess(page.index("Faster"), page.index("&lt;b&gt;One &amp; two&lt;/b&gt;"))
        self.assertIn("1,200", page)
        self.assertNotIn(ident(1), page)
        self.assertNotIn(secret(1), page)
        self.assertEqual(self.rig.ask("DELETE", "/v1/me", keys(2)).status, 200)
        self.assertNotIn("Faster", self.rig.ask("GET", "/?drill=flash").body)
        self.assertIn("No scores yet", self.rig.ask("GET", "/?drill=rooms").body)

    def test_public_config_is_just_the_worker_origin(self):
        self.rig.broken = True  # the file needs no database
        config = self.rig.ask("GET", "/online.json?url=https://other.example", keys(1))
        self.assertEqual(config.status, 200)
        self.assertEqual(config.json, {"url": "https://board.test"})
        self.assertIn("application/json", config.headers["content-type"])
        self.assertEqual(config.headers["content-disposition"], 'attachment; filename="online.json"')
        head = self.rig.ask("HEAD", "/online.json")
        self.assertEqual((head.status, head.body), (200, ""))
        self.assertEqual(head.headers["content-disposition"], config.headers["content-disposition"])
        self.assertEqual(self.rig.ask("POST", "/online.json", {}, {}).status, 404)

    def test_public_page_matches_drills_and_daily(self):
        self.at(TODAY)
        ids = re.findall(r"^\t(\w+): \{ max:", tool.DRILLS.read_text(encoding="utf-8"), re.M)
        self.assertGreaterEqual(len(ids), 48)
        for drill in ids:
            page = self.rig.ask("GET", "/?drill=" + drill)
            self.assertEqual(page.status, 200)
            self.assertIn('href="?drill=' + drill + '" aria-current="page"', page.body)
        self.assertEqual(self.submit(1, 2401, "range_easy").status, 200)
        self.assertIn("24 <small>/ 30</small>", self.rig.ask("GET", "/?drill=range_easy").body)
        self.assertEqual(self.play(3, TODAY, name="Daily only").status, 200)
        for day in ("today", date(TODAY)):
            self.assertIn("Daily only", self.rig.ask("GET", "/?day=" + day).body)
        self.assertNotIn("Daily only", self.rig.ask("GET", "/?drill=" + daily_drill(TODAY)).body)
        self.assertIn("No one posted", self.rig.ask("GET", "/?day=" + date(TODAY - 30)).body)
        for query in ["drill=constructor", "drill=nope", "day=broken", "day=" + date(TODAY + 1), "day=" + date(TODAY - 31)]:
            self.assertEqual(self.rig.ask("GET", "/?" + query).status, 404)

    def test_public_page_failure_and_rate_limit(self):
        self.rig.broken = True
        page = self.rig.ask("GET", "/")
        self.assertEqual(page.status, 503)
        self.assertIn("Rankings are unavailable", page.body)
        self.assertNotIn("INTERNAL DETAIL", page.body)
        self.rig.reset(limits={"READS": 1})
        self.assertEqual(self.rig.ask("GET", "/").status, 200)
        self.assertEqual(self.rig.ask("GET", "/").status, 429)

    # ---- everything else ----

    def test_unknown_paths(self):
        for method, path, status in [("POST", "/", 404), ("GET", "/v1/scores", 404), ("POST", "/v1/boards/micro", 405),
                                     ("GET", "/v1/admin/remove", 404), ("PUT", "/v1/me", 404), ("GET", "/v2/boards/micro", 404)]:
            self.assertEqual(self.rig.ask(method, path, {}, {} if method in ("POST", "PUT") else None).status, status, path)

    def test_errors_tell_nothing_and_nothing_is_logged(self):
        self.submit(1)
        self.fresh()
        self.rig.broken = True
        for a in (self.submit(1, 2000), self.rig.ask("GET", "/v1/boards/wide_flick"), self.rig.ask("DELETE", "/v1/me", keys(1))):
            self.refused(a, 503, "unavailable")
            self.assertEqual(a.headers["retry-after"], "600")
        self.assertEqual(self.rig.logged, [])

    def test_headers(self):
        a = self.rig.ask("GET", "/v1/boards/micro")
        self.assertEqual(a.headers["content-type"], "application/json; charset=utf-8")
        self.assertEqual(a.headers["x-content-type-options"], "nosniff")
        self.assertNotIn("access-control-allow-origin", a.headers)


if __name__ == "__main__":
    unittest.main()
