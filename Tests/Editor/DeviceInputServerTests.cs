using System;
using System.Collections.Generic;

using NUnit.Framework;

namespace Engine.DeviceInput.Tests {

    // The launch value, the request line and a game's own paths. The socket and the touches are driven on a running build.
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
    }
}
