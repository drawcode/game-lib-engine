using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Stopwatch = System.Diagnostics.Stopwatch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace Engine.DeviceInput
{
    /// <summary>
    /// Drives a running build from a script: a small HTTP server on the device's loopback that injects taps and swipes
    /// into the Input System, so an automated pass touches the real game on a phone (the port forwarded over USB) or on a
    /// desktop, with no host-side touch tooling. A game adds paths of its own with <see cref="Handle"/>.
    ///
    /// Off unless asked: it starts only when the launch carries <see cref="EnvVar"/> (an environment variable, or an
    /// Android string intent extra) whose value is the port, or 1 for <see cref="DefaultPort"/>.
    ///
    /// Store builds never carry it: the server compiles only in the Editor, in development builds and with the
    /// DEVICE_INPUT_SERVER define. A release check can look for the "input server listening" log line in a build's metadata.
    ///
    /// Scripts only: a page in a browser on the same machine can reach the loopback too, so a request that names another
    /// site is refused (<see cref="Allowed"/>).
    ///
    /// GET, JSON replies, coordinates 0-1 from the top-left: /info, /tap?x&amp;y[&amp;ms], /swipe?x1&amp;y1&amp;x2&amp;y2[&amp;ms], and the
    /// game's own. A reply comes when the action is over. Guide: Documentation~/device.md.
    /// </summary>
    public static class DeviceInputServer
    {
        public const string EnvVar = "DEVICE_INPUT_SERVER";
        public const int DefaultPort = 11010;

        /// <summary>The port asked for by a raw launch value: "1" means the default, a number is that port,
        /// anything else (or nothing) means off (0).</summary>
        public static int ParsePort(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return 0;
            value = value.Trim();
            if (value == "1") return DefaultPort;
            return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int p) && p > 1 && p < 65536 ? p : 0;
        }

        static readonly Dictionary<string, Func<IReadOnlyDictionary<string, string>, string>> handlers =
            new Dictionary<string, Func<IReadOnlyDictionary<string, string>, string>>();

        /// <summary>True once this run's launch asked for the server and the build has it. Set before the first scene
        /// loads, so any Awake can read it. Always false in a store build.</summary>
        public static bool Running { get; private set; }

        /// <summary>Answers a path of the game's own ("/cmd"): the handler gets the query and returns the JSON reply. It runs
        /// on the main thread. The last handler for a path wins; null takes it away. The built-in
        /// paths cannot be replaced. Safe to call in every build: without the server nothing calls it.</summary>
        public static void Handle(string path, Func<IReadOnlyDictionary<string, string>, string> handler)
        {
            if (string.IsNullOrEmpty(path) || path[0] != '/') throw new ArgumentException("a path starts with /", nameof(path));
            if (handler == null) handlers.Remove(path);
            else handlers[path] = handler;
        }

        /// <summary>The reply of the game's handler for a path (an error reply when it throws), or null when there is none.</summary>
        public static string Reply(string path, IReadOnlyDictionary<string, string> query)
        {
            if (path == null || !handlers.TryGetValue(path, out var handler)) return null;
            try { return handler(query) ?? "{\"ok\":true}"; }
            catch (Exception e) { return Error(e.GetType().Name + ": " + e.Message); }
        }

        /// <summary>The path and query of an HTTP request line ("GET /tap?x=0.5&amp;y=0.5 HTTP/1.1"), or null.</summary>
        public static bool ParseRequestLine(string line, out string path, out Dictionary<string, string> query)
        {
            path = null;
            query = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(line)) return false;
            var parts = line.Split(' ');
            if (parts.Length < 2 || parts[0] != "GET") return false;
            string target = parts[1];
            int q = target.IndexOf('?');
            path = q < 0 ? target : target.Substring(0, q);
            if (q >= 0)
            {
                foreach (var pair in target.Substring(q + 1).Split('&'))
                {
                    if (pair.Length == 0) continue;
                    int eq = pair.IndexOf('=');
                    string k = Uri.UnescapeDataString((eq < 0 ? pair : pair.Substring(0, eq)).Replace('+', ' '));
                    string v = eq < 0 ? "" : Uri.UnescapeDataString(pair.Substring(eq + 1).Replace('+', ' '));
                    query[k] = v;
                }
            }
            return true;
        }

        /// <summary>True when a request's head (the request line and the headers, up to and with the empty line) comes from a
        /// script or a typed address, false when a web page sent it: an Origin or a Referer, a Sec-Fetch-Site other than
        /// "none", or a Host that is not the loopback (a name rebound to it). A head without its end is refused: what was
        /// cut off could be one of those.</summary>
        public static bool Allowed(string head)
        {
            if (head == null) return false;
            int end = head.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (end < 0) return false;
            var lines = head.Substring(0, end).Split(new[] { "\r\n" }, StringSplitOptions.None);
            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon <= 0) return false;
                string value = lines[i].Substring(colon + 1).Trim();
                switch (lines[i].Substring(0, colon).Trim().ToLowerInvariant())
                {
                    case "origin":
                    case "referer":
                        return false;
                    case "sec-fetch-site":
                        if (value != "none") return false;
                        break;
                    case "host":
                        if (!IsLoopback(value)) return false;
                        break;
                }
            }
            return true;
        }

        // "127.0.0.1", "localhost" or "[::1]", with any port or none: a port forward changes the port.
        static bool IsLoopback(string host)
        {
            foreach (var name in new[] { "127.0.0.1", "localhost", "[::1]" })
            {
                if (!host.StartsWith(name, StringComparison.OrdinalIgnoreCase)) continue;
                string rest = host.Substring(name.Length);
                if (rest.Length == 0) return true;
                return rest[0] == ':' && int.TryParse(rest.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out _);
            }
            return false;
        }

        /// <summary>The longest a gesture may take: the next one waits for it.</summary>
        public const float MaxGestureMs = 30000f;

        /// <summary>A gesture's length from a query value, at most <see cref="MaxGestureMs"/>; the fallback when it is missing,
        /// negative or no finite number.</summary>
        public static float GestureMs(string value, float fallback) =>
            float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v >= 0f && !float.IsInfinity(v)
                ? Mathf.Min(v, MaxGestureMs) : fallback;

        /// <summary>Reads a request's head: stops at its empty line, at the end of the stream, at maxBytes, or when
        /// deadlineMs is over, however slowly the bytes come in.</summary>
        public static string ReadHead(Stream stream, int maxBytes, int deadlineMs)
        {
            var clock = Stopwatch.StartNew();
            var buf = new byte[maxBytes];
            int n = 0;
            while (n < maxBytes)
            {
                int left = deadlineMs - (int)clock.ElapsedMilliseconds;
                if (left <= 0) break;
                if (stream.CanTimeout) stream.ReadTimeout = left;
                int r = stream.Read(buf, n, maxBytes - n);
                if (r <= 0) break;
                int from = Math.Max(0, n - 3);
                n += r;
                if (Encoding.ASCII.GetString(buf, from, n - from).Contains("\r\n\r\n")) break;
            }
            return Encoding.ASCII.GetString(buf, 0, n);
        }

