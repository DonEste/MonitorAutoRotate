// Pruebas agregadas tras la re-revisión de calidad (v1.1.1).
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
            Assert.False(ev[0].Success, "el evento queda como fallido");
            d.FailCommit = false;
            c.Advance(TimeSpan.FromSeconds(30));
            e.Tick(false);
            Assert.Equal(Orientation.Landscape, d.Modes[D1].Orientation, "sin reintento antes de 60 s");
            c.Advance(TimeSpan.FromSeconds(31));
            e.Tick(false);
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "reintenta y aplica tras el backoff");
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
            Assert.False(ev[0].Success, "se detecta que no cambió");
            Assert.Equal(-100, ev[0].ResultCode, "código de verificación");
            d.IgnoreChanges = false;
            c.Advance(TimeSpan.FromSeconds(61));
            e.Tick(false);
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "reintenta");
        }

        [Test]
        public static void Transient_read_failure_does_not_undo_manual_override()
        {
            // QA-1 + QA-3 juntos: un fallo DDC aislado no debe borrar lo aplicado.
            var s = new FakeSensors().Set(D1, 1);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            var c = new FakeClock();
            var e = NewEngine(s, d, c);
            e.Tick(false); e.Tick(false);
            d.Add(D1, Orientation.Portrait);       // cambio manual
            s.Set(D1, -1); e.Tick(false);           // lectura fallida
            s.Set(D1, 1);
            for (int i = 0; i < 4; i++) { c.Advance(TimeSpan.FromSeconds(5)); e.Tick(false); }
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "el cambio manual sobrevive");
            Assert.Equal(0, d.SetCalls.Count, "sin Set");
        }

        [Test]
        public static void Quick_back_and_forth_is_deferred_not_lost()
        {
            var s = new FakeSensors().Set(D1, 2);
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            var c = new FakeClock();
            var e = NewEngine(s, d, c);
            e.Tick(false); e.Tick(false);
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "primer giro");
            s.Set(D1, 1);
            c.Advance(TimeSpan.FromSeconds(1)); e.Tick(false);
            c.Advance(TimeSpan.FromSeconds(1)); e.Tick(false);
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "diferido por el intervalo mínimo");
            c.Advance(TimeSpan.FromSeconds(2)); e.Tick(false);
            Assert.Equal(Orientation.Landscape, d.Modes[D1].Orientation, "aplicado después, no perdido");
        }

        [Test]
        public static void Null_empty_and_duplicate_devices_are_ignored()
        {
            var s = new RawSensors();
            s.Readings.Add(new SensorReading(null, 2));
            s.Readings.Add(new SensorReading("", 2));
            s.Readings.Add(new SensorReading(D1, 2));
            s.Readings.Add(new SensorReading(D1, 1));   // duplicado: se usa la primera
            var d = new FakeDisplays().Add(D1, Orientation.Landscape);
            var e = NewEngine(s, d, new FakeClock());
            e.Tick(false); e.Tick(false);
            Assert.Equal(Orientation.Portrait, d.Modes[D1].Orientation, "usa la primera lectura de D1");
            Assert.Equal(1, e.StatusSnapshot().Count, "solo D1 en el estado");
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
            Assert.Equal(0, d.SetCalls.Count, "nunca llama a Set");
            Assert.Equal(Orientation.Landscape, d.Modes[D1].Orientation, "respeta el cambio manual");
        }
    }
}
