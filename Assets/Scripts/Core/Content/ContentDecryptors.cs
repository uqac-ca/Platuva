// -----------------------------------------------------------------------------
// Crypto derived from fernProtect, property of Moeland SAS. Included for use in
// this project only: not to be kept, reused, or redistributed on its own, or in
// another project, by anyone who receives this source.
// -----------------------------------------------------------------------------

using System;
using System.IO;
using UnityEngine;
using YooAsset;

namespace Platuva.Content
{
    // Given to YooAsset's builtin file system (see GameContent.CreateOptions). Unity loads each bundle with
    // AssetBundle.LoadFromStream through a DecryptingStream: the plain bundle never exists on disk or whole in memory
    public sealed class StreamBundleDecryptor : IBundleStreamDecryptor
    {
        const int BufferSize = 32 * 1024;

        int IBundleStreamDecryptor.GetBufferSize(BundleDecryptArgs args) => BufferSize;

        Stream IBundleStreamDecryptor.CreateDecryptionStream(BundleDecryptArgs args)
        {
            try
            {
                return new DecryptingStream(args.FilePath, ContentCrypto.Cipher);
            }
            catch (Exception e)
            {
                // A null stream makes YooAsset fail this load with an error instead of throwing in its update loop
                Debug.LogError($"Content: cannot open {Path.GetFileName(args.FilePath)}: {e.Message}");
                return null;
            }
        }
    }

    // Used by YooAsset only when a bundle has to be retried from memory (unpacked copies on some platforms)
    public sealed class MemoryBundleDecryptor : IBundleMemoryDecryptor
    {
        byte[] IBundleMemoryDecryptor.GetDecryptedData(BundleDecryptArgs args)
        {
            using (var stream = new DecryptingStream(args.FilePath, ContentCrypto.Cipher))
            {
                var data = new byte[stream.Length];
                ContentFormat.ReadExactly(stream, data, 0, data.Length);
                return data;
            }
        }
    }

    public sealed class ManifestDecryptor : IManifestDecryptor
    {
        public byte[] Decrypt(byte[] fileData) => ContentFormat.DecodeManifest(fileData, ContentCrypto.Cipher);
    }

    // Read-only, seekable view of the plain bundle inside one of our content files
    public sealed class DecryptingStream : Stream
    {
        static readonly byte[] UnityFsSignature = { (byte)'U', (byte)'n', (byte)'i', (byte)'t', (byte)'y', (byte)'F', (byte)'S' };

        readonly FileStream file;
        readonly IContentCipherSession session;
        readonly int blockSize;
        readonly long payloadOffset, length, storedLength;
        byte[] scratch = new byte[0];
        long position;

        public DecryptingStream(string path, IContentCipher cipher)
        {
            file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess);
            try
            {
                var header = ContentFormat.ReadBundleHeader(file, cipher);
                payloadOffset = header.PayloadOffset;
                length = header.PayloadSize;
                storedLength = header.StoredSize;
                blockSize = Math.Max(1, cipher.BlockSize);
                session = cipher.Open(header.Nonce);

                // A wrong key gives garbage: say so here rather than through Unity's "not a valid AssetBundle"
                var signature = new byte[UnityFsSignature.Length];
                if (Read(signature, 0, signature.Length) != signature.Length) throw new InvalidDataException("content file is empty");
                for (int i = 0; i < signature.Length; i++)
                    if (signature[i] != UnityFsSignature[i]) throw new InvalidDataException("decrypted data is not a bundle (wrong key?)");
                position = 0;
            }
            catch
            {
                session?.Dispose();
                file.Dispose();
                throw;
            }
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;

        public override long Position
        {
            get => position;
            set => Seek(value, SeekOrigin.Begin);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));
            if (offset < 0 || count < 0 || offset + count > buffer.Length) throw new ArgumentOutOfRangeException(nameof(count));
            if (position >= length || count == 0) return 0;
            count = (int)Math.Min(count, length - position);

            if (blockSize == 1)
            {
                file.Position = payloadOffset + position;
                ContentFormat.ReadExactly(file, buffer, offset, count);
                session.Decrypt(buffer, offset, count, position);
            }
            else
            {
                // Block cipher: decrypt the whole blocks around the range, then copy the part asked for
                long start = position - position % blockSize;
                long end = Math.Min(ContentFormat.RoundUp(position + count, blockSize), storedLength);
                int span = (int)(end - start);
                if (scratch.Length < span) scratch = new byte[span];
                file.Position = payloadOffset + start;
                ContentFormat.ReadExactly(file, scratch, 0, span);
                session.Decrypt(scratch, 0, span, start);
                Buffer.BlockCopy(scratch, (int)(position - start), buffer, offset, count);
            }
            position += count;
            return count;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            long target;
            switch (origin)
            {
                case SeekOrigin.Begin: target = offset; break;
                case SeekOrigin.Current: target = position + offset; break;
                case SeekOrigin.End: target = length + offset; break;
                default: throw new ArgumentOutOfRangeException(nameof(origin));
            }
            if (target < 0) throw new IOException("seek before the start of the bundle");
            position = target;
            return position;
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                session?.Dispose();
                file.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
