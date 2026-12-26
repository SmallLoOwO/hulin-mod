using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace HulinLab
{
    // Only display data belongs here. Never serialize a game Profile or its player key.
    [DataContract]
    internal sealed class LocalIdentity
    {
        internal const string DefaultName = "訪客";
        const int MaxBytes = 512 * 1024;
        [DataMember(IsRequired = true)] public int Schema { get; private set; } = 1;
        [DataMember(IsRequired = true)] public string Name { get; private set; } = DefaultName;
        [DataMember(IsRequired = true)] public string Avatar { get; private set; } = "";
        string file;

        // The caller supplies only the already validated ProgressStore path, never a raw slot.
        internal static LocalIdentity Open(string progressFile)
        {
            if (progressFile == null) return new LocalIdentity();
            var path = Path.ChangeExtension(progressFile, ".identity.json");
            if (!File.Exists(path)) return new LocalIdentity { file = path };
            CheckFile(path);
            using var input = File.OpenRead(path);
            if (input.Length > MaxBytes) throw new InvalidDataException();
            var result = (LocalIdentity)new DataContractJsonSerializer(typeof(LocalIdentity)).ReadObject(input);
            if (result == null || result.Schema != 1 || result.Name != Clean(result.Name))
                throw new InvalidDataException();
            CheckAvatar(result.Avatar);
            result.file = path;
            return result;
        }

        static void CheckFile(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Redirected identity file.");
        }

        static string Clean(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return DefaultName;
            var text = name.Trim();
            if (text.Length > 128 || Array.Exists(text.ToCharArray(), char.IsControl))
                throw new InvalidDataException();
            return text;
        }

        static void CheckAvatar(string value)
        {
            if (value == "") return;
            if (value == null || value.Length > MaxBytes) throw new InvalidDataException();
            var data = Convert.FromBase64String(value);
            if (data.Length < 4 || data[0] != 0xff || data[1] != 0xd8 ||
                data[data.Length - 2] != 0xff || data[data.Length - 1] != 0xd9)
                throw new InvalidDataException("Expected the game's JPEG encoding.");
        }

        internal void Update(string name, string avatar)
        {
            var clean = Clean(name);
            if (Name == clean && Avatar == avatar) return;
            CheckAvatar(avatar);
            if (file != null) {
                var next = new LocalIdentity { Name = clean, Avatar = avatar };
                var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try {
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                        new DataContractJsonSerializer(typeof(LocalIdentity)).WriteObject(output, next);
                        if (output.Length > MaxBytes) throw new InvalidDataException();
                        output.Flush(true);
                    }
                    if (File.Exists(file)) {
                        CheckFile(file);
                        File.Replace(temp, file, null);
                    } else File.Move(temp, file);
                } finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            Name = clean;
            Avatar = avatar;
        }
    }
}
