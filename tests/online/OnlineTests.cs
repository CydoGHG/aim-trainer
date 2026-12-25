// Tests of src/Online against small servers on 127.0.0.1. Run them with: python toolbox/server_test.py --only client
// Arguments: a folder for test data, and optionally the address of the real Worker code (see server_test.py).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using AimTrainer.Core;
using AimTrainer.Online;

/// <summary>A server that answers what the test tells it to, on raw sockets so that it can also misbehave.</summary>
sealed class FakeServer : IDisposable
{
    public class Request
    {
        public string Method, Path, Body;
        public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, object> Json { get { return (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(Body); } }
    }

    public delegate void Answer(Request q, Stream s);

    public readonly int Port;
    public volatile Answer OnRequest = Ok;
    readonly List<Request> requests = new List<Request>();
    readonly TcpListener listener;
    volatile bool stop;

    public FakeServer() : this(0) { }

    public FakeServer(int port)
    {
        listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Thread t = new Thread(Accept);
        t.IsBackground = true;
        t.Start();
    }

    public string Url { get { return "http://127.0.0.1:" + Port; } }
    public Request[] Requests { get { lock (requests) return requests.ToArray(); } }

    void Accept()
    {
        while (!stop)
        {
            TcpClient c;
            try { c = listener.AcceptTcpClient(); }
            catch (SocketException) { return; }
            catch (ObjectDisposedException) { return; }
            Thread t = new Thread(delegate() { Serve(c); });
            t.IsBackground = true;
            t.Start();
        }
    }

    void Serve(TcpClient c)
    {
        try
        {
            using (c)
            using (NetworkStream s = c.GetStream())
            {
                Request q = new Request();
                string[] first = Line(s).Split(' ');
                q.Method = first[0]; q.Path = first[1];
                for (string h = Line(s); h.Length > 0; h = Line(s))
                    q.Headers[h.Substring(0, h.IndexOf(':'))] = h.Substring(h.IndexOf(':') + 1).Trim();
                string n;
                byte[] b = new byte[q.Headers.TryGetValue("Content-Length", out n) ? int.Parse(n) : 0];
                for (int at = 0; at < b.Length; ) { int k = s.Read(b, at, b.Length - at); if (k <= 0) return; at += k; }
                q.Body = Encoding.UTF8.GetString(b);
                lock (requests) requests.Add(q);
                OnRequest(q, s);
            }
        }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
        catch (IndexOutOfRangeException) { }        // a connection without a request
    }

    static string Line(Stream s)
    {
        StringBuilder b = new StringBuilder();
        for (int c = s.ReadByte(); c >= 0 && c != '\n'; c = s.ReadByte()) if (c != '\r') b.Append((char)c);
        return b.ToString();
    }

    public static void Send(Stream s, int status, string body, string more)
    {
        byte[] b = Encoding.UTF8.GetBytes(body);
        byte[] h = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + " X\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: " + b.Length + "\r\n" + more + "\r\n");
        s.Write(h, 0, h.Length);
        s.Write(b, 0, b.Length);
    }

    public static Answer Fixed(int status, string body) { return delegate(Request q, Stream s) { Send(s, status, body, ""); }; }

    public static void Ok(Request q, Stream s)
    {
        Send(s, 200, q.Method == "GET" ? "{\"drill\":\"" + q.Path.Substring(11) + "\",\"rows\":[],\"rank\":null,\"rank_limit\":1000}" : "{\"best\":true}", "");
    }

    public void Dispose() { stop = true; listener.Stop(); }
}

static class OnlineTests
{
    static int failed, passed;
    static string root, real;
    static int folders;

    static int Main(string[] args)
    {
        // Numbers must not turn into "12,5" on a German PC.
        Thread.CurrentThread.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = new CultureInfo("de-DE");
        root = Path.GetFullPath(args[0]);
        real = args.Length > 1 ? args[1] : null;
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Test("address", Address);
        Test("nothing happens without an address", NotConfigured);
        Test("exactly these fields are sent", Fields);
        Test("nothing is sent while disabled", Disabled);
        Test("turning off stops a request", TurnOff);
        Test("only ranked runs are sent", OnlyRanked);
        Test("own drills are never sent", OwnNeverSent);
        Test("offline scores are kept, best per drill, and sent later", Offline);
        Test("tries again after errors, waiting longer", Retry);
        Test("Retry-After is respected", RetryAfter);
        Test("a refused score is not sent again", RefusedScore);
        Test("bad replies", BadReplies);
        Test("huge replies", HugeReplies);
        Test("slow replies", SlowReplies);
        Test("redirects are not followed", Redirects);
        Test("text from the server is cleaned", Untrusted);
        Test("the caller never waits", NeverBlocks);
        Test("the secret is protected on disk", SecretOnDisk);
        Test("damaged files", DamagedFiles);
        Test("rename", Rename);
        Test("delete, also offline and while disabled", Delete);
        Test("the queue file is never missing", NeverMissing);
        Test("nothing is lost when the app closes at once", CloseAtOnce);
        Test("delete without a usable key says so", DeleteWithoutKey);
        Test("a drill the server does not know yet", UnknownDrill);
        Test("names", Names);
        Test("the drill of the day", DailyRule);
        Test("daily runs", DailyRuns);
        Test("tries, best and days in a row", DailyTries);
        Test("daily scores that come too late or too early", DailyClosed);
        Test("the course of a run is sent", CourseSent);
        Test("a course is loaded", CourseLoaded);
        Test("bad courses from the server", CourseUntrusted);
        if (real != null) Test("with the real server code", RealServer);
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }

    static void Test(string name, Action a)
    {
        try { a(); passed++; Console.WriteLine("PASS " + name); }
        catch (Exception e) { failed++; Console.WriteLine("FAIL " + name + ": " + e); }
    }

    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
    static void Same(object want, object got, string what) { if (!Equals(want, got)) throw new Exception(what + ": wanted " + want + ", got " + got); }

    static void Until(Func<bool> ok, string what)
    {
        Stopwatch w = Stopwatch.StartNew();
        while (!ok()) { if (w.ElapsedMilliseconds > 8000) throw new Exception("waited too long: " + what); Thread.Sleep(5); }
    }

    static string Folder() { return Path.Combine(root, "t" + ++folders); }

    static OnlineBoard Board(string url, string dir)
    {
        OnlineBoard b = new OnlineBoard(url, dir);
        b.TimeoutMs = 700; b.RetryMs = 40; b.MaxRetryMs = 400;
        b.Enabled = true;
        return b;
    }

    static Profile Player(string id)
    {
        Profile p = new Profile();
        p.Id = id; p.Name = "Ada"; p.CreatedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        return p;
    }

    static RunSummary Run(string drill, double score)
    {
        RunSummary r = new RunSummary();
        r.RunId = "r1"; r.ScenarioId = drill; r.Mode = "train"; r.Ranked = true; r.Duration = 60;
        r.StartedUtc = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        r.Score = score; r.AccuracyPct = 87.54321f; r.Cm360 = 40; r.MedianReactionMs = 200;
        return r;
    }

    static int Scores(FakeServer s)
    {
        int n = 0;
        foreach (FakeServer.Request q in s.Requests) if (q.Path == "/v1/scores") n++;
        return n;
    }

    // ---- tests ----

