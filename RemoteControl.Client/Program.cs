using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Win32;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using WinForms = System.Windows.Forms;

namespace RemoteControl.Agent
{
    class Program
    {
        private static string HUB_URL = "http://localhost:5000/controlHub";
        private static HubConnection? connection;
        private static KeyLoggerService? _keylogger;
        private static WebcamService? _webcam;
        private static readonly SemaphoreSlim _connectionLock = new SemaphoreSlim(1, 1);

        [STAThread]
        static async Task Main(string[] args)
        {
            Console.Title = "Remote Control Agent";
            Console.WriteLine($"Đang kết nối tới: {HUB_URL}...");

            // Khởi tạo kết nối
            connection = new HubConnectionBuilder()
                .WithUrl(HUB_URL)
                .WithAutomaticReconnect()
                .Build();

            // Xử lý sự kiện kết nối
            connection.Closed += async (error) =>
            {
                Console.WriteLine($"Mất kết nối: {error?.Message}");
                await Task.Delay(new Random().Next(0, 5) * 1000);
                await Reconnect();
            };

            connection.Reconnected += async (connectionId) =>
            {
                Console.WriteLine("Đã kết nối lại!");
                await SendLog($"Agent đã online trở lại - {DateTime.Now:HH:mm:ss}");
            };

            // Đăng ký lệnh
            RegisterCommands();

            // Kết nối
            await ConnectWithRetry();

            // Giữ chương trình chạy
            await Task.Delay(Timeout.Infinite);
        }

        private static async Task ConnectWithRetry(int maxRetries = 5)
        {
            for (int retry = 0; retry < maxRetries; retry++)
            {
                try
                {
                    await connection!.StartAsync();
                    Console.WriteLine("--> Đã kết nối thành công!");
                    await SendLog($"Máy {Environment.MachineName} ({Environment.UserName}) đã online.");
                    return;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Lỗi kết nối (lần {retry + 1}/{maxRetries}): {ex.Message}");
                    if (retry < maxRetries - 1)
                    {
                        await Task.Delay(2000 * (retry + 1)); // Exponential backoff
                    }
                }
            }
            Console.WriteLine("Không thể kết nối sau nhiều lần thử. Đang thoát...");
            Environment.Exit(1);
        }

        private static async Task Reconnect()
        {
            await _connectionLock.WaitAsync();
            try
            {
                if (connection?.State == HubConnectionState.Disconnected)
                {
                    Console.WriteLine("Đang thử kết nối lại...");
                    await ConnectWithRetry();
                }
            }
            finally
            {
                _connectionLock.Release();
            }
        }

