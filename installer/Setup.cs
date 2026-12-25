// Aim Trainer setup and uninstaller (the same exe, copied as Uninstall.exe). Per user, no admin. C# 5 only.
// Built by toolbox\package.py, which embeds the app's files as resources named "payload/<file>".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AimTrainer.Setup
{
    // Exit codes: 0 done, 1 failed (rolled back), 2 a file is in use, 3 cannot run here or bad arguments.
    class SetupException : Exception
    {
        public readonly int Code;
        public SetupException(int code, string message) : base(message) { Code = code; }
    }

    class Options
    {
        public bool Quiet, Uninstall, NoLaunch, Desktop, RemoveData;
        public string Dir, TestRoot, Render;
        public double Scale;
        public int Hold;

        public static Options Parse(string[] args)
        {
            Options o = new Options();
            foreach (string a in args)
            {
                int eq = a.IndexOf('=');
                string name = (eq < 0 ? a : a.Substring(0, eq)).ToLowerInvariant();
                string value = eq < 0 ? "" : a.Substring(eq + 1).Trim('"');
                if (name == "/quiet") o.Quiet = true;
                else if (name == "/uninstall") o.Uninstall = true;
                else if (name == "/nolaunch") o.NoLaunch = true;
                else if (name == "/desktop") o.Desktop = true;
                else if (name == "/removedata") o.RemoveData = true;   // tests only
                else if (name == "/dir" && value.Length > 0) o.Dir = value;
                else if (name == "/testroot" && value.Length > 0) o.TestRoot = value;
                else if (name == "/render" && value.Length > 0) o.Render = value;   // tests only
                else if (name == "/hold") int.TryParse(value, out o.Hold);   // tests only: an open message box
                else if (name == "/scale") double.TryParse(value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out o.Scale);
                else throw new SetupException(3, "Unknown option: " + a);
            }
            if ((o.RemoveData || o.Render != null || o.Hold != 0) && o.TestRoot == null)
                throw new SetupException(3, "This option only works together with /testroot.");
            return o;
        }
    }

    /// <summary>Every place setup writes to. With /testroot all of them move below that folder.</summary>
    class Places
    {
        public const string AppName = "Aim Trainer";
        public const string AppExe = "AimTrainer.exe";
        public const string UninstallExe = "Uninstall.exe";
        public const string ManifestName = "install-manifest.txt";

        public string TestRoot, Dir, StartLink, DesktopLink, Data, RegKey;

        public Places(Options o)
        {
            string programs, startMenu, desktop;
            if (o.TestRoot != null)
            {
                TestRoot = Full(o.TestRoot);
                programs = Path.Combine(TestRoot, "Programs");
                startMenu = Path.Combine(TestRoot, "StartMenu");
                desktop = Path.Combine(TestRoot, "Desktop");
                Data = Path.Combine(TestRoot, "AimTrainerData");
                RegKey = @"Software\AimTrainerSetupTest";
            }
            else
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                programs = Path.Combine(local, "Programs");
                startMenu = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                Data = Path.Combine(local, "AimTrainerData");
                RegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\AimTrainer";
            }
            StartLink = Path.Combine(startMenu, AppName + ".lnk");
            DesktopLink = Path.Combine(desktop, AppName + ".lnk");

            string dir = o.Dir;
            if (dir == null && o.Uninstall)
            {
                string own = Path.GetDirectoryName(Application.ExecutablePath);
                if (File.Exists(Path.Combine(own, ManifestName))) dir = own;
            }
            if (dir == null)
            {
                dir = Registered("InstallLocation");
                if (dir != null && TestRoot != null && !Inside(dir, TestRoot)) dir = null;
            }
            Dir = Full(dir ?? Path.Combine(programs, "AimTrainer"));

            if (TestRoot != null && !Inside(Dir, TestRoot))
                throw new SetupException(3, "With /testroot the install folder must be inside the test folder.");
            if (Dir.Length <= 3 || Same(Dir, Data) || Inside(Dir, Data) || Inside(Data, Dir))
                throw new SetupException(3, "Aim Trainer cannot be installed into " + Dir + ". Choose a folder of its own.");
        }

        public string Registered(string name)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegKey))
                return k == null ? null : k.GetValue(name) as string;
        }

        public static string Full(string path)
        {
            string full = Path.GetFullPath(path);
            return full.Length > 3 ? full.TrimEnd('\\') : full;
        }

        public static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        public static bool Inside(string path, string folder)
        {
            return Full(path).StartsWith(Full(folder).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }
    }

    class Manifest
    {
        public readonly List<string> Files = new List<string>();
        public bool DesktopShortcut;

        public static Manifest Read(string dir)
        {
            string path = Path.Combine(dir, Places.ManifestName);
            if (!File.Exists(path)) return null;
            Manifest m = new Manifest();
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (line.StartsWith("file\t")) m.Files.Add(line.Substring(5));
                else if (line == "shortcut\tdesktop") m.DesktopShortcut = true;
            }
            return m;
        }

        public void Write(string dir)
        {
            List<string> lines = new List<string>();
            foreach (string f in Files) lines.Add("file\t" + f);
            if (DesktopShortcut) lines.Add("shortcut\tdesktop");
            File.WriteAllLines(Path.Combine(dir, Places.ManifestName), lines.ToArray(), Encoding.UTF8);
        }

        /// <summary>Full path of a manifest entry, or null if it could reach outside the install folder.</summary>
        public static string Resolve(string dir, string entry)
        {
            if (entry.Length == 0 || entry.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || entry.IndexOf(':') >= 0) return null;
            string[] parts = entry.Split('\\', '/');
            foreach (string part in parts)
                if (part.TrimEnd('.', ' ').Length == 0 || part.IndexOfAny(new char[] { '*', '?' }) >= 0) return null;
            string current = dir;
            for (int i = 0; i < parts.Length; i++)
            {
                current = Path.Combine(current, parts[i]);
                // A junction below the install folder would lead somewhere else.
                if (i < parts.Length - 1 && Directory.Exists(current)
                    && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return null;
            }
            return Places.Inside(current, dir) ? Path.GetFullPath(current) : null;
        }
    }

    static class Files
    {
        public static bool InUse(string path)
        {
            if (!File.Exists(path)) return false;
            try
            {
                using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                return false;
            }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return false; }   // read-only: replacing it reports its own error
        }

        public static void Delete(string path)
        {
            if (!File.Exists(path)) return;
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }

        public static void TryDelete(string path)
        {
            try { Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static void RemoveIfEmpty(string dir)
        {
            try { if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    static class Shortcut
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink { }

        // Only the order matters up to the last method used.
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath(IntPtr file, int size, IntPtr findData, int flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription(IntPtr name, int size);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory(IntPtr dir, int size);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments(IntPtr args, int size);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int show);
            void SetShowCmd(int show);
            void GetIconLocation(IntPtr path, int size, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved);
            void Resolve(IntPtr window, int flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHParseDisplayName(string name, IntPtr context, out IntPtr list, uint ask, out uint got);

        static void SetLiteralTarget(IShellLinkW shell, string target)
        {
            IntPtr list;
            uint got;
            SHParseDisplayName(target, IntPtr.Zero, out list, 0, out got);
            try { shell.SetIDList(list); }
            finally { Marshal.FreeCoTaskMem(list); }
        }

        public static void Create(string link, string target)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(link));
            IShellLinkW shell = (IShellLinkW)new ShellLink();
            try
            {
                shell.SetDescription(Places.AppName);
                // SetPath and the other text fields expand %NAME%, which a folder may really contain.
                // An item list is taken literally; the icon then comes from the target itself.
                if (target.IndexOf('%') >= 0) SetLiteralTarget(shell, target);
                else
                {
                    shell.SetPath(target);
                    shell.SetWorkingDirectory(Path.GetDirectoryName(target));
                    shell.SetIconLocation(target, 0);
                }
                ((IPersistFile)shell).Save(link, true);
            }
            finally { Marshal.ReleaseComObject(shell); }
        }
    }

    static class Installer
    {
        const string NewSuffix = ".setup-new";
        const string OldSuffix = ".setup-old";

        public static string Version
        {
            get
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                return v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        public static void CheckFramework()
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"))
            {
                object release = k == null ? null : k.GetValue("Release");
                if (!(release is int) || (int)release < 461808)
                    throw new SetupException(3, "Aim Trainer needs .NET Framework 4.7.2 or newer. "
                        + "Run Windows Update, or install .NET Framework 4.8 from Microsoft, then start this setup again.");
            }
        }

        static List<string> PayloadNames()
        {
            List<string> names = new List<string>();
            foreach (string r in Assembly.GetExecutingAssembly().GetManifestResourceNames())
                if (r.StartsWith("payload/")) names.Add(r.Substring(8));
            names.Sort(StringComparer.OrdinalIgnoreCase);
            if (names.Count == 0) throw new SetupException(3, "This setup file is incomplete. Get a fresh copy.");
            return names;
        }

        // A default leaderboard is only for new installations. A player may already have
        // supplied an address by hand, or have a build configured for a private board.
        static bool KeepBoard(string dir, Manifest old, List<string> names)
        {
#if REPLACE_ONLINE
            // package.py --online explicitly requests a change of destination.
            return false;
#else
            const string address = "online.json";
            string path = Path.Combine(dir, address);
            if (!names.Contains(address) || !File.Exists(path)) return false;
            if (old == null || !old.Files.Contains(address)) return true;
            // A file installed by us and left unchanged is still ours to uninstall.
            if (new FileInfo(path).Length > 4096) return true;
            using (StreamReader reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("payload/" + address)))
                return !string.Equals(File.ReadAllText(path).Trim(), reader.ReadToEnd().Trim(), StringComparison.Ordinal);
#endif
        }

        public static void Install(Places p, bool desktop, Action<int> progress)
        {
            List<string> names = PayloadNames();
            names.Add(Places.UninstallExe);
            Manifest old = Manifest.Read(p.Dir);
            bool keepBoard = KeepBoard(p.Dir, old, names);
            if (keepBoard) names.Remove("online.json");

            foreach (string name in names)
                if (Files.InUse(Path.Combine(p.Dir, name)))
                    throw new SetupException(2, "Aim Trainer is still running, or another program is using its files.\n"
                        + "Close Aim Trainer, then try again.");

            Manifest manifest = new Manifest();
            manifest.Files.AddRange(names);
            manifest.DesktopShortcut = desktop || (old != null && old.DesktopShortcut);

            List<Action> undo = new List<Action>();
            List<string> backups = new List<string>();
            try
            {
                bool madeDir = !Directory.Exists(p.Dir);
                Directory.CreateDirectory(p.Dir);
                if (madeDir) undo.Add(delegate { Files.RemoveIfEmpty(p.Dir); });

                // 1. Write everything next to its final place, so a full disk stops us before anything changed.
                long bytes = 0;
                for (int i = 0; i < names.Count; i++)
                {
                    string staged = Path.Combine(p.Dir, names[i]) + NewSuffix;
                    Files.Delete(staged);
                    undo.Add(delegate { Files.TryDelete(staged); });
                    if (names[i] == Places.UninstallExe) File.Copy(Application.ExecutablePath, staged);
                    else
                        using (Stream from = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload/" + names[i]))
                        using (FileStream to = File.Create(staged))
                            from.CopyTo(to);
                    File.SetAttributes(staged, FileAttributes.Normal);
                    bytes += new FileInfo(staged).Length;
                    progress(10 + 50 * (i + 1) / names.Count);
                }

                // 2. Swap them in, keeping the old ones until all of setup has worked.
                names.Add(Places.ManifestName);
                foreach (string name in names)
                {
                    string target = Path.Combine(p.Dir, name);
                    string backup = target + OldSuffix;
                    bool isManifest = name == Places.ManifestName;
                    if (File.Exists(target))
                    {
                        Files.Delete(backup);
                        File.Move(target, backup);
                        backups.Add(backup);
                        undo.Add(delegate { Files.TryDelete(target); File.Move(backup, target); });
                    }
                    else undo.Add(delegate { Files.TryDelete(target); });
                    if (isManifest) manifest.Write(p.Dir);
                    else File.Move(target + NewSuffix, target);
                }
                progress(75);

                string app = Path.Combine(p.Dir, Places.AppExe);
                MakeShortcut(p.StartLink, app, undo);
                if (manifest.DesktopShortcut) MakeShortcut(p.DesktopLink, app, undo);
                progress(85);

                Register(p, bytes, undo);
                progress(95);
            }
            catch (Exception e)
            {
                bool clean = true;
                for (int i = undo.Count - 1; i >= 0; i--)
                {
                    try { undo[i](); }
                    catch (Exception) { clean = false; }
                }
                throw new SetupException(1, "Setup could not finish: " + e.Message + "\n" + (clean
                    ? "Nothing was changed."
                    : "Some changes could not be taken back. Close Aim Trainer and run this setup again."));
            }

            // 3. It worked: drop the old files, including ones this version no longer has.
            foreach (string backup in backups) Files.TryDelete(backup);
            if (old != null)
                foreach (string entry in old.Files)
                {
                    if (keepBoard && Places.Same(entry, "online.json")) continue;
                    bool kept = names.Exists(delegate(string n) { return Places.Same(n, entry); });
                    string path = kept ? null : Manifest.Resolve(p.Dir, entry);
                    if (path != null) Files.TryDelete(path);
                }
            progress(100);
        }

        static void MakeShortcut(string link, string target, List<Action> undo)
        {
            byte[] before = File.Exists(link) ? File.ReadAllBytes(link) : null;
            undo.Add(delegate { if (before == null) Files.TryDelete(link); else File.WriteAllBytes(link, before); });
            Shortcut.Create(link, target);
        }

        static void Register(Places p, long bytes, List<Action> undo)
        {
            Dictionary<string, object> before = null;
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(p.RegKey))
                if (k != null)
                {
                    before = new Dictionary<string, object>();
                    foreach (string n in k.GetValueNames()) before[n] = k.GetValue(n);
                }
            undo.Add(delegate
            {
                Registry.CurrentUser.DeleteSubKeyTree(p.RegKey, false);
                if (before == null) return;
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(p.RegKey))
                    foreach (KeyValuePair<string, object> v in before) k.SetValue(v.Key, v.Value);
            });

            string uninstall = "\"" + Path.Combine(p.Dir, Places.UninstallExe) + "\" /uninstall";
            if (p.TestRoot != null) uninstall += " \"/testroot=" + p.TestRoot + "\"";
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(p.RegKey))
            {
                k.SetValue("DisplayName", Places.AppName);
                k.SetValue("DisplayVersion", Version);
                k.SetValue("DisplayIcon", Path.Combine(p.Dir, Places.AppExe) + ",0");
                k.SetValue("InstallLocation", p.Dir);
                k.SetValue("UninstallString", uninstall);
                k.SetValue("QuietUninstallString", uninstall + " /quiet");
                k.SetValue("EstimatedSize", (int)(bytes / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        /// <summary>
        /// Removes what the manifest lists. Returns a note for the player, or null. finish must be called once
        /// nothing keeps this process open any more: it takes care of the running exe and the folder.
        /// </summary>
        public static string Uninstall(Places p, bool removeData, out Action finish)
        {
            Manifest m = Manifest.Read(p.Dir);
            string registered = p.Registered("InstallLocation");
            bool ours = registered == null ? m != null : Places.Same(Places.Full(registered), p.Dir);
            if (m == null && !ours)
                throw new SetupException(1, "There is no Aim Trainer installation in " + p.Dir + ". Nothing was removed.");

            string self = Path.GetFullPath(Application.ExecutablePath);
            List<string> paths = new List<string>();
            if (m != null)
                foreach (string entry in m.Files)
                {
                    string path = Manifest.Resolve(p.Dir, entry);
                    if (path == null) continue;
                    if (!Places.Same(path, self) && Files.InUse(path))
                        throw new SetupException(2, "Aim Trainer is still running, or another program is using its files.\n"
                            + "Close Aim Trainer, then try again.");
                    paths.Add(path);
                }

            bool deleteSelf = false;
            string left = null;
            foreach (string path in paths)
            {
                if (Places.Same(path, self)) { deleteSelf = true; continue; }
                try { Files.Delete(path); }
                catch (IOException) { left = path; }
                catch (UnauthorizedAccessException) { left = path; }
            }
            if (left != null)
                throw new SetupException(1, "Could not remove " + left + ". Close anything using it and uninstall again.");
            foreach (string path in paths)
                for (string d = Path.GetDirectoryName(path); Places.Inside(d, p.Dir); d = Path.GetDirectoryName(d))
                    Files.RemoveIfEmpty(d);

            if (ours)
            {
                // The desktop shortcut is only ours if setup made it.
                Files.TryDelete(p.StartLink);
                if (m != null && m.DesktopShortcut) Files.TryDelete(p.DesktopLink);
                Registry.CurrentUser.DeleteSubKeyTree(p.RegKey, false);
            }
            if (m != null) Files.TryDelete(Path.Combine(p.Dir, Places.ManifestName));

            string note = m == null
                ? "The list of installed files was missing, so files in " + p.Dir + " were left where they are."
                : null;
            if (removeData && Directory.Exists(p.Data))
            {
                try { Directory.Delete(p.Data, true); }
                catch (IOException) { note = "Some training data could not be removed: " + p.Data; }
                catch (UnauthorizedAccessException) { note = "Some training data could not be removed: " + p.Data; }
            }

            // The delete loop only waits about a minute, so it must not start while a message box is still open.
            if (deleteSelf) finish = delegate { DeleteSelfLater(self, p.Dir); };
            else finish = delegate { Files.RemoveIfEmpty(p.Dir); };
            return note;
        }

        // A running exe cannot delete itself, so a hidden command prompt does it once we have exited.
        // The paths travel as variables with delayed expansion, so no character in them is read as a command.
        static void DeleteSelfLater(string self, string dir)
        {
            string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            ProcessStartInfo info = new ProcessStartInfo(Path.Combine(system, "cmd.exe"));
            // The whole command after /c needs one outer pair of quotes.
            info.Arguments = "/d /v:on /c \"(for /l %i in (1,1,60) do @if exist \"!AT_SELF!\" "
                + "(ping -n 2 127.0.0.1 >nul & del /f /q \"!AT_SELF!\")) >nul 2>&1 & rmdir \"!AT_DIR!\" >nul 2>&1\"";
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.WorkingDirectory = system;
            info.EnvironmentVariables["AT_SELF"] = self;
            info.EnvironmentVariables["AT_DIR"] = dir;
            Process.Start(info);
        }
    }

    class ProgressLine : Control
    {
        int value;
        public int Value { get { return value; } set { this.value = value; Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            using (Brush track = new SolidBrush(Color.FromArgb(0x1D, 0x23, 0x27))) e.Graphics.FillRectangle(track, ClientRectangle);
            using (Brush fill = new SolidBrush(SetupForm.Accent))
                e.Graphics.FillRectangle(fill, 0, 0, Width * value / 100, Height);
        }
    }

    class SetupForm : Form
    {
        public static readonly Color Accent = Color.FromArgb(0x47, 0xCB, 0xA8);
        static readonly Color Back = Color.FromArgb(0x0C, 0x11, 0x14);
        static readonly Color Ink = Color.FromArgb(0xEA, 0xED, 0xF0);
        static readonly Color Dim = Color.FromArgb(0xA3, 0xAC, 0xB2);

        readonly Places places;
        readonly float scale;
        readonly Label status;
        readonly CheckBox desktop, launch;
        readonly ProgressLine bar;
        readonly Button action, cancel;
        bool busy, done;

        public SetupForm(Places p, Options o)
        {
            places = p;
            using (Graphics g = CreateGraphics()) scale = o.Scale > 0 ? (float)o.Scale : g.DpiX / 96f;
            Manifest old = Manifest.Read(p.Dir);
            string oldVersion = old == null ? null : p.Registered("DisplayVersion");

            Text = Places.AppName + " Setup";
            BackColor = Back;
            ForeColor = Ink;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(S(460), S(330));
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"))
                if (s != null)
                {
                    Icon = new Icon(s);
                    PictureBox logo = new PictureBox();
                    logo.SetBounds(S(28), S(26), S(48), S(48));
                    logo.SizeMode = PictureBoxSizeMode.Zoom;
                    using (Icon big = new Icon(Icon, 128, 128)) logo.Image = big.ToBitmap();
                    Controls.Add(logo);
                }

            Add(Places.AppName, 92, 24, 340, 32, 22, Ink, FontStyle.Bold);
            Add("Version " + Installer.Version + (oldVersion == null ? "" : ", replaces " + oldVersion),
                94, 58, 340, 20, 13, Dim, FontStyle.Regular);
            Add("For your Windows account only, with a start menu entry.\nNo admin rights. Updates keep your training data.",
                28, 94, 410, 40, 13, Ink, FontStyle.Regular);
            Label where = Add(p.Dir, 28, 140, 404, 20, 12, Dim, FontStyle.Regular);
            where.AutoEllipsis = true;
            where.UseMnemonic = false;

            desktop = Check("Create a desktop shortcut", 170, old == null || old.DesktopShortcut);
            launch = Check("Start Aim Trainer afterwards", 196, !o.NoLaunch);
            if (old != null && old.DesktopShortcut) { desktop.AutoCheck = false; desktop.ForeColor = Dim; }

            bar = new ProgressLine();
            bar.SetBounds(S(28), S(232), S(404), S(4));
            bar.Visible = false;
            Controls.Add(bar);
            status = Add("", 28, 242, 404, 36, 12, Dim, FontStyle.Regular);
            status.UseMnemonic = false;

            cancel = MakeButton("Cancel", 216, false);
            cancel.Click += delegate { Close(); };
            action = MakeButton(old == null ? "Install" : "Update", 328, true);
            action.Click += delegate { if (done) Finish(); else Start(); };
            AcceptButton = action;
            CancelButton = cancel;
        }

        int S(int v) { return (int)Math.Round(v * scale); }

        Font MakeFont(float px, FontStyle style) { return new Font("Segoe UI", px * scale, style, GraphicsUnit.Pixel); }

        Label Add(string text, int x, int y, int w, int h, int px, Color colour, FontStyle style)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = colour;
            l.Font = MakeFont(px, style);
            l.SetBounds(S(x), S(y), S(w), S(h));
            Controls.Add(l);
            return l;
        }

        CheckBox Check(string text, int y, bool on)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.Checked = on;
            c.Font = MakeFont(13, FontStyle.Regular);
            c.SetBounds(S(30), S(y), S(380), S(24));
            Controls.Add(c);
            return c;
        }

        Button MakeButton(string text, int x, bool primary)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.Font = MakeFont(13, primary ? FontStyle.Bold : FontStyle.Regular);
            b.BackColor = primary ? Accent : Color.FromArgb(0x1D, 0x23, 0x27);
            b.ForeColor = primary ? Back : Ink;
            b.FlatAppearance.BorderSize = 0;
            b.SetBounds(S(x), S(282), S(104), S(32));
            Controls.Add(b);
            return b;
        }

        void Start()
        {
            busy = true;
            action.Enabled = cancel.Enabled = false;
            desktop.AutoCheck = false;
            bar.Visible = true;
            status.ForeColor = Dim;
            status.Text = "Installing...";
            bool wantDesktop = desktop.Checked;
            Thread worker = new Thread(delegate()
            {
                SetupException error = null;
                try
                {
                    Installer.Install(places, wantDesktop, delegate(int v) { BeginInvoke((Action)delegate { bar.Value = v; }); });
                }
                catch (SetupException e) { error = e; }
                catch (Exception e) { error = new SetupException(1, "Setup could not finish: " + e.Message); }
                BeginInvoke((Action)delegate { Ended(error); });
            });
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        void Ended(SetupException error)
        {
            busy = false;
            cancel.Enabled = true;
            if (error == null) { ShowDone(); return; }
            Environment.ExitCode = error.Code;
            bar.Visible = false;
            status.Text = "Not installed.";
            action.Enabled = true;
            desktop.AutoCheck = true;
            action.Text = "Try again";
            MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        public void ShowDone()
        {
            done = true;
            Environment.ExitCode = 0;
            bar.Visible = true;
            bar.Value = 100;
            status.ForeColor = Accent;
            status.Text = "Done. You find Aim Trainer in the start menu.";
            desktop.Visible = false;
            cancel.Visible = false;
            action.Text = "Finish";
            action.Enabled = true;
        }

        void Finish()
        {
            if (launch.Checked && places.TestRoot == null)
            {
                try { Process.Start(Path.Combine(places.Dir, Places.AppExe)); }
                catch (Exception e) { MessageBox.Show(this, "Aim Trainer is installed but did not start: " + e.Message, Text); }
            }
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy) e.Cancel = true;
            base.OnFormClosing(e);
        }

        /// <summary>Draws the window into a PNG without ever showing it.</summary>
        public void Render(string png)
        {
            IntPtr handle = Handle;
            foreach (Control c in Controls) handle = c.Handle;
            using (Bitmap b = new Bitmap(Width, Height))
            {
                DrawToBitmap(b, new Rectangle(0, 0, Width, Height));
                b.Save(png, ImageFormat.Png);
            }
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            bool quiet = Array.Exists(args, delegate(string a) { return Places.Same(a, "/quiet") || a.StartsWith("/render", StringComparison.OrdinalIgnoreCase); });
            try
            {
                Options o = Options.Parse(args);
                if (Places.Same(Path.GetFileName(Application.ExecutablePath), Places.UninstallExe)) o.Uninstall = true;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Places p = new Places(o);
                Environment.CurrentDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);

                bool first;
                using (Mutex one = new Mutex(true, p.TestRoot == null ? @"Local\AimTrainerSetup" : @"Local\AimTrainerSetupTest", out first))
                {
                    if (!first) throw new SetupException(2, "Aim Trainer setup is already running.");
                    if (o.Uninstall) return RunUninstall(o, p);
                    Installer.CheckFramework();
                    if (o.Render != null)
                    {
                        using (SetupForm form = new SetupForm(p, o))
                        {
                            form.Render(o.Render);
                            form.ShowDone();
                            form.Render(Path.ChangeExtension(o.Render, null) + "-done.png");
                        }
                        return 0;
                    }
                    if (o.Quiet) { Installer.Install(p, o.Desktop, delegate(int v) { }); return 0; }
                    Environment.ExitCode = 0;
                    Application.Run(new SetupForm(p, o));
                    return Environment.ExitCode;
                }
            }
            catch (SetupException e) { return Fail(quiet, e.Code, e.Message); }
            catch (Exception e) { return Fail(quiet, 1, "Setup could not finish: " + e.Message); }
        }

        /// <summary>
        /// True if the data folder holds the key to scores on the online leaderboard, or a deletion that has not
        /// reached it yet. Both live in online\ below the data folder.
        /// </summary>
        static bool HoldsOnlineKey(string data)
        {
            string online = Path.Combine(data, "online");
            if (!Directory.Exists(online)) return false;
            try
            {
                if (Directory.GetFiles(online, "*.key", SearchOption.AllDirectories).Length > 0) return true;
                foreach (string queue in Directory.GetFiles(online, "queue.json", SearchOption.AllDirectories))
                    if (File.ReadAllText(queue).Contains("\"Deletes\":[{")) return true;
                return false;
            }
            catch (IOException) { return true; }   // cannot tell: better to warn
            catch (UnauthorizedAccessException) { return true; }
        }

        static string DataQuestion(string data)
        {
            string text = "Also delete your training data (profiles, results, settings)?\n\n" + data
                + "\n\nChoose No to keep it for a later install.";
            if (HoldsOnlineKey(data))
                text += "\n\nThis data holds the key to your online scores. Without it they can never be deleted. "
                    + "To delete them first, choose Cancel, then use Settings, \"Delete my online scores\", "
                    + "in Aim Trainer while you are online.";
            return text;
        }

        static int RunUninstall(Options o, Places p)
        {
            bool removeData = o.RemoveData;
            string title = Places.AppName + " Uninstall";
            if (!o.Quiet)
            {
                if (MessageBox.Show("Remove Aim Trainer from this PC?", title, MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question) != DialogResult.Yes) return 0;
                removeData = false;
                if (Directory.Exists(p.Data))
                {
                    // Cancel stops the whole uninstall, so the app is still there to delete the online scores.
                    DialogResult answer = MessageBox.Show(DataQuestion(p.Data), title,
                        HoldsOnlineKey(p.Data) ? MessageBoxButtons.YesNoCancel : MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                    if (answer == DialogResult.Cancel) return 0;
                    removeData = answer == DialogResult.Yes;
                }
            }
            string note;
            Action finish;
            while (true)
            {
                try { note = Installer.Uninstall(p, removeData, out finish); break; }
                catch (SetupException e)
                {
                    if (o.Quiet || e.Code != 2 || MessageBox.Show(e.Message, title, MessageBoxButtons.RetryCancel,
                            MessageBoxIcon.Warning) != DialogResult.Retry) throw;
                }
            }
            if (!o.Quiet) MessageBox.Show(note ?? "Aim Trainer was removed.", title);
            else if (note != null) Console.Error.WriteLine(note);
            if (o.Hold > 0) Thread.Sleep(o.Hold * 1000);
            finish();
            return 0;
        }

        static int Fail(bool quiet, int code, string message)
        {
            if (quiet) Console.Error.WriteLine(message);
            else MessageBox.Show(message, Places.AppName + " Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return code;
        }
    }
}
