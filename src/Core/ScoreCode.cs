// Friends swap their best scores as a line of text. The checksum catches typing and copying mistakes; it cannot stop
// somebody who wants to cheat, because everything needed to make a code is in this program.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AimTrainer.Core
{
    public class ImportedScore
    {
        public string ScenarioId;
        public double Score;
        public float AccuracyPct;
        public DateTime WhenUtc;
    }

    /// <summary>What a score code holds. Hand it to Store.SaveImport.</summary>
    public class ScoreCard
    {
        public string ProfileId;
        public string Name;
        public List<ImportedScore> Rows = new List<ImportedScore>();
    }

    public static class ScoreCode
    {
        const string Prefix = "AIM1-";
        const byte Version = 1;
        const int MaxChars = 8192, MaxRows = 100, MaxId = 64, MaxName = 32;
        const double MaxScore = 1000000;        // for drills this version does not know
        static readonly DateTime Epoch = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        internal static bool Possible(string scenarioId, double score)
        {
            ScenarioInfo i = Scenarios.Get(scenarioId);
            return score >= 0 && score <= (i != null && i.MaxScore > 0 ? i.MaxScore : MaxScore);
        }

        /// <summary>Best ranked run of a drill, or null.</summary>
        internal static RunSummary Best(Profile p, string scenarioId)
        {
            ScenarioInfo i = Scenarios.Get(scenarioId);
            RunSummary best = null;
            if (i == null || i.IsWarmup || p == null || p.History == null) return null;
            foreach (RunSummary s in p.History)
            {
                if (s == null || !s.Ranked || s.ScenarioId != scenarioId || !Scenarios.FullLength(i, s.Duration, s.Rounds)) continue;
                if (!Possible(scenarioId, s.Score)) continue;
                if (best == null || s.Score > best.Score || (s.Score == best.Score && s.StartedUtc < best.StartedUtc)) best = s;
            }
            return best;
        }

        /// <summary>The best ranked score of every drill, as one line without spaces.</summary>
        public static string Export(Profile p)
        {
            MemoryStream m = new MemoryStream();
            m.WriteByte(Version);
            PutText(m, Store.ValidId(p.Id) ? p.Id : "unknown");
            PutText(m, Store.CleanName(p.Name));
            List<RunSummary> rows = new List<RunSummary>();
            foreach (ScenarioInfo i in Scenarios.All)
            {
                RunSummary b = Best(p, i.Id);
                if (b != null) rows.Add(b);
            }
            m.WriteByte((byte)rows.Count);
            foreach (RunSummary r in rows)
            {
                PutText(m, r.ScenarioId);
                PutInt(m, (uint)Math.Round(r.Score * 10));
                m.WriteByte((byte)Math.Round(Math.Max(0, Math.Min(100, (double)r.AccuracyPct)) * 2));
                PutInt(m, (uint)Math.Max(0, Math.Min(uint.MaxValue, (r.StartedUtc - Epoch).TotalSeconds)));
            }
            PutInt(m, Crc(m.ToArray(), (int)m.Length));
            return Prefix + Text(m.ToArray());
        }

        /// <summary>Bytes as letters, digits, - and _.</summary>
        internal static string Text(byte[] d) { return Convert.ToBase64String(d).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }

        /// <summary>The way back, null for anything else than what Text writes.</summary>
        internal static byte[] Bytes(string s)
        {
            foreach (char c in s)
                if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_')) return null;
            byte[] d;
            try { d = Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/') + new string('=', (4 - s.Length % 4) % 4)); }
            catch (FormatException) { return null; }
            // The last letter can hold unused bits; only the exact original text is accepted.
            return Text(d) == s ? d : null;
        }

        /// <summary>The bytes of a code, its checksum (the last four) checked. Null for anything damaged; never throws.</summary>
        internal static byte[] Open(string text, string prefix, int maxChars)
        {
            if (text == null || text.Length > maxChars) return null;
            StringBuilder b = new StringBuilder();
            foreach (char c in text) if (!char.IsWhiteSpace(c)) b.Append(c);
            string s = b.ToString();
            if (!s.StartsWith(prefix, StringComparison.Ordinal)) return null;
            byte[] d = Bytes(s.Substring(prefix.Length));
            if (d == null || d.Length < 9) return null;
            int at = d.Length - 4, end = at;
            uint sum;
            return GetInt(d, ref at, d.Length, out sum) && sum == Crc(d, end) ? d : null;
        }

        /// <summary>Spaces and line breaks from chat programs are fine. False for anything damaged; never throws.</summary>
        public static bool TryImport(string text, out ScoreCard card)
        {
            card = null;
            byte[] d = Open(text, Prefix, MaxChars);
            if (d == null) return false;
            int at = 0, end = d.Length - 4;
            ScoreCard r = new ScoreCard();
            if (d[at++] != Version) return false;
            string id, name;
            if (!GetText(d, ref at, end, MaxId, out id) || !Store.ValidId(id)) return false;
            if (!GetText(d, ref at, end, MaxName * 4, out name) || name != Store.CleanName(name)) return false;
            r.ProfileId = id;
            r.Name = name;
            if (at >= end) return false;
            int rows = d[at++];
            if (rows > MaxRows) return false;
            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < rows; i++)
            {
                string sc;
                uint score, when;
                if (!GetText(d, ref at, end, MaxId, out sc) || !Store.ValidId(sc) || !seen.Add(sc)) return false;
                if (!GetInt(d, ref at, end, out score) || !Possible(sc, score / 10.0) || at >= end) return false;
                int acc = d[at++];
                if (acc > 200 || !GetInt(d, ref at, end, out when)) return false;
                ScenarioInfo info = Scenarios.Get(sc);
                if (info == null || info.IsWarmup || Drills.IsTest(sc)) continue;      // from a newer version
                ImportedScore row = new ImportedScore();
                row.ScenarioId = sc; row.Score = score / 10.0; row.AccuracyPct = acc / 2f; row.WhenUtc = Epoch.AddSeconds(when);
                r.Rows.Add(row);
            }
            if (at != end) return false;
            card = r;
            return true;
        }

        internal static void PutText(Stream m, string s)
        {
            byte[] b = Encoding.UTF8.GetBytes(s);
            m.WriteByte((byte)b.Length);        // ids up to 64, names up to 32 letters of at most 4 bytes
            m.Write(b, 0, b.Length);
        }

        internal static void PutInt(Stream m, uint v) { for (int i = 0; i < 4; i++) m.WriteByte((byte)(v >> (8 * i))); }

        internal static bool GetText(byte[] d, ref int at, int end, int max, out string s)
        {
            s = null;
            if (at >= end) return false;
            int n = d[at++];
            if (n > max || n > end - at) return false;
            try { s = new UTF8Encoding(false, true).GetString(d, at, n); }
            catch (ArgumentException) { return false; }
            at += n;
            return true;
        }

        static bool GetInt(byte[] d, ref int at, int end, out uint v)
        {
            v = 0;
            if (end - at < 4) return false;
            for (int i = 0; i < 4; i++) v |= (uint)d[at++] << (8 * i);
            return true;
        }

        internal static uint Crc(byte[] d, int n)
        {
            uint c = 0xFFFFFFFF;
            for (int i = 0; i < n; i++)
            {
                c ^= d[i];
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? (c >> 1) ^ 0xEDB88320 : c >> 1;
            }
            return ~c;
        }
    }
}
