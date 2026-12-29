using System;
using System.Reflection;

namespace Arcadia.Core.Services
{
    /// <summary>
    /// Reports the version baked into this build from the shared project version.
    /// </summary>
    public static class AppVersion
    {
        public static string Current { get; } = Resolve();

        private static string Resolve()
        {
            var assembly = typeof(AppVersion).Assembly;
            string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(informational))
            {
                int metadata = informational.IndexOf('+');
                if (metadata >= 0) informational = informational[..metadata];
                informational = informational.Trim();
                if (informational.Length > 0) return informational;
            }
            Version? version = assembly.GetName().Version;
            return version == null ? "1.0.0" : $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
        }
    }
}
