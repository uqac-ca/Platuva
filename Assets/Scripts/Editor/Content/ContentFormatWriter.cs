// -----------------------------------------------------------------------------
// Crypto derived from fernProtect, property of Moeland SAS. Included for use in
// this project only: not to be kept, reused, or redistributed on its own, or in
// another project, by anyone who receives this source.
// -----------------------------------------------------------------------------

using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Platuva.Content;
using YooAsset;

namespace Platuva.EditorTools
{
    // Writes the files described in ContentFormat (runtime side). Deterministic: the same input always gives the same
    // file (seed, padding and junk come from a hash of the content), so unchanged bundles stay byte-identical across
    // builds and YooAsset's stable encryption step can keep them.
    public static class ContentFormatWriter
    {
        const int MaxPad = 63;          // junk between the magic and the payload: 0..63 bytes
        const int MaxTrailer = 511;     // junk after the payload: 0..511 bytes

        public static byte[] EncodeBundle(string bundleName, byte[] plain, IContentCipher cipher)
        {
            int blockSize = Math.Max(1, cipher.BlockSize);
            byte[] nonce = DeriveNonce("bundle", bundleName, plain, cipher.NonceSize);
            byte[] layout = Hash("layout", nonce);
            uint seed = ContentFormat.ReadUInt32(layout, 0);
            int padLen = layout[4] & MaxPad;
            int trailerJunk = (layout[5] | layout[6] << 8) & MaxTrailer;
            long stored = ContentFormat.RoundUp(plain.Length, blockSize);

            int payloadOffset = ContentFormat.MagicSize + padLen;
            long total = checked(payloadOffset + stored + trailerJunk + ContentFormat.BundleTrailerSize);
            var file = new byte[total];

            ContentFormat.WriteUInt32(file, 0, ContentFormat.BundleMagic);
            Junk(layout, "pad", file, ContentFormat.MagicSize, padLen);

            Buffer.BlockCopy(plain, 0, file, payloadOffset, plain.Length);   // padding to the block size stays zero
            using (var session = cipher.Open(nonce)) session.Encrypt(file, payloadOffset, (int)stored, 0);

            Junk(layout, "trailer", file, (int)(payloadOffset + stored), trailerJunk);

            int t = (int)(total - ContentFormat.BundleTrailerSize);
            ContentFormat.WriteUInt32(file, t, seed);
            ContentFormat.WriteUInt64(file, t + 4, ContentFormat.SizeEncode64((ulong)plain.Length, seed, ContentFormat.IdxPayload));
            ContentFormat.WriteUInt32(file, t + 12, ContentFormat.SizeEncode((uint)padLen, seed, ContentFormat.IdxPad));
            ContentFormat.WriteUInt32(file, t + 16, ContentFormat.SizeEncode((uint)trailerJunk, seed, ContentFormat.IdxJunk));
            Buffer.BlockCopy(nonce, 0, file, t + 20, nonce.Length);
            return file;
        }

        public static byte[] EncodeManifest(byte[] plain, IContentCipher cipher)
        {
            int blockSize = Math.Max(1, cipher.BlockSize);
            byte[] deflated;
            using (var output = new MemoryStream())
            {
                using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, true))
                    deflate.Write(plain, 0, plain.Length);
                deflated = output.ToArray();
            }

            byte[] nonce = DeriveNonce("manifest", "", plain, cipher.NonceSize);
            byte[] layout = Hash("layout", nonce);
            uint seed = ContentFormat.ReadUInt32(layout, 0);
            int padLen = layout[4] & MaxPad;
            int trailerJunk = (layout[5] | layout[6] << 8) & MaxTrailer;
            int stored = (int)ContentFormat.RoundUp(deflated.Length, blockSize);

            int payloadOffset = ContentFormat.MagicSize + padLen;
            int total = payloadOffset + stored + trailerJunk + ContentFormat.ManifestTrailerSize;
            var file = new byte[total];

            ContentFormat.WriteUInt32(file, 0, ContentFormat.ManifestMagic);
            Junk(layout, "pad", file, ContentFormat.MagicSize, padLen);

            Buffer.BlockCopy(deflated, 0, file, payloadOffset, deflated.Length);
            using (var session = cipher.Open(nonce)) session.Encrypt(file, payloadOffset, stored, 0);

            Junk(layout, "trailer", file, payloadOffset + stored, trailerJunk);

            int t = total - ContentFormat.ManifestTrailerSize;
            ContentFormat.WriteUInt32(file, t, seed);
            ContentFormat.WriteUInt64(file, t + 4, ContentFormat.SizeEncode64((ulong)plain.Length, seed, ContentFormat.IdxPlain));
            ContentFormat.WriteUInt64(file, t + 12, ContentFormat.SizeEncode64((ulong)deflated.Length, seed, ContentFormat.IdxStored));
            ContentFormat.WriteUInt32(file, t + 20, ContentFormat.SizeEncode((uint)padLen, seed, ContentFormat.IdxManifestPad));
            file[t + 24] = ContentFormat.FlagDeflate;
            Buffer.BlockCopy(ContentFormat.Digest(plain), 0, file, t + 25, 8);
            Buffer.BlockCopy(nonce, 0, file, t + 25 + 8, nonce.Length);
            return file;
        }

        // Unique per content and name: never reuses a keystream for two different files
        static byte[] DeriveNonce(string kind, string name, byte[] content, int size)
        {
            byte[] digest = Hash(kind + "|" + name, ContentFormat.Digest(content));
            var nonce = new byte[size];
            for (int i = 0; i < size; i++) nonce[i] = digest[i % digest.Length];
            if (size > digest.Length)
            {
                byte[] more = Hash(kind + "|more|" + name, digest);
                for (int i = digest.Length; i < size; i++) nonce[i] = more[(i - digest.Length) % more.Length];
            }
            return nonce;
        }

        static void Junk(byte[] seed, string label, byte[] target, int offset, int count)
        {
            int counter = 0;
            while (count > 0)
            {
                byte[] block = Hash(label + "|" + counter++, seed);
                int n = Math.Min(block.Length, count);
                Buffer.BlockCopy(block, 0, target, offset, n);
                offset += n;
                count -= n;
            }
        }

        static byte[] Hash(string label, byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                byte[] prefix = Encoding.UTF8.GetBytes("platuva-content|" + label + "|");
                sha.TransformBlock(prefix, 0, prefix.Length, null, 0);
                sha.TransformFinalBlock(data, 0, data.Length);
                return sha.Hash;
            }
        }
    }

    // Picked by YooAsset's build (see ContentBuilder, also listed in its Bundle Builder window)
    public class PlatuvaBundleEncryptor : IBundleEncryptor
    {
        public BundleEncryptResult Encrypt(BundleEncryptArgs args)
        {
            byte[] plain = File.ReadAllBytes(args.FilePath);
            return new BundleEncryptResult(true, ContentFormatWriter.EncodeBundle(args.BundleName, plain, ContentCrypto.Cipher));
        }
    }

    public class PlatuvaManifestEncryptor : IManifestEncryptor
    {
        public byte[] Encrypt(byte[] fileData) => ContentFormatWriter.EncodeManifest(fileData, ContentCrypto.Cipher);
    }
}
