// Online scores as the screens see them. Every player on this PC decides alone and has an own connection, so turning it on
// for one never sends anything about another.
using System;
using System.Collections.Generic;
using System.IO;
using AimTrainer.Core;
using AimTrainer.Online;

namespace AimTrainer.App
{
    public sealed partial class App
    {
        string onlineAddress;
        OnlineBoard board;
        string boardProfile;
        /// <summary>For pictures: this is shown and nothing is ever connected.</summary>
        public BoardState DemoBoard;
        public string DemoProblem;
        public CourseState DemoCourse;

        /// <summary>address null = there is no online leaderboard and nothing about it is shown.</summary>
        public void SetOnline(string address)
        {
            onlineAddress = address;
            ConnectOnline();
        }

        void ConnectOnline()
        {
            if (board != null && P != null && onlineAddress != null && boardProfile == P.Id) return;
            CloseOnline();
            if (onlineAddress == null || P == null) return;
            board = new OnlineBoard(onlineAddress, Path.Combine(Data.DataDir, "online", P.Id));
            boardProfile = P.Id;
            board.SetPlayer(P);
            board.Enabled = OnlineOn;
        }

        void CloseOnline()
        {
            if (board != null) board.Dispose();
            board = null;
            boardProfile = null;
        }

        public bool OnlineThere { get { return DemoBoard != null || (board != null && board.Configured); } }

        public bool OnlineOn { get { return P != null && Settings.OnlineProfiles != null && Settings.OnlineProfiles.Contains(P.Id); } }
        /// <summary>This player has already answered the question.</summary>
        public bool OnlineAsked { get { return P != null && Settings.OnlineAsked != null && Settings.OnlineAsked.Contains(P.Id); } }

        public void AnswerOnline(bool on)
        {
            Settings.OnlineProfiles = With(Settings.OnlineProfiles, P.Id, on);
            Settings.OnlineAsked = With(Settings.OnlineAsked, P.Id, true);
            SaveSettings();
            if (board == null) return;
            board.Enabled = on;
            if (on) board.Rename(P);    // the name may have changed while it was off
        }

        static List<string> With(List<string> old, string id, bool inside)
        {
            List<string> l = old == null ? new List<string>() : new List<string>(old);
            l.Remove(id);
            if (inside) l.Add(id);
            return l;
        }

        public BoardState OnlineRows(string scenarioId) { return DemoBoard ?? board.Get(scenarioId); }
        public void RefreshOnline(string scenarioId) { if (board != null) board.Refresh(scenarioId); }
        public void CopyBoardLink(string id)
        {
            string url = board == null ? null : board.WebUrl(id);
            if (string.IsNullOrEmpty(url)) return;
            Tell(Headless || Win.SetClipboardText(url) ? "Public leaderboard link copied." : "Another program is using the clipboard. Try again.");
        }
        /// <summary>The run behind a row, to race against it. See OnlineBoard.GetCourse.</summary>
        public CourseState CourseOf(string boardId, string profileId) { return DemoCourse ?? (board == null ? new CourseState() : board.GetCourse(boardId, profileId)); }
        public void RefreshCourse(string boardId, string profileId) { if (board != null) board.RefreshCourse(boardId, profileId); }
        public string OnlineProblem { get { return DemoProblem ?? (board == null ? null : board.LastError); } }
        public bool OnlineDeletePending { get { return board != null && board.DeletePending; } }

        /// <summary>Deletes everything on the server and turns online scores off, so nothing new appears by itself.</summary>
        public void DeleteOnline()
        {
            if (board != null) board.DeleteMine(P);
            AnswerOnline(false);
        }

        void NameChanged() { if (board != null && OnlineOn) board.Rename(P); }

        /// <summary>After saving. Only takes a short lock; the board sends in its own thread and only ranked runs.</summary>
        void SendOnline(Profile owner, PlayedRun run)
        {
            if (board == null || !run.Summary.Ranked || owner != P || !OnlineOn) return;
            board.Submit(P, run.Summary, run.Course);
            if (run.Summary.Day > 0) board.SubmitDaily(P, run.Summary, run.Record.Seed, run.Course);
        }

        /// <summary>From the settings page: saves the new name and passes it on.</summary>
        public void SaveNewName() { SaveProfile(); NameChanged(); }
    }
}
