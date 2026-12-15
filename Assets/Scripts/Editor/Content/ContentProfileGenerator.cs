// -----------------------------------------------------------------------------
// Crypto derived from fernProtect, property of Moeland SAS. Included for use in
// this project only: not to be kept, reused, or redistributed on its own, or in
// another project, by anyone who receives this source.
// -----------------------------------------------------------------------------

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Platuva.EditorTools
{
    // Menu: Platuva > Content > Rotate keys (new profile)
    // Rewrites Assets/Scripts/Core/Content/ContentProfile.gen.cs with fresh random constants: the keys, the S-box,
    // and every fold/scramble constant, so any external tool written against the old build stops working. This breaks
    // already-shipped content, so Rebuild from scratch (and reship) afterwards. Constants are correct by construction
    // (the S-box is a shuffled bijection, the folds always invert); the EditMode ContentFormatTests are the round-trip
    // check to run after the recompile.
    public static class ContentProfileGenerator
    {
        const string ProfilePath = "Assets/Scripts/Core/Content/ContentProfile.gen.cs";

        [MenuItem("Platuva/Content/Rotate keys (new profile)", false, 140)]
        static void Rotate()
        {
            if (!EditorUtility.DisplayDialog("Rotate content keys",
                "This rewrites ContentProfile.gen.cs with new random keys and constants.\n\n" +
                "Content built by an older profile will no longer load: you must run " +
                "Platuva > Content > Rebuild from scratch (and reship) afterwards.\n\nContinue?",
                "Rotate", "Cancel"))
                return;

            File.WriteAllText(ProfilePath, Build(), new UTF8Encoding(false));
            AssetDatabase.ImportAsset(ProfilePath, ImportAssetOptions.ForceUpdate);
            Debug.Log("Platuva: a new content profile was written. After it compiles, run the EditMode tests " +
                      "(ContentFormatTests), then Platuva > Content > Rebuild from scratch.");
        }

        static string Build()
        {
            var rng = RandomNumberGenerator.Create();

            byte[] Bytes(int n) { var b = new byte[n]; rng.GetBytes(b); return b; }
            uint U32() { return ContentFormatUInt(Bytes(4)); }
            uint U32Odd() { return U32() | 1u; }
            int Range(int loInclusive, int hiInclusive)
            {
                var b = new byte[4];
                rng.GetBytes(b);
                uint v = ContentFormatUInt(b);
                return loInclusive + (int)(v % (uint)(hiInclusive - loInclusive + 1));
            }

            // S-box: a shuffled permutation of 0..255 and its inverse (Fisher-Yates with the RNG)
            var sbox = new byte[256];
            for (int i = 0; i < 256; i++) sbox[i] = (byte)i;
            for (int i = 255; i > 0; i--)
            {
                int j = Range(0, i);
                (sbox[i], sbox[j]) = (sbox[j], sbox[i]);
            }
            var inv = new byte[256];
            for (int i = 0; i < 256; i++) inv[sbox[i]] = (byte)i;

            var sb = new StringBuilder();
            sb.AppendLine("// -----------------------------------------------------------------------------");
            sb.AppendLine("// Crypto derived from fernProtect, property of Moeland SAS. Included for use in");
            sb.AppendLine("// this project only: not to be kept, reused, or redistributed on its own, or in");
            sb.AppendLine("// another project, by anyone who receives this source.");
            sb.AppendLine("// -----------------------------------------------------------------------------");
            sb.AppendLine();
            sb.AppendLine("// ===========================================================================");
            sb.AppendLine("// ContentProfile.gen.cs - GENERATED. DO NOT EDIT BY HAND.");
            sb.AppendLine("// Regenerate with Platuva > Content > Rotate keys (new profile) to rotate every");
            sb.AppendLine("// constant below, then Platuva > Content > Rebuild from scratch. Rotating these");
            sb.AppendLine("// invalidates any external tool written against a previous build.");
            sb.AppendLine("// Generated " + DateTime.UtcNow.ToString("yyyy-MM-dd"));
            sb.AppendLine("// ===========================================================================");
            sb.AppendLine("namespace Platuva.Content");
            sb.AppendLine("{");
            sb.AppendLine("    public static class ContentProfile");
            sb.AppendLine("    {");
            sb.AppendLine("        // Size of the independent obfuscation block (must be a multiple of 64 for ChaCha20)");
            sb.AppendLine("        public const int BlockSize = 4096;");
            sb.AppendLine();
            sb.AppendLine("        // Key material: KM = Part0 || Part1 || Part2 || Part3 (reserved, zero for now).");
            sb.AppendLine("        // See the key schedule in ContentCipher. These are baked; a future build could");
            sb.AppendLine("        // gather one part at runtime so the full key is never all baked in.");
            sb.Append(ByteField("Part0", Bytes(32)));
            sb.Append(ByteField("Part1", Bytes(32)));
            sb.Append(ByteField("Part2", Bytes(32)));
            sb.AppendLine("        static readonly byte[] Part3 = new byte[32];");
            sb.AppendLine();
            sb.AppendLine("        public static byte[] AssembleKeyMaterial()");
            sb.AppendLine("        {");
            sb.AppendLine("            var km = new byte[128];");
            sb.AppendLine("            System.Buffer.BlockCopy(Part0, 0, km, 0, 32);");
            sb.AppendLine("            System.Buffer.BlockCopy(Part1, 0, km, 32, 32);");
            sb.AppendLine("            System.Buffer.BlockCopy(Part2, 0, km, 64, 32);");
            sb.AppendLine("            System.Buffer.BlockCopy(Part3, 0, km, 96, 32);");
            sb.AppendLine("            return km;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        // Per-build salt folded into the master key");
            sb.Append(ByteField("ContentSalt", Bytes(32), isPublic: true));
            sb.AppendLine();
            sb.AppendLine("        // Reversible integer fold for the header trailer fields");
            sb.AppendLine($"        public const uint SzMultA = 0x{U32Odd():X8};");
            sb.AppendLine($"        public const uint SzXorA  = 0x{U32():X8};");
            sb.AppendLine($"        public const uint SzMultB = 0x{U32Odd():X8};");
            sb.AppendLine($"        public const uint SzXorB  = 0x{U32():X8};");
            sb.AppendLine($"        public const uint SzMultC = 0x{U32Odd():X8};");
            sb.AppendLine($"        public const int  SzRot   = {Range(1, 31)};");
            sb.AppendLine();
            sb.AppendLine("        // Per-block scramble (position permutation + keystream XOR)");
            sb.AppendLine($"        public const uint ScrAXor     = 0x{U32():X8};");
            sb.AppendLine($"        public const uint ScrBXor     = 0x{U32():X8};");
            sb.AppendLine($"        public const int  ScrRotA     = {Range(1, 31)};");
            sb.AppendLine($"        public const int  ScrRotB     = {Range(1, 31)};");
            sb.AppendLine($"        public const uint ScrPermMult = 0x{U32Odd():X8};");
            sb.AppendLine($"        public const uint ScrFinXor   = 0x{U32():X8};");
            sb.AppendLine($"        public const uint ScrBackXor  = 0x{U32():X8};");
            sb.AppendLine($"        public const uint ScrMixA     = 0x{U32Odd():X8};");
            sb.AppendLine($"        public const uint ScrMixB     = 0x{U32():X8};");
            sb.AppendLine();
            sb.AppendLine("        // Byte substitution (a bijection) and its inverse");
            sb.Append(ByteField("Sbox", sbox, isPublic: true));
            sb.Append(ByteField("InvSbox", inv, isPublic: true));
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        static uint ContentFormatUInt(byte[] b) => (uint)(b[0] | b[1] << 8 | b[2] << 16 | b[3] << 24);

        static string ByteField(string name, byte[] data, bool isPublic = false)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"        {(isPublic ? "public " : "")}static readonly byte[] {name} =");
            sb.AppendLine("        {");
            for (int i = 0; i < data.Length; i += 16)
            {
                sb.Append("            ");
                for (int j = i; j < i + 16 && j < data.Length; j++) sb.Append($"0x{data[j]:X2}, ");
                sb.AppendLine();
            }
            sb.AppendLine("        };");
            return sb.ToString();
        }
    }
}
