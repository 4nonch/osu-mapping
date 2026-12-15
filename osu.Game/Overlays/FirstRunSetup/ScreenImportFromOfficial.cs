// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.Settings.Sections.Maintenance;
using osu.Game.Scoring;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Overlays.FirstRunSetup
{
    /// <summary>
    /// osu!mapping unofficial: first-run import of the official client's library (ticket 08).
    /// Offered only when the official client has a library and this one is empty (<see cref="ShouldOffer"/>), so there's nothing to erase;
    /// if maps were added since (later setup steps, then Back), the sync button's erase warning is shown first.
    /// Runs the same engine as the sync button: check → prepare and link → restart, where the import is applied.
    /// The settings are imported too unless unticked (<see cref="ReplaceSettings"/>): a fresh client has none worth keeping.
    /// </summary>
    [LocalisableDescription(typeof(ScreenImportFromOfficial), nameof(TITLE))]
    public partial class ScreenImportFromOfficial : WizardScreen
    {
        /// <summary>
        /// The step's title, also on the previous step's Next button. A plain <see cref="System.ComponentModel.DescriptionAttribute"/> isn't read
        /// from a screen's type: the class name would show.
        /// </summary>
        public static readonly LocalisableString TITLE = "Import from the official client";

        public const string IMPORT_BUTTON_TEXT = "Import my official library";

        public const string COPY_BUTTON_TEXT = "Copy the files and import";

        public const string REPLACE_SETTINGS_TEXT = "Also import my settings from the official client";

        public ProgressRoundedButton ImportButton { get; private set; } = null!;

        /// <summary>
        /// Ticked = library and settings (default), unticked = library only.
        /// </summary>
        public OsuCheckbox ReplaceSettingsCheckbox { get; private set; } = null!;

        public Bindable<bool> ReplaceSettings { get; } = new BindableBool(true);

        /// <summary>
        /// What the check found: how the files are added, or why there can't be an import. Also where errors show up.
        /// </summary>
        public OsuTextFlowContainer StatusText { get; private set; } = null!;

        [Resolved]
        private OsuGameBase game { get; set; } = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private IDialogOverlay? dialogOverlay { get; set; }

        [Resolved]
        private INotificationOverlay? notifications { get; set; }

        /// <summary>
        /// Tests cache a fake; the game uses the real engine.
        /// </summary>
        [Resolved]
        private IOfficialClientSync? cachedSync { get; set; }

        private IOfficialClientSync sync = null!;

        private RealmAccess realm = null!;

        private OfficialSyncCheckResult? check;

        /// <summary>
        /// Cancelled when the screen is left: skipping the step stops a running import.
        /// </summary>
        private CancellationTokenSource? cancellationSource;

        [BackgroundDependencyLoader]
        private void load(GameHost host, Storage storage, RealmAccess realm)
        {
            this.realm = realm;
            sync = cachedSync ?? new OfficialClientSync(host, storage, realm);

            Content.Children = new Drawable[]
            {
                new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: CONTENT_FONT_SIZE))
                {
                    Colour = OverlayColourProvider.Content1,
                    Text = "Your official osu!lazer client was found. Import its library to have all your maps here right away. "
                           + "The import copies the library and doesn't change the official client.",
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                },
                StatusText = new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: CONTENT_FONT_SIZE))
                {
                    Colour = OverlayColourProvider.Content1,
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                },
                ReplaceSettingsCheckbox = new OsuCheckbox
                {
                    LabelText = REPLACE_SETTINGS_TEXT,
                    Current = ReplaceSettings,
                },
                ImportButton = new ProgressRoundedButton
                {
                    Size = new Vector2(400, 50),
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Text = IMPORT_BUTTON_TEXT,
                    Enabled = { Value = false },
                    Action = confirmImport,
                },
                new OsuTextFlowContainer(cp => cp.Font = OsuFont.Default.With(size: CONTENT_FONT_SIZE))
                {
                    Colour = OverlayColourProvider.Content2,
                    Text = $"You can skip this and import later: Settings → Maintenance → {OfficialClientSyncSettings.BUTTON_TEXT}.",
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                },
            };
        }

        /// <summary>
        /// Whether the first-run setup shows this screen: the official client has a library and this client's library is empty.
        /// Called while the first-run setup loads (not on the update thread).
        /// </summary>
        public static bool ShouldOffer(IOfficialClientSync sync, RealmAccess realm)
            => realm.Run(isLibraryEmpty) && sync.HasOfficialLibrary();

        /// <summary>
        /// Nothing the import would erase: no maps, scores, own skins or collections.
        /// Protected sets don't count: the intro's song is imported as one on the first start, and again after the import.
        /// </summary>
        private static bool isLibraryEmpty(Realms.Realm r)
            => !r.All<BeatmapSetInfo>().Any(s => !s.DeletePending && !s.Protected)
               && !r.All<ScoreInfo>().Any(s => !s.DeletePending)
               && !r.All<SkinInfo>().Any(s => !s.Protected && !s.DeletePending)
               && !r.All<BeatmapCollection>().Any();

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);
            runCheck();
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            base.OnResuming(e);
            runCheck();
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            cancel();
            base.OnSuspending(e);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            cancel();
            return base.OnExiting(e);
        }

        private void runCheck()
        {
            var token = renewCancellation();

            check = null;
            ImportButton.Enabled.Value = false;
            StatusText.Text = "Checking the official osu!lazer client...";

            Task.Run(() => sync.Check(token), token).ContinueWith(t => Schedule(() =>
            {
                if (t.IsCanceled || token.IsCancellationRequested)
                    return;

                if (t.Exception != null)
                {
                    Logger.Error(t.Exception, "The official osu!lazer client couldn't be checked.", LoggingTarget.Database);
                    StatusText.Text = "The official osu!lazer client couldn't be checked.";
                    return;
                }

                showCheck(t.GetResultSafely());
            }), CancellationToken.None);
        }

        private void showCheck(OfficialSyncCheckResult result)
        {
            if (!result.IsPossible)
            {
                showNotPossible(result.NotPossibleReason!);
                return;
            }

            check = result;

            if (result.NeedsCopy)
            {
                string free = result.FreeSpace is long freeSpace ? $", {OfficialClientSync.FormatSize(freeSpace)} free" : string.Empty;
                StatusText.Text = "Your official library is on another drive, so its files can't be linked and will be copied: "
                                  + $"{OfficialClientSync.FormatSize(result.FilesSize)} to copy{free}.";
                ImportButton.Text = COPY_BUTTON_TEXT;
            }
            else
            {
                StatusText.Text = "The map files are linked, not copied, so the import takes little extra disk space.";
                ImportButton.Text = IMPORT_BUTTON_TEXT;
            }

            ImportButton.Enabled.Value = true;
        }

        private void showNotPossible(string reason)
        {
            check = null;
            StatusText.Text = $"{reason} You can skip this step.";
            ImportButton.Enabled.Value = false;
        }

        /// <summary>
        /// The library was empty when the setup opened, but maps may have been added since, e.g. the tutorial or recommended maps from
        /// "Obtaining beatmaps" before stepping back here. Then the import would erase them: ask first, with the sync button's warning.
        /// </summary>
        private void confirmImport()
        {
            if (check == null || realm.Run(isLibraryEmpty))
            {
                runImport();
                return;
            }

            pushDialog(new SyncWithOfficialClientDialog(check, replaceSettings =>
            {
                ReplaceSettings.Value = replaceSettings;
                runImport();
            }, () => abort(null), ReplaceSettings.Value));
        }

        /// <summary>
        /// Prepares the import and links the files, then asks to restart. Called again by Retry.
        /// </summary>
        private void runImport()
        {
            if (check == null)
            {
                ImportButton.Abort();
                return;
            }

            var importCheck = check;
            var token = renewCancellation();

            StatusText.Text = "Importing...";

            var progress = new Progress<OfficialSyncLinkProgress>(p => Schedule(() => ImportButton.SetProgress(p.Fraction, false)));

            OfficialSyncFlow.RunAsync(sync, importCheck.NeedsCopy, ReplaceSettings.Value, progress, token).ContinueWith(t => Schedule(() =>
            {
                var result = t.GetResultSafely();

                switch (result.Status)
                {
                    case OfficialSyncRunStatus.Ready:
                        pushDialog(OfficialSyncFlow.CreateRestartDialog(game, sync, notifications, true, () =>
                        {
                            // The imported library comes with the official client's key bindings, skins and ruleset settings: the rest of
                            // the setup isn't needed. Set before the exit, so it's saved with the game's settings.
                            config.SetValue(OsuSetting.ShowFirstRunSetup, false);
                            ImportButton.Complete();
                            StatusText.Text = "The import is applied when the game starts again.";
                        }, () => abort("The import was cancelled. Nothing in this client has changed."),
                            // Cancelled from the notification after all: the setup isn't done.
                            () => config.SetValue(OsuSetting.ShowFirstRunSetup, true)));
                        return;

                    case OfficialSyncRunStatus.Cancelled:
                        abort(null);
                        return;

                    case OfficialSyncRunStatus.CloseOfficialClient:
                        pushDialog(new CloseOfficialClientDialog(runImport, () => abort("The official library couldn't be read. Nothing in this client has changed.")));
                        return;

                    case OfficialSyncRunStatus.NotPossible:
                        ImportButton.Abort();
                        showNotPossible(result.Message!);
                        return;

                    case OfficialSyncRunStatus.NeedsCopy:
                        // Links worked when checked, but not now: the copy button asks for the agreement to copy.
                        ImportButton.Abort();
                        showCheck(importCheck with { NeedsCopy = true });
                        return;

                    default:
                        Logger.Error(result.Exception, result.Message!, LoggingTarget.Database);
                        abort($"{result.Message} Nothing in this client has changed.");
                        return;
                }
            }), CancellationToken.None);
        }

        /// <summary>
        /// Back to the state before the import button was pressed, with a message if given.
        /// </summary>
        private void abort(string? message)
        {
            ImportButton.Abort();

            if (check != null)
                showCheck(check);

            if (message != null)
                StatusText.Text = message;
        }

        private void pushDialog(PopupDialog dialog)
        {
            if (dialogOverlay == null)
            {
                sync.CancelPending();
                abort(null);
                return;
            }

            dialogOverlay.Push(dialog);
        }

        private CancellationToken renewCancellation()
        {
            cancel();
            cancellationSource = new CancellationTokenSource();
            return cancellationSource.Token;
        }

        /// <summary>
        /// Not disposed: a running check or import may still hold its token.
        /// </summary>
        private void cancel()
        {
            cancellationSource?.Cancel();
            cancellationSource = null;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            cancel();
        }
    }
}
