using System.Diagnostics;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Microsoft.Data.Sqlite;

var counts = ParseOption(args, "--counts", new[] { 5_000, 25_000, 100_000 });
var runs = Math.Clamp(ParseOption(args, "--runs", 3), 1, 10);
Console.WriteLine($"Arcadia isolated library benchmark · .NET {Environment.Version} · runs={runs}");
Console.WriteLine("Times are per operation, per fresh synthetic database; this does not measure WPF, artwork, controller, video, or GPU work.");

foreach (var count in counts)
{
    var seedSamples = new List<long>(runs);
    var firstLoadSamples = new List<long>(runs);
    var warmLoadSamples = new List<long>(runs);
    var searchSamples = new List<long>(runs);
    var managedDeltas = new List<long>(runs);
    var workingSetDeltas = new List<long>(runs);
    var managedResidentDeltas = new List<long>(runs);
    var workingSetResidentDeltas = new List<long>(runs);

    for (int run = 1; run <= runs; run++)
    {
        string directory = Path.Combine(Path.GetTempPath(), "ArcadiaSyntheticBench", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var process = Process.GetCurrentProcess();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        long managedBefore = GC.GetTotalMemory(forceFullCollection: true);
        process.Refresh();
        long workingSetBefore = process.WorkingSet64;

        try
        {
            var database = new GameDatabase(Path.Combine(directory, "synthetic.db"));
            var games = Enumerable.Range(0, count)
                .Select(index => new Game
                {
                    Id = $"bench-{count}-{index:D6}",
                    Title = $"Synthetic game {index:D6}",
                    Platform = $"Synthetic platform {index % 32:D2}",
                    Genre = "Benchmark"
                })
                .ToArray();

            var timer = Stopwatch.StartNew();
            database.AddGamesIfNotExists(games);
            timer.Stop();
            seedSamples.Add(timer.ElapsedMilliseconds);
            long managedResidentPeak = Math.Max(0, GC.GetTotalMemory(forceFullCollection: false) - managedBefore);
            process.Refresh();
            long workingSetResidentPeak = process.WorkingSet64;

            timer.Restart();
            var firstLoad = database.GetAllGames();
            timer.Stop();
            firstLoadSamples.Add(timer.ElapsedMilliseconds);
            managedResidentPeak = Math.Max(managedResidentPeak, Math.Max(0, GC.GetTotalMemory(forceFullCollection: false) - managedBefore));
            process.Refresh();
            workingSetResidentPeak = Math.Max(workingSetResidentPeak, process.WorkingSet64);

            timer.Restart();
            var warmLoad = database.GetAllGames();
            timer.Stop();
            warmLoadSamples.Add(timer.ElapsedMilliseconds);
            managedResidentPeak = Math.Max(managedResidentPeak, Math.Max(0, GC.GetTotalMemory(forceFullCollection: false) - managedBefore));
            process.Refresh();
            workingSetResidentPeak = Math.Max(workingSetResidentPeak, process.WorkingSet64);

            timer.Restart();
            var searchResults = database.SearchGames("Synthetic game 0004");
            timer.Stop();
            searchSamples.Add(timer.ElapsedMilliseconds);
            managedResidentDeltas.Add(managedResidentPeak);
            workingSetResidentDeltas.Add(workingSetResidentPeak);

            if (firstLoad.Count != count || warmLoad.Count != count || searchResults.Count == 0)
                throw new InvalidOperationException($"Run {run} returned unexpected rows for a {count}-row library.");

            firstLoad.Clear();
            warmLoad.Clear();
            games = Array.Empty<Game>();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            managedDeltas.Add(GC.GetTotalMemory(forceFullCollection: true) - managedBefore);
            process.Refresh();
            workingSetDeltas.Add(process.WorkingSet64 - workingSetBefore);
            Console.WriteLine($"rows={count}; run={run}/{runs}; seed={seedSamples[^1]}ms; first-load={firstLoadSamples[^1]}ms; warm-load={warmLoadSamples[^1]}ms; search={searchSamples[^1]}ms; peak-live-managed-delta={managedResidentDeltas[^1]}B; sampled-peak-working-set={workingSetResidentDeltas[^1]}B; retained-managed-delta={managedDeltas[^1]}B; retained-working-set-delta={workingSetDeltas[^1]}B");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    Console.WriteLine($"rows={count}; median-seed={Median(seedSamples)}ms; median-first-load={Median(firstLoadSamples)}ms; median-warm-load={Median(warmLoadSamples)}ms; median-search={Median(searchSamples)}ms; median-peak-live-managed-delta={Median(managedResidentDeltas)}B; median-sampled-peak-working-set={Median(workingSetResidentDeltas)}B; median-retained-managed-delta={Median(managedDeltas)}B; median-retained-working-set-delta={Median(workingSetDeltas)}B");
}

static T ParseOption<T>(string[] arguments, string option, T defaultValue)
{
    int index = Array.IndexOf(arguments, option);
    if (index < 0 || index + 1 >= arguments.Length) return defaultValue;
    var value = arguments[index + 1];
    if (typeof(T) == typeof(int))
        return (T)(object)(int.TryParse(value, out int parsed) ? parsed : (int)(object)defaultValue!);
    if (typeof(T) == typeof(int[]))
    {
        var parsed = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => int.TryParse(part, out int count) ? count : 0)
            .Where(count => count > 0 && count <= 1_000_000)
            .Distinct()
            .ToArray();
        return (T)(object)(parsed.Length > 0 ? parsed : (int[])(object)defaultValue!);
    }
    return defaultValue;
}

static long Median(IReadOnlyCollection<long> samples)
{
    var sorted = samples.OrderBy(value => value).ToArray();
    return sorted[sorted.Length / 2];
}
