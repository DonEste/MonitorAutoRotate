using System;
using System.Collections.Generic;

namespace MonitorAutoRotate.Tests
{
    public static class OrientationMapTests
    {
        [Test]
        public static void Sensor_values_1_to_4_map_to_windows_orientations()
        {
            Orientation o;
            Assert.True(OrientationMap.TryFromSensor(1, out o) && o == Orientation.Landscape, "1 -> 0°");
            Assert.True(OrientationMap.TryFromSensor(2, out o) && o == Orientation.Portrait, "2 -> 90°");
            Assert.True(OrientationMap.TryFromSensor(3, out o) && o == Orientation.LandscapeFlipped, "3 -> 180°");
            Assert.True(OrientationMap.TryFromSensor(4, out o) && o == Orientation.PortraitFlipped, "4 -> 270°");
        }

        [Test]
        public static void Invalid_sensor_values_are_rejected()
        {
            Orientation o;
            foreach (int v in new[] { -2, -1, 0, 5, 0xFF, int.MaxValue })
                Assert.False(OrientationMap.TryFromSensor(v, out o), "value " + v + " must be invalid");
        }

        [Test]
        public static void IsPortrait_only_for_90_and_270()
        {
            Assert.False(OrientationMap.IsPortrait(Orientation.Landscape), "0°");
            Assert.True(OrientationMap.IsPortrait(Orientation.Portrait), "90°");
            Assert.False(OrientationMap.IsPortrait(Orientation.LandscapeFlipped), "180°");
            Assert.True(OrientationMap.IsPortrait(Orientation.PortraitFlipped), "270°");
        }

        [Test]
        public static void Rotate_landscape_to_portrait_swaps_width_and_height()
        {
            var r = OrientationMap.Rotate(new DisplayMode(Orientation.Landscape, 2560, 1440), Orientation.Portrait);
            Assert.Equal(Orientation.Portrait, r.Orientation, "orientation");
            Assert.Equal(1440, r.Width, "width");
            Assert.Equal(2560, r.Height, "height");
        }

        [Test]
        public static void Rotate_portrait_to_landscape_swaps_back()
        {
            var r = OrientationMap.Rotate(new DisplayMode(Orientation.PortraitFlipped, 1440, 2560), Orientation.Landscape);
            Assert.Equal(2560, r.Width, "width");
            Assert.Equal(1440, r.Height, "height");
        }

        [Test]
        public static void Rotate_within_same_axis_keeps_size()
        {
            var a = OrientationMap.Rotate(new DisplayMode(Orientation.Portrait, 1440, 2560), Orientation.PortraitFlipped);
            Assert.Equal(1440, a.Width, "90->270 width");
            Assert.Equal(2560, a.Height, "90->270 height");
            var b = OrientationMap.Rotate(new DisplayMode(Orientation.Landscape, 2560, 1440), Orientation.LandscapeFlipped);
            Assert.Equal(2560, b.Width, "0->180 width");
            Assert.Equal(1440, b.Height, "0->180 height");
        }

        [Test]
        public static void Describe_gives_readable_names()
        {
            Assert.Equal("Portrait (90°)", OrientationMap.Describe(Orientation.Portrait), "90°");
            Assert.Equal("Unknown", OrientationMap.Describe((Orientation)9), "out of range");
        }
    }

    public static class DebouncerTests
    {
        [Test]
        public static void One_read_is_not_stable_two_equal_reads_are()
        {
            var d = new Debouncer(2);
            Assert.False(d.Update("A", 1), "1st read");
            Assert.True(d.Update("A", 1), "2nd equal read");
            Assert.True(d.Update("A", 1), "3rd equal read stays stable");
        }

        [Test]
        public static void A_different_value_restarts_the_count()
        {
            var d = new Debouncer(2);
            d.Update("A", 1); d.Update("A", 1);
            Assert.False(d.Update("A", 2), "change to 2");
            Assert.False(d.Update("A", 1), "back to 1 restarts");
            Assert.True(d.Update("A", 1), "1 stable again");
        }

