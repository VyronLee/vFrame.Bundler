using System.Net;
using System.Net.Sockets;
using NUnit.Framework;

namespace vFrame.Bundler.Tests.EditMode
{
    public sealed class BundlerProfilerTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void ProfilerOptionControlsListenerLifetime(bool enabled)
        {
            var reservation = new TcpListener(IPAddress.Loopback, 0);
            reservation.Start();
            var port = ((IPEndPoint)reservation.LocalEndpoint).Port;
            reservation.Stop();

            var options = new BundlerOptions { ListenAddress = $"http://127.0.0.1:{port}/" };
            // Leaving the option unset also proves the compatibility default.
            if (!enabled) options.EnableProfiler = false;
            var bundler = new Bundler(new BundlerManifest(), options);
            try {
                Assert.That(CanConnect(port), Is.EqualTo(enabled));
                bundler.Update();
            }
            finally {
                bundler.Destroy();
            }
            Assert.That(CanConnect(port), Is.False, "Destroy must release the profiler listener.");
        }

        private static bool CanConnect(int port)
        {
            using var client = new TcpClient();
            try {
                client.Connect(IPAddress.Loopback, port);
                return true;
            }
            catch (SocketException) {
                return false;
            }
        }
    }
}
