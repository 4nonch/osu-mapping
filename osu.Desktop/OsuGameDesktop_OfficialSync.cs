// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Platform;
using osu.Game.Database;

namespace osu.Desktop
{
    /// <summary>
    /// osu!mapping unofficial: puts the official client's settings in place at startup, if a sync with the official client includes them
    /// (<see cref="OfficialSyncSettings"/>). A separate file so the official <c>OsuGameDesktop.cs</c> stays unchanged.
    /// </summary>
    internal partial class OsuGameDesktop
    {
        /// <summary>
        /// The framework creates the game's storage first thing in <c>GameHost.Run</c>, then reads <c>framework.ini</c> and <c>input.json</c> from it;
        /// the game reads <c>game.ini</c> later (<c>OsuGameBase.SetHost</c>) and replaces the database later still (<c>OsuGameBase.load</c>).
        /// So this is the earliest moment this client's data folder (following its <c>storage.ini</c>) is known, and before any of the three is read.
        /// </summary>
        protected override Storage CreateStorage(GameHost host, Storage defaultStorage)
        {
            var storage = base.CreateStorage(host, defaultStorage);

            OfficialSyncSettings.ApplyPending(storage.GetFullPath("."), OfficialSyncSettings.GetGameConfigFilename(UseDevelopmentServer));

            return storage;
        }
    }
}
