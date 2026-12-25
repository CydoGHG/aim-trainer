// The online leaderboard, seen from the app. Everything that can wait (network, files, encryption) happens on one
// background thread; the public members only take a short lock. Off until Enabled is set.
// Sent per ranked run: drill, score, accuracy, time and display name, the course (the score at each second) when the app
// hands it over, and the day for the daily challenge, with a random player id and its secret. Nothing else.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using AimTrainer.Core;

namespace AimTrainer.Online
{
    /// <summary>What is known about one online board. Never changed after it was handed out, so it can be read freely.</summary>
    public class BoardState
    {
        public bool Loading;
        /// <summary>DateTime.MinValue = never loaded.</summary>
        public DateTime FetchedUtc;
        /// <summary>Best first, at most 100. The player's own row carries the local profile's id.</summary>
        public List<LeaderboardRow> Rows = new List<LeaderboardRow>();
        /// <summary>1 = first, 0 = no score online or not known.</summary>
        public int MyRank;
        /// <summary>MyRank is only the lower end: "1000 or later".</summary>
        public bool MyRankIsAtLeast;
        /// <summary>Words for the player, or null. Rows from an earlier load stay.</summary>
        public string Error;
        internal HashSet<string> Courses = new HashSet<string>();

        /// <summary>True when this row's run can be raced against: RefreshCourse will find something.</summary>
        public bool HasCourse(LeaderboardRow row) { return row != null && row.ProfileId != null && Courses.Contains(row.ProfileId); }
    }

    /// <summary>The course of one entry on a board. Never changed after it was handed out.</summary>
    public class CourseState
    {
        public bool Loading;
        /// <summary>The score at second 0, 1, 2 and so on, at most 121 numbers. Null = not loaded. Do not change it.</summary>
        public int[] Points;
        /// <summary>Final score of that run.</summary>
        public double Score;
        /// <summary>Words for the player, or null.</summary>
        public string Error;
    }

    public class OnlineBoard : IDisposable
    {
        const int MaxReply = 128 * 1024, MaxRows = 100, MaxQueue = 1000, MaxFile = 4 * 1024 * 1024;
        const double MaxScore = 1000000;        // far above every drill; the server knows the exact limits
        const int MaxPoints = 121, MaxCourses = 50, NotYetSeconds = 600;
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        // The tests make these shorter.
        internal int TimeoutMs = 10000, RetryMs = 15000, MaxRetryMs = 15 * 60000, StopMs = 1500, UnknownDrillSeconds = 86400;

        // ---- kept in queue.json ----

        public class QueuedScore
        {
            public string Profile, Name, Drill;
            /// <summary>Board of the daily challenge, such as day-2026-12-24, or null.</summary>
            public string Day;
            public int[] Course;
            public double Score, Accuracy;
            public long Achieved;
            /// <summary>Not before this time (seconds since 1970): the server did not know the drill or the day yet.</summary>
            public long Later;

            internal string Board { get { return Day ?? Drill; } }
            /// <summary>For changes: the thread may be sending the old one.</summary>
            internal QueuedScore Copy() { return (QueuedScore)MemberwiseClone(); }
        }

        public class QueuedName { public string Profile, Name; }

        /// <summary>The key moves here when the player deletes everything, so a new score starts with a new one.</summary>
        public class QueuedDelete { public string Profile, Key; }      // Key = text of the key file

        public class QueueFile
        {
            public int Version = 1;
            public List<QueuedScore> Scores = new List<QueuedScore>();
            public List<QueuedName> Names = new List<QueuedName>();
            public List<QueuedDelete> Deletes = new List<QueuedDelete>();
        }

        sealed class Key { public string Id, Secret; }

        sealed class Reply
        {
            /// <summary>0 = no usable answer: offline, too slow, too large, or not from our server.</summary>
            public int Status;
            public string Code;
            public int RetryAfter;
            public Dictionary<string, object> Json;
        }

        static readonly BoardState Nothing = new BoardState();
        static readonly CourseState NoCourse = new CourseState();

        readonly string baseUrl, dir;
        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Thread thread;

        // Guarded by gate
        QueueFile queue = new QueueFile();
        readonly List<string> eraseWanted = new List<string>();
        readonly List<string> fetchWanted = new List<string>();
        readonly Dictionary<string, BoardState> boards = new Dictionary<string, BoardState>();
        readonly List<string> coursesWanted = new List<string>();       // keys of courses
        readonly Dictionary<string, CourseState> courses = new Dictionary<string, CourseState>();     // "board id"
        string player;              // profile whose rank is asked for
        bool enabled, dirty, stop;
        string lastError, deleteProblem;
        HttpWebRequest running;
        bool runningNeedsEnabled;

        // Only used by the thread
        readonly Dictionary<string, Key> keys = new Dictionary<string, Key>();
        readonly Random dice = new Random();
        int failures;
        long nextTry;               // Stopwatch milliseconds
        readonly Stopwatch clock = Stopwatch.StartNew();

        /// <summary>Reads {"url": "https://..."} from online.json in the folder of the exe. Null when it is missing or wrong.</summary>
        public static string ReadAddress(string exeDir)
        {
            try
            {
                string file = Path.Combine(exeDir, "online.json");
                if (!File.Exists(file) || new FileInfo(file).Length > 4096) return null;
                Dictionary<string, object> d = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(file)) as Dictionary<string, object>;
                object url;
                return d != null && d.TryGetValue("url", out url) ? CleanUrl(url as string) : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        /// <summary>HTTPS only; plain http is for tests on this PC. Null for anything else.</summary>
        internal static string CleanUrl(string url)
        {
            Uri u;
            if (string.IsNullOrEmpty(url) || url.Length > 300 || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out u)) return null;
            if (u.Scheme != Uri.UriSchemeHttps && !(u.Scheme == Uri.UriSchemeHttp && u.IsLoopback)) return null;
            if (u.UserInfo.Length > 0 || u.Query.Length > 0 || u.Fragment.Length > 0 || u.Host.Length == 0) return null;
            return u.AbsoluteUri.TrimEnd('/');
        }

