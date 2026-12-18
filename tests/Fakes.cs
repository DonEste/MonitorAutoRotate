using System;
using System.Collections.Generic;

namespace MonitorAutoRotate.Tests
{
    /// <summary>Fake sensor: returns whatever the test sets for each pass.</summary>
    public class FakeSensors : ISensorSource
    {
        public readonly Dictionary<string, int> Values = new Dictionary<string, int>();

        public FakeSensors Set(string device, int value) { Values[device] = value; return this; }
        public void Remove(string device) { Values.Remove(device); }

        public IList<SensorReading> ReadAll()
        {
            var list = new List<SensorReading>();
            foreach (var kv in Values) list.Add(new SensorReading(kv.Key, kv.Value));
            return list;
        }
    }

    /// <summary>Fake sensor returning a raw list (allows null or duplicate names).</summary>
    public class RawSensors : ISensorSource
    {
        public readonly List<SensorReading> Readings = new List<SensorReading>();
        public IList<SensorReading> ReadAll() { return new List<SensorReading>(Readings); }
    }

    /// <summary>Fake displays: keep the mode in memory and record the calls.</summary>
    public class FakeDisplays : IDisplaySettings
    {
        public readonly Dictionary<string, DisplayMode> Modes = new Dictionary<string, DisplayMode>();
        public readonly List<string> SetCalls = new List<string>();
        public int CommitCount;
        public bool FailSets;
        public bool FailCommit;          // the global apply step fails (N-1)
        public bool IgnoreChanges;       // the driver accepts but the display does not change (N-2)
        public int FailCode = -2;   // DISP_CHANGE_BADMODE
        public string ThrowFor;

        public FakeDisplays Add(string device, Orientation o)
        {
            bool portrait = OrientationMap.IsPortrait(o);
            Modes[device] = new DisplayMode(o, portrait ? 1440 : 2560, portrait ? 2560 : 1440);
            return this;
        }

        public bool TryGet(string device, out DisplayMode mode)
        {
            if (device == ThrowFor) throw new InvalidOperationException("simulated failure");
            return Modes.TryGetValue(device, out mode);
        }

        public bool Set(string device, DisplayMode mode, out int resultCode)
        {
            SetCalls.Add(device);
            if (FailSets) { resultCode = FailCode; return false; }
            if (!IgnoreChanges && !FailCommit) Modes[device] = mode;
            resultCode = 0;
            return true;
        }

        public bool Commit(out int resultCode)
        {
            CommitCount++;
            resultCode = FailCommit ? -1 : 0;
            return !FailCommit;
        }
    }

    /// <summary>Controllable clock.</summary>
    public class FakeClock
    {
        public DateTime Now = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        public void Advance(TimeSpan t) { Now = Now + t; }
        public DateTime Get() { return Now; }
    }
}
