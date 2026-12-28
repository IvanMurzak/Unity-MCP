/*
┌─────────────────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)                        │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-AI-Timeline)       │
│  Copyright (c) 2026 Ivan Murzak                                             │
│  Licensed under the MIT License.                                            │
│  See the LICENSE file in the project root for more information.             │
└─────────────────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Timeline;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Rql.Timelines
{
    using TimelineClip = UnityEngine.Timeline.TimelineClip;

    /// <summary>A clip returns its own mix curves: a change of a key goes through the clip's member, with Undo.</summary>
    public class TimelineClipCurveTests : TimelineTestBase
    {
        [TestCase("mixInCurve")]
        [TestCase("mixOutCurve")]
        public void AKeyOfAMixCurveIsChangedIsDirtyAndUndoable(string member)
        {
            AnimationCurve Curve(TimelineClip c) => member == "mixInCurve" ? c.mixInCurve : c.mixOutCurve;
            var track = AddTrack<AnimationTrack>("Hero");
            var clip = track.CreateClip(AnimationAsset("Walk", 4f));
            clip.mixInCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
            clip.mixOutCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
            Undo.ClearAll();
            EditorUtility.ClearDirty(track);
            EditorUtility.ClearDirty(Timeline);
            Ok(A + $" | get tracks | get clips | set {member}.keys[1].value = 0.5");
            Assert.AreEqual(0.5f, Curve(clip).keys[1].value);
            Assert.IsTrue(EditorUtility.IsDirty(track));
            Assert.IsTrue(EditorUtility.IsDirty(Timeline));
            Undo.PerformUndo();
            var restored = Timeline.GetRootTracks().First(t => t.name == "Hero").GetClips().Single();
            Assert.AreEqual(1f, Curve(restored).keys[1].value);
        }
    }
}
