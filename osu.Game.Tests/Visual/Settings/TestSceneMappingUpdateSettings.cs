// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Settings.Sections.General;

namespace osu.Game.Tests.Visual.Settings
{
    /// <summary>
    /// osu!mapping unofficial: the fork has one release stream, so the update settings have no release stream dropdown.
    /// </summary>
    [HeadlessTest]
    public partial class TestSceneMappingUpdateSettings : OsuTestScene
    {
        private UpdateSettings settings = null!;

        [Test]
        public void TestNoReleaseStreamDropdown()
        {
            AddStep("create update settings", () => Child = settings = new UpdateSettings());
            AddUntilStep("wait for load", () => settings.IsLoaded);
            AddAssert("no release stream dropdown", () => !settings.ChildrenOfType<FormEnumDropdown<ReleaseStream>>().Any());
        }
    }
}
