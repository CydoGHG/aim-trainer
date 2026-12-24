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
        Test("nothing is lost when the app closes at once", CloseAtOnce);
        Test("delete without a usable key says so", DeleteWithoutKey);
        Test("a drill the server does not know yet", UnknownDrill);
        Test("names", Names);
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
                Check(!File.ReadAllText(Path.Combine(d, "online", "queue.json")).Contains("Key\":\""), "old key is gone");
            }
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
            Check(a.LastError == null && b.LastError == null, "errors: " + a.LastError + b.LastError);
        }
    }
}
