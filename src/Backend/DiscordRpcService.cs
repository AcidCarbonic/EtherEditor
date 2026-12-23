using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Collections.Generic;

namespace EtherEditorNative.Backend
{
    /// <summary>
    /// Discord Rich Presence (RPC) Service thuần C# .NET không cần phụ thuộc thư viện ngoài.
    /// Tự động kết nối trực tiếp với Discord Desktop client qua Windows Local Named Pipe.
    /// </summary>
    public class DiscordRpcService
    {
        private static readonly Lazy<DiscordRpcService> _instance = new Lazy<DiscordRpcService>(() => new DiscordRpcService());
        public static DiscordRpcService Instance
        {
            get { return _instance.Value; }
        }

        public const string APPLICATION_ID = "1558495991273889884";
        public const string GITHUB_REPO_URL = "https://github.com/AcidCarbonic/EhterEditor";

        private NamedPipeClientStream _pipeStream;
        private readonly object _lock = new object();
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer();
        private readonly long _startTimestamp;
        private CancellationTokenSource _cts;

        private bool _isConnected = false;
        private bool _isDisposed = false;
        private bool _isEnabled = false;

        public bool IsEnabled
        {
            get { return _isEnabled; }
            set
            {
                lock (_lock)
                {
                    if (_isEnabled == value) return;
                    _isEnabled = value;
                    if (!_isEnabled)
                    {
                        SendEmptyActivityPacket();
                        ClosePipe();
                        Logger.Info("DiscordRPC", "Discord Rich Presence đã được người dùng TẮT.");
                    }
                    else
                    {
                        Logger.Info("DiscordRPC", "Discord Rich Presence đã được người dùng BẬT.");
                        Task.Run(() =>
                        {
                            try
                            {
                                lock (_lock)
                                {
                                    if (_isEnabled && !_isConnected && !_isDisposed)
                                    {
                                        TryConnectAndHandshake();
                                    }
                                }
                            }
                            catch { }
                        });
                    }
                }
            }
        }

        private string _currentDetails = "Trang chủ Ether Editor";
        private string _currentState = "Sẵn sàng biên soạn Wiki";
        private string _currentLargeImage = "app_logo";
        private string _currentLargeText = "Ether Editor v2.0";
        private string _currentSmallImage = null;
        private string _currentSmallText = null;

        private DiscordRpcService()
        {
            _startTimestamp = (long)(DateTime.UtcNow.Subtract(new DateTime(1970, 1, 1))).TotalSeconds;
        }

        public void Initialize()
        {
            if (_cts != null) return;
            _cts = new CancellationTokenSource();

            Task.Run(() => ConnectionLoopAsync(_cts.Token));
        }

        public void Shutdown()
        {
            _isDisposed = true;
            try
            {
                if (_cts != null) _cts.Cancel();
                ClosePipe();
            }
            catch { }
        }

        public void SetHomePresence(bool isIdle = false)
        {
            string details = isIdle ? "Đang treo máy" : "Đang ở trang chủ";
            UpdatePresence(details, "Ether Editor v2.0", "2", "Ether Editor", "logo", "Ether Editor");
        }

        public void SetTranslatingPresence(string gameName, string articleTitle = null, string mode = null, bool isIdle = false)
        {
            string status = isIdle ? "Đang treo máy" : (!string.IsNullOrEmpty(mode) ? mode : "Đang soạn thảo");
            string gName = !string.IsNullOrEmpty(gameName) ? gameName : "Honkai: Star Rail";

            // Dòng 1 (Details - Dòng 2 trên Discord Card): Trạng thái - Tên game
            string details = string.Format("{0} - {1}", status, gName);

            // Dòng 2 (State - Dòng 3 hiển thị trên Discord Card): Tên file.json
            string fileName = !string.IsNullOrEmpty(articleTitle) ? articleTitle : "Chưa tiêu đề";
            if (!fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                fileName += ".json";
            }

            string state = fileName;
            
            // Tài nguyên ảnh lớn theo game (1 là ZZZ, 2 là HSR, 3 là Genshin Impact)
            string largeKey = "2"; // Mặc định là HSR
            string largeText = gName;

            if (!string.IsNullOrEmpty(gameName))
            {
                string lower = gameName.ToLowerInvariant();
                if (lower.Contains("zenless") || lower.Contains("zzz"))
                {
                    largeKey = "1";
                    largeText = "Zenless Zone Zero";
                }
                else if (lower.Contains("star rail") || lower.Contains("hsr"))
                {
                    largeKey = "2";
                    largeText = "Honkai: Star Rail";
                }
                else if (lower.Contains("genshin") || lower.Contains("gi"))
                {
                    largeKey = "3";
                    largeText = "Genshin Impact";
                }
            }

            // Ảnh nhỏ (small_image) là biểu tượng ứng dụng Ether Editor với key "logo"
            UpdatePresence(details, state, largeKey, largeText, "logo", "Ether Editor");
        }

        public void UpdatePresence(string details, string state, string largeImageKey = "2", string largeImageText = "Ether Editor", string smallImageKey = null, string smallImageText = null)
        {
            lock (_lock)
            {
                _currentDetails = details;
                _currentState = state;
                _currentLargeImage = largeImageKey;
                _currentLargeText = largeImageText;
                _currentSmallImage = smallImageKey;
                _currentSmallText = smallImageText;

                if (_isEnabled && _isConnected)
                {
                    SendActivityPacket();
                }
            }
        }

