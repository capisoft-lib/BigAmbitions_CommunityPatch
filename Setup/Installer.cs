using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace CommunityPatch
{
    // Only the stock Windows x64 build and our matching managed plugin.
    // No network access, user-supplied paths, process launch or elevation.
    internal sealed class Installer
    {
        const string Bridge = "CommunityPatch.Bridge.dll";
        const string Config = "doorstop_config.ini";
        const string Native = "winhttp.dll";
        const string Version = ".doorstop_version";
        readonly string game;
        readonly string data;
        readonly string id;
        readonly string root;
        readonly Dictionary<string,byte[]> files = new Dictionary<string,byte[]>();

        internal Installer(string gameData, string profile, string modId, string modRoot)
        {
            var folder = new DirectoryInfo(gameData);
            if (folder.Name != "Big Ambitions_Data" || folder.Parent == null || !folder.Exists ||
                folder.Parent.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                folder.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                !File.Exists(Path.Combine(folder.Parent.FullName, "Big Ambitions.exe")) ||
                !File.Exists(Path.Combine(folder.Parent.FullName, "UnityPlayer.dll")) ||
                !File.Exists(Path.Combine(gameData, "Managed", "BigAmbitions.dll")) ||
                Environment.OSVersion.Platform != PlatformID.Win32NT)
                throw new NotSupportedException("Expected Big Ambitions for Windows x64.");
            game = folder.Parent.FullName;
            data = profile;
            id = modId;
            root = modRoot;
            var assets = new DirectoryInfo(Path.Combine(root,"Installer"));
            if (!assets.Exists || assets.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Missing installer.");
            byte[] ReadVerified(string name, string hash, int limit)
            {
                var bytes = VerifiedPackage.Read(assets.FullName,name,limit);
                if (VerifiedPackage.Hash(bytes) != hash)
                    throw new CryptographicException("Invalid installer file: " + name);
                return bytes;
            }
            var config = Encoding.UTF8.GetString(ReadVerified(Config,InstallerPins.Config,16384));
            const string target = "target_assembly=Doorstop.dll";
            if (!config.Contains(target)) throw new InvalidDataException("Unexpected configuration.");
            files[Bridge] = ReadVerified(Bridge,InstallerPins.Bridge,1024*1024);
            files[Version] = ReadVerified("doorstop_version.txt",InstallerPins.Version,256);
            files[Config] = Encoding.UTF8.GetBytes(config.Replace(target,"target_assembly=" + Bridge));
            files[Native] = ReadVerified(Native,InstallerPins.Native,1024*1024);
        }

        internal enum State { Absent, Installed, Disabled, Conflict }

        internal State Inspect()
        {
            foreach (var other in new[]{"version.dll","dxgi.dll","dinput8.dll","winmm.dll","BepInEx","MelonLoader","Doorstop"})
                if (Exists(Path.Combine(game,other))) return State.Conflict;
            int matches = 0;
            bool disabled = false;
            foreach (var file in files)
            {
                var path = Path.Combine(game,file.Key);
                if (!Exists(path)) continue;
                if (!Matches(path,file.Value))
                {
                    if (file.Key != Config || !File.Exists(path) || !DoorstopSettings.IsDisabled(game))
                        return State.Conflict;
                    disabled = true;
                }
                matches++;
            }
            if (matches == 0) return State.Absent;
            if (matches != files.Count) return State.Conflict;
            return disabled ? State.Disabled : State.Installed;
        }

        internal void Change(bool enable)
        {
            var state = Inspect();
            if (state != State.Installed && state != State.Disabled)
                throw new IOException("Unexpected installation state.");
            var consent = Registration.FileName(data);
            if (enable)
            {
                if (Registration.Preferred(data,game,id,root) == null)
                    throw new IOException("No enabled signed mod available.");
                Registration.Save(data,id,root);
                DoorstopSettings.SetEnabled(game,true);
            }
            else
            {
                if (File.Exists(consent)) File.Delete(consent);
                DoorstopSettings.SetEnabled(game,false);
            }
        }

        static bool Exists(string path)
        {
            try { File.GetAttributes(path); return true; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        static bool Matches(string path, byte[] bytes)
        {
            var file = new FileInfo(path);
            return file.Exists && !file.Attributes.HasFlag(FileAttributes.ReparsePoint)
                && file.Length == bytes.Length && File.ReadAllBytes(path).SequenceEqual(bytes);
        }

        // Called only by the explicit confirmation in the menu. Publish the native file
        // last, with a same-directory rename that fails if the destination now exists.
        internal void Install()
        {
            VerifiedPackage.Open(root);
            string consent = Registration.FileName(data);
            if (Inspect() != State.Absent || Exists(consent))
                throw new IOException("An installation or registration already exists.");
            var created = new List<string>();
            bool registered = false;
            try
            {
                Registration.Save(data,id,root,createOnly:true);
                registered = true;
                foreach (var name in new[]{Bridge,Version,Config,Native})
                {
                    var path = Path.Combine(game,name);
                    var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    var bytes = files[name];
                    var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                    try
                    {
                        using (stream) { stream.Write(bytes,0,bytes.Length); stream.Flush(true); }
                        File.Move(temp,path);
                        created.Add(name);
                    }
                    finally { File.Delete(temp); }
                }
                if (Inspect() != State.Installed || Registration.Resolve(data,game) == null)
                    throw new IOException("Post-install verification failed.");
            }
            catch
            {
                created.Reverse();
                foreach (var name in created)
                {
                    string path = Path.Combine(game,name);
                    if (Matches(path,files[name])) File.Delete(path);
                }
                if (registered && Matches(consent,Encoding.UTF8.GetBytes(id + "\n" + Path.GetFullPath(root)))) File.Delete(consent);
                throw;
            }
        }
    }
}
