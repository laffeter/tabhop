using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Everytab.Core
{
    [DataContract]
    public sealed class ChromeTab
    {
        [DataMember(Name = "id")] public int Id;
        [DataMember(Name = "title")] public string? Title;
        [DataMember(Name = "url")] public string? Url;
        [DataMember(Name = "active")] public bool Active;
    }

    [DataContract]
    public sealed class ChromeWindow
    {
        [DataMember(Name = "id")] public int Id;
        [DataMember(Name = "tabs")] public List<ChromeTab>? Tabs;
    }

    /// <summary>Anything the extension sends to the app.</summary>
    [DataContract]
    public sealed class FromChrome
    {
        [DataMember(Name = "type")] public string? Type;
        [DataMember(Name = "profileId")] public string? ProfileId;
        [DataMember(Name = "label")] public string? Label;
        [DataMember(Name = "windows")] public List<ChromeWindow>? Windows;
        [DataMember(Name = "requestId")] public int RequestId;
        [DataMember(Name = "ok")] public bool Ok;
    }

    /// <summary>Anything the app (or the bridge) sends to the extension.</summary>
    [DataContract]
    public sealed class ToChrome
    {
        [DataMember(Name = "type")] public string Type = "";
        [DataMember(Name = "requestId", EmitDefaultValue = false)] public int RequestId;
        [DataMember(Name = "tabId", EmitDefaultValue = false)] public int TabId;
        [DataMember(Name = "connected", EmitDefaultValue = false)] public bool Connected;
    }

    /// <summary>
    /// Chrome's native messaging format: a 4-byte little-endian length, then UTF-8 JSON.
    /// The same format is used on the pipe between the bridge and the app.
    /// </summary>
    public static class Frames
    {
        public const int MaxLength = 16 * 1024 * 1024;

        /// <summary>Returns the next message, or null when the other side closed cleanly.</summary>
        public static async Task<byte[]?> ReadAsync(Stream stream, CancellationToken cancel = default)
        {
            var header = await ReadExactAsync(stream, 4, cancel).ConfigureAwait(false);
            if (header == null) return null;
            long length = (uint)(header[0] | header[1] << 8 | header[2] << 16 | header[3] << 24);
            if (length > MaxLength) throw new InvalidDataException("Message too large: " + length);
            if (length == 0) return new byte[0];
            var body = await ReadExactAsync(stream, (int)length, cancel).ConfigureAwait(false);
            return body ?? throw new EndOfStreamException();
        }

        public static async Task WriteAsync(Stream stream, byte[] body, CancellationToken cancel = default)
        {
            var frame = new byte[body.Length + 4];
            frame[0] = (byte)body.Length;
            frame[1] = (byte)(body.Length >> 8);
            frame[2] = (byte)(body.Length >> 16);
            frame[3] = (byte)(body.Length >> 24);
            Buffer.BlockCopy(body, 0, frame, 4, body.Length);
            await stream.WriteAsync(frame, 0, frame.Length, cancel).ConfigureAwait(false);
            await stream.FlushAsync(cancel).ConfigureAwait(false);
        }

        private static async Task<byte[]?> ReadExactAsync(Stream stream, int count, CancellationToken cancel)
        {
            var buffer = new byte[count];
            int read = 0;
            while (read < count)
            {
                int n = await stream.ReadAsync(buffer, read, count - read, cancel).ConfigureAwait(false);
                if (n == 0)
                {
                    if (read == 0) return null;
                    throw new EndOfStreamException();
                }
                read += n;
            }
            return buffer;
        }
    }

    public static class Json
    {
        public static byte[] Write<T>(T value)
        {
            using (var ms = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(ms, value);
                return ms.ToArray();
            }
        }

        public static T Read<T>(byte[] utf8)
        {
            using (var ms = new MemoryStream(utf8))
                return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(ms)!;
        }

        public static T Read<T>(string text) => Read<T>(Encoding.UTF8.GetBytes(text));
    }
}