#if DEVICE_INPUT_SERVER || DEVELOPMENT_BUILD || UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            int port = ParsePort(ReadLaunchValue());
            if (port == 0) return;
            Running = true;
            var go = new GameObject("DeviceInputServer");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            go.AddComponent<Host>().Begin(port);
        }

        static string ReadLaunchValue()
        {
            string v = Environment.GetEnvironmentVariable(EnvVar);
#if UNITY_ANDROID && !UNITY_EDITOR
            if (string.IsNullOrEmpty(v))
            {
                try
                {
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
                        v = intent.Call<string>("getStringExtra", EnvVar);
                }
                catch (Exception e) { Debug.LogWarning($"[DeviceInputServer] intent extra not read: {e.Message}"); }
            }
#endif
            return v;
        }

        sealed class Job
        {
            public string Path;
            public Dictionary<string, string> Query;
            public string Response;
            public readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
        }

        // A gesture in flight: one finger, begun at Start, moved along to End, lifted at Ms.
        sealed class Gesture
        {
            public Job Job;
            public Vector2 From, To;   // 0-1 from the top-left
            public float Ms, Elapsed;
            public int Stage;          // 0 not begun, 1 down, 2 lifted (answer next frame)
        }

        sealed class Host : MonoBehaviour
        {
            const int TouchId = 0x7F01; // clear of the ids a real finger gets
            const int JobTimeoutMs = (int)MaxGestureMs + 5000;
            const int HeadBytes = 8192, HeadMs = 5000, MaxClients = 16;

            readonly ConcurrentQueue<Job> _jobs = new ConcurrentQueue<Job>();
            readonly Queue<Gesture> _gestures = new Queue<Gesture>();
            Gesture _active;
            TcpListener _listener;
            Thread _thread;
            volatile bool _stopping;
            int _clients;
            int _port;
            Touchscreen _touch;

            public void Begin(int port)
            {
                _port = port;
                Application.runInBackground = true;   // a desktop window without focus would stop answering
                _thread = new Thread(Serve) { IsBackground = true, Name = "DeviceInputServer" };
                _thread.Start();
            }

            void Serve()
            {
                string reported = null;
                while (!_stopping)
                {
                    try
                    {
                        _listener = new TcpListener(IPAddress.Loopback, _port);
                        _listener.Start();
                        reported = null;
                        Debug.Log($"[DeviceInputServer] input server listening on 127.0.0.1:{_port}");
                        while (!_stopping)
                        {
                            var client = _listener.AcceptTcpClient();
                            // One caller at a time is the normal case: past the limit someone is only holding connections.
                            if (Interlocked.Increment(ref _clients) > MaxClients)
                            {
                                Interlocked.Decrement(ref _clients);
                                client.Close();
                                continue;
                            }
                            ThreadPool.QueueUserWorkItem(_ =>
                            {
                                try { Handle(client); }
                                finally { Interlocked.Decrement(ref _clients); }
                            });
                        }
                    }
                    catch (Exception e)
                    {
                        if (_stopping) return;
                        // iOS can close the socket while the app is suspended: open it again.
                        // Said once per cause: a port that another program holds fails on every try.
                        if (reported != e.Message)
                            Debug.LogWarning($"[DeviceInputServer] no listener on port {_port} ({e.Message}), trying again until it opens");
                        reported = e.Message;
                        try { _listener?.Stop(); } catch { }
                        Thread.Sleep(500);
                    }
                }
            }

            void Handle(TcpClient client)
            {
                using (client)
                {
                    try
                    {
                        var stream = client.GetStream();
                        stream.WriteTimeout = HeadMs;
                        string head = ReadHead(stream, HeadBytes, HeadMs);
                        int eol = head.IndexOf("\r\n", StringComparison.Ordinal);
                        string body;
                        if (!ParseRequestLine(eol < 0 ? head : head.Substring(0, eol), out string path, out var query))
                            body = Error("bad request");
                        else if (!Allowed(head))
                            body = Error("refused: not a request from a script on this machine");
                        else
                        {
                            var job = new Job { Path = path, Query = query };
                            _jobs.Enqueue(job);
                            body = job.Done.Wait(JobTimeoutMs) ? job.Response : Error("timed out waiting for the app's main thread");
                        }
                        var bytes = Encoding.UTF8.GetBytes(body);
                        var header = Encoding.ASCII.GetBytes(
                            "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + bytes.Length + "\r\nConnection: close\r\n\r\n");
                        stream.Write(header, 0, header.Length);
                        stream.Write(bytes, 0, bytes.Length);
                    }
                    catch (Exception e) { Debug.LogWarning($"[DeviceInputServer] request failed: {e.Message}"); }
                }
            }

            void Update()
            {
                while (_jobs.TryDequeue(out var job)) Run(job);
                StepGesture(Time.unscaledDeltaTime * 1000f);
            }

            void Run(Job job)
            {
                switch (job.Path)
                {
                    case "/info":
                        var kb = TouchScreenKeyboard.area;
                        Answer(job, "{\"ok\":true,\"screenWidth\":" + Screen.width + ",\"screenHeight\":" + Screen.height +
                                    ",\"keyboardVisible\":" + (TouchScreenKeyboard.visible ? "true" : "false") +
                                    ",\"keyboardArea\":[" + F(kb.x) + "," + F(kb.y) + "," + F(kb.width) + "," + F(kb.height) + "]" +
                                    ",\"selected\":null}");
                        return;
                    case "/tap":
                        if (!Point(job, "x", "y", out var p)) return;
                        _gestures.Enqueue(new Gesture { Job = job, From = p, To = p, Ms = Ms(job, 60f) });
                        return;
                    case "/swipe":
                        if (!Point(job, "x1", "y1", out var a) || !Point(job, "x2", "y2", out var b)) return;
                        _gestures.Enqueue(new Gesture { Job = job, From = a, To = b, Ms = Ms(job, 300f) });
                        return;
                    default:
                        Answer(job, Reply(job.Path, job.Query) ?? Error("not supported here: " + job.Path));
                        return;
                }
            }

            void StepGesture(float dtMs)
            {
                if (_active == null)
                {
                    if (_gestures.Count == 0) return;
                    _active = _gestures.Dequeue();
                }
                var g = _active;
                if (_touch == null)
                {
                    // Lazily, on the first gesture: the real touchscreen when there is one, else a virtual one (Editor, desktop).
                    _touch = Touchscreen.current ?? InputSystem.AddDevice<Touchscreen>("DeviceInputServerTouch");
                }
                switch (g.Stage)
                {
                    case 0:
                        Queue(TouchPhase.Began, g.From);
                        g.Stage = 1;
                        return;
                    case 1:
                        g.Elapsed += dtMs;
                        float t = g.Ms <= 0f ? 1f : Mathf.Clamp01(g.Elapsed / g.Ms);
                        var pos = Vector2.Lerp(g.From, g.To, t);
                        bool moving = g.From != g.To;
                        if (t < 1f) { Queue(moving ? TouchPhase.Moved : TouchPhase.Stationary, pos); return; }
                        if (moving) Queue(TouchPhase.Moved, g.To);
                        Queue(TouchPhase.Ended, g.To);
                        g.Stage = 2;
                        return;
                    default:
                        Answer(g.Job, "{\"ok\":true}");
                        _active = null;
                        return;
                }
            }

            void Queue(TouchPhase phase, Vector2 norm)
            {
                var px = new Vector2(norm.x * Screen.width, (1f - norm.y) * Screen.height);
                _touch.MakeCurrent();
                InputSystem.QueueStateEvent(_touch, new TouchState
                {
                    touchId = TouchId,
                    phase = phase,
                    position = px,
                    pressure = phase == TouchPhase.Ended ? 0f : 1f,
                });
            }

            static bool Point(Job job, string kx, string ky, out Vector2 p)
            {
                p = default;
                if (job.Query.TryGetValue(kx, out var sx) && job.Query.TryGetValue(ky, out var sy) &&
                    float.TryParse(sx, NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                    float.TryParse(sy, NumberStyles.Float, CultureInfo.InvariantCulture, out float y) &&
                    x >= 0f && x <= 1f && y >= 0f && y <= 1f)
                {
                    p = new Vector2(x, y);
                    return true;
                }
                Answer(job, Error($"{kx} and {ky} must be 0-1"));
                return false;
            }

            static float Ms(Job job, float fallback) => job.Query.TryGetValue("ms", out var s) ? GestureMs(s, fallback) : fallback;

            static void Answer(Job job, string json) { job.Response = json; job.Done.Set(); }

            static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

            void OnDestroy()
            {
                _stopping = true;
                try { _listener?.Stop(); } catch { }
                while (_jobs.TryDequeue(out var job)) Answer(job, Error("app closing"));
                if (_active != null) Answer(_active.Job, Error("app closing"));
                foreach (var g in _gestures) Answer(g.Job, Error("app closing"));
            }
        }
#endif

        /// <summary>An error reply: {"ok":false,"error":message}, valid JSON whatever the message holds.</summary>
        public static string Error(string message)
        {
            var b = new StringBuilder("{\"ok\":false,\"error\":\"");
            foreach (char c in message ?? "")
            {
                if (c == '\r' || c == '\n') b.Append(' ');
                else if (c == '"' || c == '\\') b.Append('\\').Append(c);
                else if (c < ' ') b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else b.Append(c);
            }
            return b.Append("\"}").ToString();
        }
    }
}