        [Test]
        public static void Keys_are_independent()
        {
            var d = new Debouncer(2);
            d.Update("A", 1);
            Assert.False(d.Update("B", 1), "B starts from zero");
            Assert.True(d.Update("A", 1), "A is not affected by B");
        }

        [Test]
        public static void Retain_forgets_missing_keys()
        {
            var d = new Debouncer(2);
            d.Update("A", 1); d.Update("B", 1);
            d.Retain(new List<string> { "A" });
            Assert.Equal(1, d.TrackedCount, "remaining keys");
            Assert.False(d.Update("B", 1), "forgotten B starts over");
        }

        [Test]
        public static void Requires_at_least_one_read()
        {
            Assert.Throws<ArgumentOutOfRangeException>(delegate { new Debouncer(0); }, "Debouncer(0)");
        }
    }

    public static class RotationEngineTests
    {
        const string D1 = @"\\.\DISPLAY24";
        const string D2 = @"\\.\DISPLAY25";

        static RotationEngine NewEngine(FakeSensors s, FakeDisplays d, FakeClock c, List<string> log)
        {
            return new RotationEngine(s, d, 2, c.Get, delegate(string m) { log.Add(m); });
        }

        static RotationEngine NewEngine(FakeSensors s, FakeDisplays d, FakeClock c)
        {
            return NewEngine(s, d, c, new List<string>());
        }

        [Test]
        public static void Rotates_only_after_two_stable_reads()
        {
            var s = new FakeSensors().Set(D1, 2);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            var e = NewEngine(s, d, new FakeClock());
            Assert.Equal(0, e.Tick(false).Count, "1st pass does not rotate");
            var ev = e.Tick(false);
            Assert.Equal(1, ev.Count, "2nd pass rotates");
            Assert.True(ev[0].Success, "success");
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "ends in portrait");
            Assert.Equal(1440, d.Modes[D1].Width, "width swapped");
        }

        [Test]
        public static void Does_nothing_when_already_matching()
        {
            var s = new FakeSensors().Set(D1, 1);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            var e = NewEngine(s, d, new FakeClock());
            for (int i = 0; i < 5; i++) e.Tick(false);
            Assert.Equal(0, d.SetCalls.Count, "no Set calls");
            Assert.Equal(0, d.CommitCount, "no Commit");
        }

        [Test]
        public static void Respects_manual_orientation_until_the_sensor_changes()
        {
            // QA-1: the user rotates the display in Windows by hand; the monitor stays as it is.
            var s = new FakeSensors().Set(D1, 1);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            var c = new FakeClock();
            var e = NewEngine(s, d, c);
            e.Tick(false); e.Tick(false);
            d.Add(D1, Orientation.Portrait);   // manual change
            for (int i = 0; i < 5; i++) { c.Advance(TimeSpan.FromSeconds(10)); e.Tick(false); }
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "does not revert the manual change");
            Assert.Equal(0, d.SetCalls.Count, "no Set calls");

