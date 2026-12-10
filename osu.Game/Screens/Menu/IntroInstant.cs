// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using JetBrains.Annotations;
using osu.Framework.Graphics;

namespace osu.Game.Screens.Menu
{
    /// <summary>
    /// An intro with no animation: goes straight to the main menu, and quits without the exit sequence.
    /// Uses the circles intro beatmap so the menu still has a track to play.
    /// </summary>
    public partial class IntroInstant : IntroScreen
    {
        protected override bool SkipExitSequence => true;

        protected override string BeatmapHash => "3c8b1fcc9434dbb29e2fb613d3b9eada9d7bb6c125ceb32396c3b53437280c83";

        protected override string BeatmapFile => "circles.osz";

        public IntroInstant([CanBeNull] Func<MainMenu> createNextScreen = null)
            : base(createNextScreen)
        {
        }

        protected override void LogoArriving(OsuLogo logo, bool resuming)
        {
            base.LogoArriving(logo, resuming);

            if (!resuming)
            {
                StartTrack();

                logo.ScaleTo(1);
                logo.FadeIn();

                PrepareMenuLoad();
                LoadMenu();
            }
        }
    }
}
