using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Arcadia.Core.Services
{
    /// <summary>Resolves readable game titles and PlayStation serials from file paths and PARAM.SFO data.</summary>
    public static class GameTitleResolver
    {
        private const int MaxParamSfoBytes = 4 * 1024 * 1024;

        private static readonly HashSet<string> PlayStationIdPrefixes = new(StringComparer.OrdinalIgnoreCase)
        {
            "SCUS", "SCES", "SLUS", "SLES", "SLPS", "SLPM", "SCPS", "SIPS", "SLKA", "SLED", "SCAJ", "SCAZ", "SCED", "PBPX", "ESPM",
            "UCUS", "UCES", "ULUS", "ULES", "ULJM", "ULJS", "ULKS", "NPUZ", "NPEZ", "NPUH", "NPEH", "NPUG", "NPEG", "NPUJ", "NPEJ", "NPJH", "NPJB",
            "BCUS", "BLUS", "BCES", "BLES", "BCJS", "BLJS", "NPUB", "NPEB", "NPHB",
            "PCSC", "PCSB", "PCSA", "PCSE", "PCSG", "VLES", "VLJS",
            "CUSA", "PPSA", "PCAS", "PLAS", "ECAS", "EPAS"
        };

        private static readonly Regex SerialPattern = new(@"(?<![A-Za-z0-9])([A-Za-z]{4})[-_ ]?(\d{5})(?!\d)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static bool IsPlayStationEboot(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                string name = Path.GetFileName(path.Trim());
                return name.Equals("eboot.bin", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("eboot.elf", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return false;
            }
        }

        /// <summary>Returns the file name without extension, or the game title for a PlayStation eboot file.</summary>
        public static string ResolveTitle(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            string trimmed = path.Trim();
            try
            {
                string fileNameTitle = Path.GetFileNameWithoutExtension(trimmed);
                if (!IsPlayStationEboot(trimmed)) return fileNameTitle;

                string? directory = Path.GetDirectoryName(trimmed);
                if (string.IsNullOrWhiteSpace(directory)) return fileNameTitle;

                string? sfoTitle = FindParamSfoValue(directory, "TITLE");
                if (!string.IsNullOrWhiteSpace(sfoTitle)) return sfoTitle!.Trim();

                string folderTitle = FindFolderTitle(directory);
                return string.IsNullOrWhiteSpace(folderTitle) ? fileNameTitle : folderTitle;
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return trimmed;
            }
        }

        /// <summary>Repairs only generic eboot titles and never replaces a user-chosen name.</summary>
        public static bool TryRepairEbootTitle(string? currentTitle, string? romPath, string? executablePath, out string repairedTitle)
        {
            repairedTitle = string.Empty;
            string title = (currentTitle ?? string.Empty).Trim();
            if (title.Length > 0 && !title.Equals("eboot", StringComparison.OrdinalIgnoreCase) &&
                !title.Equals("eboot.bin", StringComparison.OrdinalIgnoreCase))
                return false;
            string? path = IsPlayStationEboot(romPath) ? romPath : IsPlayStationEboot(executablePath) ? executablePath : null;
            if (path == null) return false;
            string resolved = ResolveTitle(path);
            if (resolved.Length == 0 || resolved.Equals(title, StringComparison.OrdinalIgnoreCase)) return false;
            repairedTitle = resolved;
            return true;
        }

        /// <summary>Reads the TITLE value from a Sony PARAM.SFO file. Returns null for missing or invalid files.</summary>
        public static string? ReadParamSfoTitle(string? sfoPath) => ReadParamSfoValue(sfoPath, "TITLE");

        /// <summary>Reads one UTF-8 string value from a Sony PARAM.SFO file. Returns null for missing or invalid files.</summary>
        public static string? ReadParamSfoValue(string? sfoPath, string key)
        {
            if (string.IsNullOrWhiteSpace(sfoPath) || string.IsNullOrWhiteSpace(key)) return null;
            try
            {
                var info = new FileInfo(sfoPath);
                if (!info.Exists || info.Length < 20 || info.Length > MaxParamSfoBytes) return null;
                byte[] bytes = File.ReadAllBytes(sfoPath);
                var values = ParseParamSfoStrings(bytes);
                return values.TryGetValue(key, out string? value) ? value : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return null;
            }
        }

        /// <summary>
        /// Finds a PlayStation title ID such as CUSA-00900 from PARAM.SFO TITLE_ID data, a folder or file name,
        /// or the title text. Returns null when no known PlayStation serial is present.
        /// </summary>
        public static string? FindTitleId(string? romPath, string? executablePath = null, string? title = null)
        {
            foreach (string? path in new[] { romPath, executablePath })
            {
                if (!IsPlayStationEboot(path)) continue;
                string? directory = SafeDirectory(path);
                if (string.IsNullOrWhiteSpace(directory)) continue;
                string? sfoId = FindParamSfoValue(directory, "TITLE_ID");
                string? titleId = ExtractTitleId(sfoId);
                if (titleId != null) return titleId;
            }
            foreach (string? value in new[] { romPath, executablePath, title })
            {
                string? titleId = ExtractTitleId(value);
                if (titleId != null) return titleId;
            }
            return null;
        }

        /// <summary>Extracts and normalizes a PlayStation serial (for example CUSA00900 to CUSA-00900) from text.</summary>
        public static string? ExtractTitleId(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            foreach (Match match in SerialPattern.Matches(text))
            {
                string prefix = match.Groups[1].Value.ToUpperInvariant();
                if (!PlayStationIdPrefixes.Contains(prefix)) continue;
                return prefix + "-" + match.Groups[2].Value;
            }
            return null;
        }

        private static string? SafeDirectory(string? path)
        {
            try { return string.IsNullOrWhiteSpace(path) ? null : Path.GetDirectoryName(path.Trim()); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        }

        private static Dictionary<string, string> ParseParamSfoStrings(byte[] bytes)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (bytes.Length < 20) return values;
            if (bytes[0] != 0 || bytes[1] != (byte)'P' || bytes[2] != (byte)'S' || bytes[3] != (byte)'F') return values;
            uint keyTableStart = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8, 4));
            uint dataTableStart = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12, 4));
            uint entryCount = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16, 4));
            if (entryCount > 4096) return values;

            for (uint index = 0; index < entryCount; index++)
            {
                long entryOffset = 20L + (long)index * 16;
                if (entryOffset + 16 > bytes.Length) break;
                int entry = (int)entryOffset;
                ushort keyOffset = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(entry, 2));
                ushort dataFormat = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(entry + 2, 2));
                uint dataLength = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entry + 4, 4));
                uint dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entry + 12, 4));

                long keyStart = (long)keyTableStart + keyOffset;
                if (keyStart < 0 || keyStart >= bytes.Length) continue;
                int keyEnd = Array.IndexOf(bytes, (byte)0, (int)keyStart);
                if (keyEnd < 0) continue;
                string key = Encoding.ASCII.GetString(bytes, (int)keyStart, keyEnd - (int)keyStart);
                if (dataFormat != 0x0404) continue;

                long valueStart = (long)dataTableStart + dataOffset;
                if (valueStart < 0 || valueStart >= bytes.Length || dataLength == 0) continue;
                int available = (int)Math.Min((long)dataLength, bytes.Length - valueStart);
                if (available <= 0) continue;
                string value = Encoding.UTF8.GetString(bytes, (int)valueStart, available).TrimEnd('\0').Trim();
                if (value.Length > 0) values[key] = value;
            }
            return values;
        }

        private static string? FindParamSfoValue(string ebootDirectory, string key)
        {
            var candidates = new List<string>();
            string? directory = ebootDirectory;
            for (int depth = 0; depth < 2 && !string.IsNullOrWhiteSpace(directory); depth++)
            {
                candidates.Add(Path.Combine(directory, "sce_sys", "param.sfo"));
                candidates.Add(Path.Combine(directory, "param.sfo"));
                string? parent = Path.GetDirectoryName(directory);
                if (string.IsNullOrWhiteSpace(parent) || parent.Equals(directory, StringComparison.OrdinalIgnoreCase)) break;
                directory = parent;
            }
            foreach (string candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string? value = ReadParamSfoValue(candidate, key);
                if (!string.IsNullOrWhiteSpace(value)) return value;
            }
            return null;
        }

        private static string FindFolderTitle(string directory)
        {
            try
            {
                var current = new DirectoryInfo(directory);
                while (current != null)
                {
                    string name = current.Name;
                    if (name.Length > 0 && !IsGenericFolderName(name)) return name;
                    current = current.Parent;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
            }
            return string.Empty;
        }

        private static bool IsGenericFolderName(string name) =>
            name.Equals("app0", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("sce_sys", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("eboot", StringComparison.OrdinalIgnoreCase);
    }
}
