using System;
using System.Diagnostics;

namespace NoteNOW
{
    /// <summary>
    /// Starts a child process using the caller-supplied configuration.
    /// It does not rewrite the child environment or inspect/modify another process.
    /// </summary>
    internal static class NoteProcessLauncher
    {
        public static Process Start(ProcessStartInfo startInfo)
        {
            if (startInfo == null)
                throw new ArgumentNullException(nameof(startInfo));
            if (string.IsNullOrWhiteSpace(startInfo.FileName))
                throw new ArgumentException("A process executable or command is required.", nameof(startInfo));

            // Retain the legacy helper's non-shell launch behavior, without environment filtering.
            startInfo.UseShellExecute = false;
            return Process.Start(startInfo);
        }
    }
}