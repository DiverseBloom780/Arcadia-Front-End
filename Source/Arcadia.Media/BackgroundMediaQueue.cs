using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Arcadia.Core.Models;
using Arcadia.Core.Services;

namespace Arcadia.Media
{
    public sealed record MediaQueueError(string GameId, string GameTitle, string Message, Exception Exception);

    /// <summary>Processes missing game media in the background after the local library is visible.</summary>
    public sealed class BackgroundMediaQueue : IAsyncDisposable
    {
        private readonly Channel<Game> _channel = Channel.CreateUnbounded<Game>(new UnboundedChannelOptions { SingleReader = true, AllowSynchronousContinuations = false });
        private readonly ConcurrentDictionary<string, byte> _queued = new(StringComparer.OrdinalIgnoreCase);
        private readonly CancellationTokenSource _shutdown = new();
        private readonly MediaDownloaderService _downloader;
        private readonly GameDatabase _database;
        private readonly bool _enabled;
        private readonly Task _worker;

        public event Action<MediaQueueError>? ItemFailed;
        public event Action<Game>? MediaUpdated;

        public BackgroundMediaQueue(MediaDownloaderService downloader, GameDatabase database, bool enabled = true)
        {
            _downloader = downloader;
            _database = database;
            _enabled = enabled;
            _worker = Task.Run(ProcessQueueAsync);
        }

        public int PendingCount => _queued.Count;

        public void EnqueueMissing(IEnumerable<Game> games)
        {
            if (!_enabled) return;
            foreach (var game in games)
            {
                if (!_queued.TryAdd(game.Id, 0)) continue;
                if (!_channel.Writer.TryWrite(game)) _queued.TryRemove(game.Id, out _);
            }
        }

        private async Task ProcessQueueAsync()
        {
            try
            {
                await foreach (var game in _channel.Reader.ReadAllAsync(_shutdown.Token))
                {
                    try
                    {
                        if (!HasMissingMedia(game)) continue;
                        if (await _downloader.DownloadMetadataAsync(game, _shutdown.Token))
                        {
                            _database.UpdateGameMedia(game);
                            try { MediaUpdated?.Invoke(game); } catch (Exception ex) { Console.WriteLine($"Media update notification failed: {ex.Message}"); }
                        }
                    }
                    catch (OperationCanceledException) when (_shutdown.IsCancellationRequested) { break; }
                    catch (Exception ex)
                    {
                        try { ItemFailed?.Invoke(new MediaQueueError(game.Id, game.Title, ex.Message, ex)); } catch (Exception notificationError) { Console.WriteLine($"Media error notification failed: {notificationError.Message}"); }
                    }
                    finally { _queued.TryRemove(game.Id, out _); }
                }
            }
            catch (OperationCanceledException) when (_shutdown.IsCancellationRequested) { }
            finally
            {
                while (_channel.Reader.TryRead(out var remaining)) _queued.TryRemove(remaining.Id, out _);
                _queued.Clear();
            }
        }

        private static bool HasMissingMedia(Game game) =>
            !Exists(game.BoxArtPath) || !Exists(game.FanArtPath) || !Exists(game.LogoPath) || !Exists(game.VideoPreviewPath);

        private static bool Exists(string? path) => !string.IsNullOrWhiteSpace(path) && File.Exists(path);

        public async ValueTask DisposeAsync()
        {
            _channel.Writer.TryComplete();
            _shutdown.Cancel();
            try { await _worker; } catch (OperationCanceledException) { }
            _shutdown.Dispose();
        }
    }
}
