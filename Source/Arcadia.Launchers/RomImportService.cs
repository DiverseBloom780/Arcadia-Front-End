using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Arcadia.Core.Models;
using Arcadia.Core.Services;

namespace Arcadia.Launchers
{
    public sealed record RomImportProgress(int FilesChecked, int GamesAdded, string CurrentPath);
    public sealed record RomImportError(string Path, string Message);

    public sealed class RomImportResult
    {
        public int FilesChecked { get; internal set; }
        public int GamesAdded { get; internal set; }
        public int DuplicatesSkipped { get; internal set; }
        public List<RomImportError> Errors { get; } = new();
        public bool IsCanceled { get; internal set; }
    }

    /// <summary>Imports ROM files using the selected emulator and supported extension set.</summary>
    public sealed class RomImportService
    {
        private readonly GameDatabase _database;
        public RomImportService(GameDatabase database) => _database = database;

        public Task<RomImportResult> ImportAsync(string folder, string platform, Emulator emulator,
            IEnumerable<string> extensions, bool recursive, IProgress<RomImportProgress>? progress = null,
            CancellationToken cancellationToken = default) => Task.Run(() =>
        {
            if (!Directory.Exists(folder)) throw new DirectoryNotFoundException($"ROM folder does not exist: {folder}");
            if (string.IsNullOrWhiteSpace(platform)) throw new ArgumentException("Choose a platform.", nameof(platform));
            if (string.IsNullOrWhiteSpace(emulator.Id) || !File.Exists(emulator.ExecutablePath))
                throw new ArgumentException("Choose a saved emulator with an existing executable.", nameof(emulator));

            var allowed = new HashSet<string>((extensions ?? Array.Empty<string>())
                .Select(value => value.Trim()).Where(value => value.Length > 0)
                .Select(value => value.StartsWith('.') ? value : "." + value), StringComparer.OrdinalIgnoreCase);
            if (allowed.Count == 0) throw new ArgumentException("Enter at least one file extension.", nameof(extensions));

            var result = new RomImportResult();
            var pendingGames = new List<Game>(100);
            var options = new EnumerationOptions { RecurseSubdirectories = recursive, IgnoreInaccessible = true, ReturnSpecialDirectories = false };
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(folder, "*", options); }
            catch (Exception ex) { throw new IOException($"Could not scan ROM folder '{folder}'.", ex); }

            try
            {
                foreach (var path in files)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!allowed.Contains(Path.GetExtension(path))) continue;
                    result.FilesChecked++;
                    var game = new Game
                    {
                        Id = StableId(path),
                        Title = Path.GetFileNameWithoutExtension(path),
                        Platform = platform.Trim(),
                        ExecutablePath = emulator.ExecutablePath,
                        RomPath = path,
                        EmulatorId = emulator.Id,
                        LaunchType = LaunchType.Emulator,
                        CommandLineArgs = emulator.CommandLineTemplate
                    };
                    pendingGames.Add(game);
                    if (pendingGames.Count >= 100) FlushBatch();
                    if (result.FilesChecked % 20 == 0)
                        progress?.Report(new RomImportProgress(result.FilesChecked, result.GamesAdded, path));
                }
                if (pendingGames.Count > 0) FlushBatch();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { result.IsCanceled = true; }
            catch (Exception ex) { result.Errors.Add(new RomImportError(folder, ex.Message)); }
            return result;

            void FlushBatch()
            {
                var batchResult = _database.AddGamesIfNotExists(pendingGames);
                result.GamesAdded += batchResult.GamesAdded;
                result.DuplicatesSkipped += batchResult.DuplicatesSkipped;
                pendingGames.Clear();
            }
        }, cancellationToken);

        private static string StableId(string path)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant()));
            return "rom_" + Convert.ToHexString(hash.AsSpan(0, 12)).ToLowerInvariant();
        }
    }
}
