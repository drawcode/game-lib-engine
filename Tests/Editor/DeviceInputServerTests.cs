using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

using NUnit.Framework;

using Stopwatch = System.Diagnostics.Stopwatch;

namespace Engine.DeviceInput.Tests {

    // The launch value, the request line, who is answered, bad input and a game's own paths. The socket and the touches are driven on a running build.
    public class DeviceInputServerTests {

        private static readonly Dictionary<string, string> none = new Dictionary<string, string>();

        [TearDown]
        public void TearDown() {
            DeviceInputServer.Handle("/test", null);
        }

        [Test]
        public void PortFromLaunchValue() {
            Assert.AreEqual(0, DeviceInputServer.ParsePort(null), "not asked: off");
            Assert.AreEqual(0, DeviceInputServer.ParsePort(" "), "blank: off");
            Assert.AreEqual(DeviceInputServer.DefaultPort, DeviceInputServer.ParsePort("1"), "1: the default port");
            Assert.AreEqual(12000, DeviceInputServer.ParsePort("12000"));
            Assert.AreEqual(0, DeviceInputServer.ParsePort("yes"), "not a number: off");
            Assert.AreEqual(0, DeviceInputServer.ParsePort("70000"), "out of range: off");
            Assert.AreEqual(0, DeviceInputServer.ParsePort("-5"), "signed: off");
        }

        [Test]
        public void RequestLine() {
            Assert.IsTrue(DeviceInputServer.ParseRequestLine("GET /tap?x=0.796&y=0.696&ms=80 HTTP/1.1", out var path, out var q));
            Assert.AreEqual("/tap", path);
            Assert.AreEqual("0.796", q["x"]);
            Assert.AreEqual("80", q["ms"]);

            Assert.IsTrue(DeviceInputServer.ParseRequestLine("GET /info HTTP/1.1", out path, out q));
            Assert.AreEqual("/info", path);
            Assert.AreEqual(0, q.Count);

            Assert.IsTrue(DeviceInputServer.ParseRequestLine("GET /test?run=a%20b+c HTTP/1.1", out path, out q));
            Assert.AreEqual("a b c", q["run"]);

            Assert.IsFalse(DeviceInputServer.ParseRequestLine("POST /tap HTTP/1.1", out _, out _), "GET only");
            Assert.IsFalse(DeviceInputServer.ParseRequestLine("", out _, out _));
        }

        [Test]
        public void AGameAnswersItsOwnPaths() {
            Assert.IsNull(DeviceInputServer.Reply("/test", none), "no handler yet");
            DeviceInputServer.Handle("/test", q => "{\"run\":\"" + q["run"] + "\"}");
            Assert.AreEqual("{\"run\":\"jump\"}", DeviceInputServer.Reply("/test", new Dictionary<string, string> { { "run", "jump" } }));
            StringAssert.StartsWith("{\"ok\":false,\"error\":\"KeyNotFoundException", DeviceInputServer.Reply("/test", none), "a handler that throws answers an error");
            DeviceInputServer.Handle("/test", q => null);
            Assert.AreEqual("{\"ok\":true}", DeviceInputServer.Reply("/test", none));
            DeviceInputServer.Handle("/test", null);
            Assert.IsNull(DeviceInputServer.Reply("/test", none), "taken away");
            Assert.Throws<ArgumentException>(() => DeviceInputServer.Handle("test", q => null));
        }

        private static string Head(params string[] headers) =>
            "GET /tap?x=0.5&y=0.5 HTTP/1.1\r\n" + string.Concat(Array.ConvertAll(headers, h => h + "\r\n")) + "\r\n";

        [Test]
        public void AScriptIsAnswered() {
            foreach (var host in new[] { "127.0.0.1:11010", "127.0.0.1:12001", "localhost:11010", "LOCALHOST", "[::1]:11010", "127.0.0.1" })
                Assert.IsTrue(DeviceInputServer.Allowed(Head("Host: " + host, "User-Agent: curl/8.7.1", "Accept: */*")), host);
            Assert.IsTrue(DeviceInputServer.Allowed(Head()), "a raw request with no headers");
            Assert.IsTrue(DeviceInputServer.Allowed(Head("Host: 127.0.0.1:11010", "Sec-Fetch-Site: none")), "an address typed into a browser");
        }

