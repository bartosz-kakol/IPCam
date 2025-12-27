using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Diagnostics;
using Windows.Devices.Enumeration;
using Windows.Media.Capture;
using Windows.Media.MediaProperties;
using Windows.Networking.Sockets;

namespace IPCam
{
    public class CameraServer
    {
        public static readonly Guid VIDEO_PROPERTY_KEYFRAME_INTERVAL = new Guid("52601967-c290-449e-af10-2f3b92d6e3c0");

        private StreamSocketListener _listener;
        private StreamSocket _currentSocket;
        private bool _isStreaming = false;

        public MediaCapture MediaCaptureObject { get; private set; }

        // Configuration
        private const int TargetWidth = 1280;
        private const int TargetHeight = 720;
        private const int Port = 8285;

        public async Task StartServerAsync()
        {
            // 1. Initialize Camera
            MediaCaptureObject = new MediaCapture();
            await MediaCaptureObject.InitializeAsync(new MediaCaptureInitializationSettings
            {
                StreamingCaptureMode = StreamingCaptureMode.AudioAndVideo,
                VideoDeviceId = await GetBackCameraIdAsync(),
                MediaCategory = MediaCategory.Communications
            });

            // 2. CRITICAL: Match Camera Hardware to Encoder Settings
            // This prevents "No suitable transform found"
            await ConfigureCameraResolutionAsync();

            // 3. Start TCP Listener
            _listener = new StreamSocketListener();
            _listener.ConnectionReceived += OnConnectionReceived;

            // 3.1. Disable Nagle's Algorithm. 
            // This forces TCP to send packets immediately, even if they are small.
            _listener.Control.NoDelay = true;

            // 3.2. Set Quality of Service to LowLatency.
            // This hints the OS network stack to prioritize speed over reliability.
            _listener.Control.QualityOfService = SocketQualityOfService.LowLatency;

            // 3.3. Reduce the outbound buffer to force faster flushes
            _listener.Control.OutboundBufferSizeInBytes = 4096;

            await _listener.BindServiceNameAsync(Port.ToString());
        }

        private async void OnConnectionReceived(StreamSocketListener sender, StreamSocketListenerConnectionReceivedEventArgs args)
        {
            if (_isStreaming) return; // Only allow one client for simplicity

            _currentSocket = args.Socket;
            _isStreaming = true;

            try
            {
                // 1. Create the Encoding Profile
                // We force the resolution to match what we set on the camera hardware
                var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);

                // Explicitly set profile details to match camera 
                profile.Video.Width = TargetWidth;
                profile.Video.Height = TargetHeight;
                profile.Video.FrameRate.Numerator = 30;
                profile.Video.FrameRate.Denominator = 1;
                profile.Video.Bitrate = 4_000_000; // 6 Mbps for high quality

                // 2.1. Force Constrained Baseline Profile.
                // This removes B-frames. B-frames require the decoder to wait for future frames
                // before showing the current one. Removing them reduces latency significantly.
                profile.Video.ProfileId = H264ProfileIds.ConstrainedBaseline;

                // 2.2. Keyframe every 30 frames.
                profile.Video.Properties[VIDEO_PROPERTY_KEYFRAME_INTERVAL] = 30;

                // By using CreateMp4, we default to H.264. 
                // Attempt to force MPEG-TS container for better streaming compatibility if available
                // Note: If MPEG2 subtype fails on your specific OS build, comment this line out.
                try
                {
                    profile.Container.Subtype = "MPEG2";
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[!!!] Failed to set MPEG2 as the profile subtype: {ex.Message}");
                }

                // 3. Wrap the socket in our custom Sink
                var tcpSink = new TcpStreamSink(_currentSocket.OutputStream);

                // 4. Start recording
                await MediaCaptureObject.StartRecordToStreamAsync(profile, tcpSink);
            }
            catch (Exception ex)
            {
                // Handle disconnection or errors
#pragma warning disable CS4014
                StopStreaming();
#pragma warning restore CS4014
                Debug.WriteLine($"[!!!] Streaming error: {ex.Message}");
            }
        }

        public async Task StopStreaming()
        {
            _isStreaming = false;
            if (MediaCaptureObject != null)
            {
                await MediaCaptureObject.StopRecordAsync();
            }
            if (_currentSocket != null)
            {
                _currentSocket.Dispose();
                _currentSocket = null;
            }
        }

        // Helper: Find the Back Camera
        private async Task<string> GetBackCameraIdAsync()
        {
            var devices = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture);
            var backCam = devices.FirstOrDefault(x => x.EnclosureLocation != null && x.EnclosureLocation.Panel == Panel.Back);
            return backCam?.Id ?? devices.FirstOrDefault()?.Id;
        }

        // Helper: Find best camera capability and lock to it
        private async Task ConfigureCameraResolutionAsync()
        {
            var videoController = MediaCaptureObject.VideoDeviceController;
            var availableProperties = videoController.GetAvailableMediaStreamProperties(MediaStreamType.VideoRecord);
            
            var bestProp = availableProperties
                .OfType<VideoEncodingProperties>()
                .Where(p => p.Width == TargetWidth && p.Height == TargetHeight)
                .OrderByDescending(p => p.FrameRate.Numerator / p.FrameRate.Denominator) // Prefer higher FPS
                .FirstOrDefault();

            if (bestProp != null)
            {
                await videoController.SetMediaStreamPropertiesAsync(MediaStreamType.VideoRecord, bestProp);
            }
        }
    }
}
