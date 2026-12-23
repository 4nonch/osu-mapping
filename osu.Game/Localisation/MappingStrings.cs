// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;

namespace osu.Game.Localisation
{
    /// <summary>
    /// All strings the fork adds. Kept out of the official string classes, where upstream's additions would conflict.
    /// </summary>
    public static class MappingStrings
    {
        private const string prefix = @"osu.Game.Resources.Localisation.Mapping";

        /// <summary>
        /// "Clone timing point to current time"
        /// </summary>
        public static LocalisableString EditorCloneTimingPointToCurrentTime => new TranslatableString(getKey(@"editor_clone_timing_point_to_current_time"), @"Clone timing point to current time");

        /// <summary>
        /// "Clone timing point to current time, keeping next bar line"
        /// </summary>
        public static LocalisableString EditorCloneTimingPointToCurrentTimeKeepingNextBarLine => new TranslatableString(getKey(@"editor_clone_timing_point_to_current_time_keeping_next_bar_line"), @"Clone timing point to current time, keeping next bar line");

        /// <summary>
        /// "Move selected timing point 1ms earlier"
        /// </summary>
        public static LocalisableString EditorMoveSelectedTimingPointEarlier => new TranslatableString(getKey(@"editor_move_selected_timing_point_earlier"), @"Move selected timing point 1ms earlier");

        /// <summary>
        /// "Move selected timing point 1ms later"
        /// </summary>
        public static LocalisableString EditorMoveSelectedTimingPointLater => new TranslatableString(getKey(@"editor_move_selected_timing_point_later"), @"Move selected timing point 1ms later");

        /// <summary>
        /// "Set playback speed to 25%"
        /// </summary>
        public static LocalisableString EditorPlaybackSpeed25 => new TranslatableString(getKey(@"editor_playback_speed_25"), @"Set playback speed to 25%");

        /// <summary>
        /// "Set playback speed to 50%"
        /// </summary>
        public static LocalisableString EditorPlaybackSpeed50 => new TranslatableString(getKey(@"editor_playback_speed_50"), @"Set playback speed to 50%");

        /// <summary>
        /// "Set playback speed to 75%"
        /// </summary>
        public static LocalisableString EditorPlaybackSpeed75 => new TranslatableString(getKey(@"editor_playback_speed_75"), @"Set playback speed to 75%");

        /// <summary>
        /// "Reset playback speed to 100%"
        /// </summary>
        public static LocalisableString EditorPlaybackSpeed100 => new TranslatableString(getKey(@"editor_playback_speed_100"), @"Reset playback speed to 100%");

        /// <summary>
        /// "Allow playback speed adjustment in timing mode"
        /// </summary>
        public static LocalisableString AllowPlaybackSpeedInTimingMode => new TranslatableString(getKey(@"allow_playback_speed_in_timing_mode"), @"Allow playback speed adjustment in timing mode");

        /// <summary>
        /// "Keep scroll speed on BPM changes (this difficulty)"
        /// </summary>
        public static LocalisableString KeepScrollSpeedOnBpmChanges => new TranslatableString(getKey(@"keep_scroll_speed_on_bpm_changes"), @"Keep scroll speed on BPM changes (this difficulty)");

        /// <summary>
        /// "Hit object size"
        /// </summary>
        public static LocalisableString TimelineHitObjectSize => new TranslatableString(getKey(@"timeline_hit_object_size"), @"Hit object size");

        /// <summary>
        /// "Hit object opacity"
        /// </summary>
        public static LocalisableString TimelineHitObjectOpacity => new TranslatableString(getKey(@"timeline_hit_object_opacity"), @"Hit object opacity");

        /// <summary>
        /// "Playfield waveform opacity (mania)"
        /// </summary>
        public static LocalisableString PlayfieldWaveformOpacity => new TranslatableString(getKey(@"playfield_waveform_opacity"), @"Playfield waveform opacity (mania)");

        private static string getKey(string key) => $@"{prefix}:{key}";
    }
}
