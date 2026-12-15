// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using osu.Framework.Logging;

namespace osu.Game.Utils
{
    /// <summary>
    /// osu!mapping unofficial: restarts builds that can't restart themselves (not installed with Velopack: Debug builds, package-managed ones).
    /// </summary>
    public static class SelfRestart
    {
        /// <summary>
        /// How long the restart waits for this process to quit before starting the game anyway, in tenths of a second.
        /// </summary>
        private const int max_wait = 600;

        /// <summary>
        /// Whether this platform is supported: the waiting is done by <c>/bin/sh</c>, so Linux and macOS.
        /// </summary>
        public static bool IsSupported => (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()) && File.Exists(@"/bin/sh") && Environment.ProcessPath != null;

        /// <summary>
        /// Makes the game start again after it has exited (<see cref="OsuGameBase.RestartOnExitAction"/>).
        /// Undo with <see cref="OsuGameBase.CancelRestartOnExit"/>.
        /// </summary>
        /// <returns>Whether a restart was queued.</returns>
        public static bool TryQueue(OsuGameBase game)
        {
            if (!IsSupported)
                return false;

            var startInfo = CreateStartInfo(Environment.ProcessId, Environment.ProcessPath!, Assembly.GetEntryAssembly()?.Location, Environment.GetCommandLineArgs().Skip(1).ToArray());

            game.RestartOnExitAction = () =>
            {
                try
                {
                    Process.Start(startInfo);
                }
                catch (Exception e)
                {
                    Logger.Error(e, $"{OsuGameBase.GAME_NAME} couldn't restart itself. Start it again to continue.");
                }
            };

            return true;
        }

        /// <summary>
        /// A shell that waits until this process has quit (the second instance would otherwise refuse to start), then starts the game again
        /// with the same options and environment.
        /// </summary>
        /// <param name="processId">This process.</param>
        /// <param name="processPath">This process's executable: the game itself, or <c>dotnet</c>.</param>
        /// <param name="entryAssemblyPath">The game's assembly, passed to <c>dotnet</c> when that's the executable.</param>
        /// <param name="args">The game's arguments. Only options (<c>--…</c>) are kept: files and links were already handled at the first start.</param>
        public static ProcessStartInfo CreateStartInfo(int processId, string processPath, string? entryAssemblyPath, string[] args)
        {
            var startInfo = new ProcessStartInfo(@"/bin/sh") { UseShellExecute = false };

            startInfo.ArgumentList.Add(@"-c");
            startInfo.ArgumentList.Add($@"i=0; while kill -0 ""$1"" 2>/dev/null && [ $i -lt {max_wait} ]; do sleep 0.1; i=$((i+1)); done; shift; exec ""$@""");
            startInfo.ArgumentList.Add(@"sh");
            startInfo.ArgumentList.Add(processId.ToString());
            startInfo.ArgumentList.Add(processPath);

            if (Path.GetFileNameWithoutExtension(processPath) == @"dotnet" && entryAssemblyPath != null)
                startInfo.ArgumentList.Add(entryAssemblyPath);

            foreach (string arg in args.Where(a => a.StartsWith(@"--", StringComparison.Ordinal)))
                startInfo.ArgumentList.Add(arg);

            return startInfo;
        }
    }
}