            s.Set(D1, 3);   // now the monitor really is rotated
            e.Tick(false); e.Tick(false);
            Assert.Equal(Orientation.LandscapeFlipped, d.Modes[D1].Orientation, "follows the sensor when it changes");
        }

        [Test]
        public static void Failed_rotation_is_not_retried_during_backoff()
        {
            var s = new FakeSensors().Set(D1, 2);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            d.FailSets = true;
            var c = new FakeClock();
            var e = NewEngine(s, d, c);
            e.Tick(false); e.Tick(false);
            Assert.Equal(1, d.SetCalls.Count, "first attempt");
            for (int i = 0; i < 10; i++) { c.Advance(TimeSpan.FromSeconds(5)); e.Tick(false); }   // 50 s
            Assert.Equal(1, d.SetCalls.Count, "no retries before 60 s");
            c.Advance(TimeSpan.FromSeconds(15));
            e.Tick(false);
            Assert.Equal(2, d.SetCalls.Count, "retries after the backoff");
        }

        [Test]
        public static void Failed_rotation_event_reports_error_code()
        {
            var s = new FakeSensors().Set(D1, 2);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            d.FailSets = true;
            var e = NewEngine(s, d, new FakeClock());
            e.Tick(false);
            var ev = e.Tick(false);
            Assert.False(ev[0].Success, "failure");
            Assert.Equal(-2, ev[0].ResultCode, "code");
            Assert.Equal(Orientation.Landscape, d.Modes[D1].Orientation, "unchanged");
        }

        [Test]
        public static void A_new_target_after_a_failure_is_tried_but_respects_min_interval()
        {
            var s = new FakeSensors().Set(D1, 2);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            d.FailSets = true;
            var c = new FakeClock();
            var e = NewEngine(s, d, c);
            e.Tick(false); e.Tick(false);
            d.FailSets = false;
            s.Set(D1, 4);
            e.Tick(false); e.Tick(false);
            Assert.Equal(1, d.SetCalls.Count, "3 s minimum interval");
            c.Advance(TimeSpan.FromSeconds(4));
            e.Tick(false);
            Assert.Equal(2, d.SetCalls.Count, "new target is tried");
            Assert.Equal(Orientation.PortraitFlipped, d.Modes[D1].Orientation, "ends at 270°");
        }

        [Test]
        public static void Invalid_reading_does_not_rotate_and_shows_no_reading()
        {
            var s = new FakeSensors().Set(D1, 0xFF);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            var e = NewEngine(s, d, new FakeClock());
            e.Tick(false); e.Tick(false);
            Assert.Equal(0, d.SetCalls.Count, "no Set");
            var st = e.StatusSnapshot();
            Assert.True(st.ContainsKey(D1) && !st[D1].HasValue, "status = no reading");
        }

        [Test]
        public static void An_error_in_one_display_does_not_stop_the_others()
        {
            var s = new FakeSensors().Set(D1, 2).Set(D2, 2);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape).Add(D2, Orientation.Landscape);
            d.ThrowFor = D1;
            var log = new List<string>();
            var e = NewEngine(s, d, new FakeClock(), log);
            e.Tick(false); e.Tick(false);
            Assert.Equal(Orientation.Portrait, d.Modes[D2].Orientation, "D2 still rotates");
            Assert.True(log.Count > 0 && log[0].Contains("unexpected error"), "the error is logged");
        }

        [Test]
        public static void Several_rotations_are_committed_once()
        {
            var s = new FakeSensors().Set(D1, 2).Set(D2, 2);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape).Add(D2, Orientation.Landscape);
            var e = NewEngine(s, d, new FakeClock());
            e.Tick(false); e.Tick(false);
            Assert.Equal(2, d.SetCalls.Count, "two Set calls");
            Assert.Equal(1, d.CommitCount, "a single Commit");
        }

        [Test]
        public static void Display_that_disappears_is_forgotten_and_resynced_on_return()
        {
            // QA-3: re-docking. On return, Windows may restore an old orientation.
            var s = new FakeSensors().Set(D1, 2);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            var c = new FakeClock();
            var e = NewEngine(s, d, c);
            e.Tick(false); e.Tick(false);
            s.Remove(D1);
            e.Tick(false);
            Assert.False(e.StatusSnapshot().ContainsKey(D1), "status forgotten");
            d.Add(D1, Orientation.Landscape);   // Windows restored landscape
            s.Set(D1, 2);
            c.Advance(TimeSpan.FromSeconds(10));
            e.Tick(false); e.Tick(false);
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "gets resynchronized");
        }

        [Test]
        public static void Force_applies_immediately_and_ignores_previous_state()
        {
            var s = new FakeSensors().Set(D1, 2);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            var e = NewEngine(s, d, new FakeClock());
            Assert.Equal(1, e.Tick(true).Count, "rotates on the first pass");
            d.Add(D1, Orientation.Landscape);
            Assert.Equal(1, e.Tick(true).Count, "forces even if already applied");
        }

        [Test]
        public static void Unknown_display_in_windows_is_skipped()
        {
            var s = new FakeSensors().Set(D1, 2);
            var d = new FakeDisplays();   // Windows does not know the display
            var e = NewEngine(s, d, new FakeClock());
            e.Tick(false); e.Tick(false);
            Assert.Equal(0, d.SetCalls.Count, "no Set");
        }

        [Test]
        public static void Constructor_rejects_nulls()
        {
            var s = new FakeSensors(); var d = new FakeDisplays();
            Assert.Throws<ArgumentNullException>(delegate { new RotationEngine(null, d, 2); }, "sensors null");
            Assert.Throws<ArgumentNullException>(delegate { new RotationEngine(s, null, 2); }, "displays null");
        }
    }

    public static class LogTextTests
    {
        [Test]
        public static void Sanitize_removes_line_breaks_and_control_chars()
        {
            Assert.Equal("a b c", LogText.Sanitize("a\nb\tc"), "control");
            Assert.False(LogText.Sanitize("x\r\n2026-01-01 forged").Contains("\n"), "no line breaks");
            Assert.Equal("", LogText.Sanitize(null), "null");
        }

        [Test]
        public static void Format_describes_the_rotation()
        {
            var ev = new RotationEvent();
            ev.Device = @"\\.\DISPLAY24";
            ev.From = new DisplayMode(Orientation.Landscape, 2560, 1440);
            ev.To = new DisplayMode(Orientation.Portrait, 1440, 2560);
            ev.Success = true;
            Assert.Equal(@"\\.\DISPLAY24: Landscape (0°) -> Portrait (90°) (1440x2560) result=OK", LogText.Format(ev), "text");
            ev.Success = false; ev.ResultCode = -2;
            Assert.True(LogText.Format(ev).EndsWith("result=ERROR -2"), "error text");
        }

        [Test]
        public static void FormatStatus_handles_empty_prefix_and_missing_reading()
        {
            Assert.Equal("No sensor detected", LogText.FormatStatus(new Dictionary<string, Orientation?>()), "empty");
            var st = new Dictionary<string, Orientation?>();
            st[@"\\.\DISPLAY25"] = null;
            st[@"\\.\DISPLAY24"] = Orientation.Landscape;
            Assert.Equal("DISPLAY24: Landscape (0°)   |   DISPLAY25: no reading", LogText.FormatStatus(st), "sorted, without prefix");
        }
    }

    public static class RetryTests
    {
        [Test]
        public static void Success_on_first_attempt_does_not_sleep()
        {
            int calls = 0, sleeps = 0;
            int v = Retry.Read(delegate { calls++; return 2; }, delegate(int x) { return x > 0; }, 3, delegate { sleeps++; });
            Assert.Equal(2, v, "value"); Assert.Equal(1, calls, "calls"); Assert.Equal(0, sleeps, "sleeps");
        }

        [Test]
        public static void Retries_until_success()
        {
            int calls = 0, sleeps = 0;
            int v = Retry.Read(delegate { calls++; return calls < 3 ? -1 : 1; }, delegate(int x) { return x > 0; }, 3, delegate { sleeps++; });
            Assert.Equal(1, v, "value"); Assert.Equal(3, calls, "calls"); Assert.Equal(2, sleeps, "sleeps");
        }

        [Test]
        public static void Returns_minus_one_when_all_attempts_fail()
        {
            int calls = 0, sleeps = 0;
            int v = Retry.Read(delegate { calls++; return -1; }, delegate(int x) { return x > 0; }, 3, delegate { sleeps++; });
            Assert.Equal(-1, v, "value"); Assert.Equal(3, calls, "calls"); Assert.Equal(2, sleeps, "sleeps (none after the last one)");
        }
    }

    public static class LogRotationTests
    {
        [Test]
        public static void Rotates_only_above_the_limit()
        {
            Assert.False(LogRotation.ShouldRotate(LogRotation.MaxBytes, LogRotation.MaxBytes), "at the limit");
            Assert.True(LogRotation.ShouldRotate(LogRotation.MaxBytes + 1, LogRotation.MaxBytes), "above the limit");
        }
    }
}