    static void Address()
    {
        string d = Folder();
        Directory.CreateDirectory(d);
        Check(OnlineBoard.ReadAddress(d) == null, "no file");
        string[] text = { "{\"url\": \"https://board.example.com/\"}", "https://board.example.com",
                          "{\"url\": \"http://board.example.com\"}", null, "{\"url\": \"https://a:b@example.com\"}", null,
                          "{\"url\": \"file:///c:/x\"}", null, "{\"url\": 5}", null, "{", null, "[]", null, "", null,
                          "{\"url\": \"https://x.example/?a=1\"}", null, "{\"url\": \"http://127.0.0.1:81\"}", "http://127.0.0.1:81" };
        for (int i = 0; i < text.Length; i += 2)
        {
            File.WriteAllText(Path.Combine(d, "online.json"), text[i]);
            Same(text[i + 1], OnlineBoard.ReadAddress(d), text[i]);
        }
        using (OnlineBoard board = new OnlineBoard("https://board.example.com/", d))
        {
            Same("https://board.example.com/?drill=flash", board.WebUrl("flash"), "public drill link");
            Same("https://board.example.com/?day=2026-12-25", board.WebUrl("day-2026-12-25"), "daily link");
            Check(!board.Enabled && board.WebUrl("warm_flick") == null && board.WebUrl("missing") == null,
                "public links do not opt in or publish private drills");
        }
    }

    static void NotConfigured()
    {
        foreach (string url in new string[] { null, "", "http://example.com", "ftp://127.0.0.1", "nonsense" })
        {
            string d = Folder();
            using (OnlineBoard b = Board(url, d))
            {
                Check(!b.Configured, "configured: " + url);
                b.Submit(Player("p1"), Run("micro", 100)); b.Refresh("micro"); b.Rename(Player("p1")); b.DeleteMine(Player("p1"));
                Check(!b.Get("micro").Loading && b.Get("micro").Rows.Count == 0 && b.LastError == null, "state");
            }
            Check(!Directory.Exists(d), "wrote files");
        }
    }

