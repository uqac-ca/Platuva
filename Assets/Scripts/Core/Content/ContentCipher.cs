// -----------------------------------------------------------------------------
// Crypto derived from fernProtect, property of Moeland SAS. Included for use in
// this project only: not to be kept, reused, or redistributed on its own, or in
// another project, by anyone who receives this source.
// -----------------------------------------------------------------------------

using System;
using System.Security.Cryptography;
using System.Text;

namespace Platuva.Content
{
    // The cipher used for the bundles and the manifest payload.
    //
    // Contract (the bundles are read by Unity through a stream it seeks around in, never front to back):
    //  - random access: any range of the payload can be decrypted on its own, knowing only its position
    //  - BlockSize = 1 for a stream cipher (keystream XOR), otherwise the size of the independent unit (a "block"):
    //    offsets, counts and positions given to a session are then multiples of it, and the payload is padded with
    //    zeros to a multiple of it before encryption
    //  - the output is the same size as the input
    //  - a session belongs to one file and one thread, it may keep state; the cipher itself must be stateless
    public interface IContentCipher
    {
        int BlockSize { get; }
        int NonceSize { get; }

        // nonce: NonceSize bytes, unique per file (stored in the file header, not secret)
        IContentCipherSession Open(byte[] nonce);
    }

    public interface IContentCipherSession : IDisposable
    {
        // position: offset of data[offset] inside the payload of the file
        void Encrypt(byte[] data, int offset, int count, long position);
        void Decrypt(byte[] data, int offset, int count, long position);
    }

    public static class ContentCrypto
    {
        public static readonly IContentCipher Cipher = new LayeredCipher();
    }

    // ChaCha20 (RFC 8439) wrapped in a byte substitution (S-box) and a position scramble, both build-rotated
    // (ContentProfile.gen.cs). The S-box and scramble are obfuscation, not a substitute for the ChaCha20 layer.
    //
    // Per block (BlockSize bytes), encrypt:  ChaCha20 XOR -> S-box -> scramble ;  decrypt is the inverse.
    // Blocks are independent, so Unity can seek anywhere: block b uses the ChaCha20 counter for byte b*BlockSize.
    //
    // Key schedule (HMAC-SHA256):
    //   KM       = Part0..Part3   (baked, build-rotated; Part3 reserved)
    //   master   = HMAC(KM, "pv-master" || ContentSalt)
    //   fileKey  = HMAC(master, "pv-file"  || nonce)[0:32]      (nonce is in the file header, per file)
    //   fileIv   = HMAC(master, "pv-filen" || nonce)[0:12]
    //   scramKey = HMAC(master, "pv-scram" || nonce)[0:4]
    public sealed class LayeredCipher : IContentCipher
    {
        readonly byte[] master;

        public LayeredCipher()
        {
            byte[] km = ContentProfile.AssembleKeyMaterial();
            master = Hmac(km, Concat(Encoding.ASCII.GetBytes("pv-master"), ContentProfile.ContentSalt));
            Array.Clear(km, 0, km.Length);
        }

        public int BlockSize => ContentProfile.BlockSize;
        public int NonceSize => 12;

        public IContentCipherSession Open(byte[] nonce)
        {
            if (nonce == null || nonce.Length != NonceSize) throw new ArgumentException("content cipher needs a 12 byte nonce");
            byte[] fileKey = Take(Hmac(master, Tag("pv-file", nonce)), 32);
            byte[] fileIv = Take(Hmac(master, Tag("pv-filen", nonce)), 12);
            byte[] scram = Hmac(master, Tag("pv-scram", nonce));
            uint scramKey = (uint)(scram[0] | scram[1] << 8 | scram[2] << 16 | scram[3] << 24);
            return new Session(fileKey, fileIv, scramKey, BlockSize);
        }

        static byte[] Tag(string tag, byte[] extra) => Concat(Encoding.ASCII.GetBytes(tag), extra);

        static byte[] Hmac(byte[] key, byte[] data)
        {
            using (var h = new HMACSHA256(key)) return h.ComputeHash(data);
        }

        static byte[] Take(byte[] src, int n)
        {
            var dst = new byte[n];
            Buffer.BlockCopy(src, 0, dst, 0, n);
            return dst;
        }

        static byte[] Concat(byte[] a, byte[] b)
        {
            var r = new byte[a.Length + b.Length];
            Buffer.BlockCopy(a, 0, r, 0, a.Length);
            Buffer.BlockCopy(b, 0, r, a.Length, b.Length);
            return r;
        }

