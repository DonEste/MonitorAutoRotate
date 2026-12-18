// Tests for the settings and the invert-rotation option (v1.2.0).
using System;
using System.Collections.Generic;

namespace MonitorAutoRotate.Tests
{
    public static class SettingsTests
    {
        [Test]
        public static void No_file_gives_defaults()
        {
            var s = Settings.Parse(null, null);
            Assert.False(s.InvertRotation, "InvertRotation default");
            Assert.Equal(1500, s.PollIntervalMs, "default interval");
        }

        [Test]
        public static void Reads_values_comments_and_case_insensitive_keys()
        {
            var warnings = new List<string>();
            var s = Settings.Parse("# comment\r\n; another\r\n[section]\r\n\r\ninvertrotation = TRUE\nPollIntervalMs=3000\n",
                                   delegate(string m) { warnings.Add(m); });
            Assert.True(s.InvertRotation, "InvertRotation");
            Assert.Equal(3000, s.PollIntervalMs, "interval");
            Assert.Equal(0, warnings.Count, "no warnings");
        }

        [Test]
        public static void Accepts_word_and_numeric_booleans()
        {
            Assert.True(Settings.Parse("InvertRotation=yes", null).InvertRotation, "yes");
            Assert.True(Settings.Parse("InvertRotation=1", null).InvertRotation, "1");
            Assert.False(Settings.Parse("InvertRotation=no", null).InvertRotation, "no");
        }

        [Test]
        public static void Invalid_values_warn_and_keep_defaults()
        {
            var warnings = new List<string>();
            Action<string> w = delegate(string m) { warnings.Add(m); };
            var s = Settings.Parse("InvertRotation=maybe\nPollIntervalMs=10\nPollIntervalMs=abc\nFoo=1\nno equals sign\n", w);
            Assert.False(s.InvertRotation, "InvertRotation keeps default");
            Assert.Equal(1500, s.PollIntervalMs, "interval keeps default");
            Assert.Equal(5, warnings.Count, "one warning per bad line");
            Assert.True(warnings[0].Contains("line 1"), "names the line");
        }

        [Test]
        public static void Interval_limits_are_inclusive()
        {
            Assert.Equal(500, Settings.Parse("PollIntervalMs=500", null).PollIntervalMs, "minimum");
            Assert.Equal(60000, Settings.Parse("PollIntervalMs=60000", null).PollIntervalMs, "maximum");
            Assert.Equal(1500, Settings.Parse("PollIntervalMs=60001", null).PollIntervalMs, "above the maximum");
        }

        [Test]
        public static void Invert_swaps_only_90_and_270()
        {
            Orientation o;
            Assert.True(OrientationMap.TryFromSensor(1, true, out o) && o == Orientation.Landscape, "1 -> 0°");
            Assert.True(OrientationMap.TryFromSensor(2, true, out o) && o == Orientation.PortraitFlipped, "2 -> 270°");
            Assert.True(OrientationMap.TryFromSensor(3, true, out o) && o == Orientation.LandscapeFlipped, "3 -> 180°");
            Assert.True(OrientationMap.TryFromSensor(4, true, out o) && o == Orientation.Portrait, "4 -> 90°");
            Assert.False(OrientationMap.TryFromSensor(0xFF, true, out o), "0xFF still invalid");
        }

        [Test]
        public static void Engine_applies_inverted_mapping()
        {
            const string D = @"\\.\DISPLAY1";
            var s = new FakeSensors().Set(D, 2);
            var d = new FakeDisplays().Add(D, Orientation.Landscape);
            var e = new RotationEngine(s, d, 2);
            e.InvertRotation = true;
            e.Tick(false); e.Tick(false);
            Assert.Equal(Orientation.PortraitFlipped, d.Modes[D].Orientation, "ends at 270°");
            Assert.True(e.StatusSnapshot()[D] == Orientation.PortraitFlipped, "the status uses the same mapping");
        }
    }
}