        [Test]
        public void AWebPageIsRefused() {
            const string host = "Host: 127.0.0.1:11010";
            foreach (var h in new[] {
                "Origin: https://example.com", "origin: null", "Referer: https://example.com/", "Sec-Fetch-Site: cross-site",
                "Sec-Fetch-Site: same-site", "SEC-FETCH-SITE: same-origin", "Host: example.com", "Host: example.com:11010" })
                Assert.IsFalse(DeviceInputServer.Allowed(Head(host, h)), h);
            foreach (var h in new[] { "rebound.example.com:11010", "127.0.0.1.example.com", "localhost.example.com:80", "127.0.0.1:80@example.com", "127.0.0.1:", "" })
                Assert.IsFalse(DeviceInputServer.Allowed(Head("Host: " + h)), "host '" + h + "'");
        }

        [Test]
        public void AHeadWithoutItsEndIsRefused() {
            Assert.IsFalse(DeviceInputServer.Allowed(null));
            Assert.IsFalse(DeviceInputServer.Allowed(""));
            Assert.IsFalse(DeviceInputServer.Allowed("GET /info HTTP/1.1\r\nHost: 127.0.0.1"));
            // A page pads the address until the headers that give it away no longer fit.
            var padded = "GET /cmd?run=x&pad=" + new string('a', 9000) + " HTTP/1.1\r\nOrigin: https://example.com\r\n\r\n";
            var read = DeviceInputServer.ReadHead(new MemoryStream(Encoding.ASCII.GetBytes(padded)), 8192, 1000);
            Assert.AreEqual(8192, read.Length);
            Assert.IsFalse(DeviceInputServer.Allowed(read));
        }

        // One byte a read, each after a wait.
        private sealed class Drip : MemoryStream {
            private readonly int wait;
            public Drip(string text, int wait) : base(Encoding.ASCII.GetBytes(text)) { this.wait = wait; }
            public override int Read(byte[] buffer, int offset, int count) { Thread.Sleep(wait); return base.Read(buffer, offset, 1); }
        }

        [Test]
        public void TheHeadIsReadToItsEndAndNoLongerThanTheDeadline() {
            var head = Head("Host: 127.0.0.1:11010");
            Assert.AreEqual(head, DeviceInputServer.ReadHead(new Drip(head, 0), 8192, 5000), "byte by byte");
            var clock = Stopwatch.StartNew();
            var cut = DeviceInputServer.ReadHead(new Drip(new string('a', 1000), 20), 8192, 200);
            Assert.Less(clock.ElapsedMilliseconds, 2000, "a slow sender is given up on");
            Assert.Less(cut.Length, 1000);
        }

        [Test]
        public void AGestureEnds() {
            Assert.AreEqual(80f, DeviceInputServer.GestureMs("80", 60f));
            Assert.AreEqual(0f, DeviceInputServer.GestureMs("0", 60f));
            Assert.AreEqual(DeviceInputServer.MaxGestureMs, DeviceInputServer.GestureMs("1e30", 60f));
            foreach (var bad in new[] { null, "", "soon", "-1", "NaN", "Infinity", "-Infinity", "1e99" })
                Assert.AreEqual(60f, DeviceInputServer.GestureMs(bad, 60f), "'" + bad + "'");
        }

        [Test]
        public void AnErrorIsValidJson() {
            Assert.AreEqual("{\"ok\":false,\"error\":\"a\\u0009b\\u0000 c \\\"d\\\" \\\\\"}", DeviceInputServer.Error("a\tb\0\nc \"d\" \\"));
            Assert.AreEqual("{\"ok\":false,\"error\":\"\"}", DeviceInputServer.Error(null));
        }
    }
}
