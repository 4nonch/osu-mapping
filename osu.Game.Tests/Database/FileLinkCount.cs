// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using osu.Framework;
using osu.Game.IO;

namespace osu.Game.Tests.Database
{
    /// <summary>
    /// How many hard links a file has. Use this in tests instead of <see cref="HardLinkHelper.GetFileLinkCount"/>.
    /// </summary>
    /// <remarks>
    /// On Windows, <see cref="HardLinkHelper.GetFileLinkCount"/> closes its handle with <c>CloseHandle</c> but never disposes the
    /// <see cref="SafeFileHandle"/>, so the finalizer closes the same handle number again later. By then Windows may have given that
    /// number to something else, such as a realm's named mutex, and realm aborts the process
    /// (<c>interprocess_mutex.hpp: Assertion failed: d != WAIT_FAILED</c>).
    /// </remarks>
    public static class FileLinkCount
    {
        public static int Get(string path)
        {
            // stat() on Linux and macOS: no handle involved.
            if (RuntimeInfo.OS != RuntimeInfo.Platform.Windows)
                return HardLinkHelper.GetFileLinkCount(path);

            using (var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (!GetFileInformationByHandle(handle, out var information))
                    throw new Win32Exception(Marshal.GetLastWin32Error());

                return (int)information.NumberOfLinks;
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out ByHandleFileInformation information);

        [StructLayout(LayoutKind.Sequential)]
        private struct ByHandleFileInformation
        {
            public readonly uint FileAttributes;
            public readonly System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
            public readonly System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
            public readonly System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
            public readonly uint VolumeSerialNumber;
            public readonly uint FileSizeHigh;
            public readonly uint FileSizeLow;
            public readonly uint NumberOfLinks;
            public readonly uint FileIndexHigh;
            public readonly uint FileIndexLow;
        }
    }
}