        sealed class Session : IContentCipherSession
        {
            readonly ChaCha20 chacha;
            readonly uint scramKey;
            readonly int blockSize;

            public Session(byte[] key, byte[] iv, uint scramKey, int blockSize)
            {
                chacha = new ChaCha20(key, iv);
                this.scramKey = scramKey;
                this.blockSize = blockSize;
            }

            public void Encrypt(byte[] data, int offset, int count, long position)
            {
                CheckAligned(count, position);
                for (int done = 0; done < count; done += blockSize)
                {
                    long pos = position + done;
                    int o = offset + done;
                    chacha.Xor(data, o, blockSize, pos);
                    Sbox(data, o, blockSize);
                    Scramble(data, o, blockSize, SeedFor(pos));
                }
            }

            public void Decrypt(byte[] data, int offset, int count, long position)
            {
                CheckAligned(count, position);
                for (int done = 0; done < count; done += blockSize)
                {
                    long pos = position + done;
                    int o = offset + done;
                    Descramble(data, o, blockSize, SeedFor(pos));
                    InvSbox(data, o, blockSize);
                    chacha.Xor(data, o, blockSize, pos);
                }
            }

            void CheckAligned(int count, long position)
            {
                if (position % blockSize != 0 || count % blockSize != 0)
                    throw new InvalidOperationException("layered cipher needs block-aligned ranges");
            }

            // Per-block scramble seed, from the file key and the block index
            uint SeedFor(long position)
            {
                uint block = (uint)(position / blockSize);
                return (scramKey ^ (block * ContentProfile.ScrMixA) ^ ContentProfile.ScrMixB);
            }

            static void Sbox(byte[] b, int offset, int count)
            {
                var box = ContentProfile.Sbox;
                for (int i = 0; i < count; i++) b[offset + i] = box[b[offset + i]];
            }

            static void InvSbox(byte[] b, int offset, int count)
            {
                var box = ContentProfile.InvSbox;
                for (int i = 0; i < count; i++) b[offset + i] = box[b[offset + i]];
            }

            // Keystream XOR + 8-bit rotate + position XOR, then a swap-permutation, then a trailing XOR, within one block
            static void Scramble(byte[] r, int offset, int n, uint seed)
            {
                uint a = seed ^ ContentProfile.ScrAXor, b = seed ^ ContentProfile.ScrBXor;
                for (int i = 0; i < n; i++)
                {
                    a = Rotl32(a, ContentProfile.ScrRotA);
                    b = Rotr32(b, ContentProfile.ScrRotB);
                    byte v = r[offset + i];
                    v ^= (byte)((a & 0xFF) ^ ((b >> (i & 23)) & 0xFF));
                    v = Rotl8(v, (i & 3) + 1);
                    v ^= (byte)((i ^ (seed >> (i & 31)) ^ ContentProfile.ScrFinXor) & 0xFF);
                    r[offset + i] = v;
                }
                for (int i = 0; i < n; i++)
                {
                    int j = (int)(((ulong)i * ContentProfile.ScrPermMult + seed) % (uint)n);
                    if (i != j) { byte t = r[offset + i]; r[offset + i] = r[offset + j]; r[offset + j] = t; }
                }
                for (int i = n - 1; i >= 0; i--)
                    r[offset + i] ^= (byte)(~((seed >> (i & 15)) ^ ContentProfile.ScrBackXor));
            }

            static void Descramble(byte[] r, int offset, int n, uint seed)
            {
                for (int i = n - 1; i >= 0; i--)
                    r[offset + i] ^= (byte)(~((seed >> (i & 15)) ^ ContentProfile.ScrBackXor));
                for (int i = n - 1; i >= 0; i--)
                {
                    int j = (int)(((ulong)i * ContentProfile.ScrPermMult + seed) % (uint)n);
                    if (i != j) { byte t = r[offset + i]; r[offset + i] = r[offset + j]; r[offset + j] = t; }
                }
                uint a0 = seed ^ ContentProfile.ScrAXor, b0 = seed ^ ContentProfile.ScrBXor;
                for (int i = n - 1; i >= 0; i--)
                {
                    uint ai = Rotl32(a0, (int)((ContentProfile.ScrRotA * (ulong)(i + 1)) & 31));
                    uint bi = Rotr32(b0, (int)((ContentProfile.ScrRotB * (ulong)(i + 1)) & 31));
                    byte v = r[offset + i];
                    v ^= (byte)((i ^ (seed >> (i & 31)) ^ ContentProfile.ScrFinXor) & 0xFF);
                    v = Rotr8(v, (i & 3) + 1);
                    v ^= (byte)((ai & 0xFF) ^ ((bi >> (i & 23)) & 0xFF));
                    r[offset + i] = v;
                }
            }

