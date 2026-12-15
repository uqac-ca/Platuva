using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using Platuva.Content;
using Platuva.EditorTools;

namespace Platuva.Editor
{
    // Window > General > Test Runner > EditMode
    public class ContentFormatTests
    {
        string tempFile;

        [TearDown]
        public void TearDown()
        {
            if (tempFile != null && File.Exists(tempFile)) File.Delete(tempFile);
            tempFile = null;
        }

        // RFC 8439 section 2.4.2: key 00..1f, nonce 00 00 00 00 00 00 00 4a 00 00 00 00, counter 1 (= byte 64)
        [Test]
        public void ChaCha20MatchesRfc8439()
        {
            var key = new byte[32];
            for (int i = 0; i < 32; i++) key[i] = (byte)i;
            var nonce = new byte[12];
            nonce[7] = 0x4a;
            byte[] data = Encoding.ASCII.GetBytes("Ladies and Gentlemen of the class of '99: If I could offer you only one tip for the future, sunscreen would be it.");
            using (var chacha = new ChaCha20(key, nonce)) chacha.Xor(data, 0, data.Length, 64);

            byte[] expected =
            {
                0x6e, 0x2e, 0x35, 0x9a, 0x25, 0x68, 0xf9, 0x80, 0x41, 0xba, 0x07, 0x28, 0xdd, 0x0d, 0x69, 0x81,
                0xe9, 0x7e, 0x7a, 0xec, 0x1d, 0x43, 0x60, 0xc2, 0x0a, 0x27, 0xaf, 0xcc, 0xfd, 0x9f, 0xae, 0x0b,
            };
            for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], data[i], $"byte {i}");
        }

        [Test]
        public void BundleRoundTripWithStreamCipher() => RoundTrip(ContentCrypto.Cipher, 200_003);

        [Test]
        public void BundleRoundTripWithBlockCipher() => RoundTrip(new TestBlockCipher(), 200_003);

        [Test]
        public void EncodingIsDeterministic()
        {
            byte[] plain = FakeBundle(5000, 1);
            CollectionAssert.AreEqual(
                ContentFormatWriter.EncodeBundle("a.bundle", plain, ContentCrypto.Cipher),
                ContentFormatWriter.EncodeBundle("a.bundle", plain, ContentCrypto.Cipher));
        }

        [Test]
        public void EncodedBundleHidesUnitySignature()
        {
            byte[] file = ContentFormatWriter.EncodeBundle("a.bundle", FakeBundle(5000, 2), ContentCrypto.Cipher);
            string ascii = Encoding.ASCII.GetString(file);
            Assert.IsFalse(ascii.Contains("UnityFS"));
            Assert.AreEqual(ContentFormat.BundleMagic, ContentFormat.ReadUInt32(file, 0));
        }

        [Test]
        public void ManifestRoundTrip()
        {
            foreach (var cipher in new[] { ContentCrypto.Cipher, new TestBlockCipher() })
            {
                byte[] plain = FakeBundle(12345, 3);
                byte[] file = ContentFormatWriter.EncodeManifest(plain, cipher);
                CollectionAssert.AreEqual(plain, ContentFormat.DecodeManifest(file, cipher));
            }
        }

        [Test]
        public void ManifestWithWrongKeyIsRejected()
        {
            // A manifest encoded with the real cipher must not decode under a different one (stands in for a wrong build)
            byte[] file = ContentFormatWriter.EncodeManifest(FakeBundle(1000, 4), ContentCrypto.Cipher);
            Assert.Throws<InvalidDataException>(() => ContentFormat.DecodeManifest(file, new TestBlockCipher()));
        }

        [Test]
        public void SboxIsABijection()
        {
            var seen = new bool[256];
            for (int i = 0; i < 256; i++)
            {
                Assert.AreEqual(i, ContentProfile.InvSbox[ContentProfile.Sbox[i]], $"inverse at {i}");
                Assert.IsFalse(seen[ContentProfile.Sbox[i]], "S-box is not a bijection");
                seen[ContentProfile.Sbox[i]] = true;
            }
        }

        [Test]
        public void SizeEncodeRoundTrips()
        {
            var random = new Random(7);
            for (int i = 0; i < 1000; i++)
            {
                uint seed = (uint)random.Next();
                uint idx = (uint)random.Next();
                ulong v = ((ulong)(uint)random.Next() << 32) | (uint)random.Next();
                Assert.AreEqual(v, ContentFormat.SizeDecode64(ContentFormat.SizeEncode64(v, seed, idx), seed, idx));
            }
        }

        [Test]
        public void LayeredCipherRoundTripsPerBlock()
        {
            var cipher = ContentCrypto.Cipher;
            int bs = cipher.BlockSize;
            byte[] nonce = new byte[cipher.NonceSize];
            new Random(9).NextBytes(nonce);
            byte[] data = FakeBundle(bs * 4, 11);
            var original = (byte[])data.Clone();

            using (var session = cipher.Open(nonce))
            {
                session.Encrypt(data, 0, data.Length, 0);
                CollectionAssert.AreNotEqual(original, data);
                // Decrypt one block at a time, out of order, to prove each is independent
                session.Decrypt(data, bs * 2, bs, bs * 2);
                session.Decrypt(data, 0, bs, 0);
                session.Decrypt(data, bs * 3, bs, bs * 3);
                session.Decrypt(data, bs, bs, bs);
            }
            CollectionAssert.AreEqual(original, data);
        }

        void RoundTrip(IContentCipher cipher, int size)
        {
            byte[] plain = FakeBundle(size, 5);
            tempFile = Path.GetTempFileName();
            File.WriteAllBytes(tempFile, ContentFormatWriter.EncodeBundle("scene_game.bundle", plain, cipher));

            using (var stream = new DecryptingStream(tempFile, cipher))
            {
                Assert.AreEqual(plain.Length, stream.Length);

                // Front to back, odd chunk sizes
                var read = new byte[plain.Length];
                int total = 0;
                while (total < read.Length)
                {
                    int n = stream.Read(read, total, Math.Min(777, read.Length - total));
                    Assert.Greater(n, 0);
                    total += n;
                }
                CollectionAssert.AreEqual(plain, read);
                Assert.AreEqual(0, stream.Read(read, 0, 10));

                // Random seeks, ranges crossing block edges and the end of the payload
                var random = new Random(42);
                var chunk = new byte[5000];
                for (int i = 0; i < 300; i++)
                {
                    long at = random.Next(plain.Length);
                    int count = random.Next(1, chunk.Length);
                    stream.Seek(at, SeekOrigin.Begin);
                    int n = stream.Read(chunk, 0, count);
                    Assert.AreEqual(Math.Min(count, plain.Length - at), n);
                    for (int k = 0; k < n; k++)
                        if (chunk[k] != plain[at + k]) Assert.Fail($"mismatch at {at + k} (read of {count} at {at})");
                }

                stream.Seek(-10, SeekOrigin.End);
                Assert.AreEqual(10, stream.Read(chunk, 0, 100));
            }
        }

        static byte[] FakeBundle(int size, int seed)
        {
            var data = new byte[size];
            new Random(seed).NextBytes(data);
            Encoding.ASCII.GetBytes("UnityFS").CopyTo(data, 0);
            return data;
        }

        // Stand-in for a block cipher: every 16 byte block depends on its index and on all its bytes
        sealed class TestBlockCipher : IContentCipher
        {
            public int BlockSize => 16;
            public int NonceSize => 12;
            public IContentCipherSession Open(byte[] nonce) => new Session(nonce);

            sealed class Session : IContentCipherSession
            {
                readonly byte[] nonce;
                public Session(byte[] nonce) { this.nonce = nonce; }

                public void Encrypt(byte[] data, int offset, int count, long position) => Run(data, offset, count, position, true);
                public void Decrypt(byte[] data, int offset, int count, long position) => Run(data, offset, count, position, false);

                void Run(byte[] data, int offset, int count, long position, bool encrypt)
                {
                    Assert.AreEqual(0, count % 16, "count not block aligned");
                    Assert.AreEqual(0, position % 16, "position not block aligned");
                    var tmp = new byte[16];
                    for (int b = 0; b < count; b += 16)
                    {
                        long block = (position + b) / 16;
                        for (int i = 0; i < 16; i++)
                        {
                            byte k = (byte)(nonce[i % 12] + block * 31 + i * 7);
                            if (encrypt) tmp[(i + 5) % 16] = (byte)(data[offset + b + i] + k);
                            else tmp[i] = (byte)(data[offset + b + (i + 5) % 16] - k);
                        }
                        Buffer.BlockCopy(tmp, 0, data, offset + b, 16);
                    }
                }

                public void Dispose() { }
            }
        }
    }
}
