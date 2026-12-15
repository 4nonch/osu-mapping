// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using Moq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics.Containers;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Overlays;
using osu.Game.Overlays.FirstRunSetup;
using osu.Game.Overlays.Settings.Sections.Maintenance;
using osu.Game.Screens;
using osu.Game.Screens.Footer;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Tests.Visual.UserInterface
{
    /// <summary>
    /// osu!mapping unofficial: the first-run setup offers the import from the official client only if the official client has a library
    /// and this client's library is empty (ticket 08).
    /// </summary>
    public partial class TestSceneFirstRunSetupOverlayOfficialImport : ScreenTestScene
    {
        private TestScreen screen = null!;

        private readonly Mock<TestSceneFirstRunSetupOverlay.TestPerformerFromScreenRunner> performer = new Mock<TestSceneFirstRunSetupOverlay.TestPerformerFromScreenRunner>();

        private readonly TestOfficialClientSync sync = new TestOfficialClientSync();

        private OsuConfigManager localConfig = null!;

        private bool importScreenShown;

        [BackgroundDependencyLoader]
        private void load()
        {
            Dependencies.Cache(localConfig = new OsuConfigManager(LocalStorage));
            Dependencies.CacheAs<IPerformFromScreenRunner>(performer.Object);
            Dependencies.CacheAs<INotificationOverlay>(new TestSceneFirstRunSetupOverlay.TestNotificationOverlay());
            Dependencies.CacheAs<BeatmapStore>(new TestBeatmapStore());
            Dependencies.CacheAs<IOfficialClientSync>(sync);
            Dependencies.Cache(Realm);
        }

        [SetUpSteps]
        public override void SetUpSteps()
        {
            base.SetUpSteps();

            AddStep("setup", () =>
            {
                performer.Reset();
                performer.Setup(g => g.PerformFromScreen(It.IsAny<Action<IScreen>>(), It.IsAny<IEnumerable<Type>>()))
                         .Callback((Action<IScreen> action, IEnumerable<Type> _) => action(null!));

                sync.Reset();
                Realm.Write(r => r.RemoveAll<BeatmapSetInfo>());
                Realm.Write(r => r.RemoveAll<BeatmapCollection>());
                localConfig.SetValue(OsuSetting.ShowFirstRunSetup, true);
                importScreenShown = false;
            });
        }

        [Test]
        public void TestOfferedWithOfficialLibraryAndEmptyLibrary()
        {
            createScreen();
            stepThrough();
            AddAssert("import step shown", () => importScreenShown);
        }

        [Test]
        public void TestNotOfferedWithoutOfficialLibrary()
        {
            AddStep("no official library", () => sync.OfficialLibraryFound = false);
            createScreen();
            stepThrough();
            AddAssert("import step not shown", () => !importScreenShown);
        }

        [Test]
        public void TestNotOfferedWithMapsInLibrary()
        {
            AddStep("add a beatmap set", () => Realm.Write(r => r.Add(new BeatmapSetInfo())));
            createScreen();
            stepThrough();
            AddAssert("import step not shown", () => !importScreenShown);
        }

        [Test]
        public void TestOfferedWithOnlyProtectedSet()
        {
            AddStep("add the intro's protected set", () => Realm.Write(r => r.Add(new BeatmapSetInfo { Protected = true })));
            createScreen();
            stepThrough();
            AddAssert("import step shown", () => importScreenShown);
        }

        [Test]
        public void TestNotOfferedWithCollection()
        {
            AddStep("add a collection", () => Realm.Write(r => r.Add(new BeatmapCollection("mine"))));
            createScreen();
            stepThrough();
            AddAssert("import step not shown", () => !importScreenShown);
        }

        [Test]
        public void TestOfferedAfterUIScale()
        {
            createScreen();
            AddStep("step to UI scale", () => screen.Overlay.NextButton.AsNonNull().TriggerClick());
            AddUntilStep("next button names the import", () => screen.Overlay.NextButton.AsNonNull().Text.ToString(),
                () => Does.EndWith($"({ScreenImportFromOfficial.TITLE})"));
            AddUntilStep("step to the import", () =>
            {
                if (screen.Overlay.CurrentScreen is ScreenImportFromOfficial)
                    return true;

                if (screen.Overlay.CurrentScreen?.IsLoaded != false)
                    screen.Overlay.NextButton.AsNonNull().TriggerClick();

                return false;
            });
            AddStep("step back", () => ScreenFooter.BackButton.TriggerClick());
            AddUntilStep("at UI scale", () => screen.Overlay.CurrentScreen is ScreenUIScale);
        }

        private void stepThrough()
        {
            AddUntilStep("step through", () =>
            {
                if (screen.Overlay.CurrentScreen is ScreenImportFromOfficial)
                    importScreenShown = true;

                if (screen.Overlay.CurrentScreen?.IsLoaded != false)
                    screen.Overlay.NextButton.AsNonNull().TriggerClick();

                return screen.Overlay.State.Value == Visibility.Hidden;
            });
        }

        private void createScreen()
        {
            AddStep("push screen", () => LoadScreen(screen = new TestScreen()));
            AddUntilStep("wait until screen is loaded", () => screen.IsLoaded);
            AddUntilStep("overlay shown", () => screen.Overlay.State.Value == Visibility.Visible);
        }

        private partial class TestScreen : OsuScreen
        {
            public FirstRunSetupOverlay Overlay = null!;

            private IDisposable? overlayRegistration;

            [Resolved]
            private IOverlayManager? overlayManager { get; set; }

            [Cached]
            private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

            public TestScreen()
            {
                FooterContent.Value = ScreenFooterContent.Argon();
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                LoadComponent(Overlay = new FirstRunSetupOverlay());
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                overlayRegistration = overlayManager?.RegisterBlockingOverlay(Overlay);
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);
                overlayRegistration?.Dispose();
            }
        }
    }
}
