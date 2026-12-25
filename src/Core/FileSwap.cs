// Putting a finished file in the place of an older one.
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace AimTrainer.Core
{
    public static class FileSwap
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        static extern bool MoveFileExW(string from, string to, uint flags);

        /// <summary>
        /// Moves tmp to file in one step, so that at every moment there is either the old or the new content. File.Replace
        /// takes the old file away first: for an instant there is none, and a crash right then loses both. Same folder only.
        /// Throws IOException, also when somebody holds the file; then nothing has changed and it can be tried again.
        /// </summary>
        public static void Put(string tmp, string file)
        {
            const uint ReplaceExisting = 1, WriteThrough = 8;
            if (MoveFileExW(Path.GetFullPath(tmp), Path.GetFullPath(file), ReplaceExisting | WriteThrough)) return;
            int error = Marshal.GetLastWin32Error();
            throw new IOException("Could not write " + Path.GetFileName(file) + " (" + error + ")", unchecked((int)0x80070000) | error);
        }
    }
}
