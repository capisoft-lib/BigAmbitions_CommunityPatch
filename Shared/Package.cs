using System;
using System.IO;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CommunityPatch
{
    // One opt-in per Windows profile, written only by the native options panel.
    // The path is a locator, never an authority for the signing key.
    internal static class Registration
    {
        internal static string FileName(string data) => Path.Combine(data, "CommunityPatch", "registration.txt");

        internal static void Save(string data, string id, string root)
        {
            string path = FileName(data);
            string value = id + "\n" + Path.GetFullPath(root);
            if (!ValidRoot(data, id, root)) throw new IOException("Unexpected mod directory.");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, value, new UTF8Encoding(false));
        }

        static bool ValidRoot(string data, string id, string root)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(root)
                || !Path.IsPathRooted(root) || root.StartsWith(@"\\", StringComparison.Ordinal)
                || id.IndexOfAny(new[]{'\n','\r'}) >= 0) return false;
            var folder = new DirectoryInfo(root);
            if (!folder.Exists || (folder.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            if (ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out ulong item))
            {
                return item != 0 && folder.Name == id && folder.Parent?.Name == "1331550"
                    && string.Equals(folder.Parent.Parent?.Name, "content", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(folder.Parent.Parent.Parent?.Name, "workshop", StringComparison.OrdinalIgnoreCase);
            }
            return string.Equals(folder.FullName, Path.GetFullPath(Path.Combine(data, "ModsLocal", "CommunityPatchSetup")), StringComparison.OrdinalIgnoreCase)
                && string.Equals(folder.FullName, Path.GetFullPath(id), StringComparison.OrdinalIgnoreCase);
        }

        internal static string Resolve(string data)
        {
            var file = new FileInfo(FileName(data));
            if (!file.Exists || file.Length > 8192) return null;
            var lines = File.ReadAllLines(file.FullName);
            if (lines.Length != 2 || !ValidRoot(data, lines[0], lines[1])) return null;
            if (ulong.TryParse(lines[0], out ulong item))
            {
                var manifest = Path.Combine(data, "steam_mod_manifest.txt");
                if (!File.Exists(manifest)) return null;
                foreach (string row in File.ReadLines(manifest))
                    if (ulong.TryParse(row.Trim(), out ulong enabled) && enabled == item) return lines[1];
                return null;
            }
            return lines[1];
        }
    }

    internal sealed class VerifiedPackage
    {
        internal readonly byte[] Patch;
        internal readonly byte[] Harmony;

        VerifiedPackage(byte[] patch, byte[] harmony) { Patch = patch; Harmony = harmony; }

        static byte[] Read(string root, string relative, int max)
        {
            var file = new FileInfo(Path.Combine(root, relative));
            if (!file.Exists || file.Length == 0 || file.Length > max ||
                (file.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Invalid package file " + relative);
            using (var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > max) throw new InvalidDataException(relative);
                using (var reader = new BinaryReader(stream)) return reader.ReadBytes((int)stream.Length);
            }
        }

        static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        // Fixed file names and order. The manifest never supplies paths or a verification key.
        internal static VerifiedPackage Open(string root)
        {
            var packDir = new DirectoryInfo(Path.Combine(root, "Signed"));
            if (!packDir.Exists || (packDir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Missing signed package.");
            var manifest = Read(root, "Signed/release.txt", 1024);
            var signature = Read(root, "Signed/release.sig", 512);
            using (var rsa = RSA.Create())
            {
                rsa.ImportParameters(new RSAParameters {
                    Modulus = Convert.FromBase64String(ReleaseKey.Modulus),
                    Exponent = Convert.FromBase64String(ReleaseKey.Exponent)
                });
                if (!rsa.VerifyData(manifest, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                    throw new CryptographicException("Untrusted release signature.");
            }
            var setup = Read(root, "CommunityPatchSetup.dll", 1024*1024);
            var patch = Read(root, "Signed/CommunityPatch.dll", 2*1024*1024);
            var harmony = Read(root, "Signed/CommunityPatch.Harmony.dll", 4*1024*1024);
            var expected = "BA-CommunityPatch/1\n" + Hash(setup) + "\n" + Hash(patch) + "\n" + Hash(harmony) + "\n";
            if (!string.Equals(Encoding.UTF8.GetString(manifest), expected, StringComparison.Ordinal))
                throw new CryptographicException("Release files do not match the signed manifest.");
            return new VerifiedPackage(patch, harmony);
        }
    }
}