        private static void RegisterCommands()
        {
            // 1. Process Commands
            connection!.On("GetProcesses", async () =>
            {
                try
                {
                    Console.WriteLine("Processing GetProcesses command...");

                    var processes = Process.GetProcesses()
                        .Where(p => !string.IsNullOrEmpty(p.ProcessName))
                        .Select(p => new
                        {
                            id = p.Id,
                            name = p.ProcessName
                        })
                        .OrderBy(p => p.name)
                        .ToList();

                    Console.WriteLine($"Found {processes.Count} processes");

                    // Gửi dữ liệu về server
                    await connection.InvokeAsync("ReceiveProcesses", processes);
                    await SendLog($"Sent {processes.Count} processes to server");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error getting processes: {ex.Message}");
                    await SendLog($"Error getting processes: {ex.Message}");
                }
            });

            connection.On<int>("KillProcess", async (pid) =>
            {
                try
                {
                    var process = Process.GetProcessById(pid);
                    string name = process.ProcessName;
                    process.Kill();
                    await SendLog($"Killed process: {name} (PID: {pid})");
                }
                catch (Exception ex)
                {
                    await SendLog($"Error killing process {pid}: {ex.Message}");
                }
            });

            // 2. Start Application
            connection.On<string>("StartApplication", async (name) =>
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(name))
                        throw new ArgumentException("Tên ứng dụng không hợp lệ");

                    Process.Start(new ProcessStartInfo
                    {
                        FileName = name,
                        UseShellExecute = true,
                        WindowStyle = ProcessWindowStyle.Normal
                    });

                    await SendLog($"Đã mở ứng dụng: {name}");
                }
                catch (Exception ex)
                {
                    await SendLog($"Lỗi mở app '{name}': {ex.Message}");
                }
            });

            // 3. Screenshot
            connection.On("RequestScreenshot", async () =>
            {
                try
                {
                    string b64 = CaptureScreen();
                    if (!string.IsNullOrEmpty(b64))
                    {
                        await connection.InvokeAsync("ReceiveScreenshot", b64);
                        await SendLog("Đã chụp và gửi màn hình");
                    }
                    else
                    {
                        await SendLog("Lỗi: Không thể chụp màn hình");
                    }
                }
                catch (Exception ex)
                {
                    await SendLog($"Lỗi chụp màn hình: {ex.Message}");
                }
            });

            // 4. Keylogger
            connection.On("StartKeylogger", async () =>
            {
                try
                {
                    if (_keylogger == null)
                    {
                        _keylogger = new KeyLoggerService();
                        _keylogger.OnKeyPressed += async (key) =>
                        {
                            if (connection.State == HubConnectionState.Connected)
                            {
                                await connection.InvokeAsync("ReceiveKey", key);
                            }
                        };
                    }

                    _keylogger.Start();
                    await SendLog("Keylogger: Đã bật");
                }
                catch (Exception ex)
                {
                    await SendLog($"Lỗi bật keylogger: {ex.Message}");
                }
            });

            connection.On("StopKeylogger", async () =>
            {
                try
                {
                    _keylogger?.Stop();
                    await SendLog("Keylogger: Đã tắt");
                }
                catch (Exception ex)
                {
                    await SendLog($"Lỗi tắt keylogger: {ex.Message}");
                }
            });

            // 5. System Control
            connection.On("Shutdown", async () =>
            {
                try
                {
                    Process.Start("shutdown", "/s /t 5 /c \"Remote Control Agent đang tắt máy...\"");
                    await SendLog("Máy sẽ tắt sau 5 giây...");
                }
                catch (Exception ex)
                {
                    await SendLog($"Lỗi shutdown: {ex.Message}");
                }
            });

            connection.On("Restart", async () =>
            {
                try
                {
                    Process.Start("shutdown", "/r /t 5 /c \"Remote Control Agent đang khởi động lại máy...\"");
                    await SendLog("Máy sẽ khởi động lại sau 5 giây...");
                }
                catch (Exception ex)
                {
                    await SendLog($"Lỗi restart: {ex.Message}");
                }
            });

            // 6. Registry
            connection.On<string, string, string, string>("SetRegistry", async (root, path, key, val) =>
            {
                try
                {
                    string res = RegistryHelper.SetValue(root, path, key, val);
                    await SendLog(res);
                }
                catch (Exception ex)
                {
                    await SendLog($"Lỗi registry: {ex.Message}");
                }
            });

            // 7. Webcam Control
            connection.On("StartWebcam", async () =>
            {
                try
                {
                    if (_webcam == null)
                    {
                        _webcam = new WebcamService();
                        _webcam.OnFrameCaptured += async (base64) =>
                        {
                            if (connection.State == HubConnectionState.Connected)
                            {
                                await connection.InvokeAsync("ReceiveWebcam", base64);
                            }
                        };
                    }

                    _webcam.Start();
                    await SendLog("Webcam: Đã bật");
                }
                catch (Exception ex)
                {
                    await SendLog($"Lỗi bật webcam: {ex.Message}");
                }
            });

            connection.On("StopWebcam", async () =>
            {
                try
                {
                    _webcam?.Stop();
                    await SendLog("Webcam: Đã tắt");
                }
                catch (Exception ex)
                {
                    await SendLog($"Lỗi tắt webcam: {ex.Message}");
                }
            });

            // 8. Ping
            connection.On("Ping", async () =>
            {
                try
                {
                    await connection.InvokeAsync("Pong", DateTime.Now);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Lỗi Ping: {ex.Message}");
                }
            });

            // 9. Exit Agent
            connection.On("ExitAgent", async () =>
            {
                try
                {
                    await SendLog("Agent đang thoát...");
                    _keylogger?.Stop();
                    _webcam?.Stop();
                    await Task.Delay(1000);
                    Environment.Exit(0);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Lỗi thoát agent: {ex.Message}");
                }
            });

            // 10. Get System Info
            connection.On("GetSystemInfo", async () =>
            {
                try
                {
                    var info = new
                    {
                        MachineName = Environment.MachineName,
                        UserName = Environment.UserName,
                        OSVersion = Environment.OSVersion.ToString(),
                        ProcessorCount = Environment.ProcessorCount,
                        WorkingSet = Environment.WorkingSet / 1024 / 1024 + " MB",
                        CurrentDirectory = Environment.CurrentDirectory,
                        SystemDirectory = Environment.SystemDirectory,
                        TickCount = Environment.TickCount,
                        DateTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                    };

                    await connection.InvokeAsync("ReceiveSystemInfo", info);
                    await SendLog("Đã gửi thông tin hệ thống");
                }
                catch (Exception ex)
                {
                    await SendLog($"Lỗi lấy system info: {ex.Message}");
                }
            });
        }

        private static async Task SendLog(string msg)
        {
            try
            {
                if (connection?.State == HubConnectionState.Connected)
                {
                    var logMessage = $"[{DateTime.Now:HH:mm:ss}] {msg}";
                    await connection.InvokeAsync("ReceiveLog", logMessage);
                    Console.WriteLine(logMessage);
                }
                else
                {
                    Console.WriteLine($"[LOG - OFFLINE] {msg}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR SendLog] {ex.Message}");
            }
        }

        // --- HÀM CHỤP MÀN HÌNH ĐƠN GIẢN VÀ HIỆU QUẢ ---
        private static string CaptureScreen()
        {
            try
            {
                // Chỉ chụp màn hình chính (đơn giản, nhanh)
                var primaryScreen = WinForms.Screen.PrimaryScreen;
                if (primaryScreen == null) return string.Empty;

                var bounds = primaryScreen.Bounds;

                using (Bitmap bitmap = new Bitmap(bounds.Width, bounds.Height))
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.CopyFromScreen(bounds.X, bounds.Y, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);

                    // Tự động tính chất lượng dựa trên kích thước
                    int maxDimension = Math.Max(bounds.Width, bounds.Height);
                    long quality = 40L; // Mặc định 40%

                    if (maxDimension > 2000) quality = 20L;
                    else if (maxDimension > 1000) quality = 30L;

                    using (MemoryStream ms = new MemoryStream())
                    {
                        var encoder = GetEncoder(ImageFormat.Jpeg);
                        if (encoder != null)
                        {
                            var encoderParams = new EncoderParameters(1);
                            encoderParams.Param[0] = new EncoderParameter(
                                System.Drawing.Imaging.Encoder.Quality, quality);
                            bitmap.Save(ms, encoder, encoderParams);
                        }
                        else
                        {
                            // Fallback nếu không tìm thấy encoder
                            bitmap.Save(ms, ImageFormat.Jpeg);
                        }

                        return Convert.ToBase64String(ms.ToArray());
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CaptureScreen Error] {ex.Message}");
                return string.Empty;
            }
        }

        private static ImageCodecInfo GetEncoder(ImageFormat format)
        {
            var codecs = ImageCodecInfo.GetImageEncoders();
            foreach (var codec in codecs)
            {
                if (codec.FormatID == format.Guid)
                    return codec;
            }
            return null;
        }
    }
}