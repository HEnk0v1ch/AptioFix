using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AptioFix
{
    internal static class Backup
    {
        // Magic (8), attributes (4), payload length (4), payload, SHA-256 (32).
        // The format is specific to the AMI Setup variable identified by Known.AmiSetup.
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("APTIOBK1");
        private const int HeaderSize = 16;
        private const int DigestSize = 32;

        internal static byte[] Create(byte[] payload, uint attributes)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            using (var sha = SHA256.Create())
            {
                writer.Write(Magic);
                writer.Write(attributes);
                writer.Write(payload.Length);
                writer.Write(payload);
                writer.Flush();
                stream.Position = 0;
                byte[] digest = sha.ComputeHash(stream);
                writer.Write(digest);
                return stream.ToArray();
            }
        }

        internal static int Verify(Stream stream, out uint attributes)
        {
            using (var reader = new BinaryReader(stream, Encoding.UTF8, true))
            using (var sha = SHA256.Create())
            {
                if (stream.Length < HeaderSize + DigestSize + 1 ||
                    stream.Length > HeaderSize + DigestSize + Nvram.MaxReadSize ||
                    !Magic.SequenceEqual(reader.ReadBytes(Magic.Length)))
                    throw new InvalidDataException("Unrecognized AptioFix backup format.");

                attributes = reader.ReadUInt32();
                int length = reader.ReadInt32();
                if (length <= 0 || stream.Length != HeaderSize + (long)length + DigestSize)
                    throw new InvalidDataException("Invalid backup payload length.");

                stream.Position = 0;
                byte[] body = reader.ReadBytes(HeaderSize + length);
                byte[] digest = reader.ReadBytes(DigestSize);
                if (!sha.ComputeHash(body).SequenceEqual(digest))
                    throw new InvalidDataException("Backup SHA-256 verification failed.");
                return length;
            }
        }
    }
}