        /// <summary>baseUrl may be null: then nothing ever happens and Configured is false.</summary>
        public OnlineBoard(string baseUrl, string dataDir)
        {
            this.baseUrl = CleanUrl(baseUrl);
            if (this.baseUrl == null) return;
            dir = Path.Combine(Path.GetFullPath(dataDir), "online");
            // Windows may still offer old versions to programs like this one.
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            thread = new Thread(Work);
            thread.IsBackground = true;
            thread.Priority = ThreadPriority.BelowNormal;
            thread.Name = "Online board";
            thread.Start();
        }

        public bool Configured { get { return baseUrl != null; } }

        /// <summary>A public link can be copied without opting in or including any player information.</summary>
        public string WebUrl(string boardId)
        {
            if (!Configured || string.IsNullOrEmpty(boardId)) return null;
            DateTime day;
            if (Daily.TryDay(boardId, out day)) return baseUrl + "/?day=" + boardId.Substring(4);
            return IsBoard(boardId) ? baseUrl + "/?drill=" + Uri.EscapeDataString(boardId) : null;
        }

        /// <summary>
        /// The player's choice; the app remembers it. While false nothing is sent or loaded, with one exception: a deletion
        /// the player asked for is still carried out.
        /// </summary>
        public bool Enabled
        {
            get { lock (gate) return enabled; }
            set
            {
                HttpWebRequest abort = null;
                lock (gate)
                {
                    if (enabled == value) return;
                    enabled = value;
                    lastError = null;
                    if (!value)
                    {
                        if (runningNeedsEnabled) abort = running;
                        foreach (string s in fetchWanted) SetLoaded(s, null);
                        fetchWanted.Clear();
                        foreach (string s in coursesWanted) SetCourse(s, null);
                        coursesWanted.Clear();
                    }
                }
                AbortLater(abort);
                wake.Set();
            }
        }

        /// <summary>Words for the player about the last problem, or null when all is well.</summary>
        /// <remarks>A deletion that could not be done stays here until DeleteMine is called again.</remarks>
        public string LastError { get { lock (gate) return deleteProblem ?? lastError; } }

        /// <summary>True until the server has confirmed the deletion. After a start it takes a moment to know.</summary>
        public bool DeletePending { get { lock (gate) return eraseWanted.Count + queue.Deletes.Count > 0; } }

        /// <summary>Whose rank Get tells. Submit and Rename set it too.</summary>
        public void SetPlayer(Profile p)
        {
            if (p == null || !Store.ValidId(p.Id)) return;
            lock (gate) SetPlayerLocked(p.Id);
        }

        void SetPlayerLocked(string id)
        {
            if (player == id) return;
            player = id;
            // The ranks belong to somebody else now.
            foreach (string s in new List<string>(boards.Keys))
            {
                BoardState b = Copy(boards[s]);
                b.MyRank = 0; b.MyRankIsAtLeast = false;
                boards[s] = b;
            }
        }

        /// <summary>Sends a ranked run now or, without a connection, later. Anything not ranked is ignored.</summary>
        public void Submit(Profile p, RunSummary run) { Submit(p, run, null); }

        /// <summary>
        /// course: the score at second 0, 1, 2 and so on, the last one being the final score, so that others can race against
        /// it. Null, or one that is longer than 121 or does not fit, is left out; the score is sent all the same.
        /// </summary>
        public void Submit(Profile p, RunSummary run, int[] course)
        {
            if (run != null && run.Ranked) Queue(p, run, course, null);
        }

        /// <summary>
        /// A ranked run of the daily challenge, for that day's board only; Submit sends it to the drill's own board. seed is
        /// the one it was played with. Ignored unless drill and seed are those of the day on which it was started. The day
        /// closes five minutes after midnight UTC, also for scores that waited for a connection.
        /// </summary>
        public void SubmitDaily(Profile p, RunSummary run, int seed, int[] course)
        {
            if (run != null && run.Ranked && run.ScenarioId == Daily.DrillId(run.StartedUtc) && seed == Daily.Seed(run.StartedUtc))
                Queue(p, run, course, Daily.BoardId(run.StartedUtc));
        }

        void Queue(Profile p, RunSummary run, int[] course, string day)
        {
            if (!Configured || p == null || !Store.ValidId(p.Id)) return;
            ScenarioInfo info = Scenarios.Get(run.ScenarioId);
            if (info == null || info.IsWarmup || Drills.IsTest(run.ScenarioId)) return;
            if (!(run.Score > 0) || run.Score > MaxScore || !(run.AccuracyPct >= 0) || run.AccuracyPct > 100) return;
            QueuedScore q = new QueuedScore();
            q.Profile = p.Id;
            q.Name = CleanName(p.Name);
            q.Drill = run.ScenarioId;
            q.Day = day;
            q.Score = Math.Round(run.Score, 1);
            q.Accuracy = Math.Round((double)run.AccuracyPct, 1);
            if (GoodCourse(course, q.Score)) q.Course = (int[])course.Clone();
            q.Achieved = Math.Max(1577836800, (long)((run.StartedUtc.Kind == DateTimeKind.Local ? run.StartedUtc.ToUniversalTime() : run.StartedUtc) - Epoch).TotalSeconds);
            lock (gate)
            {
                if (!enabled) return;
                SetPlayerLocked(p.Id);
                if (!Enqueue(queue, q)) return;
                dirty = true;
            }
            wake.Set();
        }

