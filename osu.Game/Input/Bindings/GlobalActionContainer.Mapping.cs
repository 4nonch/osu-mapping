// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Framework.Input.Bindings;

namespace osu.Game.Input.Bindings
{
    public partial class GlobalActionContainer
    {
        /// <summary>
        /// Default keys of the fork's own editor actions. Kept out of the official list, where upstream's additions would conflict.
        /// </summary>
        private static IEnumerable<KeyBinding> mappingEditorKeyBindings => new[]
        {
            new KeyBinding(new[] { InputKey.A }, GlobalAction.EditorMoveSelectedTimingPointEarlier),
            new KeyBinding(new[] { InputKey.D }, GlobalAction.EditorMoveSelectedTimingPointLater),
            new KeyBinding(new[] { InputKey.Shift, InputKey.T }, GlobalAction.EditorCloneTimingPointToCurrentTime),
            new KeyBinding(new[] { InputKey.Shift, InputKey.Alt, InputKey.T }, GlobalAction.EditorCloneTimingPointToCurrentTimeKeepingNextBarLine),
            new KeyBinding(new[] { InputKey.Alt, InputKey.Number1 }, GlobalAction.EditorPlaybackSpeed25),
            new KeyBinding(new[] { InputKey.Alt, InputKey.Number2 }, GlobalAction.EditorPlaybackSpeed50),
            new KeyBinding(new[] { InputKey.Alt, InputKey.Number3 }, GlobalAction.EditorPlaybackSpeed75),
            new KeyBinding(new[] { InputKey.Alt, InputKey.Tilde }, GlobalAction.EditorPlaybackSpeed100),
        };
    }
}
