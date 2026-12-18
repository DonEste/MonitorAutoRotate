// Pure business logic: it never calls Windows. Everything here is covered by unit tests.
using System;
using System.Collections.Generic;

namespace MonitorAutoRotate
{
    /// <summary>Windows display orientation (DMDO_* values).</summary>
    public enum Orientation { Landscape = 0, Portrait = 1, LandscapeFlipped = 2, PortraitFlipped = 3 }

    /// <summary>State of a display as Windows reports it.</summary>
    public struct DisplayMode
    {
        public Orientation Orientation;
        public int Width;
        public int Height;

        public DisplayMode(Orientation orientation, int width, int height)
        {
            Orientation = orientation; Width = width; Height = height;
        }
    }

    /// <summary>One reading of a monitor's sensor.</summary>
    public struct SensorReading
    {
        public string Device;   // e.g. \\.\DISPLAY24
        public int Value;       // raw VCP 0xAA value, or -1 if the read failed

        public SensorReading(string device, int value) { Device = device; Value = value; }
    }

    /// <summary>Source of sensor readings (in production: DDC/CI).</summary>
    public interface ISensorSource
    {
        IList<SensorReading> ReadAll();
    }

    /// <summary>Access to display settings (in production: user32).</summary>
    public interface IDisplaySettings
    {
        bool TryGet(string device, out DisplayMode mode);
        /// <summary>Stages the change; it is not visible until Commit (QA-5: a single flicker for several displays).</summary>
        /// <returns>true if Windows accepted the change.</returns>
        bool Set(string device, DisplayMode mode, out int resultCode);
        /// <summary>Applies all changes staged with Set at once.</summary>
        /// <returns>true if Windows applied the changes.</returns>
        bool Commit(out int resultCode);
    }

    public static class OrientationMap
    {
        /// <summary>
        /// Converts a VCP 0xAA value (MCCS: 1=0°, 2=90°, 3=180°, 4=270°) to a Windows orientation.
        /// Any other value (0, 0xFF "not applicable", bus garbage) is invalid.
        /// </summary>
        public static bool TryFromSensor(int vcpValue, out Orientation orientation)
        {
            return TryFromSensor(vcpValue, false, out orientation);
        }

        /// <param name="invertRotation">
        /// true for monitors that report the rotation the other way round (2 = 270°, 4 = 90°).
        /// 0° and 180° are unchanged.
        /// </param>
        public static bool TryFromSensor(int vcpValue, bool invertRotation, out Orientation orientation)
        {
            if (vcpValue >= 1 && vcpValue <= 4)
            {
                orientation = (Orientation)(vcpValue - 1);
                if (invertRotation)
                {
                    if (orientation == Orientation.Portrait) orientation = Orientation.PortraitFlipped;
                    else if (orientation == Orientation.PortraitFlipped) orientation = Orientation.Portrait;
                }
                return true;
            }
            orientation = Orientation.Landscape;
            return false;
        }

        public static bool IsPortrait(Orientation o)
        {
            return o == Orientation.Portrait || o == Orientation.PortraitFlipped;
        }

        public static string Describe(Orientation o)
        {
            switch (o)
            {
                case Orientation.Landscape: return "Landscape (0°)";
                case Orientation.Portrait: return "Portrait (90°)";
                case Orientation.LandscapeFlipped: return "Landscape flipped (180°)";
                case Orientation.PortraitFlipped: return "Portrait flipped (270°)";
                default: return "Unknown";
            }
        }

        /// <summary>
        /// Mode to switch to in order to end up in <paramref name="target"/>.
        /// Width and height are swapped when changing between landscape and portrait.
        /// </summary>
        public static DisplayMode Rotate(DisplayMode current, Orientation target)
        {
            var next = new DisplayMode(target, current.Width, current.Height);
            if (IsPortrait(current.Orientation) != IsPortrait(target))
            {
                next.Width = current.Height;
                next.Height = current.Width;
            }
            return next;
        }
    }

    /// <summary>
    /// Requires N consecutive equal readings per display before a value is accepted,
    /// so nothing rotates while the monitor is still being turned.
    /// </summary>
    public class Debouncer
    {
        readonly int required;
        readonly Dictionary<string, int> lastValue = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, int> count = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public Debouncer(int requiredStableReads)
        {
            if (requiredStableReads < 1) throw new ArgumentOutOfRangeException("requiredStableReads");
            required = requiredStableReads;
        }