        /// <summary>How much a score may fall within a second depends on the drill; the server checks that.</summary>
        static bool GoodCourse(int[] c, double score)
        {
            if (c == null || c.Length == 0 || c.Length > MaxPoints || !(Math.Abs(c[c.Length - 1] - score) < 1)) return false;
            foreach (int v in c) if (v < 0 || v > MaxScore) return false;
            return true;
        }

        /// <summary>Only the best score of each profile and drill, or day, waits.</summary>
        static bool Enqueue(QueueFile f, QueuedScore q)
        {
            for (int i = 0; i < f.Scores.Count; i++)
            {
                QueuedScore o = f.Scores[i];
                if (o.Profile != q.Profile || o.Board != q.Board) continue;
                if (o.Score >= q.Score) return false;
                f.Scores[i] = q;
                return true;
            }
            if (f.Scores.Count >= MaxQueue) return false;
            f.Scores.Add(q);
            return true;
        }

        /// <summary>Call it when the profile's name has changed. Waits for the connection, and for Enabled.</summary>
        public void Rename(Profile p)
        {
            if (!Configured || p == null || !Store.ValidId(p.Id)) return;
            string name = CleanName(p.Name);
            lock (gate)
            {
                foreach (QueuedScore q in queue.Scores.ToArray())
                    if (q.Profile == p.Id)
                    {
                        QueuedScore c = q.Copy();
                        c.Name = name;
                        queue.Scores[queue.Scores.IndexOf(q)] = c;
                    }
                queue.Names.RemoveAll(delegate(QueuedName o) { return o.Profile == p.Id; });
                QueuedName n = new QueuedName();
                n.Profile = p.Id; n.Name = name;
                queue.Names.Add(n);
                SetPlayerLocked(p.Id);
                dirty = true;
            }
            wake.Set();
        }

        /// <summary>
        /// Deletes everything about this profile on the server, also while Enabled is false, and tries again until it
        /// worked. Scores sent afterwards belong to a new, unconnected online player. When the key cannot be opened here
        /// (another PC or Windows account) nothing can be deleted: LastError then says so and names the player id.
        /// </summary>
        public void DeleteMine(Profile p)
        {
            if (!Configured || p == null || !Store.ValidId(p.Id)) return;
            lock (gate)
            {
                Forget(queue, p.Id);
                deleteProblem = null;
                if (!eraseWanted.Contains(p.Id)) eraseWanted.Add(p.Id);
                foreach (string s in new List<string>(boards.Keys))
                {
                    BoardState b = Copy(boards[s]);
                    b.Rows.RemoveAll(delegate(LeaderboardRow r) { return r.ProfileId == p.Id; });
                    b.Courses.Remove(p.Id);
                    if (player == p.Id) { b.MyRank = 0; b.MyRankIsAtLeast = false; }
                    boards[s] = b;
                }
                foreach (string s in new List<string>(courses.Keys)) if (s.EndsWith(" " + p.Id, StringComparison.Ordinal)) courses.Remove(s);
                dirty = true;
            }
            wake.Set();
        }

        static void Forget(QueueFile f, string profile)
        {
            f.Scores.RemoveAll(delegate(QueuedScore o) { return o.Profile == profile; });
            f.Names.RemoveAll(delegate(QueuedName o) { return o.Profile == profile; });
        }

        /// <summary>What is known now, never null. Loads nothing; call Refresh for that. Cheap enough for every frame.</summary>
        public BoardState Get(string scenarioId)
        {
            lock (gate)
            {
                BoardState b;
                return boards.TryGetValue(scenarioId ?? "", out b) ? b : Nothing;
            }
        }

        /// <summary>
        /// Loads a board in the background; Loading is true from now until it is done. The name is a drill's id, or
        /// Daily.BoardId(day) for the daily challenge of today or one of the 30 days before.
        /// </summary>
        public void Refresh(string scenarioId)
        {
            if (!Configured || !IsBoard(scenarioId)) return;
            lock (gate)
            {
                if (!enabled || fetchWanted.Contains(scenarioId)) return;
                fetchWanted.Add(scenarioId);
                BoardState b = Copy(Get(scenarioId));
                b.Loading = true;
                boards[scenarioId] = b;
            }
            wake.Set();
        }

        static bool IsBoard(string id)
        {
            DateTime day;
            if (Daily.TryDay(id, out day)) return true;
            ScenarioInfo info = Scenarios.Get(id);
            return info != null && !info.IsWarmup && !Drills.IsTest(id);
        }

        /// <summary>
        /// What is known of the run behind a row of a board, never null. Loads nothing. The row's ProfileId is enough to
        /// name it, so the player's own online best works too.
        /// </summary>
        public CourseState GetCourse(string boardId, string profileId)
        {
            lock (gate)
            {
                CourseState c;
                return courses.TryGetValue(boardId + " " + profileId, out c) ? c : NoCourse;
            }
        }

        /// <summary>Loads the course of one row in the background. Do it before the run starts.</summary>
        public void RefreshCourse(string boardId, string profileId)
        {
            if (!Configured || !IsBoard(boardId) || !Store.ValidId(profileId)) return;
            string key = boardId + " " + profileId;
            lock (gate)
            {
                if (!enabled || coursesWanted.Contains(key)) return;
                if (courses.Count >= MaxCourses && !courses.ContainsKey(key))
                    foreach (string s in new List<string>(courses.Keys)) if (!coursesWanted.Contains(s)) courses.Remove(s);
                CourseState old = GetCourse(boardId, profileId), c = new CourseState();
                c.Loading = true; c.Points = old.Points; c.Score = old.Score;
                courses[key] = c;
                coursesWanted.Add(key);
            }
            wake.Set();
        }

