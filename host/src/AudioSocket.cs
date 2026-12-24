using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DiscoYTMusicHost
{
    /// <summary>
    /// A minimal WebSocket server on this computer only (127.0.0.1, a random port, a random path as password) that
    /// receives the captured audio straight from a worker in the page. That way the audio never waits for the page's
    /// main thread, which YouTube Music keeps busy at times (e.g. shuffling a long queue). Each binary message is one
    /// chunk, handed to <c>onChunk</c> (from this server's own threads).
    /// </summary>
    internal sealed class AudioSocket
    {
        private const string Magic = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"; // RFC 6455
        private const int MaxHeader = 16 * 1024;
        private const int MaxMessage = 1024 * 1024;

        private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        private readonly Action<byte[]> onChunk;

        public readonly string Token = Guid.NewGuid().ToString("N");
        public readonly int Port;

        /// <summary>What the page connects to.</summary>
        public string Url => "ws://127.0.0.1:" + Port + "/" + Token;

        public AudioSocket(Action<byte[]> onChunk)
        {
            this.onChunk = onChunk;
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            new Thread(Accept) { IsBackground = true, Name = "audio-socket" }.Start();
        }

        private void Accept()
        {
            while (true)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch { return; }
                new Thread(() => Serve(client)) { IsBackground = true, Name = "audio-socket-client" }.Start();
            }
        }

        private void Serve(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.NoDelay = true;
                    var stream = client.GetStream();
                    if (!Handshake(stream)) return;
                    ReadMessages(stream);
                }
                catch
                {
                    // The page went away (navigation, reload): it connects again by itself.
                }
            }
        }

        /// <summary>Answers the WebSocket upgrade, only for the right path (the token).</summary>
        private bool Handshake(NetworkStream stream)
        {
            var header = new StringBuilder();
            var one = new byte[1];
            while (!header.ToString().EndsWith("\r\n\r\n"))
            {
                if (stream.Read(one, 0, 1) != 1 || header.Length > MaxHeader) return false;
                header.Append((char)one[0]);
            }
            string[] lines = header.ToString().Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0 || !lines[0].StartsWith("GET /" + Token + " ")) return false;
            string key = null;
            foreach (string line in lines)
                if (line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase)) key = line.Substring(18).Trim();
            if (key == null) return false;

            string accept;
            using (var sha1 = SHA1.Create())
                accept = Convert.ToBase64String(sha1.ComputeHash(Encoding.ASCII.GetBytes(key + Magic)));
            byte[] reply = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n"
                + "Sec-WebSocket-Accept: " + accept + "\r\n\r\n");
            stream.Write(reply, 0, reply.Length);
            return true;
        }

        private void ReadMessages(NetworkStream stream)
        {
            var head = new byte[8];
            var mask = new byte[4];
            var message = new MemoryStream();
            while (true)
            {
                ReadExact(stream, head, 2);
                bool fin = (head[0] & 0x80) != 0;
                int opcode = head[0] & 0x0F;
                bool masked = (head[1] & 0x80) != 0;
                long length = head[1] & 0x7F;
                if (length == 126)
                {
                    ReadExact(stream, head, 2);
                    length = (head[0] << 8) | head[1];
                }
                else if (length == 127)
                {
                    ReadExact(stream, head, 8);
                    length = 0;
                    for (int i = 0; i < 8; i++) length = (length << 8) | head[i];
                }
                if (length > MaxMessage) return;
                if (masked) ReadExact(stream, mask, 4);
                var payload = new byte[length];
                ReadExact(stream, payload, (int)length);
                if (masked)
                    for (int i = 0; i < payload.Length; i++) payload[i] ^= mask[i & 3];

                switch (opcode)
                {
                    case 0x8: // close
                        Send(stream, 0x8, new byte[0]);
                        return;
                    case 0x9: // ping
                        Send(stream, 0xA, payload);
                        continue;
                    case 0x0: // continuation
                    case 0x2: // binary
                        message.Write(payload, 0, payload.Length);
                        if (message.Length > MaxMessage) return;
                        if (fin)
                        {
                            onChunk(message.ToArray());
                            message.SetLength(0);
                        }
                        continue;
                    default: // text, pong: not used
                        continue;
                }
            }
        }

        private static void Send(NetworkStream stream, int opcode, byte[] payload)
        {
            // Server frames are never masked; only small control frames are sent.
            var frame = new byte[2 + payload.Length];
            frame[0] = (byte)(0x80 | opcode);
            frame[1] = (byte)payload.Length;
            Buffer.BlockCopy(payload, 0, frame, 2, payload.Length);
            stream.Write(frame, 0, frame.Length);
        }

        private static void ReadExact(Stream stream, byte[] buffer, int count)
        {
            int done = 0;
            while (done < count)
            {
                int n = stream.Read(buffer, done, count - done);
                if (n <= 0) throw new EndOfStreamException();
                done += n;
            }
        }
    }
}
