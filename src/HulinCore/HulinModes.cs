using System;
using System.Collections.Generic;
using System.Linq;

namespace HulinLab
{
    // Core extension point for future gameplay modes (e.g. Playground mode) so feature plugins
    // plug into HulinCore without HulinCore referencing feature or game assemblies.
    public sealed class HulinModeDescriptor
    {
        public string Id { get; }
        public string DisplayName { get; }
        public string Version { get; }

        public HulinModeDescriptor(string id, string displayName, string version)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Mode id required.", nameof(id));
            if (string.IsNullOrWhiteSpace(displayName)) throw new ArgumentException("Display name required.", nameof(displayName));
            if (string.IsNullOrWhiteSpace(version)) throw new ArgumentException("Version required.", nameof(version));
            Id = id.Trim();
            DisplayName = displayName.Trim();
            Version = version.Trim();
        }
    }

    public static class HulinModes
    {
        static readonly Dictionary<string, HulinModeDescriptor> registered =
            new Dictionary<string, HulinModeDescriptor>(StringComparer.Ordinal);

        public static IReadOnlyList<HulinModeDescriptor> Entries =>
            registered.Values.OrderBy(m => m.Id, StringComparer.Ordinal).ToArray();

        public static void Register(string id, string displayName, string version)
        {
            var descriptor = new HulinModeDescriptor(id, displayName, version);
            registered[descriptor.Id] = descriptor;
        }

        internal static void Clear() => registered.Clear();
    }
}