        /// <summary>Inside the lock: loading failed or was stopped. What was there stays.</summary>
        void SetCourse(string key, string error)
        {
            CourseState old, c = new CourseState();
            if (courses.TryGetValue(key, out old)) { c.Points = old.Points; c.Score = old.Score; }
            c.Error = error;
            courses[key] = c;
        }

        /// <summary>Saves what is waiting and stops. Returns after about 1.5 seconds at the latest.</summary>
        public void Dispose()
        {
            if (thread == null) return;
            HttpWebRequest abort;
            lock (gate) { stop = true; abort = running; }
            AbortLater(abort);
            wake.Set();
            thread.Join(StopMs);
        }

        /// <summary>Abort can take a moment, so it does not run on the caller's thread.</summary>
        static void AbortLater(HttpWebRequest r)
        {
            if (r != null) ThreadPool.QueueUserWorkItem(delegate { r.Abort(); });
        }

        static BoardState Copy(BoardState b)
        {
            BoardState c = new BoardState();
            c.Loading = b.Loading; c.FetchedUtc = b.FetchedUtc; c.Rows = new List<LeaderboardRow>(b.Rows);
            c.MyRank = b.MyRank; c.MyRankIsAtLeast = b.MyRankIsAtLeast; c.Error = b.Error;
            c.Courses = new HashSet<string>(b.Courses);
            return c;
        }

        /// <summary>Inside the lock: the load is over, with or without a problem.</summary>
        void SetLoaded(string drill, string error)
        {
            BoardState b = Copy(Get(drill));
            b.Loading = false;
            b.Error = error;
            boards[drill] = b;
        }

        // ---- the background thread ----

        void Work()
        {
            // Whatever goes wrong here must not end the game, so every exception becomes a message and a later try.
            try { LoadQueue(); }
            catch (Exception) { Problem("The scores waiting to be sent cannot be read."); }
            bool trouble = false;
            for (;;)
            {
                bool more = false;
                try
                {
                    TakeKeysOfDeleted();
                    SaveQueue();
                    lock (gate)
                    {
                        // Something may have come in since it was saved a moment ago: a deletion must not get lost.
                        if (stop && (dirty || eraseWanted.Count > 0)) continue;
                        if (stop) return;
                        if (trouble) lastError = null;
                    }
                    trouble = false;
                    more = Step();
                }
                catch (Exception e)
                {
                    lock (gate) if (stop) return;
                    Problem(e is IOException || e is UnauthorizedAccessException || e is CryptographicException
                        ? "Online scores cannot be saved in the data folder. Trying again later."
                        : "Online scores have a problem (" + e.GetType().Name + "). Trying again later.");
                    trouble = true;
                    Failed(0);
                }
                if (more) continue;
                long wait = nextTry - clock.ElapsedMilliseconds;
                bool waiting;
                long later = long.MaxValue;     // seconds until the first score that has to wait
                lock (gate)
                {
                    waiting = dirty || HasWork();
                    if (enabled) foreach (QueuedScore s in queue.Scores) later = Math.Min(later, s.Later - Now());
                }
                wake.WaitOne(waiting ? (int)Math.Max(20, Math.Min(wait, 60000))
                    : later < long.MaxValue ? (int)Math.Max(1, Math.Min(later, 3600)) * 1000 : Timeout.Infinite);
            }
        }

        bool HasWork()
        {
            return eraseWanted.Count + queue.Deletes.Count > 0 || (enabled && (queue.Names.Count > 0 || NextScore() != null));
        }

        /// <summary>Inside the lock: the first score that is due, or null.</summary>
        QueuedScore NextScore()
        {
            long now = Now();
            foreach (QueuedScore s in queue.Scores)
                if (s.Later <= now || s.Later > now + UnknownDrillSeconds) return s;       // the second: the clock was set back
            return null;
        }

        static long Now() { return (long)(DateTime.UtcNow - Epoch).TotalSeconds; }

        /// <summary>One request. True when there may be more to do at once.</summary>
        bool Step()
        {
            bool ready = clock.ElapsedMilliseconds >= nextTry;
            QueuedDelete del = null;
            QueuedName name = null;
            QueuedScore score = null;
            string fetch = null, course = null;
            lock (gate)
            {
                if (ready && queue.Deletes.Count > 0) del = queue.Deletes[0];
                else if (ready && enabled && queue.Names.Count > 0) name = queue.Names[0];
                else if (ready && enabled) score = NextScore();
                if (del == null && name == null && score == null && enabled)
                {
                    if (fetchWanted.Count > 0) fetch = fetchWanted[0];
                    else if (coursesWanted.Count > 0) course = coursesWanted[0];
                }
            }
            if (del != null) return SendDelete(del);
            if (name != null) return SendName(name);
            if (score != null) return SendScore(score);
            if (fetch != null) return Fetch(fetch);
            if (course != null) return FetchCourse(course);
            return false;
        }

        bool SendDelete(QueuedDelete d)
        {
            Key k = Unprotect(d.Key);
            Reply r = k == null ? null : Call("DELETE", "/v1/me", k, null, false);
            if (r != null && r.Status != 200 && !Refused(r)) return Failed(r);
            bool deleted = r != null && r.Status == 200;
            // The scores are still online, so the id must not get lost.
            if (!deleted) WriteFile(AsideFile(d.Profile), d.Key);
            lock (gate)
            {
                queue.Deletes.Remove(d);
                dirty = true;
                lastError = null;
                if (!deleted) deleteProblem = CannotDelete(new List<string> { IdOf(d.Key) });
            }
            Worked();
            return true;
        }

