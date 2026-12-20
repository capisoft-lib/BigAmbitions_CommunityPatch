using System;
using System.IO;
using System.Text;

namespace CommunityPatch
{
    internal static class DoorstopSettings
    {
        // Stock Windows x64 4.6.0 with CommunityPatch.Bridge.dll as the only target.
        // Leave another loader or a user-edited configuration entirely alone.
        const string Active = "C9DE7FBA9DF8E4D1D171891E6D83D9DE041482BF84DC069042C8C84EE943F6C8";
        const string Inactive = "82DD01B1487268E9CB364AC9BDC50EEBA1B0745F0E23D5F023A05A980B9C8142";
        const string Native = "0F39399EBA05DEA9419781187AE2A6B0555AFCDF1859F1319B6213BE7729013B";
        const string Version = "AAB86E1DB7618EE7D82B374862D73B7494E0267FA201410012A775DE66F5EABA";
        const string Config = "doorstop_config.ini";

        internal static bool IsDisabled(string game) =>
            VerifiedPackage.Hash(VerifiedPackage.Read(game,Config,16384)) == Inactive;

        internal static void SetEnabled(string game, bool enabled)
        {
            if (new DirectoryInfo(game).Attributes.HasFlag(FileAttributes.ReparsePoint)
                || !File.Exists(Path.Combine(game,"Big Ambitions.exe"))
                || !File.Exists(Path.Combine(game,"CommunityPatch.Bridge.dll"))
                || VerifiedPackage.Hash(VerifiedPackage.Read(game,"winhttp.dll",1024*1024)) != Native
                || VerifiedPackage.Hash(VerifiedPackage.Read(game,".doorstop_version",256)) != Version)
                throw new IOException("Unrecognized Doorstop installation.");
            var before = VerifiedPackage.Read(game,Config,16384);
            var hash = VerifiedPackage.Hash(before);
            var target = enabled ? Active : Inactive;
            if (hash == target) return;
            if (hash != Active && hash != Inactive) throw new IOException("Doorstop configuration was modified.");
            var config = Encoding.UTF8.GetString(before);
            var after = Encoding.UTF8.GetBytes(enabled ? config.Replace("\nenabled=false","\nenabled=true")
                                                      : config.Replace("\nenabled=true","\nenabled=false"));
            if (VerifiedPackage.Hash(after) != target) throw new IOException("Unexpected Doorstop settings.");
            var path = Path.Combine(game,Config);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            try
            {
                using (stream) { stream.Write(after,0,after.Length); stream.Flush(true); }
                if (VerifiedPackage.Hash(VerifiedPackage.Read(game,Config,16384)) != hash)
                    throw new IOException("Doorstop settings changed during update.");
                File.Replace(temp,path,null);
            }
            finally { File.Delete(temp); }
        }
    }
}
