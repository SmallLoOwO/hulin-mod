using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace HulinLab
{
    // Stores only explicit opt-outs. An empty list preserves the existing default.
    internal sealed class ModuleChoices
    {
        readonly string path;
        HashSet<string> disabled;
        public ModuleChoices(string path)
        {
            this.path = path;
            disabled = Read();
        }

        static bool Valid(string id) => RoomList.Optional(id) && id != "local.hulin.loadprobe"
            && Regex.IsMatch(id, @"\Alocal\.hulin\.[A-Za-z0-9_.-]{1,68}\z");

        HashSet<string> Read()
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            try {
                var file = new FileInfo(path);
                if (!file.Exists) return set;
                if (file.Length > 16384 || (file.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException();
                foreach (string line in File.ReadAllLines(path)) {
                    if (!Valid(line) || !set.Add(line)) throw new InvalidDataException();
                }
            } catch (FileNotFoundException) { throw new IOException(); }
            return set;
        }

        public bool Off(string id) => disabled.Contains(id);

        public void Toggle(string id)
        {
            if (!Valid(id)) throw new ArgumentException();
            var next = Read();
            if (!next.SetEquals(disabled)) throw new IOException("Changed externally");
            if (!next.Remove(id)) next.Add(id);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(stream))
                    foreach (string item in next.OrderBy(x => x, StringComparer.Ordinal)) writer.WriteLine(item);
                if (new FileInfo(temp).Length > 16384) throw new InvalidDataException();
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                disabled = next;
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