        bool SendName(QueuedName n)
        {
            Key k = LoadKey(n.Profile, false);
            Reply r = null;
            if (k != null)
            {
                Dictionary<string, object> body = new Dictionary<string, object>();
                body["name"] = n.Name;
                r = Call("POST", "/v1/me/name", k, body, true);
                if (r.Status != 200 && !Refused(r)) return Failed(r);
            }
            lock (gate)
            {
                queue.Names.Remove(n);
                dirty = true;
                // Nothing online yet: the name goes along with the first score.
                lastError = r == null || r.Status == 200 || r.Code == "unknown_player" ? null : Words(r.Code);
            }
            Worked();
            return true;
        }

        bool SendScore(QueuedScore s)
        {
            Key k = LoadKey(s.Profile, true);
            Dictionary<string, object> body = new Dictionary<string, object>();
            body["drill"] = s.Drill;
            body["score"] = s.Score;
            body["accuracy"] = s.Accuracy;
            body["achieved"] = s.Achieved;
            body["name"] = s.Name;
            if (s.Day != null) body["day"] = s.Day.Substring(4);
            if (s.Course != null) body["course"] = s.Course;
            Reply r = Call("POST", "/v1/scores", k, body, true);
            if (r.Status != 200 && !Refused(r)) return Failed(r);
            // The server is older than this app: its owner may update it, so ask again tomorrow. Or this PC's clock is ahead
            // and the day has not begun for the server. Or it does not like the course: then the score goes without it.
            bool noCourse = r.Code == "bad_course" && s.Course != null;
            if (r.Code == "unknown_drill" || r.Code == "day_not_yet" || noCourse)
            {
                lock (gate)
                {
                    int i = queue.Scores.IndexOf(s);
                    if (i >= 0)             // otherwise a better score or a deletion replaced it
                    {
                        QueuedScore c = s.Copy();
                        if (noCourse) c.Course = null;
                        else c.Later = Now() + (r.Code == "day_not_yet" ? Math.Min(NotYetSeconds, UnknownDrillSeconds) : UnknownDrillSeconds);
                        queue.Scores[i] = c;
                    }
                    dirty = true;
                    if (!noCourse) lastError = Words(r.Code);
                }
                Worked();
                return true;
            }
            lock (gate)
            {
                // Only this one: a better score may have taken its place meanwhile.
                queue.Scores.Remove(s);
                dirty = true;
                lastError = r.Status == 200 ? null : Words(r.Code);
                object best;
                bool changed = r.Status == 200 && r.Json.TryGetValue("best", out best) && true.Equals(best);
                if (changed && enabled && boards.ContainsKey(s.Board) && !fetchWanted.Contains(s.Board)) fetchWanted.Add(s.Board);
            }
            Worked();
            return true;
        }

        bool Fetch(string drill)
        {
            string who;
            lock (gate) who = player;
            Key k = who == null ? null : LoadKey(who, false);
            Reply r = Call("GET", "/v1/boards/" + drill, k == null ? null : new Key { Id = k.Id }, null, true);
            BoardState b = r.Status == 200 ? ReadBoard(r.Json, drill, k == null ? null : k.Id, who) : null;
            lock (gate)
            {
                fetchWanted.Remove(drill);
                if (b == null) SetLoaded(drill, enabled ? Words(r.Code).Replace(" Trying again later.", "") : null);
                else
                {
                    if (who != player) { b.MyRank = 0; b.MyRankIsAtLeast = false; }
                    boards[drill] = b;
                }
            }
            return true;
        }

        bool FetchCourse(string key)
        {
            string board = key.Substring(0, key.IndexOf(' ')), id = key.Substring(board.Length + 1);
            string who;
            lock (gate) who = player;
            // The player's own rows carry the id of the local profile
            Key k = id == who ? LoadKey(who, false) : null;
            if (k != null) id = k.Id;
            // Ids of profiles on this PC are nobody else's business.
            Reply r = IsOnlineId(id) ? Call("GET", "/v1/courses/" + board + "/" + id, null, null, true) : new Reply { Code = "no_course" };
            CourseState c = r.Status == 200 ? ReadCourse(r.Json, board, id) : null;
            lock (gate)
            {
                coursesWanted.Remove(key);
                if (c != null) courses[key] = c;
                else SetCourse(key, enabled ? Words(r.Code).Replace(" Trying again later.", "") : null);
            }
            return true;
        }

        static bool IsOnlineId(string id)
        {
            if (id.Length != 32) return false;
            foreach (char c in id) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }

        /// <summary>The server understood and said no; asking again would not help.</summary>
        static bool Refused(Reply r)
        {
            return r.Code != null && r.Status >= 400 && r.Status < 500 && r.Status != 408 && r.Status != 429 && r.Code != "not_found";
        }

        void Worked() { failures = 0; nextTry = 0; }

        bool Failed(Reply r)
        {
            lock (gate) if (stop || (!enabled && queue.Deletes.Count == 0)) return false;
            Problem(Words(r.Code));
            return Failed(r.RetryAfter);
        }

        /// <summary>Waits twice as long after each failure, up to 15 minutes, and never exactly as long as everybody else.</summary>
        bool Failed(int retryAfterSeconds)
        {
            double ms = Math.Min(MaxRetryMs, RetryMs * Math.Pow(2, Math.Min(failures, 20)));
            failures++;
            ms = Math.Max(ms * (0.75 + 0.5 * dice.NextDouble()), Math.Min(3600, retryAfterSeconds) * 1000.0);
            nextTry = clock.ElapsedMilliseconds + (long)ms;
            return true;        // boards can still be asked for
        }

        void Problem(string words) { lock (gate) lastError = words; }