            public void Dispose() => chacha.Dispose();
        }

        static uint Rotl32(uint v, int r) => (v << r) | (v >> (32 - r));
        static uint Rotr32(uint v, int r) => (v >> r) | (v << (32 - r));
        static byte Rotl8(byte v, int r) => (byte)((v << r) | (v >> (8 - r)));
        static byte Rotr8(byte v, int r) => (byte)((v >> r) | (v << (8 - r)));
    }

    // ChaCha20 (RFC 8439: 256-bit key, 96-bit nonce, 32-bit block counter, so files up to 256 GiB).
    // Byte n of the keystream is byte n % 64 of block n / 64, so any range can be XOR'd on its own.
    public sealed class ChaCha20 : IDisposable
    {
        readonly uint[] state = new uint[16];
        readonly uint[] work = new uint[16];
        readonly byte[] block = new byte[64];
        long cachedBlock = -1;

        public ChaCha20(byte[] key32, byte[] nonce12)
        {
            if (key32 == null || key32.Length != 32) throw new ArgumentException("ChaCha20 needs a 32 byte key");
            if (nonce12 == null || nonce12.Length != 12) throw new ArgumentException("ChaCha20 needs a 12 byte nonce");
            state[0] = 0x61707865; state[1] = 0x3320646e; state[2] = 0x79622d32; state[3] = 0x6b206574;
            for (int i = 0; i < 8; i++) state[4 + i] = ReadUInt32(key32, i * 4);
            state[13] = ReadUInt32(nonce12, 0);
            state[14] = ReadUInt32(nonce12, 4);
            state[15] = ReadUInt32(nonce12, 8);
        }

        public void Xor(byte[] data, int offset, int count, long position)
        {
            while (count > 0)
            {
                long index = position >> 6;
                int inBlock = (int)(position & 63);
                if (index != cachedBlock) Generate(index);
                int n = Math.Min(64 - inBlock, count);
                for (int k = 0; k < n; k++) data[offset + k] ^= block[inBlock + k];
                offset += n;
                count -= n;
                position += n;
            }
        }

        void Generate(long index)
        {
            if (index > uint.MaxValue) throw new InvalidOperationException("ChaCha20: file too large");
            state[12] = (uint)index;
            Array.Copy(state, work, 16);
            for (int i = 0; i < 10; i++)
            {
                Quarter(0, 4, 8, 12); Quarter(1, 5, 9, 13); Quarter(2, 6, 10, 14); Quarter(3, 7, 11, 15);
                Quarter(0, 5, 10, 15); Quarter(1, 6, 11, 12); Quarter(2, 7, 8, 13); Quarter(3, 4, 9, 14);
            }
            for (int i = 0; i < 16; i++)
            {
                uint v = work[i] + state[i];
                block[i * 4] = (byte)v;
                block[i * 4 + 1] = (byte)(v >> 8);
                block[i * 4 + 2] = (byte)(v >> 16);
                block[i * 4 + 3] = (byte)(v >> 24);
            }
            cachedBlock = index;
        }

        void Quarter(int a, int b, int c, int d)
        {
            work[a] += work[b]; work[d] = Rotl(work[d] ^ work[a], 16);
            work[c] += work[d]; work[b] = Rotl(work[b] ^ work[c], 12);
            work[a] += work[b]; work[d] = Rotl(work[d] ^ work[a], 8);
            work[c] += work[d]; work[b] = Rotl(work[b] ^ work[c], 7);
        }

        static uint Rotl(uint v, int n) => (v << n) | (v >> (32 - n));
        static uint ReadUInt32(byte[] b, int i) => (uint)(b[i] | b[i + 1] << 8 | b[i + 2] << 16 | b[i + 3] << 24);

        public void Dispose()
        {
            Array.Clear(work, 0, work.Length);
            Array.Clear(block, 0, block.Length);
            Array.Clear(state, 0, state.Length);
        }
    }
}
