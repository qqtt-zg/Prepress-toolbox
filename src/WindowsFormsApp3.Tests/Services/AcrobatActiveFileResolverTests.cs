using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using WindowsFormsApp3.Services;
using Xunit;

namespace WindowsFormsApp3.Tests.Services
{
    public class AcrobatActiveFileResolverTests
    {
        private readonly Guid _session = Guid.NewGuid();
        private readonly Guid _nonce = Guid.NewGuid();
        private static readonly DateTime Started = new DateTime(2026, 12, 3, 7, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void ReplyPreservesUncAndRequiresExactForegroundAndNonce()
        {
            var state = Reply();
            Assert.True(AcrobatActiveFileResolver.IsCurrentReply(state, 45, 0x123, Started, _session, _nonce));
            Assert.Equal(@"\\车间\印前\字 体.pdf", state.FilePath);
            Assert.False(AcrobatActiveFileResolver.IsCurrentReply(state, 99, 0x123, Started, _session, _nonce));
            Assert.False(AcrobatActiveFileResolver.IsCurrentReply(state, 45, 0x456, Started, _session, _nonce));
            Assert.False(AcrobatActiveFileResolver.IsCurrentReply(state, 45, 0x123, Started.AddSeconds(1), _session, _nonce));
            Assert.False(AcrobatActiveFileResolver.IsCurrentReply(state, 45, 0x123, Started, Guid.NewGuid(), _nonce));
            Assert.False(AcrobatActiveFileResolver.IsCurrentReply(state, 45, 0x123, Started, _session, Guid.NewGuid()));
        }

        [Fact]
        public void MissingDirtyFlagAmbiguousPageAndInvalidPathNeverAuthorizeDiskRead()
        {
            var state = Reply();
            Assert.True(state.CanReadSavedPage);
            state.NeedsSave = null;
            Assert.False(state.CanReadSavedPage);
            state.NeedsSave = true;
            Assert.False(state.CanReadSavedPage);
            state.NeedsSave = false;
            state.PageNumber = 0;
            Assert.False(state.CanReadSavedPage);
            state.PageNumber = 2;
            state.FilePath = @"D:relative.pdf";
            Assert.False(state.CanReadSavedPage);
        }

        [Fact]
        public void PreviouslyVerifiedReplyLosesAuthorityWhenForegroundChanges()
        {
            (int Pid, long Window, DateTime Started)? foreground = (45, 0x123, Started);
            var resolver = new AcrobatActiveFileResolver("", () => foreground);
            var reply = Reply();
            Assert.True(resolver.IsStillForeground(reply));
            foreground = (45, 0x124, Started);
            Assert.False(resolver.IsStillForeground(reply));
            foreground = null;
            Assert.False(resolver.IsStillForeground(reply));
        }

        [Fact]
        public async Task CancellationIsHonoredBeforeAnyWindowOrFileAccess()
        {
            var resolver = new AcrobatActiveFileResolver();
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => resolver.RequestAsync(cancelled.Token));
        }

        [Fact]
        public async Task BridgeWaitsForFreshReplyAndCleansExchangeFiles()
        {
            string root = Path.Combine(Path.GetTempPath(), "PitStop-bridge-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var response = JObject.FromObject(Reply());
                var discovery = Path.Combine(root, $"acrobat_active_doc.45.{_session:D}.json");
                File.WriteAllText(discovery, response.ToString());
                var resolver = new AcrobatActiveFileResolver(root, () => (45, 0x123, Started));
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                var pending = resolver.RequestAsync(timeout.Token);

                string request = null;
                while (request == null && !pending.IsCompleted)
                {
                    request = Directory.EnumerateFiles(root, "acrobat_request.*.json").SingleOrDefault();
                    if (request == null)
                        await Task.Delay(10);
                }
                Assert.NotNull(request);
                var input = JObject.Parse(File.ReadAllText(request));
                string nonce = (string)input["requestNonce"];
                Assert.NotEqual(_nonce.ToString("D"), nonce);
                Assert.Equal("0x123", (string)input["windowHandle"]);

                response["RequestNonce"] = nonce;
                string reply = Path.Combine(root, $"acrobat_reply.45.{_session:D}.{nonce}.json");
                File.WriteAllText(reply + ".tmp", response.ToString());
                File.Move(reply + ".tmp", reply);

                var received = await pending;
                Assert.NotNull(received);
                Assert.Equal(Guid.Parse(nonce), received.RequestNonce);
                Assert.True(received.CanReadSavedPage);
                Assert.Equal(discovery, Assert.Single(Directory.EnumerateFiles(root)));
            }
            finally
            {
                foreach (string file in Directory.EnumerateFiles(root))
                    File.Delete(file);
                Directory.Delete(root);
            }
        }

