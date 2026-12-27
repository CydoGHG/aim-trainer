// Files: profiles\<id>.json, runs\<id>.run, friends\<id>.json (from score codes) and settings.json in the data folder.
// Every write goes to a temporary file first. A file that cannot be read is reported and never deleted or lost.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace AimTrainer.Core
{
    public partial class AppSettings
    {
        /// <summary>Null = the normal data folder.</summary>
        public string DataDirOverride;
        public string LastProfileId;
        /// <summary>True fills the current monitor with a borderless window. Keep this key for older installs.</summary>
        public bool Fullscreen = true;
        public bool Vsync;
        /// <summary>Right mouse button: false = hold to scope, true = click to scope in and out.</summary>
        public bool ScopeToggle;
        /// <summary>Enemies don't shoot back; such runs are not ranked.</summary>
        public bool HoldFire;
        /// <summary>Use a dark flash for sensitive eyes.</summary>
        public bool DarkFlash;
        public bool StillSmoke;
        public bool SpeedMeter = true, MovementCrosshair, WalkByDefault, HideMovementHints;
        public int ReplaySpeed;
        public bool LoopReplay, ErrorGraph, HideShotMarks;
        public int LibraryLayout;
        public List<string> Bookmarks = new List<string>();
        /// <summary>
        /// Left, right, forward, back and walk in the order of MoveKeys. Physical scan codes
        /// (A, D, W, S, left Shift). 0x100 is added for the extra keys such as the arrows.
        /// </summary>
        public int[] MoveKeys = { 0x1E, 0x20, 0x11, 0x1F, 0x2A };
        /// <summary>Racing: no number that tells how far ahead or behind the player is.</summary>
        public bool HideRace;
        /// <summary>0 = no limit.</summary>
        public int FrameCap;
        public double Volume = 0.5;
        public double HitVolume = 1, MissVolume = 0.75, FlashVolume = 1, RingVolume = 0.7, EffectsVolume = 0.75;
        public double StepVolume = 0.45;
        public bool ClassicSounds, MonoCues, DisableHeadCue;
        public string CrosshairColor = "#47CBA8";
        public int CrosshairSize = 6;
        /// <summary>The first board confirmed for each profile uses its original online folder.</summary>
        public Dictionary<string, string> FirstBoards = new Dictionary<string, string>();
        /// <summary>Profile and board pairs that opted in, and those that answered the question.</summary>
        public List<string> OnlineProfiles = new List<string>(), OnlineAsked = new List<string>();
    }

    public class Store
    {
        const int FileVersion = 1;
        const int MaxJson = 32 * 1024 * 1024, MaxHistory = 20000, MaxPoints = 2000, MaxPresets = 100;

        /// <summary>Look: 0 = saved when the on-target colour was still the bright one, see NewLook.</summary>
        public class ProfileFile { public int Version; public int Look; public Profile Profile; }
        public class FriendFile { public int Version; public ScoreCard Card; }
        public class SettingsFile { public int Version; public AppSettings Settings; }

        readonly string dir;
        readonly List<string> warnings = new List<string>();
        readonly Dictionary<string, Seen> seen = new Dictionary<string, Seen>(StringComparer.OrdinalIgnoreCase);

        public Store(string dataDir)
        {
            if (string.IsNullOrEmpty(dataDir)) throw new ArgumentException("No data folder given.", "dataDir");
            dir = Path.GetFullPath(dataDir);
        }

        public string DataDir { get { return dir; } }
        /// <summary>Files that were skipped, in words for the player. Clear it after showing.</summary>
        public List<string> LoadWarnings { get { return warnings; } }

        void Warn(string file, string why)
        {
            string s = Path.GetFileName(file) + ": " + why;
            if (!warnings.Contains(s)) warnings.Add(s);
        }

        // ---- names ----

        /// <summary>Letters, digits, - and _ only, so an id can never lead out of its folder.</summary>
        internal static bool ValidId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
            foreach (char c in id)
                if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_')) return false;
            // Windows keeps these names for devices, whatever the extension
            string u = id.ToUpperInvariant();
            if (u == "CON" || u == "PRN" || u == "AUX" || u == "NUL") return false;
            return !(u.Length == 4 && (u.StartsWith("COM", StringComparison.Ordinal) || u.StartsWith("LPT", StringComparison.Ordinal)) && char.IsDigit(u[3]));
        }

        internal static string CleanName(string name)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in name ?? "")
            {
                if (b.Length >= 32) break;
                // No control characters, half letters, or marks that turn the writing direction
                if (char.IsControl(c) || char.IsSurrogate(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) continue;
                b.Append(c);
            }
            string s = b.ToString().Trim();
            return s.Length == 0 ? "Player" : s;
        }

        string FileFor(string folder, string id, string ext)
        {
            if (!ValidId(id)) throw new ArgumentException("Not a valid id.", "id");
            string root = Path.Combine(dir, folder) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(root, id + ext));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Not a valid id.", "id");
            return full;
        }

        // ---- files ----

        /// <summary>With keepOld the previous content stays beside the file instead of being replaced.</summary>
        static void WriteAtomic(string file, byte[] data, bool keepOld)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string tmp = file + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            try
            {
                using (FileStream f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    f.Write(data, 0, data.Length);
                    f.Flush(true);
                }
                if (keepOld && File.Exists(file)) CopyAside(file);
                for (int tries = 0; ; tries++)
                {
                    try
                    {
                        FileSwap.Put(tmp, file);
                        return;
                    }
                    catch (Exception e)
                    {
                        // A virus scanner may hold the file for a moment, on a busy computer for longer.
                        if (tries >= Tries || !(e is IOException || e is UnauthorizedAccessException)) throw;
                        System.Threading.Thread.Sleep(20 * (tries + 1));
                    }
                }
            }
            finally
            {
                for (int tries = 0; File.Exists(tmp); tries++)
                {
                    try { File.Delete(tmp); }
                    catch (Exception e)
                    {
                        if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                        if (tries >= Tries) break;      // a leftover does no harm, and the first error matters more
                        System.Threading.Thread.Sleep(20 * (tries + 1));
                    }
                }
            }
        }

        /// <summary>The file itself stays where it is until the new one takes its place.</summary>
        static void CopyAside(string file)
        {
            string old = file + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".unreadable";
            for (int tries = 0; ; tries++)
            {
                try { File.Copy(file, old, true); return; }
                catch (Exception e)
                {
                    if (tries >= Tries || !(e is IOException || e is UnauthorizedAccessException)) throw;
                    System.Threading.Thread.Sleep(20 * (tries + 1));
                }
            }
        }

        const int Tries = 10;       // about one second in all

        static FileStream Open(string file)
        {
            for (int tries = 0; ; tries++)
            {
                try { return new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
                catch (IOException)
                {
                    if (tries >= Tries || !File.Exists(file)) throw;    // another program may be replacing it right now
                    System.Threading.Thread.Sleep(20 * (tries + 1));
                }
            }
        }

        static byte[] ReadBounded(string file, int max)
        {
            using (FileStream f = Open(file))
            {
                if (f.Length > max) throw new InvalidDataException("the file is too large");
                byte[] b = new byte[(int)f.Length];
                int at = 0;
                while (at < b.Length)
                {
                    int n = f.Read(b, at, b.Length - at);
                    if (n <= 0) throw new InvalidDataException("the file is incomplete");
                    at += n;
                }
                return b;
            }
        }

        static JavaScriptSerializer Json()
        {
            JavaScriptSerializer j = new JavaScriptSerializer();
            j.MaxJsonLength = MaxJson;
            return j;
        }

        /// <summary>Null when the file is missing or unreadable; the second case leaves a warning.</summary>
        T ReadJson<T>(string file) where T : class
        {
            try
            {
                if (!File.Exists(file)) return null;
                string s = new UTF8Encoding(false, true).GetString(ReadBounded(file, MaxJson));
                T v;
                try { v = Json().Deserialize<T>(s); }
                catch (Exception e) { throw new InvalidDataException("the file is damaged", e); }      // it throws nearly anything
                if (v == null) Warn(file, "skipped, the file is empty or damaged");
                return v;
            }
            catch (Exception e)
            {
                if (!Harmless(e)) throw;
                Warn(file, "skipped, " + (e is IOException || e is UnauthorizedAccessException ? "it cannot be opened" : "the file is damaged or incomplete"));
                return null;
            }
        }

        /// <summary>What reading a damaged file can throw. Anything else is a bug and must show.</summary>
        static bool Harmless(Exception e)
        {
            return e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is ArgumentException;
        }

        void WriteJson(string file, object value, bool oldIsFine)
        {
            byte[] s = new UTF8Encoding(false).GetBytes(Json().Serialize(value));
            // Whatever ReadJson can read again
            if (s.Length > MaxJson) throw new InvalidDataException("Too much data for one file.");
            WriteAtomic(file, s, File.Exists(file) && !oldIsFine);
        }

        static bool Finite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }
        static double Within(double v, double lo, double hi, double otherwise) { return v >= lo && v <= hi ? v : otherwise; }

        // ---- profiles ----

        public Profile CreateProfile(string name)
        {
            Profile p = new Profile();
            p.Id = "p" + Guid.NewGuid().ToString("N");
            p.Name = CleanName(name);
            p.CreatedUtc = DateTime.UtcNow;
            SaveProfile(p);
            return p;
        }

        /// <summary>
        /// Merges with what another open copy of the program saved in the meantime: runs and sensitivity points of both
        /// are kept, presets and settings follow whoever changed them. p itself does not get the other copy's runs.
        /// </summary>
        public void SaveProfile(Profile p)
        {
            string file = FileFor("profiles", p.Id, ".json");
            Repair(p);
            Mutex m = Lock();
            try
            {
                Profile disk = File.Exists(file) ? ReadProfile(file) : null;
                Seen old;
                lock (seen) seen.TryGetValue(p.Id, out old);
                ProfileFile f = new ProfileFile();
                f.Version = FileVersion;
                f.Look = 1;
                f.Profile = disk == null ? p : Merge(p, disk, old);
                WriteJson(file, f, disk != null || !File.Exists(file));
                lock (seen) seen[p.Id] = new Seen(p);
            }
            finally { m.ReleaseMutex(); m.Dispose(); }
        }

        /// <summary>One program at a time may read, merge and write.</summary>
        Mutex Lock()
        {
            string name;
            using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create())
                name = BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(dir.TrimEnd('\\').ToUpperInvariant()))).Replace("-", "");
            Mutex m = new Mutex(false, "Local\\AimTrainer" + name);
            bool mine = false;
            try { mine = m.WaitOne(30000); }
            catch (AbandonedMutexException) { mine = true; }        // the other program was ended while saving; files stay whole
            if (mine) return m;
            m.Dispose();
            throw new IOException("Another open copy of the aim trainer is still saving.");
        }

        /// <summary>What the caller had when it last loaded or saved a profile: the difference to now is its own work.</summary>
        sealed class Seen
        {
            public readonly HashSet<string> Runs, Points;
            public readonly Dictionary<string, string> Presets = new Dictionary<string, string>(), Drills = new Dictionary<string, string>();
            public readonly string Name, Aim, Style, Scope, Program;
            public readonly bool Balanced;

            public Seen(Profile p)
            {
                Runs = new HashSet<string>(Keys(p.History, RunKey));
                Points = new HashSet<string>(Keys(p.SensPoints, PointKey));
                foreach (TargetStyle s in p.StylePresets) Presets[s.Name] = Text(s);
                foreach (OwnDrill d in p.OwnDrills) Drills[d.Id] = d.Name;
                Name = p.Name; Aim = AimText(p); Style = Text(p.Style); Scope = Text(p.ScopeSens); Program = ProgramText(p);
                Balanced = p.BalancedTestDone;
            }
        }

        static string Text(object o) { return Json().Serialize(o); }
        static string Num(double v) { return v.ToString("R", System.Globalization.CultureInfo.InvariantCulture); }
        static string AimText(Profile p) { return p.Game + " " + Num(p.Dpi) + " " + Num(p.Sens) + " " + p.SettingsConfirmed; }
        static string ProgramText(Profile p) { return p.ProgramId + " " + Ms(p.ProgramStartedUtc); }
        static long Ms(DateTime t) { return t.Ticks / TimeSpan.TicksPerMillisecond; }       // the file keeps no more
        static string RunKey(RunSummary s) { return s.RunId ?? s.ScenarioId + " " + Ms(s.StartedUtc) + " " + Num(s.Score); }
        static string PointKey(SensPoint s) { return Ms(s.WhenUtc) + " " + Num(s.Cm360) + " " + Num(s.Score); }

        /// <summary>One key per entry; the second of two equal entries gets its own.</summary>
        static List<string> Keys<T>(List<T> l, Func<T, string> key)
        {
            Dictionary<string, int> times = new Dictionary<string, int>();
            List<string> r = new List<string>(l.Count);
            foreach (T v in l)
            {
                string k = key(v);
                int n;
                times.TryGetValue(k, out n);
                times[k] = n + 1;
                r.Add(n == 0 ? k : k + "#" + n);
            }
            return r;
        }

        /// <summary>Mine, plus what is on disk and was not deleted here, in order of time.</summary>
        static List<T> Union<T>(List<T> mine, List<T> disk, HashSet<string> seen, Func<T, string> key, Func<T, DateTime> when)
        {
            HashSet<string> have = new HashSet<string>(Keys(mine, key));
            List<string> names = Keys(disk, key);
            List<T> extra = new List<T>();
            for (int i = 0; i < disk.Count; i++)
                if (!have.Contains(names[i]) && (seen == null || !seen.Contains(names[i]))) extra.Add(disk[i]);
            if (extra.Count == 0) return mine;
            List<T> r = new List<T>(mine.Count + extra.Count);
            int e = 0;
            foreach (T v in mine)
            {
                while (e < extra.Count && when(extra[e]) < when(v)) r.Add(extra[e++]);
                r.Add(v);
            }
            while (e < extra.Count) r.Add(extra[e++]);
            return r;
        }

        static Profile Merge(Profile p, Profile disk, Seen old)
        {
            Profile r = new Profile();
            r.Id = p.Id; r.CreatedUtc = p.CreatedUtc;
            r.History = Union(p.History, disk.History, old == null ? null : old.Runs, RunKey, delegate(RunSummary s) { return s.StartedUtc; });
            r.SensPoints = Union(p.SensPoints, disk.SensPoints, old == null ? null : old.Points, PointKey, delegate(SensPoint s) { return s.WhenUtc; });

            Profile f = old != null && old.Name == p.Name ? disk : p;
            r.Name = f.Name;
            // These belong together: a DPI from one copy with a sensitivity from the other would be a third setting.
            f = old != null && old.Aim == AimText(p) ? disk : p;
            r.Game = f.Game; r.Dpi = f.Dpi; r.Sens = f.Sens; r.SettingsConfirmed = f.SettingsConfirmed;
            r.Style = (old != null && old.Style == Text(p.Style) ? disk : p).Style;
            r.ScopeSens = (old != null && old.Scope == Text(p.ScopeSens) ? disk : p).ScopeSens;
            f = old != null && old.Program == ProgramText(p) ? disk : p;
            r.ProgramId = f.ProgramId; r.ProgramStartedUtc = f.ProgramStartedUtc;
            r.BalancedTestDone = (old != null && old.Balanced == p.BalancedTestDone ? disk : p).BalancedTestDone;

            foreach (TargetStyle s in p.StylePresets)
            {
                string was = null;
                bool unchanged = old != null && old.Presets.TryGetValue(s.Name, out was) && was == Text(s);
                TargetStyle there = unchanged ? disk.StylePresets.Find(delegate(TargetStyle d) { return d.Name == s.Name; }) : s;
                if (there != null) r.StylePresets.Add(there);       // otherwise deleted in the other copy
            }
            foreach (TargetStyle d in disk.StylePresets)
                if (!p.StylePresets.Exists(delegate(TargetStyle s) { return s.Name == d.Name; }) && (old == null || !old.Presets.ContainsKey(d.Name)))
                    r.StylePresets.Add(d);

            foreach (OwnDrill m in p.OwnDrills)
            {
                string was = null;
                bool unchanged = old != null && old.Drills.TryGetValue(m.Id, out was) && was == m.Name;
                OwnDrill there = unchanged ? disk.OwnDrills.Find(delegate(OwnDrill d) { return d.Id == m.Id; }) : m;
                if (there != null) r.OwnDrills.Add(there);          // otherwise deleted in the other copy
            }
            foreach (OwnDrill d in disk.OwnDrills)
                if (!p.OwnDrills.Exists(delegate(OwnDrill m) { return m.Id == d.Id; }) && (old == null || !old.Drills.ContainsKey(d.Id))) r.OwnDrills.Add(d);
            Repair(r);      // the limits
            return r;
        }

        /// <summary>
        /// Load once and keep the result: what is missing from it at the next save counts as deleted.
        /// </summary>
        public List<Profile> LoadProfiles()
        {
            List<Profile> l = ReadProfiles();
            lock (seen)
                foreach (Profile p in l)
                    if (!seen.ContainsKey(p.Id)) seen[p.Id] = new Seen(p);
            return l;
        }

        List<Profile> ReadProfiles()
        {
            List<Profile> l = new List<Profile>();
            // While another copy replaces a file, that file is missing for a moment. So wait for it, but read in any case.
            Mutex m = null;
            try { m = Lock(); }
            catch (IOException) { }
            try
            {
                foreach (string file in Files("profiles"))
                {
                    Profile p = ReadProfile(file);
                    if (p != null) l.Add(p);
                }
            }
            finally { if (m != null) { m.ReleaseMutex(); m.Dispose(); } }
            l.Sort(delegate(Profile a, Profile b)
            {
                int c = a.CreatedUtc.CompareTo(b.CreatedUtc);
                return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
            });
            return l;
        }

        string[] Files(string folder)
        {
            string d = Path.Combine(dir, folder);
            if (!Directory.Exists(d)) return new string[0];
            List<string> l = new List<string>();
            foreach (string f in Directory.GetFiles(d, "*.json"))
                if (string.Equals(Path.GetExtension(f), ".json", StringComparison.OrdinalIgnoreCase)) l.Add(f);
            l.Sort(StringComparer.OrdinalIgnoreCase);
            return l.ToArray();
        }

        Profile ReadProfile(string file)
        {
            ProfileFile f = ReadJson<ProfileFile>(file);
            if (f == null) return null;
            if (f.Version > FileVersion) { Warn(file, "skipped, it was saved by a newer version"); return null; }
            if (f.Version < 1 || f.Profile == null) { Warn(file, "skipped, it is not a profile"); return null; }
            if (!ValidId(f.Profile.Id) || !string.Equals(f.Profile.Id, Path.GetFileNameWithoutExtension(file), StringComparison.OrdinalIgnoreCase))
            {
                Warn(file, "skipped, the file name does not match the profile inside (a copy?)");
                return null;
            }
            Repair(f.Profile);
            if (f.Look < 1) NewLook(f.Profile);
            return f.Profile;
        }

        /// <summary>Brings every value into a range the rest of the program can rely on.</summary>
        static void Repair(Profile p)
        {
            Profile d = new Profile();
            p.Name = CleanName(p.Name);
            if (!Enum.IsDefined(typeof(GameId), p.Game)) p.Game = d.Game;
            p.Dpi = Within(p.Dpi, 50, 100000, d.Dpi);
            p.Sens = Within(p.Sens, 0.0001, 1000, d.Sens);
            if (p.ProgramId != null && !ValidId(p.ProgramId)) p.ProgramId = null;

            p.History = p.History ?? new List<RunSummary>();
            p.History.RemoveAll(delegate(RunSummary s)
            {
                return s == null || !ValidId(s.ScenarioId) || !Finite(s.Duration) || s.Duration < 0 || s.Duration > 3600
                    || !Finite(s.Score) || !Finite(s.SkillScore) || !Finite(s.Cm360) || !Finite(s.EndDifficulty)
                    || !Finite(s.AccuracyPct) || !Finite(s.OvershootPct) || !Finite(s.UndershootPct) || !Finite(s.CleanPct)
                    || !Finite(s.OffAxisPct) || !Finite(s.MedianReactionMs) || !Finite(s.MedianTotalMs)
                    || !Finite(s.MedianPeakSpeed) || !Finite(s.OnTargetPct) || !Finite(s.LagMs) || !Finite(s.ShakeDegS)
                    || !Finite(s.MedianMs) || !Finite(s.BestMs) || !Finite(s.AverageMs) || !Finite(s.SpreadMs)
                    || !Finite(s.PlacementDeg) || !Finite(s.PlacementHeightDeg) || !Finite(s.PlacementUpDeg)
                    || s.Rounds < 0 || s.Won < 0 || s.FalseStarts < 0 || s.WrongShots < 0 || s.Heads < 0 || s.PlacementCount < 0;
            });
            // Flash dodge got other times: scores from before cannot be compared with those of today.
            foreach (RunSummary s in p.History) if (s.ScenarioId == "flash" && s.Rules < Flash.Rules) s.Ranked = false;
            foreach (RunSummary s in p.History)
            {
                if (!ValidId(s.RunId)) s.RunId = null;
                if (s.Day < 0) s.Day = 0;
                if (s.OpticId != null && !ValidId(s.OpticId)) s.OpticId = null;
                s.StartedUtc = Utc(s.StartedUtc);
            }
            if (p.History.Count > MaxHistory) p.History.RemoveRange(0, p.History.Count - MaxHistory);

            p.SensPoints = p.SensPoints ?? new List<SensPoint>();
            p.SensPoints.RemoveAll(delegate(SensPoint s)
            {
                return s == null || !Finite(s.Cm360) || !Finite(s.Score) || !Finite(s.OvershootPct) || !Finite(s.UndershootPct)
                    || !Finite(s.SmallScore) || !Finite(s.WideScore) || !Finite(s.WideMs) || !Finite(s.ShakeDegS);
            });
            foreach (SensPoint s in p.SensPoints)
            {
                s.WhenUtc = Utc(s.WhenUtc);
                if (s.Mode != "sens" && s.Mode != "refine") s.Mode = null;
                if (!Enum.IsDefined(typeof(GameId), s.Game)) s.Game = GameId.Valorant;
                if (s.Sections != null && !SensScore.Sound(s.Sections)) s.Sections = null;
                if (s.Parts == null) { s.Sections = null; continue; }
                foreach (float v in SensScore.List(s.Parts))
                    if (!(v == -1 || (v >= 0 && v <= 100))) { s.Parts = null; break; }
            }
            if (p.SensPoints.Count > MaxPoints) p.SensPoints.RemoveRange(0, p.SensPoints.Count - MaxPoints);

            p.Style = p.Style ?? new TargetStyle();
            Repair(p.Style);
            p.StylePresets = p.StylePresets ?? new List<TargetStyle>();
            p.StylePresets.RemoveAll(delegate(TargetStyle s) { return s == null; });
            if (p.StylePresets.Count > MaxPresets) p.StylePresets.RemoveRange(MaxPresets, p.StylePresets.Count - MaxPresets);
            foreach (TargetStyle s in p.StylePresets) Repair(s);

            HashSet<string> own = new HashSet<string>();
            OwnSpec spec;
            p.OwnDrills = p.OwnDrills ?? new List<OwnDrill>();
            p.OwnDrills.RemoveAll(delegate(OwnDrill o) { return o == null || !OwnDrills.Read(o.Id, out spec) || !own.Add(o.Id); });
            if (p.OwnDrills.Count > OwnDrills.Most) p.OwnDrills.RemoveRange(OwnDrills.Most, p.OwnDrills.Count - OwnDrills.Most);
            foreach (OwnDrill o in p.OwnDrills) o.Name = CleanName(o.Name);

            Dictionary<string, double> scope = new Dictionary<string, double>();
            if (p.ScopeSens != null)
                foreach (KeyValuePair<string, double> k in p.ScopeSens)
                    if (ValidId(k.Key) && Finite(k.Value) && scope.Count < 100) scope[k.Key] = k.Value;
            p.ScopeSens = scope;
            p.CreatedUtc = Utc(p.CreatedUtc);
            p.ProgramStartedUtc = Utc(p.ProgramStartedUtc);
        }

        static DateTime Utc(DateTime t)
        {
            // An unset date read as local time would move by some hours at the very start of the calendar.
            if (t.Year < 1970) return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            return t.Kind == DateTimeKind.Local ? t.ToUniversalTime() : DateTime.SpecifyKind(t, DateTimeKind.Utc);
        }

        /// <summary>
        /// The old default could hardly be told from the crosshair. Done once per file, so whoever picks that colour later keeps it.
        /// </summary>
        static void NewLook(Profile p)
        {
            List<TargetStyle> all = new List<TargetStyle>(p.StylePresets);
            all.Add(p.Style);
            foreach (TargetStyle s in all)
                if (string.Equals(s.HotColor, "#47CBA8", StringComparison.OrdinalIgnoreCase)) s.HotColor = new TargetStyle().HotColor;
        }

        static void Repair(TargetStyle s)
        {
            TargetStyle d = new TargetStyle();
            s.Name = CleanName(s.Name);
            if (!Enum.IsDefined(typeof(TargetShape), s.Shape)) s.Shape = d.Shape;
            s.SizeScale = Within(s.SizeScale, 0.4, 2.5, 1);
            s.SpeedScale = Within(s.SpeedScale, 0.4, 2.5, 1);
            s.Color = Color(s.Color, d.Color);
            s.HotColor = Color(s.HotColor, d.HotColor);
            s.OutlineColor = Color(s.OutlineColor, d.OutlineColor);
        }

        static string Color(string c, string otherwise)
        {
            if (c == null || c.Length != 7 || c[0] != '#') return otherwise;
            for (int i = 1; i < 7; i++) if (!Uri.IsHexDigit(c[i])) return otherwise;
            return c;
        }

        // ---- leaderboard ----

        /// <summary>Keeps a friend's scores. A newer code from the same friend replaces the older one.</summary>
        public void SaveImport(ScoreCard card)
        {
            string file = FileFor("friends", card.ProfileId, ".json");
            FriendFile f = new FriendFile();
            f.Version = FileVersion;
            f.Card = card;
            WriteJson(file, f, !File.Exists(file) || ReadFriend(file) != null);
        }

        ScoreCard ReadFriend(string file)
        {
            FriendFile f = ReadJson<FriendFile>(file);
            if (f == null) return null;
            if (f.Version != FileVersion || f.Card == null || f.Card.Rows == null || !ValidId(f.Card.ProfileId))
            {
                Warn(file, "skipped, it does not hold a friend's scores");
                return null;
            }
            f.Card.Name = CleanName(f.Card.Name);
            f.Card.Rows.RemoveAll(delegate(ImportedScore r)
            {
                return r == null || !ScoreCode.Possible(r.ScenarioId, r.Score) || !(r.AccuracyPct >= 0) || r.AccuracyPct > 100;
            });
            return f.Card;
        }

        /// <summary>
        /// The best ranked run of each profile, highest first, plus friends from score codes. Ranked runs all have the
        /// drill's default length and settings, so lengths are never mixed; the 30 s runs of the balanced test do not count.
        /// </summary>
        public IList<LeaderboardRow> Leaderboard(string scenarioId)
        {
            List<LeaderboardRow> l = new List<LeaderboardRow>();
            HashSet<string> own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Profile p in ReadProfiles())
            {
                own.Add(p.Id);
                RunSummary b = ScoreCode.Best(p, scenarioId);
                if (b != null) l.Add(Row(p.Id, p.Name, b.Score, b.AccuracyPct, b.StartedUtc, false));
            }
            foreach (string file in Files("friends"))
            {
                ScoreCard c = ReadFriend(file);
                if (c == null || !own.Add(c.ProfileId)) continue;       // your own code brings nothing new
                foreach (ImportedScore r in c.Rows)
                    if (r.ScenarioId == scenarioId) { l.Add(Row(c.ProfileId, c.Name, r.Score, r.AccuracyPct, Utc(r.WhenUtc), true)); break; }
            }
            l.Sort(delegate(LeaderboardRow a, LeaderboardRow b)
            {
                int c = b.Score.CompareTo(a.Score);
                if (c == 0) c = a.WhenUtc.CompareTo(b.WhenUtc);
                return c != 0 ? c : string.CompareOrdinal(a.ProfileId, b.ProfileId);
            });
            return l;
        }

        static LeaderboardRow Row(string id, string name, double score, float acc, DateTime when, bool imported)
        {
            LeaderboardRow r = new LeaderboardRow();
            r.ProfileId = id; r.Name = name; r.Score = score; r.AccuracyPct = acc; r.WhenUtc = when; r.Imported = imported;
            return r;
        }

        // ---- settings ----

        string SettingsPath { get { return Path.Combine(dir, "settings.json"); } }

        AppSettings ReadSettings()
        {
            SettingsFile f = ReadJson<SettingsFile>(SettingsPath);
            if (f == null) return null;
            if (f.Version != FileVersion || f.Settings == null) { Warn(SettingsPath, "skipped, these are not settings we know"); return null; }
            return f.Settings;
        }

        public AppSettings LoadSettings()
        {
            AppSettings s = ReadSettings() ?? new AppSettings();
            Repair(s);
            return s;
        }

        static void Repair(AppSettings s)
        {
            AppSettings d = new AppSettings();
            if (s.LastProfileId != null && !ValidId(s.LastProfileId)) s.LastProfileId = null;
            if (string.IsNullOrEmpty(s.DataDirOverride)) s.DataDirOverride = null;
            s.FrameCap = s.FrameCap <= 0 ? 0 : Math.Max(30, Math.Min(2000, s.FrameCap));
            s.Volume = Within(s.Volume, 0, 1, d.Volume);
            s.HitVolume = Within(s.HitVolume, 0, 1, d.HitVolume);
            s.MissVolume = Within(s.MissVolume, 0, 1, d.MissVolume);
            s.FlashVolume = Within(s.FlashVolume, 0, 1, d.FlashVolume);
            s.RingVolume = Within(s.RingVolume, 0, 1, d.RingVolume);
            s.EffectsVolume = Within(s.EffectsVolume, 0, 1, d.EffectsVolume);
            s.StepVolume = Within(s.StepVolume, 0, 1, d.StepVolume);
            s.CrosshairColor = Color(s.CrosshairColor, d.CrosshairColor);
            if (s.LibraryLayout < 0 || s.LibraryLayout > 2) s.LibraryLayout = 0;
            if (s.ReplaySpeed < 0 || s.ReplaySpeed > 3) s.ReplaySpeed = 0;
            if (s.Bookmarks == null) s.Bookmarks = d.Bookmarks;
            else
            {
                HashSet<string> ids = new HashSet<string>();
                s.Bookmarks.RemoveAll(delegate(string id) { return !ValidId(id) || !ids.Add(id); });
            }
            if (s.MoveKeys != null && s.MoveKeys.Length == 4)
            {
                // Add a free modifier without changing any of the player's four existing keys.
                foreach (int key in new int[] { 0x2A, 0x36, 0x39, 0x1D, 0x11D })
                    if (Array.IndexOf(s.MoveKeys, key) < 0) { Array.Resize(ref s.MoveKeys, 5); s.MoveKeys[4] = key; break; }
            }
            bool good = s.MoveKeys != null && s.MoveKeys.Length == 5;
            for (int i = 0; good && i < 5; i++) good = s.MoveKeys[i] > 1 && s.MoveKeys[i] < 0x200 && Array.IndexOf(s.MoveKeys, s.MoveKeys[i]) == i;
            if (!good) s.MoveKeys = d.MoveKeys;
            s.RepairAppearance();
        }

        public void SaveSettings(AppSettings s)
        {
            Repair(s);
            SettingsFile f = new SettingsFile();
            f.Version = FileVersion;
            f.Settings = s;
            WriteJson(SettingsPath, f, !File.Exists(SettingsPath) || ReadSettings() != null);
        }

        // ---- runs ----

        /// <summary>Gives the run an id if it has none.</summary>
        public void SaveRun(RunRecord r)
        {
            if (string.IsNullOrEmpty(r.Id)) r.Id = "r" + Guid.NewGuid().ToString("N");
            string file = FileFor("runs", r.Id, ".run");
            WriteAtomic(file, RunFile.Pack(r), File.Exists(file) && LoadRun(r.Id) == null);
        }

        /// <summary>Null when there is no such run or its file is damaged (then with a warning).</summary>
        public RunRecord LoadRun(string runId)
        {
            if (!ValidId(runId)) return null;
            string file = FileFor("runs", runId, ".run");
            if (!File.Exists(file)) return null;
            try
            {
                RunRecord r = RunFile.Unpack(ReadBounded(file, RunFile.MaxFile));
                if (!string.Equals(r.Id, runId, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("another run inside");
                return r;
            }
            catch (Exception e)
            {
                if (!Harmless(e)) throw;
                Warn(file, "skipped, " + e.Message);
                return null;
            }
        }
    }

    /// <summary>"AIMR", version, checksum of the rest, then gzip. Times are whole 0.1 microseconds, angles keep every bit.</summary>
    internal static class RunFile
    {
        public const int MaxFile = 64 * 1024 * 1024;
        const int Version = 7;      // 2 added walls and VisibleT, 3 rounds and signals, 4 bodies and hits on the head, 5 shooting back and flashes, 6 rules, 7 movement keys
        const int MaxFlashes = 10000, MaxFlashPoints = 1000, MaxWalls = 64, MaxRounds = 10000;
        const int MaxSamples = 4000000, MaxEvents = 200000, MaxTargets = 100000, MaxPoints = 4000000;

        public static byte[] Pack(RunRecord r)
        {
            MemoryStream body = new MemoryStream();
            using (GZipStream z = new GZipStream(body, CompressionLevel.Fastest, true))
            using (BinaryWriter w = new BinaryWriter(new BufferedStream(z, 65536), Encoding.UTF8))
            {
                Text(w, r.Id); Text(w, r.ProfileId); Text(w, r.ScenarioId); Text(w, r.Mode); Text(w, r.OpticId);
                w.Write(r.StartedUtc.Ticks);
                w.Write(r.Duration); w.Write(r.Seed); w.Write((int)r.Game);
                Real(w, r.Dpi); Real(w, r.Sens); Real(w, r.Cm360); Real(w, r.MonitorHz); Real(w, r.PollingHz);
                Real(w, r.ScopeSensRatio); Real(w, r.SizeScale); Real(w, r.SpeedScale); w.Write(r.Adaptive); Real(w, r.EndDifficulty);
                w.Write(r.Rounds); w.Write(r.HoldFire); w.Write(r.Rules);

                w.Write(r.Occluders.Count);
                foreach (Occluder o in r.Occluders) { w.Write(o.YawLeft); w.Write(o.YawRight); w.Write(o.PitchBottom); w.Write(o.PitchTop); }
                w.Write(r.Flashes.Count);
                foreach (FlashTrack f in r.Flashes)
                {
                    w.Write(f.TargetId); w.Write((byte)f.Kind); w.Write(f.SpawnT); w.Write(f.PopT); w.Write(f.AngleDeg); w.Write(f.BlindS);
                    w.Write(f.Points.Count);
                    foreach (TargetPoint p in f.Points) { w.Write(p.T); w.Write(p.Yaw); w.Write(p.Pitch); }
                }
                w.Write(r.Keys.Count);
                foreach (KeyPress k in r.Keys) { w.Write(k.T); w.Write((byte)k.Keys); }
                w.Write(r.Scope.Count);
                foreach (ScopeEvent e in r.Scope) { w.Write(e.T); w.Write(e.On); }
                w.Write(r.Clicks.Count);
                foreach (ClickEvent c in r.Clicks) { w.Write(c.T); w.Write(c.Yaw); w.Write(c.Pitch); w.Write(c.Hit); w.Write(c.TargetId); w.Write(c.Head); w.Write(c.Late); }

                // Differences, one column after the other: that is what makes it small.
                w.Write(r.Samples.Count);
                long t = 0;
                foreach (AimSample s in r.Samples) { long v = Tick(s.T); Num(w, v - t); t = v; }
                int b = 0;
                foreach (AimSample s in r.Samples) { int v = Bits(s.Yaw); Num(w, (long)v - b); b = v; }
                b = 0;
                foreach (AimSample s in r.Samples) { int v = Bits(s.Pitch); Num(w, (long)v - b); b = v; }

                w.Write(r.Targets.Count);
                foreach (TargetTrack g in r.Targets)
                {
                    w.Write(g.Id); w.Write(g.SpawnT); w.Write(g.VisibleT); w.Write(g.EndT); w.Write(g.Killed); w.Write(g.RadiusDeg); w.Write((byte)g.Shape);
                    w.Write(g.GoT); w.Write((byte)g.Kind); w.Write(g.Body); w.Write(g.ShotT);
                    w.Write(g.Points.Count);
                    long pt = 0;
                    int py = 0, pp = 0;
                    foreach (TargetPoint p in g.Points)
                    {
                        long v = Tick(p.T); Num(w, v - pt); pt = v;
                        int y = Bits(p.Yaw); Num(w, (long)y - py); py = y;
                        int q = Bits(p.Pitch); Num(w, (long)q - pp); pp = q;
                    }
                }
            }
            byte[] data = body.ToArray();
            MemoryStream all = new MemoryStream(data.Length + 12);
            BinaryWriter h = new BinaryWriter(all);
            h.Write(new byte[] { (byte)'A', (byte)'I', (byte)'M', (byte)'R' });
            h.Write(Version);
            h.Write(Sum(data, 0));
            h.Write(data);
            h.Flush();
            return all.ToArray();
        }

        public static RunRecord Unpack(byte[] file)
        {
            if (file.Length < 12 || file[0] != 'A' || file[1] != 'I' || file[2] != 'M' || file[3] != 'R')
                throw new InvalidDataException("this is not a saved run");
            int version = BitConverter.ToInt32(file, 4);
            if (version < 1 || version > Version) throw new InvalidDataException("saved by another version");
            if (BitConverter.ToUInt32(file, 8) != Sum(file, 12)) throw new InvalidDataException("the file is damaged or incomplete");
            RunRecord r = new RunRecord();
            using (GZipStream z = new GZipStream(new MemoryStream(file, 12, file.Length - 12), CompressionMode.Decompress))
            using (BinaryReader d = new BinaryReader(new BufferedStream(z, 65536), Encoding.UTF8))
            {
                r.Id = Text(d); r.ProfileId = Text(d); r.ScenarioId = Text(d); r.Mode = Text(d); r.OpticId = Text(d);
                long ticks = d.ReadInt64();
                Check(ticks >= 0 && ticks <= DateTime.MaxValue.Ticks);
                r.StartedUtc = new DateTime(ticks, DateTimeKind.Utc);
                r.Duration = d.ReadDouble();
                Check(r.Duration >= 0 && r.Duration <= 3600);
                r.Seed = d.ReadInt32();
                r.Game = (GameId)d.ReadInt32();
                Check(Enum.IsDefined(typeof(GameId), r.Game));
                r.Dpi = Real(d); r.Sens = Real(d); r.Cm360 = Real(d); r.MonitorHz = Real(d); r.PollingHz = Real(d);
                r.ScopeSensRatio = Real(d); r.SizeScale = Real(d); r.SpeedScale = Real(d); r.Adaptive = d.ReadBoolean(); r.EndDifficulty = Real(d);
                Check(r.SizeScale > 0 && r.SpeedScale > 0 && r.EndDifficulty > 0);

                r.Rounds = version >= 3 ? Count(d, MaxRounds) : 0;
                r.HoldFire = version >= 5 && d.ReadBoolean();
                r.Rules = version >= 6 ? Count(d, 1000) : 0;
                int n = version >= 2 ? Count(d, MaxWalls) : 0;
                for (int i = 0; i < n; i++)
                {
                    Occluder o = new Occluder();
                    o.YawLeft = Angle(d.ReadSingle()); o.YawRight = Angle(d.ReadSingle());
                    o.PitchBottom = Angle(d.ReadSingle()); o.PitchTop = Angle(d.ReadSingle());
                    Check(o.YawRight > o.YawLeft && o.YawRight - o.YawLeft <= 360 && o.PitchTop > o.PitchBottom);
                    // Version 7 already stores per-drill rules. Old Smoke recordings keep the rectangular wall.
                    o.Spherical = (r.ScenarioId == "smoke" || r.ScenarioId == "smoke_tap") && r.Rules >= SmokeCover.Rules;
                    r.Occluders.Add(o);
                }
                double last = 0;
                n = version >= 5 ? Count(d, MaxFlashes) : 0;
                for (int i = 0; i < n; i++)
                {
                    FlashTrack f = new FlashTrack();
                    f.TargetId = d.ReadInt32(); f.Kind = (FlashKind)d.ReadByte(); f.SpawnT = d.ReadDouble(); f.PopT = d.ReadDouble();
                    f.AngleDeg = Angle(d.ReadSingle()); f.BlindS = Angle(d.ReadSingle());
                    Check(Enum.IsDefined(typeof(FlashKind), f.Kind) && f.SpawnT >= 0 && f.SpawnT <= 3700 && (f.PopT == 0 || f.PopT >= f.SpawnT) && f.PopT <= 3700 && f.BlindS >= 0);
                    int m = Count(d, MaxFlashPoints);
                    last = 0;
                    for (int k = 0; k < m; k++) { double at = Later(d.ReadDouble(), ref last); float yaw = Angle(d.ReadSingle()); f.Points.Add(new TargetPoint(at, yaw, Angle(d.ReadSingle()))); }
                    r.Flashes.Add(f);
                }
                last = 0;
                n = version >= 7 ? Count(d, MaxEvents) : 0;
                for (int i = 0; i < n; i++)
                {
                    KeyPress k = new KeyPress();
                    k.T = Later(d.ReadDouble(), ref last); k.Keys = d.ReadByte();
                    Check(k.Keys <= MoveKeys.All);
                    r.Keys.Add(k);
                }
                last = 0;
                n = Count(d, MaxEvents);
                for (int i = 0; i < n; i++)
                {
                    ScopeEvent e = new ScopeEvent();
                    e.T = Later(d.ReadDouble(), ref last); e.On = d.ReadBoolean();
                    r.Scope.Add(e);
                }
                n = Count(d, MaxEvents);
                last = 0;
                for (int i = 0; i < n; i++)
                {
                    ClickEvent c = new ClickEvent();
                    c.T = Later(d.ReadDouble(), ref last);
                    c.Yaw = Angle(d.ReadSingle()); c.Pitch = Angle(d.ReadSingle()); c.Hit = d.ReadBoolean(); c.TargetId = d.ReadInt32();
                    if (version >= 4) c.Head = d.ReadBoolean();
                    if (version >= 5) c.Late = d.ReadBoolean();
                    r.Clicks.Add(c);
                }

                // The lists grow while reading: a false count alone cannot take up memory.
                n = Count(d, MaxSamples);
                long t = 0;
                last = 0;
                for (int i = 0; i < n; i++) { t += Num(d); r.Samples.Add(new AimSample(Later(t / 1e7, ref last), 0, 0)); }
                int b = 0;
                for (int i = 0; i < n; i++) { b = unchecked((int)(b + Num(d))); AimSample s = r.Samples[i]; s.Yaw = Angle(Single(b)); r.Samples[i] = s; }
                b = 0;
                for (int i = 0; i < n; i++) { b = unchecked((int)(b + Num(d))); AimSample s = r.Samples[i]; s.Pitch = Angle(Single(b)); r.Samples[i] = s; }

                n = Count(d, MaxTargets);
                int points = 0;
                for (int i = 0; i < n; i++)
                {
                    TargetTrack g = new TargetTrack();
                    g.Points = new List<TargetPoint>(1);
                    g.Id = d.ReadInt32(); g.SpawnT = d.ReadDouble(); g.VisibleT = version >= 2 ? d.ReadDouble() : g.SpawnT; g.EndT = d.ReadDouble(); g.Killed = d.ReadBoolean();
                    g.RadiusDeg = d.ReadSingle(); g.Shape = (TargetShape)d.ReadByte();
                    g.GoT = version >= 3 ? d.ReadDouble() : g.SpawnT;
                    if (version >= 3) g.Kind = (TargetState)d.ReadByte();
                    if (version >= 4) g.Body = d.ReadBoolean();
                    if (version >= 5) g.ShotT = d.ReadDouble();
                    Check(g.ShotT == 0 || (g.ShotT >= g.SpawnT && g.ShotT <= g.EndT));
                    Check(g.GoT >= 0 && g.GoT <= 3700 && Enum.IsDefined(typeof(TargetState), g.Kind));
                    Check(g.SpawnT >= 0 && g.SpawnT <= 3600 && g.EndT >= g.SpawnT && g.EndT <= 3601);
                    Check(g.VisibleT >= 0 && g.VisibleT <= 3601);
                    Check(g.RadiusDeg > 0 && g.RadiusDeg <= 45 && Enum.IsDefined(typeof(TargetShape), g.Shape));
                    int m = Count(d, MaxPoints);
                    points += m;
                    Check(points <= MaxPoints);
                    long pt = 0;
                    int py = 0, pp = 0;
                    last = 0;
                    for (int k = 0; k < m; k++)
                    {
                        pt += Num(d); py = unchecked((int)(py + Num(d))); pp = unchecked((int)(pp + Num(d)));
                        g.Points.Add(new TargetPoint(Later(pt / 1e7, ref last), Angle(Single(py)), Angle(Single(pp))));
                    }
                    r.Targets.Add(g);
                }
                Check(d.BaseStream.ReadByte() < 0);
            }
            return r;
        }

        static void Check(bool ok) { if (!ok) throw new InvalidDataException("the file holds impossible values"); }
        static void Real(BinaryWriter w, double v) { w.Write(double.IsNaN(v) || double.IsInfinity(v) ? 0 : v); }
        static double Real(BinaryReader d) { double v = d.ReadDouble(); Check(!double.IsNaN(v) && !double.IsInfinity(v)); return v; }
        static float Angle(float v) { Check(v > -1e7f && v < 1e7f); return v; }
        static double Later(double t, ref double last) { Check(t >= last && t <= 3601); last = t; return t; }
        static int Count(BinaryReader d, int max) { int n = d.ReadInt32(); Check(n >= 0 && n <= max); return n; }
        static long Tick(double t) { return (long)Math.Round(t * 1e7); }
        static int Bits(float v) { return BitConverter.ToInt32(BitConverter.GetBytes(v), 0); }
        static float Single(int v) { return BitConverter.ToSingle(BitConverter.GetBytes(v), 0); }

        static void Text(BinaryWriter w, string s)
        {
            w.Write(s != null);
            if (s == null) return;
            if (s.Length > 64) throw new ArgumentException("A text in the run is too long.");
            w.Write((byte)s.Length);
            foreach (char c in s) w.Write((ushort)c);
        }

        static string Text(BinaryReader d)
        {
            if (!d.ReadBoolean()) return null;
            int n = d.ReadByte();
            Check(n <= 64);
            char[] c = new char[n];
            for (int i = 0; i < n; i++) c[i] = (char)d.ReadUInt16();
            return new string(c);
        }

        /// <summary>Small numbers take one byte, whatever their sign.</summary>
        static void Num(BinaryWriter w, long v)
        {
            ulong u = unchecked((ulong)((v << 1) ^ (v >> 63)));
            while (u >= 0x80) { w.Write((byte)(u | 0x80)); u >>= 7; }
            w.Write((byte)u);
        }

        static long Num(BinaryReader d)
        {
            ulong u = 0;
            for (int shift = 0; shift < 64; shift += 7)
            {
                byte b = d.ReadByte();
                u |= (ulong)(b & 0x7F) << shift;
                if (b < 0x80) return unchecked((long)(u >> 1) ^ -(long)(u & 1));
            }
            throw new InvalidDataException("the file is damaged");
        }

        /// <summary>Adler-32, quick enough for the largest file.</summary>
        static uint Sum(byte[] d, int from)
        {
            uint a = 1, b = 0;
            for (int i = from; i < d.Length; )
            {
                int stop = Math.Min(d.Length, i + 3800);
                for (; i < stop; i++) { a += d[i]; b += a; }
                a %= 65521; b %= 65521;
            }
            return (b << 16) | a;
        }
    }
}
