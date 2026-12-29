using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Arcadia.Core.Models;

namespace Arcadia.Core.Services
{
    public interface IGameProcessStarter
    {
        Process? Start(ProcessStartInfo startInfo);
    }

    public sealed class SystemGameProcessStarter : IGameProcessStarter
    {
        private readonly ArcadiaLogger? _logger;
        public SystemGameProcessStarter(ArcadiaLogger? logger = null) => _logger = logger;
        public Process? Start(ProcessStartInfo startInfo)
        {
            var process = Process.Start(startInfo);
            if (process == null) return null;
            int processId;
            try { processId = process.Id; } catch (InvalidOperationException) { return process; }
            _logger?.Write(ArcadiaLogLevel.Info, "game.process_started", $"ProcessId={processId}; FileName={startInfo.FileName}");
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) =>
            {
                try { _logger?.Write(ArcadiaLogLevel.Info, "game.process_exited", $"ProcessId={processId}; ExitCode={process.ExitCode}; FileName={startInfo.FileName}"); }
                catch (Exception ex) { _logger?.Write(ArcadiaLogLevel.Warning, "game.process_exit_details_unavailable", $"ProcessId={processId}; FileName={startInfo.FileName}", ex); }
                process.Dispose();
            };
            return process;
        }
    }

    /// <summary>
    /// Handles launching games, emulators, and PC launchers
    /// </summary>
    public class GameLauncher
    {
        private readonly GameDatabase _gameDatabase;
        private readonly IGameProcessStarter _processStarter;
        private readonly ArcadiaLogger? _logger;
        private readonly bool _allowExternalLaunch;
        private readonly string? _teknoParrotExecutablePath;
        public string? LastLaunchError { get; private set; }

        public GameLauncher(GameDatabase gameDatabase, IGameProcessStarter? processStarter = null, ArcadiaLogger? logger = null,
            bool allowExternalLaunch = true, string? teknoParrotExecutablePath = null)
        {
            _gameDatabase = gameDatabase;
            _logger = logger;
            _processStarter = processStarter ?? new SystemGameProcessStarter(logger);
            _allowExternalLaunch = allowExternalLaunch;
            _teknoParrotExecutablePath = teknoParrotExecutablePath;
        }

        /// <summary>
        /// Launch a game by its ID
        /// </summary>
        public bool LaunchGame(string gameId)
        {
            var game = _gameDatabase.GetGame(gameId);
            if (game == null)
            {
                throw new ArgumentException($"Game with ID {gameId} not found");
            }

            return LaunchGame(game);
        }

        /// <summary>
        /// Launch a game
        /// </summary>
        public bool LaunchGame(Game game)
        {
            var launched = false;
            LastLaunchError = null;
            if (!_allowExternalLaunch)
            {
                LastLaunchError = "External game and emulator launches are disabled in Arcadia test mode.";
                return false;
            }
            try
            {
                launched = game.LaunchType switch
                {
                    LaunchType.Emulator => LaunchEmulator(game),
                    LaunchType.Steam => LaunchSteamGame(game),
                    LaunchType.GOG => LaunchGOGGame(game),
                    LaunchType.EpicGames => LaunchEpicGame(game),
                    LaunchType.TeknoParrot => LaunchTeknoParrotGame(game),
                    LaunchType.Standalone => LaunchStandaloneGame(game),
                    _ => throw new NotSupportedException($"Launch type {game.LaunchType} is not supported")
                };
                return launched;
            }
            catch (Exception ex)
            {
                LastLaunchError = ex.Message;
                _logger?.Write(ArcadiaLogLevel.Error, "game.launch_failed", $"GameId={game.Id}; Title={game.Title}", ex);
                return false;
            }
            finally
            {
                if (launched)
                {
                    try { _gameDatabase.RecordLaunchRequestAccepted(game.Id, DateTime.Now); }
                    catch (Exception ex) { _logger?.Write(ArcadiaLogLevel.Warning, "game.launch_stats_update_failed", $"GameId={game.Id}; Title={game.Title}", ex); }
                }
            }
        }

        private bool LaunchEmulator(Game game)
        {
            if (string.IsNullOrWhiteSpace(game.RomPath))
                throw new InvalidOperationException("ROM path is not set");

            var emulator = string.IsNullOrWhiteSpace(game.EmulatorId) ? null : _gameDatabase.GetEmulator(game.EmulatorId);
            if (!string.IsNullOrWhiteSpace(game.EmulatorId) && emulator == null)
                throw new InvalidOperationException("The selected emulator configuration is missing.");

            string executable = !string.IsNullOrWhiteSpace(emulator?.ExecutablePath)
                ? emulator.ExecutablePath
                : game.ExecutablePath;
            if (string.IsNullOrWhiteSpace(executable))
                throw new InvalidOperationException("Emulator executable path is not set");
            if (!File.Exists(executable))
                throw new FileNotFoundException($"Emulator executable not found: {executable}");
            if (!File.Exists(game.RomPath))
                throw new FileNotFoundException($"ROM file not found: {game.RomPath}");

            EmulatorProfile? profile = null;
            if (!string.IsNullOrWhiteSpace(game.EmulatorProfileId))
            {
                profile = emulator?.Profiles?.FirstOrDefault(candidate =>
                    string.Equals(candidate.Id, game.EmulatorProfileId, StringComparison.OrdinalIgnoreCase));
                if (profile == null)
                    throw new InvalidOperationException($"The selected emulator profile '{game.EmulatorProfileId}' is missing.");
            }

            string template = !string.IsNullOrWhiteSpace(profile?.CommandLineTemplate)
                ? profile.CommandLineTemplate
                : !string.IsNullOrWhiteSpace(emulator?.CommandLineTemplate)
                    ? emulator.CommandLineTemplate
                    : game.CommandLineArgs;
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = EmulatorLaunchArguments.Build(game.RomPath, template),
                UseShellExecute = true,
                WorkingDirectory = !string.IsNullOrWhiteSpace(emulator?.WorkingDirectory)
                    ? emulator.WorkingDirectory
                    : Path.GetDirectoryName(executable) ?? string.Empty
            };

            return StartProcess(startInfo, requireProcess: true);
        }

        private bool LaunchSteamGame(Game game)
        {
            // Steam URI format: steam://rungameid/<appid>
            if (string.IsNullOrEmpty(game.LauncherId))
            {
                throw new InvalidOperationException("Steam App ID is not set");
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = $"steam://rungameid/{game.LauncherId}",
                UseShellExecute = true
            };

            return StartProcess(startInfo, requireProcess: false);
        }

        private bool LaunchGOGGame(Game game)
        {
            // GOG Galaxy URI format: goggalaxy://openGameView/<gameId>
            // Or direct executable launch
            if (!string.IsNullOrEmpty(game.LauncherId))
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = $"goggalaxy://openGameView/{game.LauncherId}",
                    UseShellExecute = true
                };

                return StartProcess(startInfo, requireProcess: false);
            }
            else if (!string.IsNullOrEmpty(game.ExecutablePath) && File.Exists(game.ExecutablePath))
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = game.ExecutablePath,
                    Arguments = game.CommandLineArgs,
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(game.ExecutablePath) ?? string.Empty
                };

                return StartProcess(startInfo, requireProcess: true);
            }

            throw new InvalidOperationException("GOG game ID or executable path is not set");
        }

        private bool LaunchEpicGame(Game game)
        {
            // Epic Games URI format: com.epicgames.launcher://apps/<appName>?action=launch
            if (string.IsNullOrEmpty(game.LauncherId))
            {
                throw new InvalidOperationException("Epic Games App Name is not set");
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = $"com.epicgames.launcher://apps/{game.LauncherId}?action=launch",
                UseShellExecute = true
            };

            return StartProcess(startInfo, requireProcess: false);
        }

        private bool LaunchTeknoParrotGame(Game game)
        {
            if (string.IsNullOrEmpty(game.TeknoParrotProfilePath) || !File.Exists(game.TeknoParrotProfilePath))
            {
                throw new InvalidOperationException("TeknoParrot profile path is not set or does not exist");
            }

            string? profileGamePath = ReadTeknoParrotGamePath(game.TeknoParrotProfilePath);
            if (!string.IsNullOrWhiteSpace(profileGamePath) && !File.Exists(profileGamePath) && !Directory.Exists(profileGamePath))
                throw new FileNotFoundException("The TeknoParrot profile game path is missing: " + profileGamePath);

            // Find TeknoParrot executable (typically TeknoParrotUi.exe)
            string teknoParrotPath = FindTeknoParrotExecutable();
            if (string.IsNullOrEmpty(teknoParrotPath))
            {
                throw new FileNotFoundException("TeknoParrot executable not found");
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = teknoParrotPath,
                Arguments = $"--profile=\"{game.TeknoParrotProfilePath}\" {game.CommandLineArgs}",
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(teknoParrotPath) ?? string.Empty
            };

            return StartProcess(startInfo, requireProcess: true);
        }

        private bool LaunchStandaloneGame(Game game)
        {
            if (string.IsNullOrEmpty(game.ExecutablePath) || !File.Exists(game.ExecutablePath))
            {
                throw new InvalidOperationException("Standalone game executable path is not set or does not exist");
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = game.ExecutablePath,
                Arguments = game.CommandLineArgs,
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(game.ExecutablePath) ?? string.Empty
            };

            return StartProcess(startInfo, requireProcess: true);
        }

        private bool StartProcess(ProcessStartInfo startInfo, bool requireProcess)
        {
            var process = _processStarter.Start(startInfo);
            if (requireProcess && process == null)
            {
                LastLaunchError = "The process did not start.";
                return false;
            }
            return true;
        }

        private static string? ReadTeknoParrotGamePath(string profilePath)
        {
            try
            {
                return XDocument.Load(profilePath).Descendants()
                    .FirstOrDefault(element => element.Name.LocalName == "GamePath")?.Value.Trim();
            }
            catch { return null; }
        }

        private string FindTeknoParrotExecutable()
        {
            if (!string.IsNullOrWhiteSpace(_teknoParrotExecutablePath) && File.Exists(_teknoParrotExecutablePath))
                return _teknoParrotExecutablePath;

            // Common TeknoParrot installation paths
            string[] searchPaths = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "TeknoParrot", "TeknoParrotUi.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "TeknoParrot", "TeknoParrotUi.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "TeknoParrot", "TeknoParrotUi.exe"),
                @"C:\TeknoParrot\TeknoParrotUi.exe"
            };

            foreach (var path in searchPaths)
            {
                if (File.Exists(path))
                {
                    return path;
                }
            }

            return string.Empty;
        }

    }
}
