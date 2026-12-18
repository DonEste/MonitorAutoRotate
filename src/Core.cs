// Lógica de negocio pura: no llama a Windows. Todo lo de aquí se prueba con pruebas unitarias.
using System;
using System.Collections.Generic;

namespace MonitorAutoRotate
{
    /// <summary>Orientación de Windows (valores DMDO_*).</summary>
    public enum Orientation { Landscape = 0, Portrait = 1, LandscapeFlipped = 2, PortraitFlipped = 3 }

    /// <summary>Estado de una pantalla según Windows.</summary>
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

    /// <summary>Una lectura del sensor de un monitor.</summary>
    public struct SensorReading
    {
        public string Device;   // p. ej. \\.\DISPLAY24
        public int Value;       // valor crudo de VCP 0xAA, o -1 si falló la lectura

        public SensorReading(string device, int value) { Device = device; Value = value; }
    }

    /// <summary>Fuente de lecturas del sensor (en producción: DDC/CI).</summary>
    public interface ISensorSource
    {
        IList<SensorReading> ReadAll();
    }

    /// <summary>Acceso a la configuración de pantallas (en producción: user32).</summary>
    public interface IDisplaySettings
    {
        bool TryGet(string device, out DisplayMode mode);
        /// <summary>Deja el cambio registrado; no se ve hasta Commit (QA-5: un solo parpadeo para varias pantallas).</summary>
        /// <returns>true si Windows aceptó el cambio.</returns>
        bool Set(string device, DisplayMode mode, out int resultCode);
        /// <summary>Aplica de una vez todos los cambios registrados con Set.</summary>
        /// <returns>true si Windows aplicó los cambios.</returns>
        bool Commit(out int resultCode);
    }

    public static class OrientationMap
    {
        /// <summary>
        /// Convierte el valor de VCP 0xAA (MCCS: 1=0°, 2=90°, 3=180°, 4=270°) a la orientación de Windows.
        /// Cualquier otro valor (0, 0xFF "no aplica", basura del bus) es inválido.
        /// </summary>
        public static bool TryFromSensor(int vcpValue, out Orientation orientation)
        {
            return TryFromSensor(vcpValue, false, out orientation);
        }

