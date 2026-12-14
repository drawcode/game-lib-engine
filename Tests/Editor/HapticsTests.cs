using System.Collections.Generic;

using NUnit.Framework;

using UnityEngine;

using Engine.Utility;

namespace Engine.Utility.Tests {

    public class HapticsTests {

        private List<HapticKind> played;
        private float now;
        private bool hadKey;
        private int savedValue;

        [SetUp]
        public void SetUp() {
            hadKey = PlayerPrefs.HasKey(Haptics.EnabledKey);
            savedValue = PlayerPrefs.GetInt(Haptics.EnabledKey, 1);
            PlayerPrefs.DeleteKey(Haptics.EnabledKey);

            Haptics.Reset();
            played = new List<HapticKind>();
            now = 100f;
            Haptics.Backend = k => played.Add(k);
            Haptics.Clock = () => now;
        }

        [TearDown]
        public void TearDown() {
            Haptics.Reset();
            if (hadKey) {
                PlayerPrefs.SetInt(Haptics.EnabledKey, savedValue);
            }
            else {
                PlayerPrefs.DeleteKey(Haptics.EnabledKey);
            }
        }

        [Test]
        public void EnabledDefaultsOn() {
            Assert.IsTrue(Haptics.Enabled);
        }

        [Test]
        public void EnabledPersistsInPlayerPrefs() {
            Haptics.Enabled = false;
            Assert.AreEqual(0, PlayerPrefs.GetInt(Haptics.EnabledKey, 1));

            Haptics.Reset();
            Assert.IsFalse(Haptics.Enabled);

            Haptics.Enabled = true;
            Haptics.Reset();
            Assert.IsTrue(Haptics.Enabled);
        }

        [Test]
        public void DisabledPlaysNothing() {
            Haptics.Enabled = false;
            Haptics.Backend = k => played.Add(k);
            Haptics.Clock = () => now;
            Haptics.Play(HapticKind.Heavy);
            Assert.AreEqual(0, played.Count);
        }

        [Test]
        public void SupportedIsFalseInEditor() {
            Assert.IsFalse(Haptics.Supported);
        }

        [Test]
        public void SameKindWithinIntervalIsDropped() {
            Haptics.Play(HapticKind.Light);
            now += 0.02f;
            Haptics.Play(HapticKind.Light);
            Assert.AreEqual(1, played.Count);

            now += 0.06f;
            Haptics.Play(HapticKind.Light);
            Assert.AreEqual(2, played.Count);
        }

        [Test]
        public void HeavyIntervalIsLongerThanLight() {
            Haptics.Play(HapticKind.Heavy);
            now += 0.1f;
            Haptics.Play(HapticKind.Heavy);
            Assert.AreEqual(1, played.Count);

            now += 0.05f;
            Haptics.Play(HapticKind.Heavy);
            Assert.AreEqual(2, played.Count);
        }

        [Test]
        public void WeakerKindAfterStrongerInWindowIsDropped() {
            Haptics.Play(HapticKind.Heavy);
            now += 0.06f;
            Haptics.Play(HapticKind.Light);
            Assert.AreEqual(new[] { HapticKind.Heavy }, played.ToArray());
        }

        [Test]
        public void StrongerKindInWindowWins() {
            Haptics.Play(HapticKind.Light);
            now += 0.03f;
            Haptics.Play(HapticKind.Heavy);
            Assert.AreEqual(new[] { HapticKind.Light, HapticKind.Heavy }, played.ToArray());
        }

        [Test]
        public void WeakerKindPlaysAfterStrongerWindowExpires() {
            Haptics.Play(HapticKind.Heavy);
            now += 0.13f;
            Haptics.Play(HapticKind.Light);
            Assert.AreEqual(2, played.Count);
        }

        [Test]
        public void BurstIsBounded() {
            for (int i = 0; i < 100; i++) {
                Haptics.Play(HapticKind.Light);
                now += 0.001f;
            }
            Assert.LessOrEqual(played.Count, 3);
        }

        [Test]
        public void PatternNamesMapToKinds() {
            Assert.AreEqual(HapticKind.Selection, Haptics.ParsePattern("haptic.selection"));
            Assert.AreEqual(HapticKind.Light, Haptics.ParsePattern("haptic.light"));
            Assert.AreEqual(HapticKind.Medium, Haptics.ParsePattern("haptic.medium"));
            Assert.AreEqual(HapticKind.Heavy, Haptics.ParsePattern("haptic.heavy"));
            Assert.AreEqual(HapticKind.Success, Haptics.ParsePattern("haptic.success"));
            Assert.AreEqual(HapticKind.Warning, Haptics.ParsePattern("haptic.warning"));
            Assert.AreEqual(HapticKind.Failure, Haptics.ParsePattern("haptic.failure"));
        }

        [Test]
        public void BareWordsAndCaseMap() {
            Assert.AreEqual(HapticKind.Heavy, Haptics.ParsePattern("heavy"));
            Assert.AreEqual(HapticKind.Success, Haptics.ParsePattern("Haptic.Success"));
        }

        [Test]
        public void UnknownPatternIsMedium() {
            Assert.AreEqual(HapticKind.Medium, Haptics.ParsePattern("haptic.nope"));
            Assert.AreEqual(HapticKind.Medium, Haptics.ParsePattern(""));
            Assert.AreEqual(HapticKind.Medium, Haptics.ParsePattern(null));
        }
    }
}