        [Fact]
        public async Task ValidDiscoverySnapshotAndExpiredReplyCannotSatisfyNewCaptureRequest()
        {
            string root = Path.Combine(Path.GetTempPath(), "PitStop-bridge-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var snapshot = Reply();
                string discovery = Path.Combine(root, $"acrobat_active_doc.45.{_session:D}.json");
                string expired = Path.Combine(root, $"acrobat_reply.45.{_session:D}.{_nonce:D}.json");
                string json = JObject.FromObject(snapshot).ToString();
                File.WriteAllText(discovery, json);
                File.WriteAllText(expired, json);
                var resolver = new AcrobatActiveFileResolver(root, () => (45, 0x123, Started));
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));

                Assert.Null(await resolver.RequestAsync(timeout.Token));
                Assert.Equal(new[] { discovery, expired },
                    Directory.EnumerateFiles(root).OrderBy(path => path, StringComparer.Ordinal));
            }
            finally
            {
                foreach (string file in Directory.EnumerateFiles(root))
                    File.Delete(file);
                Directory.Delete(root);
            }
        }

        [Fact]
        public async Task TwoLiveDiscoverySessionsForSameProcessFailClosed()
        {
            string root = Path.Combine(Path.GetTempPath(), "PitStop-bridge-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var snapshot = Reply();
                string first = Path.Combine(root, $"acrobat_active_doc.45.{snapshot.SessionId:D}.json");
                File.WriteAllText(first, JObject.FromObject(snapshot).ToString());
                snapshot.SessionId = Guid.NewGuid();
                string second = Path.Combine(root, $"acrobat_active_doc.45.{snapshot.SessionId:D}.json");
                File.WriteAllText(second, JObject.FromObject(snapshot).ToString());
                var resolver = new AcrobatActiveFileResolver(root, () => (45, 0x123, Started));
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));

                Assert.Null(await resolver.RequestAsync(timeout.Token));
                Assert.Equal(2, Directory.EnumerateFiles(root).Count());
                Assert.Empty(Directory.EnumerateFiles(root, "acrobat_request.*.json"));
            }
            finally
            {
                foreach (string file in Directory.EnumerateFiles(root))
                    File.Delete(file);
                Directory.Delete(root);
            }
        }

        [Theory]
        [InlineData(@"\\?\UNC\192.168.0.10\share\测试 01.pdf", @"\\192.168.0.10\share\测试 01.pdf")]
        [InlineData(@"//192.168.0.10/share/子目录/测试.pdf", @"\\192.168.0.10\share\子目录\测试.pdf")]
        [InlineData(@"\\?\D:\orders\铭牌.pdf", @"D:\orders\铭牌.pdf")]
        [InlineData(@"\\车间\印前\字 体.pdf", @"\\车间\印前\字 体.pdf")]
        public void NormalizesNetworkAndExtendedPdfPaths(string raw, string expected)
        {
            Assert.Equal(expected, AcrobatActiveFileResolver.NormalizePdfPath(raw));
            Assert.True(AcrobatActiveFileResolver.IsFullPdfPath(raw));
            var state = Reply();
            state.FilePath = raw;
            Assert.True(state.CanReadSavedPage);
            Assert.Equal(expected, state.NormalizedFilePath);
        }

        private AcrobatActiveDocState Reply() => new AcrobatActiveDocState
        {
            SchemaVersion = 1,
            AcrobatPid = 45,
            ProcessStartUtc = Started,
            SessionId = _session,
            WindowHandle = "0x123",
            RequestNonce = _nonce,
            Seq = 3,
            HasActiveDoc = true,
            NeedsSave = false,
            PageNumber = 2,
            TotalPages = 3,
            FilePath = @"\\车间\印前\字 体.pdf"
        };
    }
}