        /// <param name="invertRotation">
        /// true para monitores que informan el giro en sentido contrario (2 = 270°, 4 = 90°).
        /// 0° y 180° no cambian.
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
                case Orientation.Landscape: return "Horizontal (0°)";
                case Orientation.Portrait: return "Vertical (90°)";
                case Orientation.LandscapeFlipped: return "Horizontal volteada (180°)";
                case Orientation.PortraitFlipped: return "Vertical volteada (270°)";
                default: return "Desconocida";
            }
        }

        /// <summary>
        /// Modo al que hay que pasar para quedar en <paramref name="target"/>.
        /// Si cambia entre horizontal y vertical, se intercambian ancho y alto.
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
    /// Exige N lecturas iguales seguidas por pantalla antes de dar un valor por bueno,
    /// para no rotar mientras el monitor está a medio girar.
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

        /// <returns>true cuando el valor lleva al menos N lecturas iguales seguidas.</returns>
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

        /// <summary>Olvida pantallas que ya no existen (desconexión, cambio de nombre al re-acoplar).</summary>
        public void Retain(ICollection<string> keys)
        {
            var stale = new List<string>();
            foreach (string k in lastValue.Keys)
                if (!keys.Contains(k)) stale.Add(k);
            foreach (string k in stale) { lastValue.Remove(k); count.Remove(k); }
        }

        public int TrackedCount { get { return lastValue.Count; } }
    }

    /// <summary>Resultado de una rotación, para el registro.</summary>
    public struct RotationEvent
    {
        public string Device;
        public DisplayMode From;
        public DisplayMode To;
        public bool Success;
        public int ResultCode;
    }

    /// <summary>
    /// Motor: en cada Tick lee los sensores y decide qué pantallas rotar.
    ///
    /// Reglas:
    ///  1. Se ignoran lecturas inválidas (fallo DDC, 0xFF) y lecturas aún no estables (debounce).
    ///  2. Solo se actúa cuando el valor estable del sensor CAMBIA respecto al último aplicado (QA-1):
    ///     si el usuario cambia la orientación a mano, se respeta hasta que el monitor se gire.
    ///     Una pantalla nueva (inicio, re-acople) no tiene valor aplicado, así que se sincroniza.
    ///  3. Si Windows rechaza el cambio, no se reintenta el mismo objetivo durante FailureBackoff (QA-2, SEC-4).
    ///  4. Entre dos rotaciones de una misma pantalla pasan al menos MinIntervalBetweenRotations (SEC-4).
    ///  5. Un error en una pantalla no impide procesar las demás (QA-7).
    ///  6. Se olvida el estado de pantallas que dejan de existir (QA-3).
    /// No es seguro para hilos: Tick se llama desde un solo hilo a la vez. StatusSnapshot sí lo es.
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

        /// <summary>Invierte 90°/270° (monitores con la convención contraria). Ver Settings.</summary>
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

        /// <param name="force">true: aplica de inmediato sin debounce, sin backoff y aunque ya se haya aplicado (modo --once).</param>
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
                    newStatus[r.Device] = null;   // QA-8: "sin lectura", no el último valor conocido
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
                    log(LogText.Sanitize(r.Device) + ": error inesperado: " + LogText.Sanitize(ex.ToString()));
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
                return false;   // ya aplicado para este valor del sensor: respetar cambios manuales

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
        /// N-1/N-2: aplica el lote y comprueba que Windows de verdad quedó en la orientación pedida.
        /// Si no, la rotación se marca como fallida: se olvida lastApplied (para reintentar tras el backoff).
        /// </summary>
        void CommitAndVerify(List<RotationEvent> events)
        {
            bool committed = false;
            int code = -1;
            try { committed = displays.Commit(out code); }
            catch (Exception ex) { log("Error al aplicar cambios: " + LogText.Sanitize(ex.ToString())); }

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
                    if (!applied) code = -100;   // Windows aceptó, pero la pantalla no cambió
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

        /// <summary>Copia del último estado (null = sin lectura). Segura para leer desde otro hilo.</summary>
        public Dictionary<string, Orientation?> StatusSnapshot()
        {
            lock (statusLock) return new Dictionary<string, Orientation?>(status, StringComparer.OrdinalIgnoreCase);
        }
    }

    public static class LogText
    {
        /// <summary>Quita saltos de línea y caracteres de control para que nada pueda falsificar líneas del registro.</summary>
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
            return string.Format("{0}: {1} -> {2} ({3}x{4}) resultado={5}",
                Sanitize(e.Device),
                OrientationMap.Describe(e.From.Orientation),
                OrientationMap.Describe(e.To.Orientation),
                e.To.Width, e.To.Height,
                e.Success ? "OK" : "ERROR " + e.ResultCode);
        }

        /// <summary>Texto del menú de estado.</summary>
        public static string FormatStatus(IDictionary<string, Orientation?> status)
        {
            if (status == null || status.Count == 0) return "Ningún sensor detectado";
            var keys = new List<string>(status.Keys);
            keys.Sort(StringComparer.OrdinalIgnoreCase);
            var parts = new List<string>();
            foreach (string k in keys)
            {
                string name = k.StartsWith(@"\\.\", StringComparison.Ordinal) ? k.Substring(4) : k;
                Orientation? o = status[k];
                parts.Add(Sanitize(name) + ": " + (o.HasValue ? OrientationMap.Describe(o.Value) : "sin lectura"));
            }
            return string.Join("   |   ", parts.ToArray());
        }
    }

    /// <summary>Reintenta una lectura hasta obtener un valor válido. Se prueba sin hardware.</summary>
    public static class Retry
    {
        /// <returns>El primer valor válido, o -1 si se agotaron los intentos.</returns>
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

    /// <summary>Rotación del archivo de registro: al superar el tope se renombra a .1 (se conserva el historial anterior).</summary>
    public static class LogRotation
    {
        public const long MaxBytes = 512 * 1024;

        public static bool ShouldRotate(long currentLength, long maxBytes)
        {
            return currentLength > maxBytes;
        }
    }
    /// <summary>
    /// Configuración opcional, leída de MonitorAutoRotate.ini junto al ejecutable.
    /// Formato: una clave=valor por línea; las líneas que empiezan con # o ; son comentarios.
    /// Una clave desconocida o un valor inválido se informan y se usa el valor por defecto.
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
                if (eq <= 0) { warn(string.Format("Configuración, línea {0}: se esperaba clave=valor", i + 1)); continue; }
                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();

                if (key.Equals("InvertRotation", StringComparison.OrdinalIgnoreCase))
                {
                    bool b;
                    if (TryParseBool(value, out b)) s.InvertRotation = b;
                    else warn(string.Format("Configuración, línea {0}: InvertRotation debe ser true o false", i + 1));
                }
                else if (key.Equals("PollIntervalMs", StringComparison.OrdinalIgnoreCase))
                {
                    int n;
                    if (int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n)
                        && n >= MinPollIntervalMs && n <= MaxPollIntervalMs)
                        s.PollIntervalMs = n;
                    else
                        warn(string.Format("Configuración, línea {0}: PollIntervalMs debe estar entre {1} y {2}", i + 1, MinPollIntervalMs, MaxPollIntervalMs));
                }
                else
                {
                    warn(string.Format("Configuración, línea {0}: clave desconocida '{1}'", i + 1, LogText.Sanitize(key)));
                }
            }
            return s;
        }

        static bool TryParseBool(string v, out bool b)
        {
            switch (v.ToLowerInvariant())
            {
                case "true": case "1": case "yes": case "si": case "sí": b = true; return true;
                case "false": case "0": case "no": b = false; return true;
                default: b = false; return false;
            }
        }

        public override string ToString()
        {
            return string.Format("InvertRotation={0}, PollIntervalMs={1}", InvertRotation, PollIntervalMs);
        }
    }
}