    static void Fields()
    {
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            b.Submit(Player("p1"), Run("wide_flick", 4321.5));
            Until(delegate { return s.Requests.Length == 1; }, "request");
            FakeServer.Request q = s.Requests[0];
            Same("POST /v1/scores", q.Method + " " + q.Path, "address");
            string id = q.Headers["X-Player"], secret = q.Headers["X-Player-Secret"];
            Check(id.Length == 32 && secret.Length == 64, "id and secret");
            Same("{\"drill\":\"wide_flick\",\"score\":4321.5,\"accuracy\":87.5,\"achieved\":1796126400,\"name\":\"Ada\"}", q.Body, "body");
            List<string> h = new List<string>(q.Headers.Keys);
            h.Sort(StringComparer.OrdinalIgnoreCase);
            Same("Accept,Connection,Content-Length,Content-Type,Host,User-Agent,X-Player,X-Player-Secret", string.Join(",", h.ToArray()), "headers");
            Same("AimTrainer", q.Headers["User-Agent"], "user agent");

            b.Refresh("micro");
            Until(delegate { return s.Requests.Length == 2 && !b.Get("micro").Loading; }, "board");
            q = s.Requests[1];
            Same("GET /v1/boards/micro", q.Method + " " + q.Path, "board address");
            Check(q.Headers["X-Player"] == id && !q.Headers.ContainsKey("X-Player-Secret") && q.Body == "", "a board needs no secret");

            b.Submit(Player("p2"), Run("wide_flick", 100));
            Until(delegate { return s.Requests.Length == 3; }, "second player");
            Check(s.Requests[2].Headers["X-Player"] != id && s.Requests[2].Headers["X-Player-Secret"] != secret, "each profile has its own key");
        }
    }

    static void Disabled()
    {
        string d = Folder();
        using (FakeServer s = new FakeServer())
        {
            using (OnlineBoard b = new OnlineBoard(s.Url, d))
            {
                Check(!b.Enabled, "off by default");
                b.Submit(Player("p1"), Run("micro", 100)); b.Refresh("micro"); b.Rename(Player("p1")); b.DeleteMine(Player("p1"));
                Thread.Sleep(300);
                Same(0, s.Requests.Length, "requests");
                Check(!b.Get("micro").Loading && !b.DeletePending, "state");
                b.Enabled = true;
                Thread.Sleep(300);
                Same(0, s.Requests.Length, "a run from before is not sent later");
            }
            // waiting from earlier, but turned off after a restart
            s.OnRequest = FakeServer.Fixed(503, "{\"error\":\"unavailable\"}");
            using (OnlineBoard b = Board(s.Url, d)) { b.Submit(Player("p1"), Run("micro", 100)); Until(delegate { return s.Requests.Length > 0; }, "try"); }
            int n = s.Requests.Length;
            using (OnlineBoard b = new OnlineBoard(s.Url, d)) { Thread.Sleep(300); Same(n, s.Requests.Length, "requests after a restart"); }
        }
    }

    static void TurnOff()
    {
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            bool closed = false;
            s.OnRequest = delegate(FakeServer.Request q, Stream st)
            {
                try { closed = st.ReadByte() < 0; } catch (IOException) { closed = true; }
            };
            b.TimeoutMs = 60000;
            b.Submit(Player("p1"), Run("micro", 100));
            Until(delegate { return s.Requests.Length == 1; }, "request");
            b.Enabled = false;
            Until(delegate { return closed; }, "connection closed");
            Thread.Sleep(200);
            Same(1, s.Requests.Length, "requests");
            Check(b.LastError == null, "turning off is not an error");
        }
    }

    static void OnlyRanked()
    {
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            RunSummary r = Run("micro", 100);
            r.Ranked = false;
            b.Submit(Player("p1"), r);
            b.Submit(Player("p1"), Run("warm_flick", 100));
            b.Submit(Player("p1"), Run("sens_mix", 100));
            b.Submit(Player("p1"), Run("nope", 100));
            b.Submit(Player("p1"), Run("micro", 0));
            b.Submit(Player("p1"), Run("micro", double.NaN));
            b.Submit(Player("..\\x"), Run("micro", 100));
            b.Submit(null, null);
            Thread.Sleep(300);
            Same(0, s.Requests.Length, "requests");
        }
    }

    static void OwnNeverSent()
    {
        DateTime noon = DateTime.UtcNow.Date.AddHours(12);
        string real = Daily.DrillId(noon);
        List<OwnDrill> all = new List<OwnDrill>();
        // Made here, and pasted from a friend who gave it the name or the id of the drill of the day
        foreach (string name in new string[] { "Mine", Scenarios.Get(real).Name, real })
        {
            OwnDrill o = new OwnDrill(), pasted;
            OwnSpec spec = OwnDrills.Start();
            spec.Count = 1 + all.Count;
            o.Id = OwnDrills.Id(spec); o.Name = name;
            Check(OwnDrills.TryImport(OwnDrills.Code(o), out pasted) && pasted.Name == name && OwnDrills.Is(pasted.Id), "pasted: " + name);
            OwnDrills.Name(pasted.Id, pasted.Name);
            Same(name, Scenarios.Get(pasted.Id).Name, "its name");
            all.Add(pasted);
        }
        // A code cannot carry the id of a real drill
        OwnDrill fake = new OwnDrill();
        fake.Id = real; fake.Name = "Fake";
        Same(null, OwnDrills.Code(fake), "no code for a real id");

        string d = Folder();
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, d))
        {
            foreach (OwnDrill o in all)
            {
                // Worst case: the run claims to be ranked and has the day and the seed of the challenge
                RunSummary r = DailyRun(noon, 500);
                r.ScenarioId = o.Id;
                b.Submit(Player("p1"), r, new int[] { 0, 500 });
                b.SubmitDaily(Player("p1"), r, Daily.Seed(noon), new int[] { 0, 500 });
            }
            Thread.Sleep(300);
            Same(0, s.Requests.Length, "requests");
            // The same run of the real drill is sent, and it is the only thing that ever was in the queue
            b.Submit(Player("p1"), DailyRun(noon, 500));
            b.SubmitDaily(Player("p1"), DailyRun(noon, 500), Daily.Seed(noon), null);
            Until(delegate { return Scores(s) == 2; }, "the real drill");
            Thread.Sleep(200);
            foreach (FakeServer.Request q in s.Requests) Check(!q.Body.Contains("own_") && !q.Path.Contains("own_"), "sent: " + q.Path + " " + q.Body);
            Same(2, Scores(s), "scores");
        }
    }

    static int FreePort() { using (FakeServer s = new FakeServer()) return s.Port; }

    static void Offline()
    {
        string d = Folder();
        int port = FreePort();
        string url = "http://127.0.0.1:" + port;
        using (OnlineBoard b = Board(url, d))
        {
            foreach (double v in new double[] { 100, 300, 200 }) b.Submit(Player("p1"), Run("micro", v));
            b.Submit(Player("p1"), Run("switch", 50));
            b.Submit(Player("p2"), Run("micro", 70));
            Until(delegate { return b.LastError != null; }, "error");
            Check(b.LastError.Contains("cannot be reached"), b.LastError);
        }
        using (FakeServer s = new FakeServer(port))
        using (OnlineBoard b = Board(url, d))
        {
            Until(delegate { return Scores(s) >= 3; }, "scores");
            Thread.Sleep(200);
            List<string> got = new List<string>();
            foreach (FakeServer.Request q in s.Requests) got.Add(q.Json["drill"] + " " + q.Json["score"]);
            got.Sort(StringComparer.Ordinal);
            Same("micro 300,micro 70,switch 50", string.Join(",", got.ToArray()), "sent");
            Check(b.LastError == null, "error is gone");
        }
        using (FakeServer s = new FakeServer(port))
        using (OnlineBoard b = Board(url, d)) { Thread.Sleep(200); Same(0, s.Requests.Length, "sent twice"); }
    }

    static void Retry()
    {
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            List<long> at = new List<long>();
            Stopwatch w = Stopwatch.StartNew();
            s.OnRequest = delegate(FakeServer.Request q, Stream st)
            {
                lock (at) at.Add(w.ElapsedMilliseconds);
                if (at.Count < 5) FakeServer.Send(st, at.Count % 2 == 0 ? 500 : 503, "{\"error\":\"unavailable\"}", ""); else FakeServer.Ok(q, st);
            };
            b.Submit(Player("p1"), Run("micro", 100));
            Until(delegate { return at.Count >= 5 && b.LastError == null; }, "success");
            Thread.Sleep(300);
            Same(5, at.Count, "requests");
            Check(at[1] - at[0] >= 28 && at[4] - at[3] >= 230, "waits: " + string.Join(" ", at.ConvertAll<string>(delegate(long v) { return v.ToString(); }).ToArray()));
        }
    }

    static void RetryAfter()
    {
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            s.OnRequest = delegate(FakeServer.Request q, Stream st)
            {
                if (s.Requests.Length == 1) FakeServer.Send(st, 429, "{\"error\":\"too_many\"}", "Retry-After: 1\r\n"); else FakeServer.Ok(q, st);
            };
            b.Submit(Player("p1"), Run("micro", 100));
            Until(delegate { return b.LastError != null; }, "busy");
            Check(b.LastError.Contains("busy"), b.LastError);
            Thread.Sleep(600);
            Same(1, s.Requests.Length, "too early");
            b.Refresh("switch");
            Until(delegate { return !b.Get("switch").Loading; }, "a board can be loaded meanwhile");
            Until(delegate { return Scores(s) == 2; }, "second try");
        }
    }

    static void RefusedScore()
    {
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            foreach (string code in new string[] { "bad_score", "blocked", "wrong_secret", "bad_name" })
            {
                int n = s.Requests.Length;
                s.OnRequest = FakeServer.Fixed(code == "blocked" || code == "wrong_secret" ? 403 : 400, "{\"error\":\"" + code + "\"}");
                b.Submit(Player("p1"), Run("micro", 100));
                Until(delegate { return s.Requests.Length == n + 1; }, code);
                Thread.Sleep(150);
                Same(n + 1, s.Requests.Length, code);
                Check(b.LastError != null && !b.LastError.Contains("_"), "words: " + b.LastError);
            }
        }
    }

    static void BadReplies()
    {
        string[] bad = { "", "null", "[]", "5", "<html>Sign in to the hotel</html>", "{\"rows\":[]}", "{\"drill\":\"switch\",\"rows\":[]}",
                         "{\"drill\":\"micro\",\"rows\":5}", new string('[', 5000), "{\"drill\":\"micro\",\"rows\":" };
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            foreach (string t in bad)
            {
                s.OnRequest = FakeServer.Fixed(200, t);
                b.Refresh("micro");
                Check(b.Get("micro").Loading, "loading");
                Until(delegate { return !b.Get("micro").Loading; }, t);
                Check(b.Get("micro").Error != null && b.Get("micro").Rows.Count == 0, "error for " + t);
            }
            s.OnRequest = delegate(FakeServer.Request q, Stream st) { byte[] x = Encoding.ASCII.GetBytes("rubbish\r\n\r\n"); st.Write(x, 0, x.Length); };
            b.Refresh("micro");
            Until(delegate { return !b.Get("micro").Loading; }, "rubbish");
            // A sign-in page must not count as "sent".
            s.OnRequest = FakeServer.Fixed(200, "<html>Sign in</html>");
            int n = s.Requests.Length;
            b.Submit(Player("p1"), Run("micro", 100));
            Until(delegate { return s.Requests.Length >= n + 3; }, "tries again");
            s.OnRequest = FakeServer.Ok;
            Until(delegate { return b.LastError == null && b.Get("micro").Error == null; }, "recovers");
        }
    }

    static void HugeReplies()
    {
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            s.OnRequest = FakeServer.Fixed(200, new string(' ', 200000) + "{\"drill\":\"micro\",\"rows\":[]}");
            b.Refresh("micro");
            Until(delegate { return !b.Get("micro").Loading; }, "announced size");
            Check(b.Get("micro").Error != null, "error");

            long sent = 0;
            b.TimeoutMs = 5000;
            s.OnRequest = delegate(FakeServer.Request q, Stream st)
            {
                byte[] h = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nConnection: close\r\n\r\n"), x = new byte[65536];
                st.Write(h, 0, h.Length);
                for (; sent < 500000000; sent += x.Length) st.Write(x, 0, x.Length);
            };
            b.Refresh("micro");
            Until(delegate { return !b.Get("micro").Loading; }, "endless");
            Check(b.Get("micro").Error != null && sent < 50000000, "read " + sent);
        }
    }

    static void SlowReplies()
    {
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            s.OnRequest = delegate(FakeServer.Request q, Stream st)
            {
                byte[] h = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 1000\r\n\r\n");
                st.Write(h, 0, h.Length);
                for (int i = 0; i < 1000; i++) { st.WriteByte(32); Thread.Sleep(100); }
            };
            Stopwatch w = Stopwatch.StartNew();
            b.Refresh("micro");
            Until(delegate { return !b.Get("micro").Loading; }, "drip");
            Check(w.ElapsedMilliseconds < 3000, "took " + w.ElapsedMilliseconds);
            s.OnRequest = delegate { Thread.Sleep(20000); };
            b.Refresh("micro");
            Until(delegate { return !b.Get("micro").Loading; }, "silence");
        }
    }

    static void Redirects()
    {
        using (FakeServer other = new FakeServer())
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            s.OnRequest = delegate(FakeServer.Request q, Stream st) { FakeServer.Send(st, 307, "{}", "Location: " + other.Url + q.Path + "\r\n"); };
            b.Submit(Player("p1"), Run("micro", 100));
            b.Refresh("micro");
            Until(delegate { return !b.Get("micro").Loading && Scores(s) > 1; }, "answers");
            Same(0, other.Requests.Length, "followed");
        }
    }

    static void Untrusted()
    {
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            b.Submit(Player("p1"), Run("micro", 100));
            Until(delegate { return Scores(s) == 1; }, "score");
            string me = s.Requests[0].Headers["X-Player"];
            string rows = "{\"id\":\"aa\",\"name\":\"" + new string('x', 5000) + "\",\"score\":900,\"accuracy\":50,\"achieved\":1767225600}"
                + ",{\"id\":\"bb\",\"name\":\"a\\u202e\\n\\u0000b\\u0301\\u0301\\u0301\\u0301\",\"score\":800.5,\"accuracy\":50,\"achieved\":-5}"
                + ",{\"id\":\"" + me + "\",\"name\":\"Ada\",\"score\":700,\"accuracy\":100,\"achieved\":1e300}"
                + ",{\"id\":\"../x\",\"name\":\"a\",\"score\":1,\"accuracy\":1,\"achieved\":1},{\"id\":\"cc\",\"name\":\"a\",\"score\":\"5\",\"accuracy\":1,\"achieved\":1}"
                + ",{\"id\":\"cc\",\"name\":\"a\",\"score\":-1,\"accuracy\":1,\"achieved\":1},{\"id\":\"cc\",\"name\":\"a\",\"score\":1e9,\"accuracy\":1,\"achieved\":1}"
                + ",{\"id\":\"cc\",\"name\":\"a\",\"score\":1,\"accuracy\":101,\"achieved\":1},{\"id\":\"cc\",\"name\":7,\"score\":1,\"accuracy\":1,\"achieved\":1},null,5,[]";
            s.OnRequest = FakeServer.Fixed(200, "{\"drill\":\"micro\",\"rank\":3,\"rank_limit\":1000,\"rows\":[" + rows + "]}");
            b.Refresh("micro");
            Until(delegate { return b.Get("micro").Rows.Count > 0; }, "rows");
            BoardState t = b.Get("micro");
            Same(3, t.Rows.Count, "rows");
            Same(new string('x', 32), t.Rows[0].Name, "long name");
            Same(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), t.Rows[0].WhenUtc, "time");
            Same("ab\u0301\u0301", t.Rows[1].Name, "strange name");
            Same(800.5, t.Rows[1].Score, "score");
            Same("p1", t.Rows[2].ProfileId, "own row");
            Check(t.MyRank == 3 && !t.MyRankIsAtLeast && t.Error == null, "rank");
            b.SetPlayer(Player("p2"));
            Same(0, b.Get("micro").MyRank, "rank of another profile");
            b.SetPlayer(Player("p1"));

            StringBuilder many = new StringBuilder();
            for (int i = 0; i < 150; i++) many.Append(i > 0 ? "," : "").Append("{\"id\":\"i" + i + "\",\"name\":\"n\",\"score\":1,\"accuracy\":1,\"achieved\":1}");
            s.OnRequest = FakeServer.Fixed(200, "{\"drill\":\"micro\",\"rank\":1000,\"rank_limit\":1000,\"rows\":[" + many + "]}");
            b.Refresh("micro");
            Until(delegate { return b.Get("micro").Rows.Count == 100; }, "at most 100 rows");
            Check(b.Get("micro").MyRankIsAtLeast, "1000 or later");
        }
    }

    static void NeverBlocks()
    {
        using (FakeServer s = new FakeServer())
        {
            OnlineBoard b = Board(s.Url, Folder());
            b.TimeoutMs = 60000;
            s.OnRequest = delegate { Thread.Sleep(30000); };
            b.Submit(Player("p0"), Run("micro", 1));
            Until(delegate { return s.Requests.Length == 1; }, "request");
            Stopwatch w = Stopwatch.StartNew();
            double worst = 0;
            for (int i = 0; i < 2000; i++)
            {
                double t = w.Elapsed.TotalMilliseconds;
                b.Submit(Player("p" + i % 5), Run("switch", i + 1)); b.Refresh("micro"); b.Get("micro"); b.Rename(Player("p1"));
                if (i % 100 == 0) b.DeleteMine(Player("p3"));
                if (b.LastError == "x" || !b.Enabled) return;
                worst = Math.Max(worst, w.Elapsed.TotalMilliseconds - t);
            }
            Check(worst < 100 && w.ElapsedMilliseconds < 1000, "worst " + worst + " ms, all " + w.ElapsedMilliseconds + " ms");
            w.Restart();
            b.Dispose();
            Check(w.ElapsedMilliseconds < 2000, "Dispose took " + w.ElapsedMilliseconds);
        }
    }

    static void SecretOnDisk()
    {
        string d = Folder();
        using (FakeServer s = new FakeServer())
        {
            using (OnlineBoard b = Board(s.Url, d)) { b.Submit(Player("p1"), Run("micro", 100)); Until(delegate { return Scores(s) == 1; }, "score"); }
            string id = s.Requests[0].Headers["X-Player"], secret = s.Requests[0].Headers["X-Player-Secret"];
            foreach (string f in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
            {
                string t = File.ReadAllText(f);
                Check(!t.Contains(secret), f);
                if (!f.EndsWith(".key", StringComparison.Ordinal)) continue;
                Same(id, t.Split('\n')[0], "the id can be read");
                string raw = Encoding.ASCII.GetString(Convert.FromBase64String(t.Split('\n')[1]));
                Check(!raw.Contains(secret.Substring(0, 16)), "readable in " + f);
            }
            using (OnlineBoard b = Board(s.Url, d)) { b.Submit(Player("p1"), Run("micro", 200)); Until(delegate { return Scores(s) == 2; }, "score"); }
            Check(s.Requests[1].Headers["X-Player"] == id && s.Requests[1].Headers["X-Player-Secret"] == secret, "same key after a restart");
        }
    }

    static void DamagedFiles()
    {
        foreach (string text in new string[] { "", "{", "null", "5", "{\"Version\":9}", "{\"Version\":1}", "{\"Version\":1,\"Scores\":[null,{\"Profile\":\"../x\"},{\"Profile\":\"p1\",\"Drill\":\"micro\",\"Score\":-4}],\"Names\":null}" })
        {
            string d = Folder();
            Directory.CreateDirectory(Path.Combine(d, "online"));
            File.WriteAllText(Path.Combine(d, "online", "queue.json"), text);
            File.WriteAllText(Path.Combine(d, "online", "p1.key"), "bm90IG91cnM=");
            using (FakeServer s = new FakeServer())
            using (OnlineBoard b = Board(s.Url, d))
            {
                b.Submit(Player("p1"), Run("micro", 100));
                Until(delegate { return Scores(s) == 1; }, "works with " + text);
                Same(1, Directory.GetFiles(Path.Combine(d, "online"), "p1.*.unreadable").Length, "the old key is kept");
            }
        }
    }

    static void Rename()
    {
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            Profile p = Player("p1");
            b.Rename(p);
            Thread.Sleep(150);
            Same(0, s.Requests.Length, "nothing online yet, nothing to rename");
            b.Submit(p, Run("micro", 100));
            Until(delegate { return Scores(s) == 1; }, "score");
            p.Name = " B\u00f6 \n";
            b.Rename(p);
            Until(delegate { return s.Requests.Length == 2; }, "rename");
            Same("POST /v1/me/name {\"name\":\"B\u00f6\"}", s.Requests[1].Method + " " + s.Requests[1].Path + " " + s.Requests[1].Body, "rename");
            s.OnRequest = FakeServer.Fixed(503, "{\"error\":\"unavailable\"}");
            b.Submit(p, Run("micro", 200));
            p.Name = "Cleo";
            b.Rename(p);
            Until(delegate { return b.LastError != null; }, "offline");
            s.OnRequest = FakeServer.Ok;
            Until(delegate { return b.LastError == null && Scores(s) > 1; }, "sent");
            Thread.Sleep(200);
            Same("Cleo", s.Requests[s.Requests.Length - 1].Json["name"], "a waiting score gets the new name");
        }
    }

    static void Delete()
    {
        string d = Folder();
        using (FakeServer s = new FakeServer())
        {
            string id, secret;
            using (OnlineBoard b = Board(s.Url, d))
            {
                b.Submit(Player("p1"), Run("micro", 100));
                Until(delegate { return Scores(s) == 1; }, "score");
                id = s.Requests[0].Headers["X-Player"]; secret = s.Requests[0].Headers["X-Player-Secret"];
                s.OnRequest = FakeServer.Fixed(503, "{\"error\":\"unavailable\"}");
                b.Submit(Player("p1"), Run("switch", 100));
                b.Enabled = false;
                b.DeleteMine(Player("p1"));
                Check(b.DeletePending, "pending");
            }
            Check(!File.Exists(Path.Combine(d, "online", "p1.key")), "key file is gone");
            int n = Scores(s);
            s.OnRequest = FakeServer.Ok;
            using (OnlineBoard b = new OnlineBoard(s.Url, d))       // disabled, after a restart
            {
                Until(delegate { return s.Requests[s.Requests.Length - 1].Method == "DELETE" && !b.DeletePending; }, "deleted");
                FakeServer.Request q = s.Requests[s.Requests.Length - 1];
                Check(q.Method == "DELETE" && q.Path == "/v1/me" && q.Headers["X-Player"] == id && q.Headers["X-Player-Secret"] == secret, "request");
                Same(n, Scores(s), "waiting scores are not sent after a deletion");
                b.Enabled = true;
                b.Submit(Player("p1"), Run("micro", 50));
                Until(delegate { return Scores(s) == n + 1; }, "new score");
                Check(s.Requests[s.Requests.Length - 1].Headers["X-Player"] != id, "a new player");
                Check(!ReadQueue(d).Contains("Key\":\""), "old key is gone");
            }
        }
    }

    /// <summary>The app may be replacing the file right now: that can make it busy for a moment, but it must never be missing.</summary>
    static string ReadQueue(string dir)
    {
        for (int tries = 0; ; tries++)
        {
            try
            {
                using (FileStream f = new FileStream(Path.Combine(dir, "online", "queue.json"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader r = new StreamReader(f)) return r.ReadToEnd();
            }
            catch (FileNotFoundException) { throw; }
            catch (IOException) { if (tries >= 50) throw; }
            catch (UnauthorizedAccessException) { if (tries >= 50) throw; }
            Thread.Sleep(10);
        }
    }

    static void NeverMissing()
    {
        string d = Folder(), queue = Path.Combine(d, "online", "queue.json");
        int looks = 0, missing = 0;
        using (FakeServer s = new FakeServer())
        {
            using (OnlineBoard b = Board(s.Url, d))
            {
                b.Submit(Player("p1"), Run("micro", 1));
                Until(delegate { return File.Exists(queue); }, "first file");
                bool stop = false;
                Thread watch = new Thread(delegate() { while (!Volatile.Read(ref stop)) { looks++; if (!File.Exists(queue)) missing++; } });
                watch.Start();
                for (int i = 2; i < 150; i++)
                {
                    int n = i;
                    b.Submit(Player("p1"), Run("micro", i));
                    Until(delegate { return Scores(s) >= n; }, "score " + i);
                }
                Volatile.Write(ref stop, true);
                watch.Join();
            }
            Check(missing == 0, "missing in " + missing + " of " + looks + " looks: a crash then loses what is waiting");
            // What an older version left behind when it stopped in the middle of a change
            string tmp = queue + ".tmp";
            if (File.Exists(queue)) File.Delete(queue);
            File.WriteAllText(tmp, "{\"Version\":1,\"Scores\":[{\"Profile\":\"p1\",\"Name\":\"Alex\",\"Drill\":\"switch\",\"Score\":321,\"Accuracy\":80}]}");
            int before = Scores(s);
            using (OnlineBoard b = Board(s.Url, d)) Until(delegate { return Scores(s) == before + 1; }, "the waiting score is sent");
        }
    }

    static string RealKey(int i)
    {
        string id = i.ToString("x32");
        return id + "\n" + Convert.ToBase64String(System.Security.Cryptography.ProtectedData.Protect(
            Encoding.ASCII.GetBytes(id + new string('a', 64)), null, System.Security.Cryptography.DataProtectionScope.CurrentUser));
    }

    static void CloseAtOnce()
    {
        FakeServer s = new FakeServer();
        s.OnRequest = FakeServer.Fixed(503, "{\"error\":\"unavailable\"}");
        string d = Folder(), key = Path.Combine(d, "online", "p1.key"), queue = Path.Combine(d, "online", "queue.json");
        for (int i = 0; i < 120; i++)
        {
            if (!File.Exists(key)) File.WriteAllText(Directory.CreateDirectory(Path.GetDirectoryName(key)).FullName + "\\p1.key", RealKey(i));
            using (OnlineBoard b = Board(s.Url, d))
            {
                b.RetryMs = 100000;
                b.Submit(Player("p2"), Run("micro", i + 1));
                Until(delegate { return b.LastError != null; }, "first try");
                b.Submit(Player("p2"), Run("micro", i + 1.5));
                Thread.SpinWait(i * 100);       // hits the thread at different moments while it saves
                b.DeleteMine(Player("p1"));
            }
            string q = File.ReadAllText(queue);
            Check(!File.Exists(key) && q.Contains("\"Key\":\"" + i.ToString("x32")), "deletion " + i);
            Check(q.Contains("\"Score\":" + (i + 1.5).ToString(CultureInfo.InvariantCulture)), "score " + i);
        }
        s.Dispose();
    }

    static void DeleteWithoutKey()
    {
        // As after copying the data folder to another PC or Windows account: the id is there, the secret cannot be opened.
        string old = "0123456789abcdef0123456789abcdef", text = old + "\nbm90IG91cnM=";
        string d = Folder(), key = Path.Combine(d, "online", "p1.key");
        Directory.CreateDirectory(Path.GetDirectoryName(key));
        File.WriteAllText(key, text);
        using (FakeServer s = new FakeServer())
        {
            using (OnlineBoard b = new OnlineBoard(s.Url, d))
            {
                b.DeleteMine(Player("p1"));
                Until(delegate { return !b.DeletePending; }, "done");
                Check(b.LastError != null && b.LastError.Contains("could not be deleted") && b.LastError.Contains(old), "words: " + b.LastError);
                Same(text, File.ReadAllText(key), "the key file stays");
                Same(0, s.Requests.Length, "requests");
            }
            using (OnlineBoard b = Board(s.Url, d))
            {
                // Playing on makes a new online player; the old one is still remembered, and so is the failed deletion.
                b.Submit(Player("p1"), Run("micro", 100));
                Until(delegate { return Scores(s) == 1; }, "score");
                string id = s.Requests[0].Headers["X-Player"];
                Check(id != old, "new player");
                b.DeleteMine(Player("p1"));
                Until(delegate { return !b.DeletePending; }, "deleted");
                Check(s.Requests[1].Method == "DELETE" && s.Requests[1].Headers["X-Player"] == id, "the new one is deleted");
                Check(b.LastError != null && b.LastError.Contains(old) && !b.LastError.Contains(id), "words: " + b.LastError);
                b.Submit(Player("p1"), Run("micro", 100));
                Until(delegate { return Scores(s) == 2; }, "score");
                Thread.Sleep(100);
                Check(b.LastError != null && b.LastError.Contains(old), "a later success does not hide it");
            }
        }
        // The server says no
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            b.Submit(Player("p1"), Run("micro", 100));
            Until(delegate { return Scores(s) == 1; }, "score");
            s.OnRequest = FakeServer.Fixed(403, "{\"error\":\"wrong_secret\"}");
            for (int i = 0; i < 2; i++)
            {
                b.DeleteMine(Player("p1"));
                Until(delegate { return !b.DeletePending; }, "refused");
                Check(b.LastError != null && b.LastError.Contains(s.Requests[0].Headers["X-Player"]), "words: " + b.LastError);
            }
        }
        // A waiting deletion whose key can no longer be opened
        d = Folder();
        Directory.CreateDirectory(Path.Combine(d, "online"));
        File.WriteAllText(Path.Combine(d, "online", "queue.json"), "{\"Version\":1,\"Deletes\":[{\"Profile\":\"p1\",\"Key\":\"" + text.Replace("\n", "\\n") + "\"}]}");
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = new OnlineBoard(s.Url, d))
        {
            Until(delegate { return b.LastError != null; }, "problem");
            Check(b.LastError.Contains(old), "words: " + b.LastError);
            Same(1, Directory.GetFiles(Path.Combine(d, "online"), "p1.*.unreadable").Length, "kept");
        }
    }

    static void UnknownDrill()
    {
        string d = Folder();
        using (FakeServer s = new FakeServer())
        {
            FakeServer.Answer old = delegate(FakeServer.Request q, Stream st)
            {
                if (q.Body.Contains("\"micro\"")) FakeServer.Send(st, 400, "{\"error\":\"unknown_drill\"}", ""); else FakeServer.Ok(q, st);
            };
            s.OnRequest = old;
            using (OnlineBoard b = Board(s.Url, d))
            {
                b.Submit(Player("p1"), Run("micro", 100));
                Until(delegate { return b.LastError != null; }, "refused");
                Check(b.LastError.Contains("kept"), b.LastError);
                b.Submit(Player("p1"), Run("switch", 50));
                Until(delegate { return Scores(s) == 2; }, "other drills go on");
                b.Submit(Player("p1"), Run("micro", 90));
                Thread.Sleep(300);
                Same(2, Scores(s), "not asked again today");
            }
            using (OnlineBoard b = Board(s.Url, d)) { Thread.Sleep(200); Same(2, Scores(s), "nor after a restart"); }

            // A day later; the file is the only place where the time is kept.
            string file = Path.Combine(d, "online", "queue.json"), text = File.ReadAllText(file);
            long later = Convert.ToInt64(((Dictionary<string, object>)((object[])((Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(text))["Scores"])[0])["Later"]);
            double hours = (new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(later) - DateTime.UtcNow).TotalHours;
            Check(hours > 23.9 && hours <= 24, "about a day: " + hours);
            File.WriteAllText(file, text.Replace("\"Later\":" + later, "\"Later\":" + (later - 86400)));
            s.OnRequest = FakeServer.Ok;
            using (OnlineBoard b = Board(s.Url, d))
            {
                Until(delegate { return Scores(s) == 3; }, "asked again");
                Same("micro", s.Requests[2].Json["drill"], "drill");
                Until(delegate { return ReadShared(file).Contains("\"Scores\":[]"); }, "done");
            }
        }
        // Without a restart, too
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            b.UnknownDrillSeconds = 1;
            s.OnRequest = FakeServer.Fixed(400, "{\"error\":\"unknown_drill\"}");
            b.Submit(Player("p1"), Run("micro", 100));
            Until(delegate { return Scores(s) >= 3; }, "asks again by itself");
            Check(Scores(s) < 5, "not in a rush");
        }
    }

    static void Names()
    {
        string[] n = { null, "Player", "", "Player", "\u200b\u202e", "Player", "  a  b ", "a b", "Jo\u0308rg", "J\u00f6rg", "\ud83d\ude00x", "x",
                       "\u3164\u2800", "Player", new string('w', 99), new string('w', 32), "\u0301a", "a", "a\u00a0b", "a b" };
        for (int i = 0; i < n.Length; i += 2) Same(n[i + 1], OnlineBoard.CleanName(n[i]), "name " + i / 2);
    }

    static DateTime Day(string s) { return DateTime.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal); }

    static RunSummary DailyRun(DateTime at, double score)
    {
        RunSummary r = Run(Daily.DrillId(at), score);
        r.StartedUtc = at;
        r.AccuracyPct = 100;
        return r;
    }

    static void DailyRule()
    {
        string file = Path.Combine(Path.GetDirectoryName(typeof(OnlineTests).Assembly.Location), "..\\..\\tests\\online\\daily.json");
        object[] all = (object[])new JavaScriptSerializer().DeserializeObject(File.ReadAllText(file));
        Check(all.Length > 5, "values");
        foreach (Dictionary<string, object> d in all)
        {
            DateTime t = Day((string)d["day"]), day;
            foreach (DateTime at in new DateTime[] { t, t.AddDays(1).AddTicks(-1), t.AddHours(12).ToLocalTime(), DateTime.SpecifyKind(t.AddHours(1), DateTimeKind.Unspecified) })
            {
                Same(d["drill"], Daily.DrillId(at), "drill of " + d["day"]);
                Same(d["seed"], Daily.Seed(at), "seed of " + d["day"]);
                Same("day-" + d["day"], Daily.BoardId(at), "board");
            }
            Check(Daily.TryDay("day-" + d["day"], out day) && day == t && day.Kind == DateTimeKind.Utc, "back");
        }
        foreach (string s in new string[] { null, "", "day-", "micro", "day-2026-02-30", "day-2026-1-1", "2026-12-24", "day-2026-12-24 " })
        { DateTime x; Check(!Daily.TryDay(s, out x), "not a day: " + s); }
        // Every drill can be played with the seed, ranked, and comes up equally often.
        HashSet<string> seen = new HashSet<string>();
        for (int i = 0; i < Daily.DrillIds.Count; i++)
        {
            DateTime at = Day("2026-12-24").AddDays(i);
            string id = Daily.DrillId(at);
            ScenarioInfo info = Scenarios.Get(id);
            Check(seen.Add(id) && info != null && !info.IsWarmup && !info.IsScoped && Daily.Seed(at) >= 0 && Daily.Seed(at) != Daily.Seed(at.AddDays(1)), id);
        }
        Check(Daily.DrillId(new DateTime(1960, 1, 1)) != null, "before 1970");
    }

    static RunSummary Try(int day, double score) { RunSummary r = Run("micro", score); r.Day = day; return r; }

    static void DailyTries()
    {
        DateTime now = new DateTime(2026, 12, 24, 23, 59, 30, DateTimeKind.Utc);
        int today = Daily.DayNumber(now);
        Profile p = Player("p1");
        DailyLog l = new DailyLog(p, now);
        Check(l.Best == null && l.Tries.Count == 0 && l.Streak == 0 && Array.IndexOf(l.Week, true) < 0, "nothing played");
        p.History.Add(Run("micro", 999));                                   // an ordinary run
        foreach (int ago in new int[] { 9, 5, 3, 2, 1 }) p.History.Add(Try(today - ago, 100));
        l = new DailyLog(p, now);
        Same(3, l.Streak, "a day that is not over does not end the row");
        Check(l.Best == null && l.Tries.Count == 0, "no try today");
        p.History.Add(Try(today, 50)); p.History.Add(Try(today, 80)); p.History.Add(Try(today, 80)); p.History.Add(Try(today, 60));
        l = new DailyLog(p, now);
        Check(l.Streak == 4 && l.Tries.Count == 4 && l.Tries[0].Score == 60 && l.Best == p.History[7], "the first of the best tries, newest first");
        Same("False True False True True True True", string.Join(" ", Array.ConvertAll(l.Week, delegate(bool b) { return b.ToString(); })), "week");
        Check(DailyLog.Left(now) == TimeSpan.FromSeconds(30), "time left");
        l = new DailyLog(p, now.AddSeconds(30));
        Check(l.Tries.Count == 0 && l.Best == null && l.Streak == 4 && DailyLog.Left(now.AddSeconds(30)) == TimeSpan.FromDays(1), "midnight");
        Same(0, new DailyLog(p, now.AddDays(2)).Streak, "a missed day ends it");

        RunRecord r = new RunRecord();
        r.StartedUtc = now; r.ScenarioId = Daily.DrillId(now); r.Seed = Daily.Seed(now);
        Same(today, DailyLog.DayOf(r, true), "a try");
        Same(0, DailyLog.DayOf(r, false), "not ranked");
        r.Seed++;
        Same(0, DailyLog.DayOf(r, true), "other targets");
        r.Seed--; r.StartedUtc = now.AddMinutes(1);
        Same(0, DailyLog.DayOf(r, true), "started after midnight");
    }

    static void DailyRuns()
    {
        DateTime now = DateTime.UtcNow, noon = now.Date.AddHours(12);
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            int seed = Daily.Seed(noon);
            RunSummary r = DailyRun(noon, 500);
            b.SubmitDaily(Player("p1"), r, seed + 1, null);
            b.SubmitDaily(Player("p1"), null, seed, null);
            r.Ranked = false;
            b.SubmitDaily(Player("p1"), r, seed, null);
            r = DailyRun(noon, 500);
            r.ScenarioId = Daily.DrillId(noon.AddDays(1));
            b.SubmitDaily(Player("p1"), r, seed, null);
            Thread.Sleep(200);
            Same(0, s.Requests.Length, "not this day's run");

            b.SubmitDaily(Player("p1"), DailyRun(noon, 500), seed, new int[] { 0, 500 });
            Until(delegate { return Scores(s) == 1; }, "score");
            Same(Daily.BoardId(noon), "day-" + s.Requests[0].Json["day"], "day");
            Same(Daily.DrillId(noon), s.Requests[0].Json["drill"], "drill");
            Check(((object[])s.Requests[0].Json["course"]).Length == 2, "course");
            string board = Daily.BoardId(noon);
            b.Refresh(board);
            Until(delegate { return !b.Get(board).Loading; }, "board");
            Same("/v1/boards/" + board, s.Requests[1].Path, "address");
            Check(b.Get(board).Error == null, "loaded");
            b.SubmitDaily(Player("p1"), DailyRun(noon, 600), seed, null);
            Until(delegate { return s.Requests.Length == 4; }, "a new best loads the day's board again");
            Same("/v1/boards/" + board, s.Requests[3].Path, "address");
        }
        // Offline: the best of the day and the best of the drill wait side by side
        string d = Folder();
        int port = FreePort();
        using (OnlineBoard b = Board("http://127.0.0.1:" + port, d))
        {
            foreach (double v in new double[] { 300, 500, 400 })
            {
                b.SubmitDaily(Player("p1"), DailyRun(noon, v), Daily.Seed(noon), new int[] { (int)v });
                b.Submit(Player("p1"), DailyRun(noon, v + 1), new int[] { (int)v + 1 });
            }
            b.Rename(Player("p1"));
        }
        using (FakeServer s = new FakeServer(port))
        using (OnlineBoard b = Board("http://127.0.0.1:" + port, d))
        {
            Until(delegate { return Scores(s) == 2; }, "scores");
            List<string> got = new List<string>();
            foreach (FakeServer.Request q in s.Requests) if (q.Path == "/v1/scores") got.Add(q.Json["score"] + " " + q.Json.ContainsKey("day") + " " + ((object[])q.Json["course"])[0]);
            got.Sort(StringComparer.Ordinal);
            Same("500 True 500,501 False 501", string.Join(",", got.ToArray()), "sent");
        }
    }

    static void DailyClosed()
    {
        DateTime noon = DateTime.UtcNow.Date.AddHours(12);
        foreach (string code in new string[] { "day_over", "wrong_drill", "unknown_day" })
            using (FakeServer s = new FakeServer())
            using (OnlineBoard b = Board(s.Url, Folder()))
            {
                s.OnRequest = delegate(FakeServer.Request q, Stream st)
                {
                    if (q.Body.Contains("\"day\"")) FakeServer.Send(st, 400, "{\"error\":\"" + code + "\"}", ""); else FakeServer.Ok(q, st);
                };
                b.SubmitDaily(Player("p1"), DailyRun(noon, 500), Daily.Seed(noon), null);
                Until(delegate { return b.LastError != null; }, code);
                Check(!b.LastError.Contains("_") && !b.LastError.Contains("Trying again"), b.LastError);
                Thread.Sleep(200);
                Same(1, Scores(s), "not again");
                b.Submit(Player("p1"), Run("micro", 5));
                Until(delegate { return Scores(s) == 2 && b.LastError == null; }, "the others go on");
            }
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            b.UnknownDrillSeconds = 1;
            s.OnRequest = delegate(FakeServer.Request q, Stream st)
            {
                if (s.Requests.Length < 2) FakeServer.Send(st, 400, "{\"error\":\"day_not_yet\"}", ""); else FakeServer.Ok(q, st);
            };
            b.SubmitDaily(Player("p1"), DailyRun(noon, 500), Daily.Seed(noon), null);
            Until(delegate { return Scores(s) == 2 && b.LastError == null; }, "sent when the day has begun");
        }
    }

    static void CourseSent()
    {
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            int[] mine = { 0, 100, 75, 1000 };
            b.Submit(Player("p1"), Run("micro", 1000.4), mine);
            mine[0] = 999;          // the app may use its array again
            Until(delegate { return Scores(s) == 1; }, "score");
            Same("{\"drill\":\"micro\",\"score\":1000.4,\"accuracy\":87.5,\"achieved\":1796126400,\"name\":\"Ada\",\"course\":[0,100,75,1000]}", s.Requests[0].Body, "body");
            int n = 1;
            foreach (int[] bad in new int[][] { null, new int[0], new int[] { 1 }, new int[] { -1, 1000 }, new int[] { 2000000, 1000 }, new int[122] })
            {
                if (bad != null && bad.Length == 122) bad[121] = 1000;
                b.Submit(Player("p1"), Run("micro", 1000), bad);
                Until(delegate { return Scores(s) == n + 1; }, "score " + n);
                Check(!s.Requests[n].Json.ContainsKey("course"), "sent without a course");
                n++;
            }
            // The server does not like it: the score still counts.
            s.OnRequest = delegate(FakeServer.Request q, Stream st)
            {
                if (q.Body.Contains("course")) FakeServer.Send(st, 400, "{\"error\":\"bad_course\"}", ""); else FakeServer.Ok(q, st);
            };
            b.Submit(Player("p1"), Run("micro", 1000), new int[] { 900, 1000 });
            Until(delegate { return Scores(s) == n + 2; }, "again without");
            Thread.Sleep(150);
            Check(Scores(s) == n + 2 && b.LastError == null, "done");
        }
    }

    static CourseState Load(OnlineBoard b, string board, string id)
    {
        b.RefreshCourse(board, id);
        Until(delegate { return !b.GetCourse(board, id).Loading; }, "course");
        return b.GetCourse(board, id);
    }

    static void CourseLoaded()
    {
        string friend = new string('a', 32);
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            Check(b.GetCourse("micro", friend).Points == null && !b.GetCourse("micro", null).Loading && b.GetCourse(null, null) != null, "nothing yet");
            b.Submit(Player("p1"), Run("micro", 100));
            Until(delegate { return Scores(s) == 1; }, "score");
            string me = s.Requests[0].Headers["X-Player"];
            s.OnRequest = delegate(FakeServer.Request q, Stream st)
            {
                string[] p = q.Path.Split('/');
                FakeServer.Send(st, 200, "{\"drill\":\"" + p[3] + "\",\"id\":\"" + p[4] + "\",\"score\":120.5,\"course\":[0,50,120]}", "");
            };
            CourseState c = Load(b, "micro", friend);
            Check(c.Error == null && c.Points.Length == 3 && c.Points[2] == 120 && c.Score == 120.5, "course");
            FakeServer.Request r = s.Requests[1];
            Check(r.Path == "/v1/courses/micro/" + friend && !r.Headers.ContainsKey("X-Player") && !r.Headers.ContainsKey("X-Player-Secret"), "request");
            Check(Load(b, "micro", "p1").Points != null && s.Requests[2].Path.EndsWith(me, StringComparison.Ordinal), "the own row");
            // a profile that is only on this PC is not told to anybody
            int n = s.Requests.Length;
            c = Load(b, "micro", "p2");
            Check(c.Points == null && c.Error != null && s.Requests.Length == n, "local id");
            b.RefreshCourse("nope", friend); b.RefreshCourse("micro", "../me"); b.RefreshCourse(null, null);
            Check(!b.GetCourse("nope", friend).Loading, "nonsense");
            // what was loaded stays when it fails later
            s.OnRequest = FakeServer.Fixed(503, "{\"error\":\"unavailable\"}");
            c = Load(b, "micro", friend);
            Check(c.Error != null && c.Points != null, "old one stays");
            s.OnRequest = FakeServer.Fixed(404, "{\"error\":\"no_course\"}");
            Check(Load(b, "switch", friend).Error.Contains("nothing to race"), "words");
            for (int i = 0; i < 130; i++) b.RefreshCourse("micro", i.ToString("x32"));
            Until(delegate { return !b.GetCourse("micro", 129.ToString("x32")).Loading; }, "many");
            s.OnRequest = delegate { Thread.Sleep(3000); };
            b.RefreshCourse("micro", friend);
            b.Enabled = false;
            Check(!b.GetCourse("micro", friend).Loading, "turned off");
        }
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            s.OnRequest = FakeServer.Fixed(200, "{\"drill\":\"micro\",\"rank\":null,\"rank_limit\":1000,\"rows\":[{\"id\":\"" + friend
                + "\",\"name\":\"a\",\"score\":9,\"accuracy\":1,\"achieved\":1,\"course\":true},{\"id\":\"bb\",\"name\":\"a\",\"score\":8,\"accuracy\":1,\"achieved\":1,\"course\":\"yes\"}]}");
            b.Refresh("micro");
            Until(delegate { return b.Get("micro").Rows.Count == 2; }, "rows");
            BoardState t = b.Get("micro");
            Check(t.HasCourse(t.Rows[0]) && !t.HasCourse(t.Rows[1]) && !t.HasCourse(null), "marks");
        }
    }

    static void CourseUntrusted()
    {
        string id = new string('a', 32), head = "{\"drill\":\"micro\",\"id\":\"" + id + "\",\"score\":100,\"course\":";
        StringBuilder many = new StringBuilder("0");
        for (int i = 0; i < 120; i++) many.Append(",0");
        string[] bad = { "", "null", "{}", head + "null}", head + "[]}", head + "5}", head + "[\"100\"]}", head + "[1.5,100]}", head + "[-1,100]}", head + "[null,100]}",
                         head + "[1e9,100]}", head + "[99999999999,100]}", head + "[100,5]}", head + "[" + many + ",100]}", head.Replace("micro", "switch") + "[100]}",
                         head.Replace(id, new string('b', 32)) + "[100]}", head.Replace("100", "\"x\"") + "[100]}", head.Replace("100", "1e300") + "[100]}" };
        using (FakeServer s = new FakeServer())
        using (OnlineBoard b = Board(s.Url, Folder()))
        {
            foreach (string t in bad)
            {
                s.OnRequest = FakeServer.Fixed(200, t);
                CourseState c = Load(b, "micro", id);
                Check(c.Points == null && c.Error != null, t);
            }
            s.OnRequest = FakeServer.Fixed(200, head + "[100]}");
            Check(Load(b, "micro", id).Points.Length == 1, "a good one");
        }
    }

    static string ReadShared(string file)
    {
        try
        {
            using (StreamReader r = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
                return r.ReadToEnd();
        }
        catch (IOException) { return ""; }      // being replaced right now
    }

    static void RealServer()
    {
        string d1 = Folder(), d2 = Folder();
        using (OnlineBoard a = Board(real, d1))
        using (OnlineBoard b = Board(real, d2))
        {
            a.TimeoutMs = b.TimeoutMs = 10000;
            Profile ada = Player("p1"), bo = Player("p2");
            bo.Name = "B\u00f6 '); DROP TABLE scores;--";
            a.Submit(ada, Run("micro", 1000.5));
            b.Submit(bo, Run("micro", 2000));
            a.Refresh("micro");
            Until(delegate { a.Refresh("micro"); Thread.Sleep(50); return a.Get("micro").Rows.Count == 2; }, "two rows: " + a.LastError);
            BoardState s = a.Get("micro");
            Check(s.MyRank == 2 && s.Rows[1].ProfileId == "p1" && s.Rows[1].Score == 1000.5 && s.Rows[1].AccuracyPct == 87.5f, "own row");
            Same("B\u00f6 '); DROP TABLE scores;--", s.Rows[0].Name, "name");
            Same(new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc), s.Rows[1].WhenUtc, "time");

            a.Submit(ada, Run("micro", 3000));
            Until(delegate { return a.Get("micro").MyRank == 1; }, "a new best shows by itself");
            ada.Name = "Ada L.";
            a.Rename(ada);
            Until(delegate { b.Refresh("micro"); Thread.Sleep(50); BoardState t = b.Get("micro"); return t.Rows.Count == 2 && t.Rows[0].Name == "Ada L." && t.MyRank == 2; }, "new name");

            // The daily challenge and the course of a run
            DateTime now = DateTime.UtcNow;
            string day = Daily.BoardId(now);
            a.SubmitDaily(ada, DailyRun(now, 300.4), Daily.Seed(now), new int[] { 0, 100, 75, 300 });
            Until(delegate { b.Refresh(day); Thread.Sleep(50); return b.Get(day).Rows.Count == 1; }, "daily: " + a.LastError + b.LastError);
            LeaderboardRow row = b.Get(day).Rows[0];
            Check(b.Get(day).HasCourse(row) && row.Score == 300.4, "daily row");
            CourseState run = Load(b, day, row.ProfileId);
            Check(run.Points != null && run.Points.Length == 4 && run.Points[2] == 75 && run.Score == 300.4, "course: " + run.Error);

            // Every name the client lets through is fine for the server, or scores would be lost.
            Random dice = new Random(5);
            for (int i = 0; i < 150; i++)
            {
                StringBuilder n = new StringBuilder();
                for (int k = 0; k < 12; k++) n.Append((char)(dice.Next(4) == 0 ? dice.Next(1, 0x3000) : dice.Next(1, 0xFFFE)));
                ada.Name = n.ToString();
                a.Rename(ada);
                Until(delegate { return a.LastError != null || ReadShared(Path.Combine(d1, "online", "queue.json")).Contains("\"Names\":[]"); }, "rename");
                Check(a.LastError == null, "refused: " + a.LastError + " " + new JavaScriptSerializer().Serialize(OnlineBoard.CleanName(ada.Name)));
            }
            a.DeleteMine(ada);
            Until(delegate { b.Refresh("micro"); Thread.Sleep(50); return !a.DeletePending && b.Get("micro").Rows.Count == 1; }, "deleted");
            Check(Load(b, "day-" + day.Substring(4), row.ProfileId).Error != null, "the course is deleted too");
            Check(a.LastError == null && b.LastError == null, "errors: " + a.LastError + b.LastError);
        }
    }
}
