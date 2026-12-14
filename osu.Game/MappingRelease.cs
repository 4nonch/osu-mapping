// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game
{
    /// <summary>
    /// osu!mapping unofficial: how the fork's releases differ from official ones.
    /// </summary>
    public static class MappingRelease
    {
        /// <summary>
        /// Crash reports go to ppy's Sentry, which is only for official builds. The fork never sends them.
        /// </summary>
        public static bool SendCrashReports => false;

        /// <summary>
        /// The fork has one release stream, so the release stream setting is hidden.
        /// </summary>
        public static bool HasReleaseStreams => false;
    }
}
