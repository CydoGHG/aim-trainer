// Entry point: normal start, --shots <folder> and --selftest.
using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using AimTrainer.Core;
using AimTrainer.Platform;

namespace AimTrainer.App
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            string shots = null, server = null;
            bool test = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--shots" && i + 1 < args.Length) shots = args[++i];
                else if (args[i] == "--selftest") { test = true; if (i + 1 < args.Length) server = args[++i]; }     // the address of a test server, see toolbox/server_test.py --app
                else { Console.Error.WriteLine("Usage: AimTrainer.exe [--shots <folder> | --selftest]"); return 2; }
            }
            if (shots != null || test)
            {
                try { return test ? SelfTest.Run(server) : Shots.Run(Path.GetFullPath(shots)); }
                catch (Exception e) { Console.Error.WriteLine(e.ToString()); return 1; }
            }
            return Start();
        }

        /// <summary>From the VERSION file, put in by toolbox/build.py.</summary>
        public static readonly string Version = typeof(Program).Assembly.GetName().Version.ToString(3);

        /// <summary>A copy with portable.txt beside it keeps its data beside it; an installed one in the user's folder.</summary>
        public static string DataDir(string exeDir, string localAppData)
        {
            return File.Exists(Path.Combine(exeDir, "portable.txt")) ? Path.Combine(exeDir, "data") : Path.Combine(localAppData, "AimTrainerData");
        }

        static int Start()
        {
            string dir = DataDir(AppDomain.CurrentDomain.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            App a = null;
            try
            {
                Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
                Directory.CreateDirectory(dir);
                AppWindow w = new AppWindow("Aim Trainer", false, true);
                a = new App(w, false);
                a.OpenData(dir);
                a.SetOnline(AimTrainer.Online.OnlineBoard.ReadAddress(AppDomain.CurrentDomain.BaseDirectory));
                a.Mouse = new RawMouse();
                a.Mouse.Start();
                a.Input = new RealInput(a.Mouse);
                a.Snd = new Sound();
                a.Start();
                a.Loop();
                a.Dispose();
                return 0;
            }
            catch (Exception e)
            {
                WriteLog(dir, e);
                // Give the mouse back first, or the message could not be clicked.
                try { if (a != null) { a.Win.CaptureMouse(false); a.Win.Fullscreen = false; } } catch (Exception) { }
                MessageBox.Show("The aim trainer had to stop.\n\n" + e.Message + "\n\nDetails are in " + Path.Combine(dir, "error.log"),
                    "Aim Trainer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        public static void Log(App a, Exception e) { if (a.Data != null) WriteLog(a.Data.DataDir, e); }

        static void WriteLog(string dir, Exception e)
        {
            try
            {
                string file = Path.Combine(dir, "error.log");
                if (File.Exists(file) && new FileInfo(file).Length > 1000000) File.Delete(file);
                File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Num.Inv) + "\r\n" + e + "\r\n\r\n");
            }
            catch (IOException) { }                 // nothing left to tell anyone with
            catch (UnauthorizedAccessException) { }
        }
    }
}
