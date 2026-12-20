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

        internal static void Save(string data, string id, string root, bool createOnly = false)
        {
            string path = FileName(data);
            string value = id + "\n" + Path.GetFullPath(root);
            if (!ValidRoot(data, id, root) || !Directory.Exists(root)) throw new IOException("Unexpected mod directory.");
            var folder = Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)))
                throw new IOException("Unexpected registration link.");
            var bytes = Encoding.UTF8.GetBytes(value);
            using (var stream = new FileStream(path,createOnly ? FileMode.CreateNew : FileMode.Create,FileAccess.Write,FileShare.None))
                stream.Write(bytes,0,bytes.Length);
        }

        static bool ValidRoot(string data, string id, string root)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(root)
                || !Path.IsPathRooted(root) || root.StartsWith(@"\\", StringComparison.Ordinal)
                || id.IndexOfAny(new[]{'\n','\r'}) >= 0) return false;
            var folder = new DirectoryInfo(root);
            if (folder.Exists && (folder.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            if (ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out ulong item))
            {
                return item != 0 && id == item.ToString(CultureInfo.InvariantCulture)
                    && (ReleaseKey.WorkshopId == 0 || item == ReleaseKey.WorkshopId)
                    && folder.Name == id && folder.Parent?.Name == "1331550"
                    && string.Equals(folder.Parent.Parent?.Name, "content", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(folder.Parent.Parent.Parent?.Name, "workshop", StringComparison.OrdinalIgnoreCase);
            }
            return string.Equals(folder.FullName, Path.GetFullPath(Path.Combine(data, "ModsLocal", "CommunityPatchSetup")), StringComparison.OrdinalIgnoreCase)
                && string.Equals(folder.FullName, Path.GetFullPath(id), StringComparison.OrdinalIgnoreCase);
        }

        // The previously selected folder may be gone. An explicit opt-out still
        // wins over both sources, including when a new subscription appears.
        internal static VerifiedPackage Resolve(string data, string game)
        {
            var file = new FileInfo(FileName(data));
            if (!file.Exists || file.Length > 8192 || file.Attributes.HasFlag(FileAttributes.ReparsePoint)
                || file.Directory.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
            var lines = File.ReadAllLines(file.FullName);
            if (lines.Length != 2 || !ValidRoot(data, lines[0], lines[1])) return null;
            return Preferred(data, game, lines[0], lines[1]);
        }

        internal static VerifiedPackage Preferred(string data, string game, string id, string root)
        {
            if (!ValidRoot(data,id,root)) return null;
            var local = Path.GetFullPath(Path.Combine(data,"ModsLocal","CommunityPatchSetup"));
            var common = new DirectoryInfo(game).Parent;
            var library = string.Equals(common?.Name,"common",StringComparison.OrdinalIgnoreCase)
                && string.Equals(common.Parent?.Name,"steamapps",StringComparison.OrdinalIgnoreCase)
                ? Path.Combine(common.Parent.FullName,"workshop","content","1331550") : null;
            var fromWorkshop = ulong.TryParse(id,NumberStyles.None,CultureInfo.InvariantCulture,out ulong item);
            var expected = ReleaseKey.WorkshopId != 0 ? ReleaseKey.WorkshopId : item;
            Exception failure = null;
            VerifiedPackage TryOpen(string candidate)
            {
                if (!File.Exists(Path.Combine(candidate,"CommunityPatchSetup.dll"))) return null;
                try { return VerifiedPackage.Open(candidate); }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException ||
                    ex is CryptographicException || ex is UnauthorizedAccessException)
                {
                    failure = ex;
                    return null;
                }
            }

            var manifest = new FileInfo(Path.Combine(data, "steam_mod_manifest.txt"));
            if (manifest.Exists && manifest.Length <= 1024*1024 && !manifest.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                foreach (string row in File.ReadLines(manifest.FullName))
                {
                    if (!ulong.TryParse(row.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out ulong enabled)
                        || enabled == 0 || (expected != 0 && enabled != expected)) continue;
                    // A registered workshop item can live in another Steam library.
                    if (fromWorkshop && enabled == item)
                    {
                        var registered = TryOpen(root);
                        if (registered != null) return registered;
                    }
                    if (library == null) continue;
                    var folder = Path.Combine(library,enabled.ToString(CultureInfo.InvariantCulture));
                    if (string.Equals(folder,root,StringComparison.OrdinalIgnoreCase)) continue;
                    var package = TryOpen(folder);
                    if (package != null) return package;
                }
            }
            var fallback = TryOpen(local);
            if (fallback == null && failure != null)
                throw new InvalidDataException("No trusted Community Patch package.",failure);
            return fallback;
        }
    }

    internal sealed class VerifiedPackage
    {
        internal readonly byte[] Patch;
        internal readonly byte[] Harmony;
        internal readonly string Root;

        VerifiedPackage(string root, byte[] patch, byte[] harmony)
        {
            Root = Path.GetFullPath(root);
            Patch = patch;
            Harmony = harmony;
        }

        internal static byte[] Read(string root, string relative, int max)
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

        internal static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        // Fixed file names and order. The manifest never supplies paths or a verification key.
        internal static VerifiedPackage Open(string root)
        {
            var folder = new DirectoryInfo(root);
            if (!folder.Exists || folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Invalid package directory.");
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
            return new VerifiedPackage(root, patch, harmony);
        }
    }
}
