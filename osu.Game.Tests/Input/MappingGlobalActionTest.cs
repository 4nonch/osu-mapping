// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.Input.Bindings;

namespace osu.Game.Tests.Input
{
    /// <summary>
    /// Key bindings are stored by <see cref="GlobalAction"/> number, so the fork's actions must not shift the official ones.
    /// </summary>
    [TestFixture]
    public class MappingGlobalActionTest
    {
        [Test]
        public void TestOfficialNumbersAreNotShifted()
        {
            int[] official = Enum.GetValues<GlobalAction>().Select(a => (int)a).Where(n => n < 1000).ToArray();

            Assert.That((int)GlobalAction.ToggleChat, Is.Zero);
            Assert.That(official, Is.EqualTo(Enumerable.Range(0, official.Length)));
        }

        [Test]
        public void TestForkNumbers()
        {
            Assert.That((int)GlobalAction.EditorCloneTimingPointToCurrentTime, Is.EqualTo(1000));
            Assert.That((int)GlobalAction.EditorCloneTimingPointToCurrentTimeKeepingNextBarLine, Is.EqualTo(1001));
            Assert.That((int)GlobalAction.EditorMoveSelectedTimingPointEarlier, Is.EqualTo(1002));
            Assert.That((int)GlobalAction.EditorMoveSelectedTimingPointLater, Is.EqualTo(1003));
            Assert.That((int)GlobalAction.EditorPlaybackSpeed25, Is.EqualTo(1004));
            Assert.That((int)GlobalAction.EditorPlaybackSpeed50, Is.EqualTo(1005));
            Assert.That((int)GlobalAction.EditorPlaybackSpeed75, Is.EqualTo(1006));
            Assert.That((int)GlobalAction.EditorPlaybackSpeed100, Is.EqualTo(1007));
        }

        [Test]
        public void TestForkActionsHaveDefaultKeysInEditorCategory()
        {
            var fork = Enum.GetValues<GlobalAction>().Where(a => (int)a >= 1000).ToArray();

            Assert.That(fork, Is.SubsetOf(GlobalActionContainer.GetGlobalActionsFor(GlobalActionCategory.Editor)));
            Assert.That(fork, Is.SubsetOf(new GlobalActionContainer(null).DefaultKeyBindings.Select(b => (GlobalAction)b.Action)));
        }
    }
}