        /// <returns>true once the value has been read at least N times in a row.</returns>
        public bool Update(string key, int value)
        {
            int prev;
            if (lastValue.TryGetValue(key, out prev) && prev == value)
                count[key] = Math.Min(count[key] + 1, required);
            else
            {
                lastValue[key] = value;
                count[key] = 1;
            }
            return count[key] >= required;
        }

        /// <summary>Forgets displays that no longer exist (disconnected, or renamed after re-docking).</summary>
        public void Retain(ICollection<string> keys)
        {
            var stale = new List<string>();
            foreach (string k in lastValue.Keys)
                if (!keys.Contains(k)) stale.Add(k);
            foreach (string k in stale) { lastValue.Remove(k); count.Remove(k); }
        }

        public int TrackedCount { get { return lastValue.Count; } }
    }

    /// <summary>Outcome of a rotation, for the log.</summary>
    public struct RotationEvent
    {
        public string Device;
        public DisplayMode From;
        public DisplayMode To;
        public bool Success;
        public int ResultCode;
    }

    /// <summary>
    /// Engine: on each Tick it reads the sensors and decides which displays to rotate.
    ///
    /// Rules:
    ///  1. Invalid readings (DDC failure, 0xFF) and readings that are not stable yet (debounce) are ignored.
    ///  2. It only acts when the stable sensor value CHANGES from the last one applied (QA-1):
    ///     a manual orientation change by the user is respected until the monitor is rotated.
    ///     A new display (startup, re-docking) has no applied value, so it gets synchronized.
    ///  3. If Windows rejects a change, the same target is not retried for FailureBackoff (QA-2, SEC-4).
    ///  4. At least MinIntervalBetweenRotations passes between two rotations of the same display (SEC-4).
    ///  5. An error on one display does not stop the others from being processed (QA-7).
    ///  6. State of displays that disappear is forgotten (QA-3).
    /// Not thread-safe: Tick is called from one thread at a time. StatusSnapshot is thread-safe.
    /// </summary>
    public class RotationEngine
    {
        public static readonly TimeSpan FailureBackoff = TimeSpan.FromSeconds(60);
        public static readonly TimeSpan MinIntervalBetweenRotations = TimeSpan.FromSeconds(3);

        readonly ISensorSource sensors;
        readonly IDisplaySettings displays;
        readonly Debouncer debouncer;
        readonly Func<DateTime> clock;
        readonly Action<string> log;

        readonly Dictionary<string, Orientation> lastApplied = new Dictionary<string, Orientation>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, DateTime> lastRotation = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, KeyValuePair<Orientation, DateTime>> lastFailure =
            new Dictionary<string, KeyValuePair<Orientation, DateTime>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Swaps 90°/270° (monitors using the opposite convention). See Settings.</summary>
        public bool InvertRotation { get; set; }

        readonly object statusLock = new object();
        Dictionary<string, Orientation?> status = new Dictionary<string, Orientation?>(StringComparer.OrdinalIgnoreCase);

        public RotationEngine(ISensorSource sensors, IDisplaySettings displays, int requiredStableReads)
            : this(sensors, displays, requiredStableReads, delegate { return DateTime.UtcNow; }, delegate(string s) { }) { }

        public RotationEngine(ISensorSource sensors, IDisplaySettings displays, int requiredStableReads,
                              Func<DateTime> clock, Action<string> log)
        {
            if (sensors == null) throw new ArgumentNullException("sensors");
            if (displays == null) throw new ArgumentNullException("displays");
            if (clock == null) throw new ArgumentNullException("clock");
            if (log == null) throw new ArgumentNullException("log");
            this.sensors = sensors;
            this.displays = displays;
            this.clock = clock;
            this.log = log;
            debouncer = new Debouncer(requiredStableReads);
        }

