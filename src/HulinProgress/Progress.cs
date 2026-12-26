using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;

namespace HulinLab
{
    [DataContract]
    public sealed class Progress
    {
        [DataMember(IsRequired=true)] public int Schema { get; private set; } = 1;
        [DataMember(IsRequired=true)] public int LastFloor { get; private set; }
        [DataMember(IsRequired=true)] public int BestFloor { get; private set; }
        [DataMember(IsRequired=true)] public int ClearedRuns { get; private set; }

        internal Progress Advance(int floor, bool cleared)
        {
            if (floor < 1 || floor > 13 || (cleared && floor != 13))
                throw new ArgumentOutOfRangeException(nameof(floor));
            return new Progress {
                LastFloor = floor, BestFloor = Math.Max(BestFloor, floor),
                ClearedRuns = checked(ClearedRuns + (cleared ? 1 : 0))
            };
        }
    }

    public sealed class ProgressStore
    {
        public string FileName { get; }
        public Progress Current { get; private set; }
        public ProgressStore(string slot = null)
        {
            if (slot == null) { Current = new Progress(); return; }
            if (!Regex.IsMatch(slot, @"\A[a-z0-9_-]{1,32}\z"))
                throw new ArgumentException("Use 1-32 lowercase letters, digits, underscores or hyphens.");
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(root) || !Path.IsPathRooted(root) || root.StartsWith(@"\\"))
                throw new IOException("Local profile unavailable.");
            foreach (var part in new[] {"HulinModLab", "progress-v1"}) {
                root = Path.Combine(root, part);
                if ((Directory.CreateDirectory(root).Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Redirected directory rejected.");
            }
            FileName = Path.Combine(root, "slot-" + slot + ".json");
            Current = Read();
        }

        private Progress Read()
        {
            if (!File.Exists(FileName)) return new Progress();
            if ((File.GetAttributes(FileName) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Redirected file rejected.");
            using var input = File.OpenRead(FileName);
            if (input.Length > 4096) throw new InvalidDataException("Oversized progress file.");
            var p = (Progress)new DataContractJsonSerializer(typeof(Progress)).ReadObject(input);
            if (p == null || p.Schema != 1 || p.LastFloor < 1 || p.LastFloor > p.BestFloor ||
                p.BestFloor > 13 || p.ClearedRuns < 0 || (p.ClearedRuns > 0 && p.BestFloor != 13))
                throw new InvalidDataException("Invalid or unsupported progress file.");
            return p;
        }

        // Called by the custom mode only. A boss encounter alone is not a clear.
        public Progress Record(int floor, bool cleared = false)
        {
            if (FileName == null) return Current = Current.Advance(floor, cleared);
            using var gate = new FileStream(FileName + ".lock", FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            var next = Read().Advance(floor, cleared);
            var temp = FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    new DataContractJsonSerializer(typeof(Progress)).WriteObject(output, next);
                    output.Flush(true);
                }
                if (File.Exists(FileName)) File.Replace(temp, FileName, FileName + ".bak");
                else File.Move(temp, FileName);
                return Current = next;
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