        static string Words(string code)
        {
            switch (code)
            {
                case "wrong_secret": return "The online board does not accept this PC's key. Delete your online scores here to start again.";
                case "blocked": return "The owner of the online board has blocked this player.";
                case "bad_name": return "The online board does not accept this name. Please choose another one.";
                case "too_many": case "busy": return "The online board is busy. Trying again later.";
                case "day_over": return "The day of this challenge was already over, so the score is only on this PC.";
                case "day_not_yet": return "The new day has not begun for the online board. The score is sent soon. Is the clock of this PC right?";
                case "unknown_day": return "The online board has nothing for this day. Is the clock of this PC right?";
                case "wrong_drill": return "The online board has another drill for this day. An update of this program may help.";
                case "no_course": return "There is nothing to race against for this run.";
                case "bad_score": case "bad_time": return "The online board did not accept a score.";
                case "unknown_drill": return "The online board does not know this drill yet. The score is kept and tried again tomorrow.";
                case null: return "The online board cannot be reached. Trying again later.";
                default: return "The online board has a problem. Trying again later.";
            }
        }

        // ---- network ----

        Reply Call(string method, string path, Key key, Dictionary<string, object> body, bool needsEnabled)
        {
            Reply reply = new Reply();
            HttpWebRequest q = (HttpWebRequest)WebRequest.Create(baseUrl + path);
            q.Method = method;
            q.Timeout = TimeoutMs;
            q.ReadWriteTimeout = TimeoutMs;
            q.AllowAutoRedirect = false;        // the secret goes to no other address
            q.UserAgent = "AimTrainer";
            q.Accept = "application/json";
            q.ServicePoint.Expect100Continue = false;
            if (q.RequestUri.IsLoopback) q.Proxy = null;
            if (key != null) q.Headers["X-Player"] = key.Id;
            if (key != null && key.Secret != null) q.Headers["X-Player-Secret"] = key.Secret;
            lock (gate)
            {
                if (stop || (needsEnabled && !enabled)) return reply;
                running = q;
                runningNeedsEnabled = needsEnabled;
            }
            Stopwatch time = Stopwatch.StartNew();
            HttpWebResponse a = null;
            try
            {
                if (body != null)
                {
                    byte[] b = new UTF8Encoding(false).GetBytes(new JavaScriptSerializer().Serialize(body));
                    q.ContentType = "application/json";
                    q.ContentLength = b.Length;
                    using (Stream s = q.GetRequestStream()) s.Write(b, 0, b.Length);
                }
                try { a = (HttpWebResponse)q.GetResponse(); }
                catch (WebException e)
                {
                    a = e.Response as HttpWebResponse;      // 4xx and 5xx come this way
                    if (a == null) return reply;
                }
                int wait;
                if (int.TryParse(a.Headers["Retry-After"], NumberStyles.None, CultureInfo.InvariantCulture, out wait)) reply.RetryAfter = wait;
                string text = ReadText(a, time);
                Dictionary<string, object> json = text == null ? null : Parse(text);
                if (json == null) return reply;             // for example a hotel's sign-in page
                object code;
                json.TryGetValue("error", out code);
                reply.Code = code as string;
                reply.Json = json;
                int status = (int)a.StatusCode;
                if (status == 200 || reply.Code != null) reply.Status = status;
                return reply;
            }
            catch (WebException) { return reply; }
            catch (IOException) { return reply; }
            catch (ProtocolViolationException) { return reply; }
            catch (InvalidOperationException) { return reply; }
            catch (NotSupportedException) { return reply; }
            finally
            {
                lock (gate) running = null;
                if (reply.Status == 0) q.Abort();           // do not read the rest of a huge answer
                if (a != null) a.Close();
            }
        }

        /// <summary>Null when the answer is too large or comes too slowly.</summary>
        string ReadText(HttpWebResponse a, Stopwatch time)
        {
            if (a.ContentLength > MaxReply) return null;
            byte[] b = new byte[8192];
            MemoryStream m = new MemoryStream();
            using (Stream s = a.GetResponseStream())
                for (;;)
                {
                    long left = TimeoutMs - time.ElapsedMilliseconds;
                    if (left <= 0) return null;
                    if (s.CanTimeout) s.ReadTimeout = (int)left;
                    int n = s.Read(b, 0, b.Length);
                    if (n <= 0) break;
                    m.Write(b, 0, n);
                    if (m.Length > MaxReply) return null;
                }
            try { return new UTF8Encoding(false, true).GetString(m.ToArray()); }
            catch (ArgumentException) { return null; }
        }

        static Dictionary<string, object> Parse(string text)
        {
            JavaScriptSerializer j = new JavaScriptSerializer();
            j.MaxJsonLength = MaxReply;
            j.RecursionLimit = 8;
            try { return j.DeserializeObject(text) as Dictionary<string, object>; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (FormatException) { return null; }
            catch (OverflowException) { return null; }
        }

        // ---- text and numbers from the server are not trusted ----

        /// <summary>Null when this is not a board at all; single rows that make no sense are left out.</summary>
        static BoardState ReadBoard(Dictionary<string, object> json, string drill, string myId, string myProfile)
        {
            object v, rank, limit;
            json.TryGetValue("rows", out v);
            object[] rows = v as object[];
            if (rows == null || !json.TryGetValue("drill", out v) || v as string != drill) return null;
            BoardState b = new BoardState();
            b.FetchedUtc = DateTime.UtcNow;
            foreach (object o in rows)
            {
                if (b.Rows.Count >= MaxRows) break;
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null) continue;
                object id, name, score, acc, when, course;
                d.TryGetValue("id", out id); d.TryGetValue("name", out name); d.TryGetValue("score", out score);
                d.TryGetValue("accuracy", out acc); d.TryGetValue("achieved", out when); d.TryGetValue("course", out course);
                double s = Number(score), c = Number(acc), t = Number(when);
                if (!Store.ValidId(id as string) || !(name is string) || !(s >= 0) || s > MaxScore || !(c >= 0) || c > 100) continue;
                LeaderboardRow r = new LeaderboardRow();
                r.ProfileId = (string)id == myId ? myProfile : (string)id;
                r.Name = CleanName((string)name);
                r.Score = s;
                r.AccuracyPct = (float)c;
                r.WhenUtc = t >= 0 && t < 32503680000.0 ? Epoch.AddSeconds(t) : Epoch;
                b.Rows.Add(r);
                if (true.Equals(course)) b.Courses.Add(r.ProfileId);
            }
            json.TryGetValue("rank", out rank);
            json.TryGetValue("rank_limit", out limit);
            double n = Number(rank);
            if (myId != null && n >= 1 && n <= 10000000)
            {
                b.MyRank = (int)n;
                b.MyRankIsAtLeast = n >= Number(limit);
            }
            return b;
        }