        /// <param name="force">true: apply immediately, skipping debounce and backoff, even if already applied (--once mode).</param>
        public IList<RotationEvent> Tick(bool force)
        {
            var events = new List<RotationEvent>();
            var seen = new List<string>();
            var newStatus = new Dictionary<string, Orientation?>(StringComparer.OrdinalIgnoreCase);

            foreach (SensorReading r in sensors.ReadAll())
            {
                if (string.IsNullOrEmpty(r.Device) || seen.Contains(r.Device)) continue;
                seen.Add(r.Device);

                Orientation wanted;
                if (!OrientationMap.TryFromSensor(r.Value, InvertRotation, out wanted))
                {
                    newStatus[r.Device] = null;   // QA-8: "no reading", not the last known value
                    continue;
                }
                newStatus[r.Device] = wanted;

                try
                {
                    RotationEvent ev;
                    if (Process(r.Device, wanted, r.Value, force, out ev)) events.Add(ev);
                }
                catch (Exception ex)
                {
                    log(LogText.Sanitize(r.Device) + ": unexpected error: " + LogText.Sanitize(ex.ToString()));
                }
            }

            if (events.Count > 0) CommitAndVerify(events);

            debouncer.Retain(seen);
            RetainKeys(lastApplied, seen);
            RetainKeys(lastRotation, seen);
            RetainKeys(lastFailure, seen);
            lock (statusLock) status = newStatus;
            return events;
        }

        bool Process(string device, Orientation wanted, int rawValue, bool force, out RotationEvent ev)
        {
            ev = new RotationEvent();
            bool stable = debouncer.Update(device, rawValue);
            if (!stable && !force) return false;

            Orientation applied;
            if (!force && lastApplied.TryGetValue(device, out applied) && applied == wanted)
                return false;   // already applied for this sensor value: respect manual changes

            DisplayMode current;
            if (!displays.TryGet(device, out current)) return false;
            if (current.Orientation == wanted)
            {
                lastApplied[device] = wanted;
                lastFailure.Remove(device);
                return false;
            }

            DateTime now = clock();
            if (!force && InBackoff(device, wanted, now)) return false;

            DisplayMode next = OrientationMap.Rotate(current, wanted);
            int code;
            bool ok = displays.Set(device, next, out code);
            lastRotation[device] = now;
            if (ok)
            {
                lastApplied[device] = wanted;
                lastFailure.Remove(device);
            }
            else
            {
                lastFailure[device] = new KeyValuePair<Orientation, DateTime>(wanted, now);
            }

            ev.Device = device; ev.From = current; ev.To = next; ev.Success = ok; ev.ResultCode = code;
            return true;
        }

        /// <summary>
        /// N-1/N-2: applies the batch and checks that Windows really ended up in the requested orientation.
        /// Otherwise the rotation is marked as failed and lastApplied is forgotten (so it is retried after the backoff).
        /// </summary>
        void CommitAndVerify(List<RotationEvent> events)
        {
            bool committed = false;
            int code = -1;
            try { committed = displays.Commit(out code); }
            catch (Exception ex) { log("Error applying changes: " + LogText.Sanitize(ex.ToString())); }

            DateTime now = clock();
            for (int i = 0; i < events.Count; i++)
            {
                RotationEvent ev = events[i];
                if (!ev.Success) continue;
                bool applied = committed;
                if (applied)
                {
                    DisplayMode actual;
                    applied = displays.TryGet(ev.Device, out actual) && actual.Orientation == ev.To.Orientation;
                    if (!applied) code = -100;   // Windows accepted it, but the display did not change
                }
                if (applied) continue;
                lastApplied.Remove(ev.Device);
                lastFailure[ev.Device] = new KeyValuePair<Orientation, DateTime>(ev.To.Orientation, now);
                ev.Success = false;
                ev.ResultCode = code;
                events[i] = ev;
            }
        }

        bool InBackoff(string device, Orientation wanted, DateTime now)
        {
            DateTime t;
            if (lastRotation.TryGetValue(device, out t) && now - t < MinIntervalBetweenRotations) return true;
            KeyValuePair<Orientation, DateTime> f;
            if (lastFailure.TryGetValue(device, out f) && f.Key == wanted && now - f.Value < FailureBackoff) return true;
            return false;
        }

        static void RetainKeys<T>(Dictionary<string, T> dict, ICollection<string> keep)
        {
            var stale = new List<string>();
            foreach (string k in dict.Keys) if (!keep.Contains(k)) stale.Add(k);
            foreach (string k in stale) dict.Remove(k);
        }

        /// <summary>Copy of the latest state (null = no reading). Safe to read from another thread.</summary>
        public Dictionary<string, Orientation?> StatusSnapshot()
        {
            lock (statusLock) return new Dictionary<string, Orientation?>(status, StringComparer.OrdinalIgnoreCase);
        }
    }

