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
        /// The fork's GitHub repository, where its releases are published.
        /// </summary>
        public const string REPOSITORY_URL = @"https://github.com/4nonch/osu-mapping";

        /// <summary>
        /// Crash reports go to ppy's Sentry, which is only for official builds. The fork never sends them.
        /// </summary>
        public static bool SendCrashReports => false;

        /// <summary>
        /// The fork has one release stream, so the release stream setting is hidden.
        /// </summary>
        public static bool HasReleaseStreams => false;

        /// <summary>
        /// The GitHub release page of a version. Release tags are the version string, e.g. <c>2026.1117.0-lazer-mapping.1</c>.
        /// </summary>
        public static string ReleasePageUrl(string version) => $@"{REPOSITORY_URL}/releases/tag/{version}";
    }
}
