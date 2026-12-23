// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;

namespace osu.Game.Screens.Edit
{
    /// <summary>
    /// Lets the editor add to a change right before it becomes an undo step.
    /// </summary>
    public partial class BeatmapEditorChangeHandlerWithCommitHook : BeatmapEditorChangeHandler
    {
        /// <summary>
        /// Raised before a state is stored, on SaveState and at the end of a transaction, never during undo/redo.
        /// Changes made here land in the same undo step.
        /// </summary>
        public event Action? Committing;

        /// <summary>
        /// Raised right before undo/redo changes the beatmap.
        /// </summary>
        public event Action? Restoring;

        private bool restoring;
        private bool committing;

        public BeatmapEditorChangeHandlerWithCommitHook(EditorBeatmap editorBeatmap)
            : base(editorBeatmap)
        {
        }

        protected override void UpdateState()
        {
            if (!restoring)
            {
                // a save asked for by the handlers' own changes: stored once, right after.
                if (committing)
                    return;

                committing = true;

                try
                {
                    Committing?.Invoke();
                }
                finally
                {
                    committing = false;
                }
            }

            base.UpdateState();
        }

        protected override void ApplyStateChange(byte[] previousState, byte[] newState)
        {
            restoring = true;

            try
            {
                Restoring?.Invoke();
                base.ApplyStateChange(previousState, newState);
            }
            finally
            {
                restoring = false;
            }
        }
    }
}