        /// <summary>Null when it is not a course that could belong to this entry.</summary>
        static CourseState ReadCourse(Dictionary<string, object> json, string board, string id)
        {
            object v, points, score;
            if (!json.TryGetValue("drill", out v) || v as string != board || !json.TryGetValue("id", out v) || v as string != id) return null;
            json.TryGetValue("course", out points);
            json.TryGetValue("score", out score);
            object[] l = points as object[];
            if (l == null || l.Length > MaxPoints) return null;
            CourseState c = new CourseState();
            c.Score = Number(score);
            c.Points = new int[l.Length];
            for (int i = 0; i < l.Length; i++) { if (!(l[i] is int)) return null; c.Points[i] = (int)l[i]; }
            return GoodCourse(c.Points, c.Score) ? c : null;
        }

        static double Number(object o)
        {
            return o is int || o is long || o is decimal || o is double ? Convert.ToDouble(o, CultureInfo.InvariantCulture) : double.NaN;
        }

        /// <summary>
        /// At most 32 letters on one line, without anything invisible, that turns the writing direction, or that piles up
        /// accents. The server has the same rules.
        /// </summary>
        internal static string CleanName(string name)
        {
            if (name == null) return "Player";
            if (name.Length > 1000) name = name.Substring(0, 1000);
            StringBuilder b = new StringBuilder();
            foreach (char c in name)
            {
                UnicodeCategory k = char.GetUnicodeCategory(c);
                if (k == UnicodeCategory.SpaceSeparator) { b.Append(' '); continue; }
                if (k == UnicodeCategory.Control || k == UnicodeCategory.Format || k == UnicodeCategory.Surrogate
                    || k == UnicodeCategory.PrivateUse || k == UnicodeCategory.OtherNotAssigned
                    || k == UnicodeCategory.LineSeparator || k == UnicodeCategory.ParagraphSeparator || Unseen(c)) continue;
                b.Append(c);
            }
            string s = b.ToString().Normalize(NormalizationForm.FormC);
            b.Length = 0;
            int marks = 0;
            foreach (char c in s)
            {
                if (c == ' ' && (b.Length == 0 || b[b.Length - 1] == ' ')) continue;
                UnicodeCategory k = char.GetUnicodeCategory(c);
                bool mark = k == UnicodeCategory.NonSpacingMark || k == UnicodeCategory.SpacingCombiningMark || k == UnicodeCategory.EnclosingMark;
                marks = mark ? marks + 1 : 0;
                if (marks > 2 || (mark && b.Length == 0)) continue;
                if (b.Length >= 32) break;
                b.Append(c);
            }
            s = b.ToString().Trim();
            return s.Length == 0 ? "Player" : s;
        }

        /// <summary>Characters that count as letters or marks but are drawn as nothing.</summary>
        static bool Unseen(char c)
        {
            return c == '\u034F' || c == '\u115F' || c == '\u1160' || c == '\u17B4' || c == '\u17B5' || c == '\u2065' || c == '\u2800'
                || c == '\u3164' || c == '\uFFA0' || (c >= '\u180B' && c <= '\u180F') || (c >= '\uFE00' && c <= '\uFE0F')
                || (c >= '\uFFF0' && c <= '\uFFF8');
        }

        // ---- the secret: one file per profile, readable only for this Windows user ----
        // First line: the player id, which is public. Second line: id and secret, encrypted by Windows.

        string KeyFile(string profile) { return Path.Combine(dir, profile + ".key"); }

        Key LoadKey(string profile, bool create)
        {
            Key k;
            if (keys.TryGetValue(profile, out k)) return k;
            string file = KeyFile(profile);
            if (File.Exists(file))
            {
                k = Unprotect(File.ReadAllText(file));
                if (k != null) { keys[profile] = k; return k; }
                if (!create) return null;
                // Copied from another PC or user: it cannot be opened here, so this becomes a new online player.
                File.Move(file, AsideFile(profile));
            }
            if (!create) return null;
            byte[] b = new byte[48];
            using (RandomNumberGenerator g = RandomNumberGenerator.Create()) g.GetBytes(b);
            string hex = BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
            k = new Key();
            k.Id = hex.Substring(0, 32);
            k.Secret = hex.Substring(32);
            byte[] p = ProtectedData.Protect(Encoding.ASCII.GetBytes(hex), null, DataProtectionScope.CurrentUser);
            WriteFile(file, k.Id + "\n" + Convert.ToBase64String(p));
            keys[profile] = k;
            return k;
        }

        /// <summary>A key that is of no use here is kept under a name of its own.</summary>
        string AsideFile(string profile)
        {
            return Path.Combine(dir, profile + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".unreadable");
        }

        /// <summary>The player id in a key file, also when the secret cannot be opened. Null when it is damaged.</summary>
        static string IdOf(string text)
        {
            string id = (text ?? "").Split('\n')[0].Trim();
            if (id.Length != 32) return null;
            foreach (char c in id) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return null;
            return id;
        }

