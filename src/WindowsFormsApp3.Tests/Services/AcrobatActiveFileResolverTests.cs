using System;
using System.Diagnostics;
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
        public async Task DetachedEditorMustProveTheDocumentPathAndStopOnATabSwitch()
        {
            string root = Path.Combine(Path.GetTempPath(), "PitStop-bridge-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var source = Reply();
                string snapshotPath = Path.Combine(root, $"acrobat_active_doc.45.{_session:D}.json");
                File.WriteAllText(snapshotPath, JObject.FromObject(source).ToString());
                (int Pid, long Window, DateTime Started)? foreground = (45, 0xBEE, Started);
                var resolver = new AcrobatActiveFileResolver(root, () => foreground);
                var editor = new IntPtr(0xBEE);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                var pending = resolver.RequestForEditorAsync(source, editor, timeout.Token);
                string request = null;
                while (request == null && !pending.IsCompleted)
                {
                    request = Directory.EnumerateFiles(root, "acrobat_request.*.json").SingleOrDefault();
                    if (request == null)
                        await Task.Delay(10);
                }

                Assert.NotNull(request);
                var input = JObject.Parse(File.ReadAllText(request));
                Assert.Equal(source.WindowHandle, (string)input["windowHandle"]);
                string nonce = (string)input["requestNonce"];
                var response = Reply();
                response.RequestNonce = Guid.Parse(nonce);
                response.Seq = 4;
                string reply = Path.Combine(root, $"acrobat_reply.45.{_session:D}.{nonce}.json");
                File.WriteAllText(reply + ".tmp", JObject.FromObject(response).ToString());
                File.Move(reply + ".tmp", reply);

                var verified = await pending;
                Assert.True(AcrobatActiveFileResolver.MatchesLinkedDocument(source, verified, requireSamePage: true));
                Assert.True(resolver.IsEditorContextCurrent(verified, editor, requireSamePage: true));

                response.Seq = 5;
                response.FilePath = @"\\车间\其他订单\字 体.pdf";
                File.WriteAllText(snapshotPath, JObject.FromObject(response).ToString());
                Assert.False(AcrobatActiveFileResolver.MatchesLinkedDocument(source, response, requireSamePage: false));
                Assert.False(resolver.IsEditorContextCurrent(verified, editor, requireSamePage: true));

                foreground = (45, 0xBAD, Started);
                Assert.Null(await resolver.RequestForEditorAsync(source, editor, timeout.Token));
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

        [Fact]
        public void CheckLinkedDocumentStateDetectsSwitchSaveAsAndCloseWhileKeepingSameDocumentActive()
        {
            string root = Path.Combine(Path.GetTempPath(), "PitStop-bridge-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                using var current = Process.GetCurrentProcess();
                int pid = current.Id;
                DateTime started = current.StartTime.ToUniversalTime();
                var linked = new AcrobatActiveDocState
                {
                    SchemaVersion = 1,
                    AcrobatPid = pid,
                    ProcessStartUtc = started,
                    SessionId = _session,
                    WindowHandle = "0x123",
                    Seq = 10,
                    HasActiveDoc = true,
                    NeedsSave = false,
                    PageNumber = 1,
                    TotalPages = 1,
                    FilePath = @"D:\原稿\276 铭牌.pdf"
                };

                string snapshotPath = Path.Combine(root, $"acrobat_active_doc.{pid}.{_session:D}.json");
                var resolver = new AcrobatActiveFileResolver(root);

                void WriteSnapshot(long seq, bool hasActiveDoc, string filePath, bool needsSave = false, int totalPages = 1)
                {
                    var state = new AcrobatActiveDocState
                    {
                        SchemaVersion = 1,
                        AcrobatPid = pid,
                        ProcessStartUtc = started,
                        SessionId = _session,
                        WindowHandle = "0x123",
                        Seq = seq,
                        HasActiveDoc = hasActiveDoc,
                        NeedsSave = needsSave,
                        PageNumber = 1,
                        TotalPages = totalPages,
                        FilePath = filePath
                    };
                    File.WriteAllText(snapshotPath, JObject.FromObject(state).ToString());
                }

                // 1. 读取前的旧快照（Seq < linked.Seq）不会误触发清空
                WriteSnapshot(seq: 9, hasActiveDoc: true, filePath: @"D:\原稿\上一款.pdf");
                Assert.Equal(AcrobatLinkedDocState.Active, resolver.CheckLinkedDocumentState(linked, Array.Empty<IntPtr>()));

                // 2. 同文件编辑、跑完 PitStop 动作增加页数或原位保存 -> 保持 Active
                WriteSnapshot(seq: 11, hasActiveDoc: true, filePath: @"D:\原稿\276 铭牌.pdf", needsSave: true, totalPages: 45);
                Assert.Equal(AcrobatLinkedDocState.Active, resolver.CheckLinkedDocumentState(linked, Array.Empty<IntPtr>()));

                // 3. 用 MyAcroPlugin 另存到监控路径（即使文件名相同但目录不同）-> 判定为 SwitchedOrSavedAs
                WriteSnapshot(seq: 12, hasActiveDoc: true, filePath: @"D:\监控路径\276 铭牌.pdf");
                Assert.Equal(AcrobatLinkedDocState.SwitchedOrSavedAs, resolver.CheckLinkedDocumentState(linked, Array.Empty<IntPtr>()));

                // 4. 未关闭旧文件但打开或切换到另一份 PDF -> 判定为 SwitchedOrSavedAs
                WriteSnapshot(seq: 13, hasActiveDoc: true, filePath: @"D:\原稿\281 另一款.pdf");
                Assert.Equal(AcrobatLinkedDocState.SwitchedOrSavedAs, resolver.CheckLinkedDocumentState(linked, Array.Empty<IntPtr>()));

                // 5. 切换到新建未保存文档（无完整 .pdf 路径）-> 也必须判定为 SwitchedOrSavedAs 防串稿
                WriteSnapshot(seq: 14, hasActiveDoc: true, filePath: "");
                Assert.Equal(AcrobatLinkedDocState.SwitchedOrSavedAs, resolver.CheckLinkedDocumentState(linked, Array.Empty<IntPtr>()));

                // 6. 盘符路径使用正斜杠时仍正确归一到同一文件 -> 保持 Active
                WriteSnapshot(seq: 15, hasActiveDoc: true, filePath: "D:/原稿/276 铭牌.pdf");
                Assert.Equal(AcrobatLinkedDocState.Active, resolver.CheckLinkedDocumentState(linked, Array.Empty<IntPtr>()));

                // 7. 关闭所有文档 -> 判定为 Closed
                WriteSnapshot(seq: 16, hasActiveDoc: false, filePath: "");
                Assert.Equal(AcrobatLinkedDocState.Closed, resolver.CheckLinkedDocumentState(linked, Array.Empty<IntPtr>()));

                // 8. 切到另一份 PDF 但原稿仍在 Acrobat 后台标签页打开 -> 判定为 BackgroundTab（不清空，仅防串稿暂挂）
                WriteSnapshot(seq: 17, hasActiveDoc: true, filePath: @"D:\原稿\281 另一款.pdf");
                Assert.Equal(AcrobatLinkedDocState.BackgroundTab,
                    resolver.CheckLinkedDocumentState(linked, Array.Empty<IntPtr>(), _ => true));
                Assert.Equal(AcrobatLinkedDocState.SwitchedOrSavedAs,
                    resolver.CheckLinkedDocumentState(linked, Array.Empty<IntPtr>(), _ => false));
            }
            finally
            {
                foreach (string file in Directory.EnumerateFiles(root))
                    File.Delete(file);
                Directory.Delete(root);
            }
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