    public static class LogText
    {
        /// <summary>Replaces line breaks and control characters so nothing can forge log lines.</summary>
        public static string Sanitize(string s)
        {
            if (s == null) return "";
            var chars = s.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (char.IsControl(chars[i])) chars[i] = ' ';
            return new string(chars);
        }

        public static string Format(RotationEvent e)
        {
            return string.Format("{0}: {1} -> {2} ({3}x{4}) result={5}",
                Sanitize(e.Device),
                OrientationMap.Describe(e.From.Orientation),
                OrientationMap.Describe(e.To.Orientation),
                e.To.Width, e.To.Height,
                e.Success ? "OK" : "ERROR " + e.ResultCode);
        }

        /// <summary>Text for the status menu item.</summary>
        public static string FormatStatus(IDictionary<string, Orientation?> status)
        {
            if (status == null || status.Count == 0) return "No sensor detected";
            var keys = new List<string>(status.Keys);
            keys.Sort(StringComparer.OrdinalIgnoreCase);
            var parts = new List<string>();
            foreach (string k in keys)
            {
                string name = k.StartsWith(@"\\.\", StringComparison.Ordinal) ? k.Substring(4) : k;
                Orientation? o = status[k];
                parts.Add(Sanitize(name) + ": " + (o.HasValue ? OrientationMap.Describe(o.Value) : "no reading"));
            }
            return string.Join("   |   ", parts.ToArray());
        }
    }

    /// <summary>Retries a read until it gets a valid value. Testable without hardware.</summary>
    public static class Retry
    {
        /// <returns>The first valid value, or -1 if all attempts failed.</returns>
        public static int Read(Func<int> read, Func<int, bool> isValid, int attempts, Action sleep)
        {
            for (int i = 0; i < attempts; i++)
            {
                int v = read();
                if (isValid(v)) return v;
                if (i < attempts - 1) sleep();
            }
            return -1;
        }
    }

    /// <summary>Log file rotation: above the limit the file is renamed to .1 (the previous history is kept).</summary>
    public static class LogRotation
    {
        public const long MaxBytes = 512 * 1024;

        public static bool ShouldRotate(long currentLength, long maxBytes)
        {
            return currentLength > maxBytes;
        }
    }

    /// <summary>
    /// Optional settings, read from MonitorAutoRotate.ini next to the executable.
    /// Format: one key=value per line; lines starting with # or ; are comments.
    /// An unknown key or an invalid value is reported and the default is used.
    /// </summary>
    public class Settings
    {
        public const int DefaultPollIntervalMs = 1500;
        public const int MinPollIntervalMs = 500;
        public const int MaxPollIntervalMs = 60000;

        public bool InvertRotation;
        public int PollIntervalMs = DefaultPollIntervalMs;

        public static Settings Parse(string text, Action<string> warn)
        {
            var s = new Settings();
            if (text == null) return s;
            if (warn == null) warn = delegate(string m) { };
            string[] lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";") || line.StartsWith("[")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) { warn(string.Format("Settings, line {0}: expected key=value", i + 1)); continue; }
                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();

                if (key.Equals("InvertRotation", StringComparison.OrdinalIgnoreCase))
                {
                    bool b;
                    if (TryParseBool(value, out b)) s.InvertRotation = b;
                    else warn(string.Format("Settings, line {0}: InvertRotation must be true or false", i + 1));
                }
                else if (key.Equals("PollIntervalMs", StringComparison.OrdinalIgnoreCase))
                {
                    int n;
                    if (int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n)
                        && n >= MinPollIntervalMs && n <= MaxPollIntervalMs)
                        s.PollIntervalMs = n;
                    else
                        warn(string.Format("Settings, line {0}: PollIntervalMs must be between {1} and {2}", i + 1, MinPollIntervalMs, MaxPollIntervalMs));
                }
                else
                {
                    warn(string.Format("Settings, line {0}: unknown key '{1}'", i + 1, LogText.Sanitize(key)));
                }
            }
            return s;
        }

        static bool TryParseBool(string v, out bool b)
        {
            switch (v.ToLowerInvariant())
            {
                case "true": case "1": case "yes": case "on": b = true; return true;
                case "false": case "0": case "no": case "off": b = false; return true;
                default: b = false; return false;
            }
        }

        public override string ToString()
        {
            return string.Format("InvertRotation={0}, PollIntervalMs={1}", InvertRotation, PollIntervalMs);
        }
    }
}
