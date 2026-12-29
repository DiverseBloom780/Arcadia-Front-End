using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Arcadia.Core.Models;
using Arcadia.Core.Services;

namespace Arcadia.Launchers
{
    public sealed record LibraryScanSource(string Name, bool Enabled, Func<IReadOnlyList<Game>> Scan);
    public sealed record LibraryScanProgress(string Source, int CompletedSources, int TotalSources, int GamesAdded);
    public sealed record LibraryScanError(string Source, string Message, Exception Exception);

    public sealed class LibraryScanResult
    {
        public int SourcesScanned { get; internal set; }
        public int GamesDiscovered { get; internal set; }
        public int GamesAdded { get; internal set; }
        public int DuplicatesSkipped { get; internal set; }
        public bool IsCanceled { get; internal set; }
        public List<LibraryScanError> Errors { get; } = new();
    }

    /// <summary>Runs enabled launcher discovery off the UI thread and imports results without replacing user data.</summary>
    public sealed class LibraryScanService
    {
        private readonly GameDatabase _database;
        private readonly IReadOnlyList<LibraryScanSource> _sources;
        private readonly SemaphoreSlim _scanGate = new(1, 1);

        public LibraryScanService(GameDatabase database, IEnumerable<LibraryScanSource> sources)
        {
            _database = database;
            _sources = sources.ToList();
        }

        public async Task<LibraryScanResult> ScanAsync(IProgress<LibraryScanProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            if (!await _scanGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("A library scan is already running.");

            var result = new LibraryScanResult();
            var enabled = _sources.Where(source => source.Enabled).ToArray();
            try
            {
                for (int i = 0; i < enabled.Length; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var source = enabled[i];
                    try
                    {
                        var games = await Task.Run(source.Scan, cancellationToken).ConfigureAwait(false);
                        result.GamesDiscovered += games.Count;
                        const int batchSize = 100;
                        for (int offset = 0; offset < games.Count; offset += batchSize)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var batch = games.Skip(offset).Take(batchSize).ToArray();
                            var batchResult = _database.AddGamesIfNotExists(batch);
                            result.GamesAdded += batchResult.GamesAdded;
                            result.DuplicatesSkipped += batchResult.DuplicatesSkipped;
                        }
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        result.Errors.Add(new LibraryScanError(source.Name, ex.Message, ex));
                    }
                    result.SourcesScanned++;
                    progress?.Report(new LibraryScanProgress(source.Name, result.SourcesScanned, enabled.Length, result.GamesAdded));
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                result.IsCanceled = true;
            }
            finally
            {
                _scanGate.Release();
            }
            return result;
        }
    }
}
