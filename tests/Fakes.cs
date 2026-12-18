using System;
using System.Collections.Generic;

namespace MonitorAutoRotate.Tests
{
    /// <summary>Sensor falso: devuelve lo que la prueba le indique en cada pasada.</summary>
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

    /// <summary>Sensor falso que devuelve una lista cruda (permite nombres nulos o repetidos).</summary>
    public class RawSensors : ISensorSource
    {
        public readonly List<SensorReading> Readings = new List<SensorReading>();
        public IList<SensorReading> ReadAll() { return new List<SensorReading>(Readings); }
    }

    /// <summary>Pantallas falsas: guardan el modo en memoria y registran las llamadas.</summary>
    public class FakeDisplays : IDisplaySettings
    {
        public readonly Dictionary<string, DisplayMode> Modes = new Dictionary<string, DisplayMode>();
        public readonly List<string> SetCalls = new List<string>();
        public int CommitCount;
        public bool FailSets;
        public bool FailCommit;          // el paso global de aplicar falla (N-1)
        public bool IgnoreChanges;       // el driver acepta pero la pantalla no cambia (N-2)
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
            if (device == ThrowFor) throw new InvalidOperationException("fallo simulado");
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

    /// <summary>Reloj controlable.</summary>
    public class FakeClock
    {
        public DateTime Now = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        public void Advance(TimeSpan t) { Now = Now + t; }
        public DateTime Get() { return Now; }
    }
}
