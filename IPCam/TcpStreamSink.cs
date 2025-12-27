using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Storage.Streams;

namespace IPCam
{
    public class TcpStreamSink : IRandomAccessStream
    {
        private readonly IOutputStream _networkOutput;
        private ulong _bytesWritten = 0;

        public TcpStreamSink(IOutputStream networkOutput)
        {
            _networkOutput = networkOutput;
        }

        // The MediaCapture engine calls this to write video data
        public IAsyncOperationWithProgress<uint, uint> WriteAsync(IBuffer buffer)
        {
            return AsyncInfo.Run<uint, uint>(async (token, progress) =>
            {
                await _networkOutput.WriteAsync(buffer);
                await _networkOutput.FlushAsync();
                _bytesWritten += buffer.Length;
                return buffer.Length;
            });
        }

        // Required Interface Implementations (Boilerplate)
        public bool CanRead => false;
        public bool CanWrite => true;
        public ulong Position => _bytesWritten;
        public ulong Size { get => _bytesWritten; set { } } // Ignore size setting

        public IInputStream GetInputStreamAt(ulong position) => throw new NotImplementedException();
        public IOutputStream GetOutputStreamAt(ulong position) => throw new NotImplementedException();
        public void Seek(ulong position) { /* Ignore seeking for live stream */ }
        public IRandomAccessStream CloneStream() => throw new NotImplementedException();
        public void Dispose() { _networkOutput.Dispose(); }

        // Async boilerplate for Flush
        public IAsyncOperation<bool> FlushAsync()
        {
            return AsyncInfo.Run(async (token) =>
            {
                await _networkOutput.FlushAsync();
                return true;
            });
        }

        // Boilerplate for Read (Not used in recording)
        public IAsyncOperationWithProgress<IBuffer, uint> ReadAsync(IBuffer buffer, uint count, InputStreamOptions options)
        {
            throw new NotImplementedException();
        }
    }
}