        static string CannotDelete(List<string> ids)
        {
            ids.RemoveAll(delegate(string s) { return s == null; });
            return "Some online scores could not be deleted from here: their key belongs to another PC or Windows account. "
                + (ids.Count == 0 ? "Ask the owner of the board to delete them and tell your player name."
                    : "Ask the owner of the board to delete player " + string.Join(", ", ids.ToArray()) + ".");
        }

        static Key Unprotect(string text)
        {
            try
            {
                text = text == null ? "" : text.Substring(text.LastIndexOf('\n') + 1);
                string hex = Encoding.ASCII.GetString(ProtectedData.Unprotect(Convert.FromBase64String(text), null, DataProtectionScope.CurrentUser));
                if (hex.Length != 96) return null;
                Key k = new Key();
                k.Id = hex.Substring(0, 32);
                k.Secret = hex.Substring(32);
                return k;
            }
            catch (CryptographicException) { return null; }
            catch (FormatException) { return null; }
        }

        /// <summary>Turns "delete this profile" into a request that no longer needs the key file.</summary>
        void TakeKeysOfDeleted()
        {
            for (;;)
            {
                string profile;
                lock (gate)
                {
                    if (eraseWanted.Count == 0) return;
                    profile = eraseWanted[0];
                }
                string file = KeyFile(profile);
                string key = File.Exists(file) ? File.ReadAllText(file) : null;
                bool usable = key != null && Unprotect(key) != null;
                List<string> stuck = new List<string>();
                if (key != null && !usable) stuck.Add(IdOf(key));
                if (Directory.Exists(dir))
                    foreach (string f in Directory.GetFiles(dir, profile + ".*.unreadable"))
                        if (new FileInfo(f).Length < 65536) stuck.Add(IdOf(File.ReadAllText(f)));
                lock (gate)
                {
                    if (stuck.Count > 0) deleteProblem = CannotDelete(stuck);
                    if (usable)
                    {
                        QueuedDelete d = new QueuedDelete();
                        d.Profile = profile; d.Key = key;
                        queue.Deletes.RemoveAll(delegate(QueuedDelete o) { return o.Key == key; });
                        queue.Deletes.Add(d);
                    }
                    dirty = true;
                }
                SaveQueue();                // first the note, then the file: a crash in between loses nothing
                if (usable) File.Delete(file);
                keys.Remove(profile);
                lock (gate) eraseWanted.RemoveAt(0);
                Worked();                   // the player is waiting for this one
            }
        }

        // ---- queue.json ----

        string QueuePath { get { return Path.Combine(dir, "queue.json"); } }

        void LoadQueue()
        {
            string file = QueuePath;
            // Older versions could stop between taking the old file away and putting the new one there
            if (!File.Exists(file) && File.Exists(file + ".tmp")) File.Move(file + ".tmp", file);
            if (!File.Exists(file)) return;
            QueueFile f = null;
            if (new FileInfo(file).Length <= MaxFile)
            {
                JavaScriptSerializer j = new JavaScriptSerializer();
                j.MaxJsonLength = MaxFile;
                try { f = j.Deserialize<QueueFile>(File.ReadAllText(file)); }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (FormatException) { }
            }
            if (f == null || f.Version != 1)
            {
                File.Delete(file + ".unreadable");
                File.Move(file, file + ".unreadable");
                return;
            }
            lock (gate)
            {
                // Something may have been added since the start.
                QueueFile now = queue;
                queue = new QueueFile();
                foreach (QueuedDelete d in f.Deletes ?? new List<QueuedDelete>()) if (d != null && Store.ValidId(d.Profile) && d.Key != null) queue.Deletes.Add(d);
                foreach (QueuedName n in f.Names ?? new List<QueuedName>())
                    if (n != null && Store.ValidId(n.Profile)) { n.Name = CleanName(n.Name); queue.Names.Add(n); }
                foreach (QueuedScore s in f.Scores ?? new List<QueuedScore>())
                    if (s != null && Store.ValidId(s.Profile) && Store.ValidId(s.Drill) && s.Score > 0 && s.Score <= MaxScore && s.Accuracy >= 0 && s.Accuracy <= 100)
                    {
                        DateTime day;
                        if (s.Day != null && !Daily.TryDay(s.Day, out day)) continue;
                        if (!GoodCourse(s.Course, s.Score)) s.Course = null;
                        s.Name = CleanName(s.Name);
                        Enqueue(queue, s);
                    }
                foreach (string p in eraseWanted) Forget(queue, p);
                foreach (QueuedName n in now.Names) { queue.Names.RemoveAll(delegate(QueuedName o) { return o.Profile == n.Profile; }); queue.Names.Add(n); }
                foreach (QueuedScore s in now.Scores) Enqueue(queue, s);
                dirty = true;
            }
            // The program ended between the note and removing the file.
            foreach (QueuedDelete d in queue.Deletes)
                if (File.Exists(KeyFile(d.Profile)) && File.ReadAllText(KeyFile(d.Profile)) == d.Key) File.Delete(KeyFile(d.Profile));
        }

        void SaveQueue()
        {
            string text;
            lock (gate)
            {
                if (!dirty) return;
                text = new JavaScriptSerializer().Serialize(queue);
                dirty = false;
            }
            try { WriteFile(QueuePath, text); }
            catch (Exception) { lock (gate) dirty = true; throw; }
        }

        static void WriteFile(string file, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string tmp = file + ".tmp";
            byte[] data = new UTF8Encoding(false).GetBytes(text);
            using (FileStream f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(data, 0, data.Length); f.Flush(true); }
            for (int tries = 0; ; tries++)
            {
                try
                {
                    FileSwap.Put(tmp, file);
                    return;
                }
                catch (IOException)
                {
                    if (tries >= 4) throw;      // a virus scanner may hold the file for a moment
                    Thread.Sleep(40);
                }
            }
        }
    }
}
