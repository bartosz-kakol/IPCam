using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.Media.Capture;
using Windows.Networking;
using Windows.Networking.Connectivity;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Data;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;
using Windows.ApplicationModel.ExtendedExecution;
using System.Threading.Tasks;
using System.Diagnostics;
using Windows.Networking.Sockets;
using Windows.Media.MediaProperties;
using Windows.Storage.Streams;

namespace IPCam
{
    public sealed partial class MainPage : Page
    {
        private CameraServer server = new CameraServer();
        private ExtendedExecutionSession session;

        public MainPage()
        {
            this.InitializeComponent();
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            // Get the device's IP address
            var hostnames = NetworkInformation.GetHostNames();
            var ip = hostnames.FirstOrDefault(h => h.Type == HostNameType.Ipv4)?.DisplayName;

            // Setup streaming server
            await server.StartServerAsync();

            // Begin an Extended Execution Session so that the server doesn't sleep when the screen turns off
            await BeginExtendedExecution();

            // Setup feed preview
            preview.Source = server.MediaCaptureObject;
            await server.MediaCaptureObject.StartPreviewAsync();

            statusText.Text = $"Streaming at {ip}:8285";
        }

        private async Task BeginExtendedExecution()
        {
            ClearExtendedExecution();

            var newSession = new ExtendedExecutionSession
            {
                Reason = ExtendedExecutionReason.Unspecified,
                Description = "IP Camera Stream"
            };

            newSession.Revoked += Session_Revoked;

            ExtendedExecutionResult result = await newSession.RequestExtensionAsync();

            switch (result)
            {
                case ExtendedExecutionResult.Allowed:
                    session = newSession;
                    // The app can now run in the background
                    break;
                default:
                    // OS denied the request (usually due to battery saver being on)
                    newSession.Dispose();
                    break;
            }
        }

        private void Session_Revoked(object sender, ExtendedExecutionRevokedEventArgs args)
        {
            // The OS is forcing the app to suspend (e.g., critical low battery)
            ClearExtendedExecution();
        }

        private void ClearExtendedExecution()
        {
            if (session != null)
            {
                session.Dispose();
                session = null;
            }
        }
    }
}