        private async Task ConnectionLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested && !_isDisposed)
            {
                if (_isEnabled && !_isConnected)
                {
                    TryConnectAndHandshake();
                }

                // Kiểm tra lại trạng thái kết nối định kỳ mỗi 5 giây
                try
                {
                    await Task.Delay(5000, token);
                }
                catch (TaskCanceledException)
                {
                    break;
                }
            }
        }

        private void TryConnectAndHandshake()
        {
            lock (_lock)
            {
                ClosePipe();

                // Quét qua các Pipe tiêu chuẩn của Discord (discord-ipc-0 đến discord-ipc-9 và fallback discord-rpc-0)
                for (int i = 0; i < 10; i++)
                {
                    string[] pipeCandidates = new[] { "discord-ipc-" + i, "discord-rpc-" + i };
                    foreach (var pipeName in pipeCandidates)
                    {
                        NamedPipeClientStream pipe = null;
                        try
                        {
                            pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                            pipe.Connect(350); // Timeout 350ms mỗi pipe để không tốn thời gian

                            _pipeStream = pipe;

                            // 1. Gửi Handshake (Opcode 0)
                            var handshakeObj = new Dictionary<string, object>
                            {
                                { "v", 1 },
                                { "client_id", APPLICATION_ID }
                            };
                            string handshakeJson = _serializer.Serialize(handshakeObj);
                            WritePacket(0, handshakeJson);

                            // 2. Đọc phản hồi READY
                            int opcode;
                            string responseJson = ReadPacket(out opcode);
                            if (!string.IsNullOrEmpty(responseJson) && responseJson.Contains("READY"))
                            {
                                _isConnected = true;
                                Logger.Info("DiscordRPC", string.Format("Connected to {0} successfully (AppID: {1})", pipeName, APPLICATION_ID));
                                SendActivityPacket();
                                return; // Kết nối thành công!
                            }
                        }
                        catch
                        {
                            if (pipe != null)
                            {
                                try { pipe.Dispose(); } catch { }
                            }
                            ClosePipe();
                        }
                    }
                }
            }
        }

        private void SendActivityPacket()
        {
            try
            {
                if (_pipeStream == null || !_pipeStream.IsConnected)
                {
                    _isConnected = false;
                    return;
                }

                var activity = new Dictionary<string, object>
                {
                    { "details", _currentDetails ?? "" },
                    { "state", _currentState ?? "" },
                    { "timestamps", new Dictionary<string, object> { { "start", _startTimestamp } } }
                };

                var assets = new Dictionary<string, object>();
                if (!string.IsNullOrEmpty(_currentLargeImage))
                {
                    assets["large_image"] = _currentLargeImage;
                    if (!string.IsNullOrEmpty(_currentLargeText)) assets["large_text"] = _currentLargeText;
                }
                if (!string.IsNullOrEmpty(_currentSmallImage))
                {
                    assets["small_image"] = _currentSmallImage;
                    if (!string.IsNullOrEmpty(_currentSmallText)) assets["small_text"] = _currentSmallText;
                }
                if (assets.Count > 0)
                {
                    activity["assets"] = assets;
                }

                // Nút bấm dẫn tới dự án GitHub
                var buttons = new List<object>
                {
                    new Dictionary<string, string>
                    {
                        { "label", "GitHub" },
                        { "url", GITHUB_REPO_URL }
                    }
                };
                activity["buttons"] = buttons;

                var root = new Dictionary<string, object>
                {
                    { "cmd", "SET_ACTIVITY" },
                    { "args", new Dictionary<string, object>
                        {
                            { "pid", Process.GetCurrentProcess().Id },
                            { "activity", activity }
                        }
                    },
                    { "nonce", Guid.NewGuid().ToString("N") }
                };

                string json = _serializer.Serialize(root);
                Logger.Info("DiscordRPC", "Sent payload: " + json);
                WritePacket(1, json); // Opcode 1 (FRAME)
            }
            catch (Exception)
            {
                _isConnected = false;
                ClosePipe();
            }
        }

        private void SendEmptyActivityPacket()
        {
            try
            {
                if (_pipeStream == null || !_pipeStream.IsConnected) return;

                var root = new Dictionary<string, object>
                {
                    { "cmd", "SET_ACTIVITY" },
                    { "args", new Dictionary<string, object>
                        {
                            { "pid", Process.GetCurrentProcess().Id },
                            { "activity", null }
                        }
                    },
                    { "nonce", Guid.NewGuid().ToString("N") }
                };

                string json = _serializer.Serialize(root);
                WritePacket(1, json);
            }
            catch { }
        }

        private void WritePacket(int opcode, string json)
        {
            byte[] payloadBytes = Encoding.UTF8.GetBytes(json);
            byte[] headerBytes = new byte[8];

            BitConverter.GetBytes(opcode).CopyTo(headerBytes, 0);
            BitConverter.GetBytes(payloadBytes.Length).CopyTo(headerBytes, 4);

            _pipeStream.Write(headerBytes, 0, 8);
            _pipeStream.Write(payloadBytes, 0, payloadBytes.Length);
            _pipeStream.Flush();
        }

        private string ReadPacket(out int opcode)
        {
            opcode = -1;
            byte[] header = new byte[8];
            int read = _pipeStream.Read(header, 0, 8);
            if (read < 8) return null;

            opcode = BitConverter.ToInt32(header, 0);
            int length = BitConverter.ToInt32(header, 4);
            if (length <= 0 || length > 1024 * 64) return null;

            byte[] buffer = new byte[length];
            int totalRead = 0;
            while (totalRead < length)
            {
                int r = _pipeStream.Read(buffer, totalRead, length - totalRead);
                if (r <= 0) break;
                totalRead += r;
            }

            return Encoding.UTF8.GetString(buffer, 0, totalRead);
        }

        private void ClosePipe()
        {
            try
            {
                _isConnected = false;
                if (_pipeStream != null)
                {
                    _pipeStream.Dispose();
                    _pipeStream = null;
                }
            }
            catch { }
        }
    }
}
