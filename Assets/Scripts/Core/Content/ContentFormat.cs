// -----------------------------------------------------------------------------
// Crypto derived from fernProtect, property of Moeland SAS. Included for use in
// this project only: not to be kept, reused, or redistributed on its own, or in
// another project, by anyone who receives this source.
// -----------------------------------------------------------------------------

using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Platuva.Content
{
    // Our container around YooAsset's files (writer: Assets/Scripts/Editor/Content/ContentFormatWriter.cs).
    // Sizes and offsets live in a fixed tail trailer, each folded with SizeEncode (build-rotated constants), so
    // nothing readable sits at a fixed offset. The front is a 4 byte magic then junk, payload, junk. Little endian.
    //
    // Bundle file
    //   0                    magic            4   9E 50 56 1B
    //   4                    pad              padLen (junk)
    //   4+padLen             payload          storedSize, encrypted (cipher position 0 = first byte)
    //   ..                   trailerJunk      (junk)
    //   EOF-BundleTrailer    trailer          BundleTrailer bytes:
    //       seed             4   per-file fold seed
    //       payloadSize      8   SizeEncode64(payloadSize, seed, Payload)
    //       padLen           4   SizeEncode(padLen, seed, Pad)
    //       trailerJunk      4   SizeEncode(trailerJunk, seed, Junk)
    //       nonce            12  cipher nonce (not secret)
    //
    // Manifest file (YooAsset's binary manifest, deflated then encrypted; decoded whole, not streamed)
    //   0                    magic            4   9E 50 4D 2C
    //   4                    pad              padLen (junk)
    //   4+padLen             payload          storedSize, encrypted deflated manifest
    //   ..                   trailerJunk      (junk)
    //   EOF-ManifestTrailer  trailer          ManifestTrailer bytes:
    //       seed             4
    //       plainSize        8   SizeEncode64(size of YooAsset's manifest, seed, Plain)
    //       storedSize       8   SizeEncode64(deflated size before block padding, seed, Stored)
    //       padLen           4   SizeEncode(padLen, seed, Pad)
    //       flags            1   bit 0: payload is deflated
    //       digest           8   first 8 bytes of SHA-256 of YooAsset's manifest (detects a wrong key)
    //       nonce            12
    public static class ContentFormat
    {
        public const uint BundleMagic = 0x1B56509E;
        public const uint ManifestMagic = 0x2C4D509E;
        public const int MagicSize = 4;
        public const int BundleTrailerSize = 4 + 8 + 4 + 4 + 12;      // 32
        public const int ManifestTrailerSize = 4 + 8 + 8 + 4 + 1 + 8 + 12;  // 45
        public const byte FlagDeflate = 1;

        // Disjoint per-field indexes for the integer fold
        enum Idx : uint
        {
            Payload = 0x10000000, Pad = 0x20000000, Junk = 0x30000000,
            Plain = 0x40000000, Stored = 0x50000000, ManifestPad = 0x60000000,
        }

        public struct BundleHeader
        {
            public byte[] Nonce;
            public long PayloadOffset;
            public long PayloadSize;
            public long StoredSize;
        }

        public static long RoundUp(long size, int blockSize) => blockSize <= 1 ? size : (size + blockSize - 1) / blockSize * blockSize;

        public static BundleHeader ReadBundleHeader(Stream file, IContentCipher cipher)
        {
            long fileLength = file.Length;
            if (fileLength < MagicSize + BundleTrailerSize) throw new InvalidDataException("content file is truncated");

            var magic = new byte[MagicSize];
            file.Position = 0;
            ReadExactly(file, magic, 0, MagicSize);
            if (ReadUInt32(magic, 0) != BundleMagic) throw new InvalidDataException("not a Platuva content file");

            var trailer = new byte[BundleTrailerSize];
            file.Position = fileLength - BundleTrailerSize;
            ReadExactly(file, trailer, 0, BundleTrailerSize);

            uint seed = ReadUInt32(trailer, 0);
            long payloadSize = (long)SizeDecode64(ReadUInt64(trailer, 4), seed, (uint)Idx.Payload);
            long padLen = SizeDecode(ReadUInt32(trailer, 12), seed, (uint)Idx.Pad);
            long trailerJunk = SizeDecode(ReadUInt32(trailer, 16), seed, (uint)Idx.Junk);
            var nonce = new byte[cipher.NonceSize];
            if (BundleTrailerSize - 20 != nonce.Length) throw new InvalidDataException("content file nonce does not match the cipher");
            Buffer.BlockCopy(trailer, 20, nonce, 0, nonce.Length);

            long storedSize = RoundUp(payloadSize, cipher.BlockSize);
            long payloadOffset = MagicSize + padLen;
            if (payloadSize < 0 || padLen < 0 || trailerJunk < 0
                || payloadOffset + storedSize + trailerJunk + BundleTrailerSize != fileLength)
                throw new InvalidDataException("content file layout is invalid (wrong build?)");

            return new BundleHeader { Nonce = nonce, PayloadOffset = payloadOffset, PayloadSize = payloadSize, StoredSize = storedSize };
        }

        public static byte[] DecodeManifest(byte[] file, IContentCipher cipher)
        {
            if (file == null || file.Length < MagicSize + ManifestTrailerSize || ReadUInt32(file, 0) != ManifestMagic)
                throw new InvalidDataException("not a Platuva manifest");

            int t = file.Length - ManifestTrailerSize;
            uint seed = ReadUInt32(file, t);
            int plainSize = (int)SizeDecode64(ReadUInt64(file, t + 4), seed, (uint)Idx.Plain);
            int storedSize = (int)SizeDecode64(ReadUInt64(file, t + 12), seed, (uint)Idx.Stored);
            long padLen = SizeDecode(ReadUInt32(file, t + 20), seed, (uint)Idx.ManifestPad);
            bool deflated = (file[t + 24] & FlagDeflate) != 0;
            int nonceOffset = t + 25 + 8;
            if (ManifestTrailerSize - 25 - 8 != cipher.NonceSize) throw new InvalidDataException("manifest nonce does not match the cipher");

            int padded = (int)RoundUp(storedSize, cipher.BlockSize);
            long payloadOffset = MagicSize + padLen;
            if (plainSize < 0 || storedSize < 0 || padLen < 0 || payloadOffset + padded + ManifestTrailerSize > file.Length)
                throw new InvalidDataException("manifest layout is invalid (wrong build?)");

            var nonce = new byte[cipher.NonceSize];
            Buffer.BlockCopy(file, nonceOffset, nonce, 0, nonce.Length);
            var payload = new byte[padded];
            Buffer.BlockCopy(file, (int)payloadOffset, payload, 0, padded);
            using (var session = cipher.Open(nonce)) session.Decrypt(payload, 0, padded, 0);

            byte[] plain = new byte[plainSize];
            if (deflated)
            {
                try
                {
                    using (var input = new MemoryStream(payload, 0, storedSize))
                    using (var inflate = new DeflateStream(input, CompressionMode.Decompress))
                        ReadExactly(inflate, plain, 0, plainSize);
                }
                catch (Exception e) when (!(e is InvalidDataException))
                {
                    throw new InvalidDataException("manifest cannot be inflated (wrong key or corrupted file)", e);
                }
            }
            else
            {
                Buffer.BlockCopy(payload, 0, plain, 0, plainSize);
            }

            var digest = Digest(plain);
            for (int i = 0; i < 8; i++)
                if (digest[i] != file[t + 25 + i]) throw new InvalidDataException("manifest digest mismatch (wrong key or corrupted file)");
            return plain;
        }

        public static byte[] Digest(byte[] data)
        {
            using (var sha = SHA256.Create()) return sha.ComputeHash(data);
        }

        // Reversible integer fold, per field index, under the build's constants
        public static uint SizeEncode(uint v, uint seed, uint idx)
        {
            uint m = (ContentProfile.SzMultA * seed) ^ ContentProfile.SzXorA ^ (ContentProfile.SzMultB * idx);
            uint add = seed ^ ContentProfile.SzXorB ^ (ContentProfile.SzMultC * idx);
            return Rotl32(v ^ m, ContentProfile.SzRot) + add;
        }

        public static uint SizeDecode(uint enc, uint seed, uint idx)
        {
            uint m = (ContentProfile.SzMultA * seed) ^ ContentProfile.SzXorA ^ (ContentProfile.SzMultB * idx);
            uint add = seed ^ ContentProfile.SzXorB ^ (ContentProfile.SzMultC * idx);
            return Rotr32(enc - add, ContentProfile.SzRot) ^ m;
        }

        public static ulong SizeEncode64(ulong v, uint seed, uint idx)
        {
            uint lo = SizeEncode((uint)v, seed, idx);
            uint hi = SizeEncode((uint)(v >> 32), seed, idx ^ 0xA5A5A5A5u);
            return ((ulong)hi << 32) | lo;
        }

        public static ulong SizeDecode64(ulong e, uint seed, uint idx)
        {
            uint lo = SizeDecode((uint)e, seed, idx);
            uint hi = SizeDecode((uint)(e >> 32), seed, idx ^ 0xA5A5A5A5u);
            return ((ulong)hi << 32) | lo;
        }

        // Indexes for the writer (kept in step with ReadBundleHeader / DecodeManifest)
        public static uint IdxPayload => (uint)Idx.Payload;
        public static uint IdxPad => (uint)Idx.Pad;
        public static uint IdxJunk => (uint)Idx.Junk;
        public static uint IdxPlain => (uint)Idx.Plain;
        public static uint IdxStored => (uint)Idx.Stored;
        public static uint IdxManifestPad => (uint)Idx.ManifestPad;

        public static void ReadExactly(Stream stream, byte[] buffer, int offset, int count)
        {
            while (count > 0)
            {
                int n = stream.Read(buffer, offset, count);
                if (n <= 0) throw new EndOfStreamException("content file is truncated");
                offset += n;
                count -= n;
            }
        }

        public static uint ReadUInt32(byte[] b, int i) => (uint)(b[i] | b[i + 1] << 8 | b[i + 2] << 16 | b[i + 3] << 24);
        public static ulong ReadUInt64(byte[] b, int i) => ReadUInt32(b, i) | (ulong)ReadUInt32(b, i + 4) << 32;

        public static void WriteUInt32(byte[] b, int i, uint v)
        {
            b[i] = (byte)v; b[i + 1] = (byte)(v >> 8); b[i + 2] = (byte)(v >> 16); b[i + 3] = (byte)(v >> 24);
        }

        public static void WriteUInt64(byte[] b, int i, ulong v)
        {
            WriteUInt32(b, i, (uint)v);
            WriteUInt32(b, i + 4, (uint)(v >> 32));
        }

        static uint Rotl32(uint v, int r) => (v << r) | (v >> (32 - r));
        static uint Rotr32(uint v, int r) => (v >> r) | (v << (32 - r));
    }
}
