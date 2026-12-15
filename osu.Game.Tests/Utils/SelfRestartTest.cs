// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Utils;

namespace osu.Game.Tests.Utils
{
    /// <summary>
    /// osu!mapping unofficial: the restart for builds that can't restart through Velopack.
    /// </summary>
    [TestFixture]
    public class SelfRestartTest
    {
        [Test]
        public void TestKeepsOnlyOptions()
        {
            var startInfo = SelfRestart.CreateStartInfo(42, "/game/osu!", "/game/osu!.dll", new[] { "--debug-client-id=1", "/maps/song.osz", "osu://b/1" });

            Assert.That(startInfo.ArgumentList.Skip(3), Is.EqualTo(new[] { "42", "/game/osu!", "--debug-client-id=1" }));
        }

        [Test]
        public void TestDotnetGetsTheAssembly()
        {
            var startInfo = SelfRestart.CreateStartInfo(42, "/usr/bin/dotnet", "/game/osu!.dll", Array.Empty<string>());

            Assert.That(startInfo.ArgumentList.Skip(3), Is.EqualTo(new[] { "42", "/usr/bin/dotnet", "/game/osu!.dll" }));
        }

        /// <summary>
        /// The shell waits until the process has quit, then starts the program with its arguments.
        /// </summary>
        [Test]
        public void TestWaitsForExitThenStarts()
        {
            if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
                Assert.Ignore("The restart uses /bin/sh.");

            string marker = Path.Combine(Path.GetTempPath(), $"self-restart-{Guid.NewGuid()}");

            try
            {
                using var waitedFor = Process.Start(new ProcessStartInfo("/bin/sleep", "1") { UseShellExecute = false })!;
                var startInfo = SelfRestart.CreateStartInfo(waitedFor.Id, "/bin/sh", null, new[] { "--unused" });

                // Replace the program with one that records whether the waited-for process was still running.
                startInfo.ArgumentList[^2] = "/bin/sh";
                startInfo.ArgumentList[^1] = "-c";
                startInfo.ArgumentList.Add($"kill -0 {waitedFor.Id} 2>/dev/null && echo running > '{marker}' || echo exited > '{marker}'");

                using var restart = Process.Start(startInfo)!;
                Assert.That(restart.WaitForExit(10000), Is.True);
                waitedFor.WaitForExit();

                Assert.That(File.ReadAllText(marker).Trim(), Is.EqualTo("exited"));
            }
            finally
            {
                File.Delete(marker);
            }
        }
    }
}
