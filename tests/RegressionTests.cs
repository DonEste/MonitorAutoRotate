// Tests added after the quality re-review (v1.1.1).
using System;
using System.Collections.Generic;

namespace MonitorAutoRotate.Tests
{
    public static class RegressionTests
    {
        const string D1 = @"\\.\DISPLAY24";

        static RotationEngine NewEngine(ISensorSource s, FakeDisplays d, FakeClock c)
        {
            return new RotationEngine(s, d, 2, c.Get, delegate(string m) { });
        }

        [Test]
        public static void Failed_commit_marks_rotation_failed_and_retries_after_backoff()
        {
            // N-1
            var s = new FakeSensors().Set(D1, 2);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            d.FailCommit = true;
            var c = new FakeClock();
            var e = NewEngine(s, d, c);
            e.Tick(false);
            var ev = e.Tick(false);
            Assert.False(ev[0].Success, "the event is marked as failed");
            d.FailCommit = false;
            c.Advance(TimeSpan.FromSeconds(30));
            e.Tick(false);
            Assert.Equal(Orientation.Landscape, d.Modes[D1].Orientation, "no retry before 60 s");
            c.Advance(TimeSpan.FromSeconds(31));
            e.Tick(false);
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "retries and applies after the backoff");
        }

        [Test]
        public static void Change_accepted_but_not_applied_is_detected_and_retried()
        {
            // N-2
            var s = new FakeSensors().Set(D1, 2);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            d.IgnoreChanges = true;
            var c = new FakeClock();
            var e = NewEngine(s, d, c);
            e.Tick(false);
            var ev = e.Tick(false);
            Assert.False(ev[0].Success, "detects that it did not change");
            Assert.Equal(-100, ev[0].ResultCode, "verification code");
            d.IgnoreChanges = false;
            c.Advance(TimeSpan.FromSeconds(61));
            e.Tick(false);
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "retries");
        }

        [Test]
        public static void Transient_read_failure_does_not_undo_manual_override()
        {
            // QA-1 + QA-3 together: an isolated DDC failure must not erase what was applied.
            var s = new FakeSensors().Set(D1, 1);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            var c = new FakeClock();
            var e = NewEngine(s, d, c);
            e.Tick(false); e.Tick(false);
            d.Add(D1, Orientation.Portrait);       // manual change
            s.Set(D1, -1); e.Tick(false);           // failed read
            s.Set(D1, 1);
            for (int i = 0; i < 4; i++) { c.Advance(TimeSpan.FromSeconds(5)); e.Tick(false); }
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "the manual change survives");
            Assert.Equal(0, d.SetCalls.Count, "no Set");
        }

        [Test]
        public static void Quick_back_and_forth_is_deferred_not_lost()
        {
            var s = new FakeSensors().Set(D1, 2);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            var c = new FakeClock();
            var e = NewEngine(s, d, c);
            e.Tick(false); e.Tick(false);
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "first rotation");
            s.Set(D1, 1);
            c.Advance(TimeSpan.FromSeconds(1)); e.Tick(false);
            c.Advance(TimeSpan.FromSeconds(1)); e.Tick(false);
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "deferred by the minimum interval");
            c.Advance(TimeSpan.FromSeconds(2)); e.Tick(false);
            Assert.Equal(Orientation.Landscape, d.Modes[D1].Orientation, "applied later, not lost");
        }

        [Test]
        public static void Null_empty_and_duplicate_devices_are_ignored()
        {
            var s = new RawSensors();
            s.Readings.Add(new SensorReading(null, 2));
            s.Readings.Add(new SensorReading("", 2));
            s.Readings.Add(new SensorReading(D1, 2));
            s.Readings.Add(new SensorReading(D1, 1));   // duplicate: the first one is used
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            var e = NewEngine(s, d, new FakeClock());
            e.Tick(false); e.Tick(false);
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "uses the first D1 reading");
            Assert.Equal(1, e.StatusSnapshot().Count, "only D1 in the status");
        }

        [Test]
        public static void Starting_already_correct_then_manual_change_is_respected()
        {
            var s = new FakeSensors().Set(D1, 2);
            var d = new FakeDisplays().Add(D1, Orientation.Portrait);
            var c = new FakeClock();
            var e = NewEngine(s, d, c);
            e.Tick(false); e.Tick(false);
            d.Add(D1, Orientation.Landscape);
            for (int i = 0; i < 3; i++) { c.Advance(TimeSpan.FromSeconds(5)); e.Tick(false); }
            Assert.Equal(0, d.SetCalls.Count, "never calls Set");
            Assert.Equal(Orientation.Landscape, d.Modes[D1].Orientation, "respects the manual change");
        }
    }
}
