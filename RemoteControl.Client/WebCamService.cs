using AForge.Video;
using AForge.Video.DirectShow;
using System.Drawing;
using System.Drawing.Imaging;

namespace RemoteControl.Agent
{
    public class WebcamService : IDisposable
    {
        private FilterInfoCollection? _videoDevices;
        private VideoCaptureDevice? _videoSource;
        public event Action<string>? OnFrameCaptured;

        private DateTime _lastFrameTime = DateTime.MinValue;
        private readonly object _frameLock = new object();
        private bool _isDisposed = false;
        private bool _isRunning = false;

        public void Start()
        {
            if (_isRunning || _isDisposed) return;

            try
            {
                // Lấy danh sách camera
                _videoDevices = new FilterInfoCollection(FilterCategory.VideoInputDevice);

                if (_videoDevices.Count == 0)
                {
                    Console.WriteLine("Không tìm thấy camera nào!");
                    return;
                }

                Console.WriteLine($"Tìm thấy {_videoDevices.Count} camera:");
                for (int i = 0; i < _videoDevices.Count; i++)
                {
                    Console.WriteLine($"  [{i}] {_videoDevices[i].Name}");
                }

                // Sử dụng camera đầu tiên
                string monikerString = _videoDevices[0].MonikerString;
                _videoSource = new VideoCaptureDevice(monikerString);

                // Thiết lập resolution thấp để giảm tải
                if (_videoSource.VideoCapabilities.Length > 0)
                {
                    // Tìm resolution 320x240 hoặc thấp hơn
                    var lowRes = _videoSource.VideoCapabilities
                        .Where(cap => cap.FrameSize.Width <= 320 && cap.FrameSize.Height <= 240)
                        .OrderByDescending(cap => cap.FrameSize.Width * cap.FrameSize.Height)
                        .FirstOrDefault();

                    if (lowRes != null)
                        _videoSource.VideoResolution = lowRes;
                }

                _videoSource.NewFrame += HandleNewFrame;
                _videoSource.Start();
                _isRunning = true;

                Console.WriteLine($"Webcam bắt đầu: {_videoDevices[0].Name}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Lỗi khởi động webcam: {ex.Message}");
                Cleanup();
            }
        }

        public void Stop()
        {
            if (!_isRunning || _isDisposed) return;

            try
            {
                if (_videoSource != null && _videoSource.IsRunning)
                {
                    Console.WriteLine("Đang dừng webcam...");

                    // Hủy đăng ký event trước
                    _videoSource.NewFrame -= HandleNewFrame;

                    // Tín hiệu dừng
                    _videoSource.SignalToStop();

                    // Đợi dừng (có timeout)
                    for (int i = 0; i < 50; i++) // 5 giây timeout
                    {
                        if (!_videoSource.IsRunning) break;
                        Thread.Sleep(100);
                    }

                    // Force stop nếu cần
                    if (_videoSource.IsRunning)
                        _videoSource.Stop();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Lỗi khi dừng webcam: {ex.Message}");
            }
            finally
            {
                Cleanup();
                _isRunning = false;
                Console.WriteLine("Webcam đã dừng");
            }
        }

        private void HandleNewFrame(object sender, NewFrameEventArgs eventArgs)
        {
            // Giới hạn FPS: 5fps (200ms) để giảm tải
            if ((DateTime.Now - _lastFrameTime).TotalMilliseconds < 200)
            {
                try { eventArgs.Frame?.Dispose(); } catch { }
                return;
            }

            lock (_frameLock)
            {
                try
                {
                    if (_isDisposed || eventArgs.Frame == null)
                    {
                        try { eventArgs.Frame?.Dispose(); } catch { }
                        return;
                    }

                    _lastFrameTime = DateTime.Now;

                    // Sử dụng using để đảm bảo dispose
                    using (var frame = eventArgs.Frame)
                    {
                        // Resize nhỏ lại
                        using (var resized = ResizeImage(frame, 320, 240))
                        {
                            // Chuyển sang base64
                            string base64 = ConvertToBase64(resized, 40L);

                            // Gửi event
                            OnFrameCaptured?.Invoke(base64);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Webcam Frame Error] {ex.Message}");
                }
            }
        }

        private Bitmap ResizeImage(Bitmap original, int maxWidth, int maxHeight)
        {
            try
            {
                // Tính toán kích thước mới giữ tỉ lệ
                double ratioX = (double)maxWidth / original.Width;
                double ratioY = (double)maxHeight / original.Height;
                double ratio = Math.Min(ratioX, ratioY);

                int newWidth = (int)(original.Width * ratio);
                int newHeight = (int)(original.Height * ratio);

                // Đảm bảo kích thước tối thiểu
                if (newWidth < 160) newWidth = 160;
                if (newHeight < 120) newHeight = 120;

                return new Bitmap(original, newWidth, newHeight);
            }
            catch
            {
                // Fallback nếu có lỗi
                return new Bitmap(original, 320, 240);
            }
        }

        private string ConvertToBase64(Bitmap image, long quality)
        {
            try
            {
                using (var ms = new MemoryStream())
                {
                    var encoder = GetEncoder(ImageFormat.Jpeg);

                    if (encoder != null)
                    {
                        var encoderParams = new EncoderParameters(1);
                        encoderParams.Param[0] = new EncoderParameter(
                            System.Drawing.Imaging.Encoder.Quality, quality);
                        image.Save(ms, encoder, encoderParams);
                    }
                    else
                    {
                        image.Save(ms, ImageFormat.Jpeg);
                    }

                    return Convert.ToBase64String(ms.ToArray());
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ConvertToBase64 Error] {ex.Message}");
                return string.Empty;
            }
        }

        private ImageCodecInfo GetEncoder(ImageFormat format)
        {
            try
            {
                var codecs = ImageCodecInfo.GetImageEncoders();
                foreach (var codec in codecs)
                {
                    if (codec.FormatID == format.Guid)
                        return codec;
                }
            }
            catch { }
            return null;
        }

        private void Cleanup()
        {
            try
            {
                if (_videoSource != null)
                {
                    _videoSource.NewFrame -= HandleNewFrame;
                    _videoSource = null;
                }
            }
            catch { }
        }

        public void Dispose()
        {
            if (_isDisposed) return;

            Stop();
            _isDisposed = true;
            GC.SuppressFinalize(this);
        }

        ~WebcamService()
        {
            Dispose();
        }
    }
}