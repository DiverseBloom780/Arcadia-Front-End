using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Arcadia.Core.Services
{
    /// <summary>Resolves readable game titles from file paths, including PlayStation eboot folders.</summary>
    public static class GameTitleResolver
    {
        private const int MaxParamSfoBytes = 4 * 1024 * 1024;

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

                string? sfoTitle = FindParamSfoTitle(directory);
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
        public static string? ReadParamSfoTitle(string? sfoPath)
        {
            if (string.IsNullOrWhiteSpace(sfoPath)) return null;
            try
            {
                var info = new FileInfo(sfoPath);
                if (!info.Exists || info.Length < 20 || info.Length > MaxParamSfoBytes) return null;
                byte[] bytes = File.ReadAllBytes(sfoPath);
                return ParseParamSfoTitle(bytes);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return null;
            }
        }

        private static string? ParseParamSfoTitle(byte[] bytes)
        {
            if (bytes.Length < 20) return null;
            if (bytes[0] != 0 || bytes[1] != (byte)'P' || bytes[2] != (byte)'S' || bytes[3] != (byte)'F') return null;
            uint keyTableStart = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8, 4));
            uint dataTableStart = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12, 4));
            uint entryCount = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16, 4));
            if (entryCount > 4096) return null;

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
                if (!key.Equals("TITLE", StringComparison.Ordinal)) continue;
                if (dataFormat != 0x0404) return null;

                long valueStart = (long)dataTableStart + dataOffset;
                if (valueStart < 0 || valueStart >= bytes.Length || dataLength == 0) return null;
                int available = (int)Math.Min((long)dataLength, bytes.Length - valueStart);
                if (available <= 0) return null;
                string value = Encoding.UTF8.GetString(bytes, (int)valueStart, available).TrimEnd('\0').Trim();
                return value.Length == 0 ? null : value;
            }
            return null;
        }

        private static string? FindParamSfoTitle(string ebootDirectory)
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
                string? title = ReadParamSfoTitle(candidate);
                if (!string.IsNullOrWhiteSpace(title)) return title;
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
