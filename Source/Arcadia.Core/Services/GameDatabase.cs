using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;
using System.IO;
using System.Linq;
using Arcadia.Core.Models;
using Newtonsoft.Json;

namespace Arcadia.Core.Services
{
    /// <summary>
    /// Manages the game database using SQLite
    /// </summary>
    public class GameDatabase
    {
        private static readonly (string Name, string Definition)[] GameColumnDefinitions =
        {
            ("Id", "TEXT"),
            ("Title", "TEXT NOT NULL DEFAULT ''"),
            ("Platform", "TEXT"),
            ("Publisher", "TEXT"),
            ("Developer", "TEXT"),
            ("ReleaseYear", "INTEGER"),
            ("Genre", "TEXT"),
            ("Description", "TEXT"),
            ("ExecutablePath", "TEXT"),
            ("RomPath", "TEXT"),
            ("BoxArtPath", "TEXT"),
            ("CartArtPath", "TEXT"),
            ("LogoPath", "TEXT"),
            ("FanArtPath", "TEXT"),
            ("VideoPreviewPath", "TEXT"),
            ("ThemePath", "TEXT"),
            ("PlayerCount", "INTEGER DEFAULT 1"),
            ("IsFavorite", "INTEGER DEFAULT 0"),
            ("PlayTime", "REAL DEFAULT 0"),
            ("LastPlayed", "TEXT"),
            ("TimesPlayed", "INTEGER DEFAULT 0"),
            ("CompletionStatus", "INTEGER DEFAULT 0"),
            ("LaunchType", "INTEGER"),
            ("EmulatorId", "TEXT"),
            ("EmulatorProfileId", "TEXT"),
            ("LauncherId", "TEXT"),
            ("CommandLineArgs", "TEXT"),
            ("Tags", "TEXT"),
            ("Collections", "TEXT"),
            ("IsTeknoParrotGame", "INTEGER DEFAULT 0"),
            ("TeknoParrotProfilePath", "TEXT"),
            ("TeknoParrotType", "INTEGER DEFAULT 0")
        };

        private readonly string _databasePath;
        private readonly string _connectionString;
        public string DatabasePath => _databasePath;

        public GameDatabase(string databasePath)
        {
            _databasePath = databasePath;
            _connectionString = $"Data Source={databasePath};Default Timeout=5;";
            InitializeDatabase();
        }

        private void InitializeDatabase()
        {
            if (!File.Exists(_databasePath))
            {
                using (File.Create(_databasePath)) { }
            }

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            string createTableQuery = @"
                CREATE TABLE IF NOT EXISTS Games (
                    Id TEXT PRIMARY KEY,
                    Title TEXT NOT NULL,
                    Platform TEXT,
                    Publisher TEXT,
                    Developer TEXT,
                    ReleaseYear INTEGER,
                    Genre TEXT,
                    Description TEXT,
                    ExecutablePath TEXT,
                    RomPath TEXT,
                    BoxArtPath TEXT,
                    CartArtPath TEXT,
                    LogoPath TEXT,
                    FanArtPath TEXT,
                    VideoPreviewPath TEXT,
                    ThemePath TEXT,
                    PlayerCount INTEGER DEFAULT 1,
                    IsFavorite INTEGER DEFAULT 0,
                    PlayTime REAL DEFAULT 0,
                    LastPlayed TEXT,
                    TimesPlayed INTEGER DEFAULT 0,
                    CompletionStatus INTEGER DEFAULT 0,
                    LaunchType INTEGER,
                    EmulatorId TEXT,
                    EmulatorProfileId TEXT,
                    LauncherId TEXT,
                    CommandLineArgs TEXT,
                    Tags TEXT,
                    Collections TEXT,
                    IsTeknoParrotGame INTEGER DEFAULT 0,
                    TeknoParrotProfilePath TEXT,
                    TeknoParrotType INTEGER DEFAULT 0
                );

                CREATE TABLE IF NOT EXISTS Emulators (
                    Id TEXT PRIMARY KEY,
                    Name TEXT NOT NULL,
                    Data TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS Playlists (
                    Id TEXT PRIMARY KEY,
                    Name TEXT NOT NULL,
                    IsSmart INTEGER NOT NULL DEFAULT 1,
                    MatchAll INTEGER NOT NULL DEFAULT 1,
                    RulesJson TEXT NOT NULL DEFAULT '[]',
                    CreatedAt TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS PlaylistGames (
                    PlaylistId TEXT NOT NULL,
                    GameId TEXT NOT NULL,
                    PRIMARY KEY (PlaylistId, GameId)
                );
            ";

            using var transaction = connection.BeginTransaction();
            using (var command = new SqliteCommand(createTableQuery, connection, transaction))
                command.ExecuteNonQuery();
            EnsureGameColumns(connection, transaction);
            using (var command = new SqliteCommand(@"
                CREATE INDEX IF NOT EXISTS idx_title ON Games(Title);
                CREATE INDEX IF NOT EXISTS idx_platform ON Games(Platform);
                CREATE INDEX IF NOT EXISTS idx_genre ON Games(Genre);
                CREATE INDEX IF NOT EXISTS idx_launch_type ON Games(LaunchType);
                CREATE INDEX IF NOT EXISTS idx_last_played ON Games(LastPlayed);
                CREATE INDEX IF NOT EXISTS idx_playlist_games ON PlaylistGames(PlaylistId);", connection, transaction))
                command.ExecuteNonQuery();
            transaction.Commit();
        }

        /// <summary>Adds missing columns to an older Games table without replacing rows.</summary>
        private static void EnsureGameColumns(SqliteConnection connection, SqliteTransaction transaction)
        {
            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var command = new SqliteCommand("PRAGMA table_info(Games)", connection, transaction))
            using (var reader = command.ExecuteReader())
                while (reader.Read()) existing.Add(reader.GetString(1));

            foreach (var (name, definition) in GameColumnDefinitions)
            {
                if (existing.Contains(name)) continue;
                using var command = new SqliteCommand($"ALTER TABLE Games ADD COLUMN \"{name}\" {definition}", connection, transaction);
                command.ExecuteNonQuery();
            }
        }

        public void AddGame(Game game)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            string insertQuery = @"
                INSERT OR REPLACE INTO Games (
                    Id, Title, Platform, Publisher, Developer, ReleaseYear, Genre, Description,
                    ExecutablePath, RomPath, BoxArtPath, CartArtPath, LogoPath, FanArtPath,
                    VideoPreviewPath, ThemePath, PlayerCount, IsFavorite, PlayTime, LastPlayed,
                    TimesPlayed, CompletionStatus, LaunchType, EmulatorId, EmulatorProfileId, LauncherId,
                    CommandLineArgs, Tags, Collections, IsTeknoParrotGame, TeknoParrotProfilePath,
                    TeknoParrotType
                ) VALUES (
                    @Id, @Title, @Platform, @Publisher, @Developer, @ReleaseYear, @Genre, @Description,
                    @ExecutablePath, @RomPath, @BoxArtPath, @CartArtPath, @LogoPath, @FanArtPath,
                    @VideoPreviewPath, @ThemePath, @PlayerCount, @IsFavorite, @PlayTime, @LastPlayed,
                    @TimesPlayed, @CompletionStatus, @LaunchType, @EmulatorId, @EmulatorProfileId, @LauncherId,
                    @CommandLineArgs, @Tags, @Collections, @IsTeknoParrotGame, @TeknoParrotProfilePath,
                    @TeknoParrotType
                )
            ";

            using var command = new SqliteCommand(insertQuery, connection);
            AddGameParameters(command, game);
            command.ExecuteNonQuery();
        }

        /// <summary>Add a discovered or imported game only when its stable source identity is new.</summary>
        public bool AddGameIfNotExists(Game game)
        {
            return AddGamesIfNotExists(new[] { game }).GamesAdded == 1;
        }

        /// <summary>Imports a group of discovered games with one connection and one transaction.</summary>
        public (int GamesAdded, int DuplicatesSkipped) AddGamesIfNotExists(IReadOnlyList<Game> games)
        {
            int added = 0;
            int duplicates = 0;
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var transaction = connection.BeginTransaction();
            // Load import identities once. A per-game SELECT with a multi-branch OR predicate
            // regressed toward O(existing rows × imported rows), which made large imports unusable.
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var launcherKeys = new HashSet<(int LaunchType, string Value)>();
            var romKeys = new HashSet<(int LaunchType, string Value)>();
            var romEmulatorKeys = new HashSet<(int LaunchType, string RomPath, string EmulatorId)>();
            var executableKeys = new HashSet<(int LaunchType, string Value)>();
            using (var existing = new SqliteCommand("SELECT Id, LaunchType, LauncherId, RomPath, EmulatorId, ExecutablePath FROM Games", connection, transaction))
            using (var reader = existing.ExecuteReader())
            {
                while (reader.Read())
                {
                    var launchType = reader.IsDBNull(1) ? 0 : reader.GetInt32(1);
                    var launcherId = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
                    var romPath = reader.IsDBNull(3) ? string.Empty : reader.GetString(3);
                    var emulatorId = reader.IsDBNull(4) ? string.Empty : reader.GetString(4);
                    var executablePath = reader.IsDBNull(5) ? string.Empty : reader.GetString(5);
                    ids.Add(reader.GetString(0));
                    if (launcherId.Length > 0) launcherKeys.Add(LauncherKey(launchType, launcherId));
                    if (romPath.Length > 0)
                    {
                        romKeys.Add(PathKey(launchType, romPath));
                        romEmulatorKeys.Add(RomEmulatorKey(launchType, romPath, emulatorId));
                    }
                    if (romPath.Length == 0 && executablePath.Length > 0) executableKeys.Add(PathKey(launchType, executablePath));
                }
            }
            using var insert = CreateInsertCommand(connection, transaction, games.Count > 0 ? games[0] : new Game());

            foreach (var game in games)
            {
                int launchType = (int)game.LaunchType;
                string launcherId = game.LauncherId ?? string.Empty;
                string romPath = game.RomPath ?? string.Empty;
                string emulatorId = game.EmulatorId ?? string.Empty;
                string executablePath = game.ExecutablePath ?? string.Empty;
                bool exists = ids.Contains(game.Id) ||
                    (launcherId.Length > 0 && launcherKeys.Contains(LauncherKey(launchType, launcherId))) ||
                    (romPath.Length > 0 && (emulatorId.Length == 0
                        ? romKeys.Contains(PathKey(launchType, romPath))
                        : romEmulatorKeys.Contains(RomEmulatorKey(launchType, romPath, emulatorId)))) ||
                    (executablePath.Length > 0 && romPath.Length == 0 && executableKeys.Contains(PathKey(launchType, executablePath)));
                if (exists)
                {
                    duplicates++;
                    continue;
                }

                AddGameParameters(insert, game);
                insert.ExecuteNonQuery();
                added++;
                ids.Add(game.Id);
                if (launcherId.Length > 0) launcherKeys.Add(LauncherKey(launchType, launcherId));
                if (romPath.Length > 0)
                {
                    romKeys.Add(PathKey(launchType, romPath));
                    romEmulatorKeys.Add(RomEmulatorKey(launchType, romPath, emulatorId));
                }
                if (romPath.Length == 0 && executablePath.Length > 0) executableKeys.Add(PathKey(launchType, executablePath));
            }

            transaction.Commit();
            return (added, duplicates);
        }

        private static (int LaunchType, string Value) LauncherKey(int launchType, string launcherId) => (launchType, FoldSqliteNoCase(launcherId));
        private static (int LaunchType, string Value) PathKey(int launchType, string path) => (launchType, FoldSqliteNoCase(path));
        private static (int LaunchType, string RomPath, string EmulatorId) RomEmulatorKey(int launchType, string romPath, string emulatorId) =>
            (launchType, FoldSqliteNoCase(romPath), emulatorId);

        private static string FoldSqliteNoCase(string value)
        {
            // SQLite's built-in NOCASE collation folds ASCII only; match its legacy behavior exactly.
            return string.Create(value.Length, value, static (destination, source) =>
            {
                for (int index = 0; index < source.Length; index++)
                {
                    char character = source[index];
                    destination[index] = character is >= 'a' and <= 'z' ? (char)(character - ('a' - 'A')) : character;
                }
            });
        }

        public List<Emulator> GetAllEmulators()
        {
            var emulators = new List<Emulator>();
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand("SELECT Data FROM Emulators ORDER BY Name", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var emulator = JsonConvert.DeserializeObject<Emulator>(reader.GetString(0));
                if (emulator != null) emulators.Add(emulator);
            }
            return emulators;
        }

        public Emulator? GetEmulator(string id)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand("SELECT Data FROM Emulators WHERE Id = @Id", connection);
            command.Parameters.AddWithValue("@Id", id);
            var data = command.ExecuteScalar() as string;
            return data == null ? null : JsonConvert.DeserializeObject<Emulator>(data);
        }

        public string? GetEmulatorData(string id)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand("SELECT Data FROM Emulators WHERE Id = @Id", connection);
            command.Parameters.AddWithValue("@Id", id);
            return command.ExecuteScalar() as string;
        }

        /// <summary>Writes an emulator record only if its JSON has not changed since the preview.</summary>
        public bool UpdateEmulatorIfUnchanged(string id, string expectedData, Emulator emulator)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand(@"UPDATE Emulators SET Name = @Name, Data = @Data
                WHERE Id = @Id AND Data = @ExpectedData", connection);
            command.Parameters.AddWithValue("@Id", id);
            command.Parameters.AddWithValue("@Name", emulator.Name ?? string.Empty);
            command.Parameters.AddWithValue("@Data", JsonConvert.SerializeObject(emulator));
            command.Parameters.AddWithValue("@ExpectedData", expectedData ?? string.Empty);
            return command.ExecuteNonQuery() == 1;
        }

        public void SaveEmulator(Emulator emulator)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand(@"INSERT INTO Emulators (Id, Name, Data) VALUES (@Id, @Name, @Data)
                ON CONFLICT(Id) DO UPDATE SET Name = excluded.Name, Data = excluded.Data", connection);
            command.Parameters.AddWithValue("@Id", emulator.Id);
            command.Parameters.AddWithValue("@Name", emulator.Name);
            command.Parameters.AddWithValue("@Data", JsonConvert.SerializeObject(emulator));
            command.ExecuteNonQuery();
        }

        public void DeleteEmulator(string id)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using (var usage = new SqliteCommand("SELECT COUNT(*) FROM Games WHERE EmulatorId = @Id", connection))
            {
                usage.Parameters.AddWithValue("@Id", id);
                var count = Convert.ToInt32(usage.ExecuteScalar());
                if (count > 0)
                    throw new InvalidOperationException($"This emulator is assigned to {count} game(s). Reassign those games before removing it.");
            }
            using var command = new SqliteCommand("DELETE FROM Emulators WHERE Id = @Id", connection);
            command.Parameters.AddWithValue("@Id", id);
            command.ExecuteNonQuery();
        }

        public Game? GetGame(string id)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            string selectQuery = "SELECT * FROM Games WHERE Id = @Id";
            using var command = new SqliteCommand(selectQuery, connection);
            command.Parameters.AddWithValue("@Id", id);

            using var reader = command.ExecuteReader();
            if (reader.Read())
            {
                return ReadGameFromReader(reader);
            }

            return null;
        }

        public string CheckHealth()
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand("PRAGMA integrity_check", connection);
            return Convert.ToString(command.ExecuteScalar()) ?? "Unknown SQLite integrity result";
        }

        public List<Game> GetAllGames()
        {
            var games = new List<Game>();

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            string selectQuery = "SELECT * FROM Games ORDER BY Title";
            using var command = new SqliteCommand(selectQuery, connection);
            using var reader = command.ExecuteReader();

            while (reader.Read())
            {
                games.Add(ReadGameFromReader(reader));
            }

            return games;
        }

        public List<Game> SearchGames(string searchTerm)
        {
            var games = new List<Game>();

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            string selectQuery = @"
                SELECT * FROM Games 
                WHERE Title LIKE @SearchTerm 
                   OR Platform LIKE @SearchTerm 
                   OR Genre LIKE @SearchTerm
                   OR Publisher LIKE @SearchTerm
                ORDER BY Title
            ";

            using var command = new SqliteCommand(selectQuery, connection);
            command.Parameters.AddWithValue("@SearchTerm", $"%{searchTerm}%");
            using var reader = command.ExecuteReader();

            while (reader.Read())
            {
                games.Add(ReadGameFromReader(reader));
            }

            return games;
        }

        public List<Game> GetGamesByPlatform(string platform)
        {
            var games = new List<Game>();

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            string selectQuery = "SELECT * FROM Games WHERE Platform = @Platform ORDER BY Title";
            using var command = new SqliteCommand(selectQuery, connection);
            command.Parameters.AddWithValue("@Platform", platform);
            using var reader = command.ExecuteReader();

            while (reader.Read())
            {
                games.Add(ReadGameFromReader(reader));
            }

            return games;
        }

        public void UpdateGame(Game game)
        {
            AddGame(game); // INSERT OR REPLACE handles updates
        }

        /// <summary>Updates launch statistics atomically without replacing concurrent user edits.</summary>
        public void RecordLaunchRequestAccepted(string gameId, DateTime playedAt)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand(@"UPDATE Games SET TimesPlayed = TimesPlayed + 1, LastPlayed = @LastPlayed WHERE Id = @Id", connection);
            command.Parameters.AddWithValue("@LastPlayed", playedAt.ToString("o"));
            command.Parameters.AddWithValue("@Id", gameId);
            command.ExecuteNonQuery();
        }

        /// <summary>Updates only media references, avoiding stale background work replacing user-edited game data.</summary>
        public void UpdateGameMedia(Game game)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand(@"UPDATE Games SET
                BoxArtPath = CASE WHEN IFNULL(BoxArtPath, '') = '' THEN @BoxArtPath ELSE BoxArtPath END,
                CartArtPath = CASE WHEN IFNULL(CartArtPath, '') = '' THEN @CartArtPath ELSE CartArtPath END,
                LogoPath = CASE WHEN IFNULL(LogoPath, '') = '' THEN @LogoPath ELSE LogoPath END,
                FanArtPath = CASE WHEN IFNULL(FanArtPath, '') = '' THEN @FanArtPath ELSE FanArtPath END,
                VideoPreviewPath = CASE WHEN IFNULL(VideoPreviewPath, '') = '' THEN @VideoPreviewPath ELSE VideoPreviewPath END,
                ThemePath = CASE WHEN IFNULL(ThemePath, '') = '' THEN @ThemePath ELSE ThemePath END
                WHERE Id = @Id", connection);
            command.Parameters.AddWithValue("@BoxArtPath", game.BoxArtPath ?? string.Empty);
            command.Parameters.AddWithValue("@CartArtPath", game.CartArtPath ?? string.Empty);
            command.Parameters.AddWithValue("@LogoPath", game.LogoPath ?? string.Empty);
            command.Parameters.AddWithValue("@FanArtPath", game.FanArtPath ?? string.Empty);
            command.Parameters.AddWithValue("@VideoPreviewPath", game.VideoPreviewPath ?? string.Empty);
            command.Parameters.AddWithValue("@ThemePath", game.ThemePath ?? string.Empty);
            command.Parameters.AddWithValue("@Id", game.Id);
            command.ExecuteNonQuery();
        }

        /// <summary>Changes only the selected launch path so a repair cannot overwrite concurrent metadata edits.</summary>
        public void UpdateGamePath(string gameId, bool updateRomPath, string path)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            string column = updateRomPath ? "RomPath" : "ExecutablePath";
            using var command = new SqliteCommand($"UPDATE Games SET {column} = @Path WHERE Id = @Id", connection);
            command.Parameters.AddWithValue("@Path", path);
            command.Parameters.AddWithValue("@Id", gameId);
            if (command.ExecuteNonQuery() == 0) throw new InvalidOperationException("The game no longer exists in the library.");
        }

        /// <summary>Changes one media reference so a repair cannot overwrite unrelated metadata.</summary>
        public void UpdateGameMediaReference(string gameId, string column, string? value)
        {
            string[] allowed = { "BoxArtPath", "CartArtPath", "LogoPath", "FanArtPath", "VideoPreviewPath", "ThemePath" };
            if (!allowed.Contains(column, StringComparer.Ordinal))
                throw new ArgumentException("Unsupported media column.", nameof(column));
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand($"UPDATE Games SET {column} = @Value WHERE Id = @Id", connection);
            command.Parameters.AddWithValue("@Value", value ?? string.Empty);
            command.Parameters.AddWithValue("@Id", gameId);
            if (command.ExecuteNonQuery() == 0) throw new InvalidOperationException("The game no longer exists in the library.");
        }

        public void DeleteGame(string id)
        {
            DeleteGames(new[] { id });
        }

        /// <summary>Deletes an explicit set of games in one transaction. Callers must preview and confirm duplicates.</summary>
        public int DeleteGames(IReadOnlyList<string> ids)
        {
            if (ids == null || ids.Count == 0) return 0;
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var transaction = connection.BeginTransaction();
            int deleted = 0;
            foreach (string id in ids.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal))
            {
                using (var playlist = new SqliteCommand("DELETE FROM PlaylistGames WHERE GameId = @Id", connection, transaction))
                {
                    playlist.Parameters.AddWithValue("@Id", id);
                    playlist.ExecuteNonQuery();
                }
                using var command = new SqliteCommand("DELETE FROM Games WHERE Id = @Id", connection, transaction);
                command.Parameters.AddWithValue("@Id", id);
                deleted += command.ExecuteNonQuery();
            }
            transaction.Commit();
            return deleted;
        }

        /// <summary>Updates user-editable metadata and the selected emulator profile without replacing launch paths.</summary>
        public void UpdateGameMetadata(Game game)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand(@"UPDATE Games SET
                Title = @Title, Platform = @Platform, Publisher = @Publisher, Developer = @Developer,
                ReleaseYear = @ReleaseYear, Genre = @Genre, Tags = @Tags, Collections = @Collections,
                EmulatorProfileId = @EmulatorProfileId WHERE Id = @Id", connection);
            command.Parameters.AddWithValue("@Title", game.Title ?? string.Empty);
            command.Parameters.AddWithValue("@Platform", game.Platform ?? string.Empty);
            command.Parameters.AddWithValue("@Publisher", game.Publisher ?? string.Empty);
            command.Parameters.AddWithValue("@Developer", game.Developer ?? string.Empty);
            command.Parameters.AddWithValue("@ReleaseYear", game.ReleaseYear ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("@Genre", game.Genre ?? string.Empty);
            command.Parameters.AddWithValue("@Tags", JsonConvert.SerializeObject(game.Tags ?? new List<string>()));
            command.Parameters.AddWithValue("@Collections", JsonConvert.SerializeObject(game.Collections ?? new List<string>()));
            command.Parameters.AddWithValue("@EmulatorProfileId", game.EmulatorProfileId ?? string.Empty);
            command.Parameters.AddWithValue("@Id", game.Id);
            if (command.ExecuteNonQuery() == 0) throw new InvalidOperationException("The game no longer exists in the library.");
        }

        /// <summary>Changes only the title, for safe repair of generic eboot entries.</summary>
        public void UpdateGameTitle(string gameId, string title)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand("UPDATE Games SET Title = @Title WHERE Id = @Id", connection);
            command.Parameters.AddWithValue("@Title", title ?? string.Empty);
            command.Parameters.AddWithValue("@Id", gameId);
            if (command.ExecuteNonQuery() == 0) throw new InvalidOperationException("The game no longer exists in the library.");
        }

        public void UpdateGameFavorite(string gameId, bool isFavorite)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand("UPDATE Games SET IsFavorite = @Favorite WHERE Id = @Id", connection);
            command.Parameters.AddWithValue("@Favorite", isFavorite ? 1 : 0);
            command.Parameters.AddWithValue("@Id", gameId);
            if (command.ExecuteNonQuery() == 0) throw new InvalidOperationException("The game no longer exists in the library.");
        }

        public void UpdateGameProfile(string gameId, string? emulatorProfileId)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand("UPDATE Games SET EmulatorProfileId = @ProfileId WHERE Id = @Id", connection);
            command.Parameters.AddWithValue("@ProfileId", emulatorProfileId ?? string.Empty);
            command.Parameters.AddWithValue("@Id", gameId);
            if (command.ExecuteNonQuery() == 0) throw new InvalidOperationException("The game no longer exists in the library.");
        }

        /// <summary>Sets only the selected emulator for an explicit set of games in one transaction. Paths and launch type stay unchanged.</summary>
        public int UpdateEmulatorForGames(IReadOnlyList<string> gameIds, string? emulatorId)
        {
            if (gameIds == null || gameIds.Count == 0) return 0;
            string normalizedEmulatorId = (emulatorId ?? string.Empty).Trim();
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var transaction = connection.BeginTransaction();
            int updated = 0;
            foreach (string id in gameIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal))
            {
                using var command = new SqliteCommand("UPDATE Games SET EmulatorId = @EmulatorId WHERE Id = @Id", connection, transaction);
                command.Parameters.AddWithValue("@EmulatorId", normalizedEmulatorId);
                command.Parameters.AddWithValue("@Id", id);
                updated += command.ExecuteNonQuery();
            }
            transaction.Commit();
            return updated;
        }

        public List<Game> GetRecentlyPlayed(int limit = 25)
        {
            var games = new List<Game>();
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand("SELECT * FROM Games WHERE LastPlayed IS NOT NULL AND LastPlayed <> '' ORDER BY LastPlayed DESC LIMIT @Limit", connection);
            command.Parameters.AddWithValue("@Limit", Math.Clamp(limit, 1, 500));
            using var reader = command.ExecuteReader();
            while (reader.Read()) games.Add(ReadGameFromReader(reader));
            return games;
        }

        public List<Game> GetFavorites()
        {
            var games = new List<Game>();
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand("SELECT * FROM Games WHERE IsFavorite = 1 ORDER BY Title", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read()) games.Add(ReadGameFromReader(reader));
            return games;
        }

        public List<SmartCollection> GetPlaylists()
        {
            var playlists = new List<SmartCollection>();
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand("SELECT Id, Name, IsSmart, MatchAll, RulesJson, CreatedAt FROM Playlists ORDER BY Name", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var playlist = new SmartCollection
                {
                    Id = reader.GetString(0),
                    Name = reader.GetString(1),
                    IsSmart = reader.GetInt32(2) == 1,
                    MatchAll = reader.GetInt32(3) == 1,
                    CreatedAt = DateTime.TryParse(reader.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var created) ? created : DateTime.UtcNow
                };
                try { playlist.Rules = JsonConvert.DeserializeObject<List<SmartCollectionRule>>(reader.GetString(4)) ?? new(); }
                catch (JsonException) { playlist.Rules = new(); }
                playlists.Add(playlist);
            }
            return playlists;
        }

        public void SavePlaylist(SmartCollection playlist)
        {
            if (playlist == null) throw new ArgumentNullException(nameof(playlist));
            if (string.IsNullOrWhiteSpace(playlist.Id)) playlist.Id = Guid.NewGuid().ToString("N");
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand(@"INSERT INTO Playlists (Id, Name, IsSmart, MatchAll, RulesJson, CreatedAt)
                VALUES (@Id, @Name, @IsSmart, @MatchAll, @RulesJson, @CreatedAt)
                ON CONFLICT(Id) DO UPDATE SET Name = excluded.Name, IsSmart = excluded.IsSmart,
                    MatchAll = excluded.MatchAll, RulesJson = excluded.RulesJson", connection);
            command.Parameters.AddWithValue("@Id", playlist.Id);
            command.Parameters.AddWithValue("@Name", playlist.Name ?? string.Empty);
            command.Parameters.AddWithValue("@IsSmart", playlist.IsSmart ? 1 : 0);
            command.Parameters.AddWithValue("@MatchAll", playlist.MatchAll ? 1 : 0);
            command.Parameters.AddWithValue("@RulesJson", JsonConvert.SerializeObject(playlist.Rules ?? new List<SmartCollectionRule>()));
            command.Parameters.AddWithValue("@CreatedAt", playlist.CreatedAt.ToString("o"));
            command.ExecuteNonQuery();
        }

        public void DeletePlaylist(string playlistId)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var transaction = connection.BeginTransaction();
            using (var members = new SqliteCommand("DELETE FROM PlaylistGames WHERE PlaylistId = @Id", connection, transaction))
            {
                members.Parameters.AddWithValue("@Id", playlistId);
                members.ExecuteNonQuery();
            }
            using (var playlist = new SqliteCommand("DELETE FROM Playlists WHERE Id = @Id", connection, transaction))
            {
                playlist.Parameters.AddWithValue("@Id", playlistId);
                playlist.ExecuteNonQuery();
            }
            transaction.Commit();
        }

        public void AddGameToPlaylist(string playlistId, string gameId)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand("INSERT OR IGNORE INTO PlaylistGames (PlaylistId, GameId) VALUES (@PlaylistId, @GameId)", connection);
            command.Parameters.AddWithValue("@PlaylistId", playlistId);
            command.Parameters.AddWithValue("@GameId", gameId);
            command.ExecuteNonQuery();
        }

        public void RemoveGameFromPlaylist(string playlistId, string gameId)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand("DELETE FROM PlaylistGames WHERE PlaylistId = @PlaylistId AND GameId = @GameId", connection);
            command.Parameters.AddWithValue("@PlaylistId", playlistId);
            command.Parameters.AddWithValue("@GameId", gameId);
            command.ExecuteNonQuery();
        }

        public List<string> GetPlaylistGameIds(string playlistId)
        {
            var ids = new List<string>();
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = new SqliteCommand("SELECT GameId FROM PlaylistGames WHERE PlaylistId = @PlaylistId", connection);
            command.Parameters.AddWithValue("@PlaylistId", playlistId);
            using var reader = command.ExecuteReader();
            while (reader.Read()) ids.Add(reader.GetString(0));
            return ids;
        }

        private void AddGameParameters(SqliteCommand command, Game game)
        {
            SetParameter(command, "@Id", game.Id);
            SetParameter(command, "@Title", game.Title);
            SetParameter(command, "@Platform", game.Platform ?? string.Empty);
            SetParameter(command, "@Publisher", game.Publisher ?? string.Empty);
            SetParameter(command, "@Developer", game.Developer ?? string.Empty);
            SetParameter(command, "@ReleaseYear", game.ReleaseYear ?? (object)DBNull.Value);
            SetParameter(command, "@Genre", game.Genre ?? string.Empty);
            SetParameter(command, "@Description", game.Description ?? string.Empty);
            SetParameter(command, "@ExecutablePath", game.ExecutablePath ?? string.Empty);
            SetParameter(command, "@RomPath", game.RomPath ?? string.Empty);
            SetParameter(command, "@BoxArtPath", game.BoxArtPath ?? string.Empty);
            SetParameter(command, "@CartArtPath", game.CartArtPath ?? string.Empty);
            SetParameter(command, "@LogoPath", game.LogoPath ?? string.Empty);
            SetParameter(command, "@FanArtPath", game.FanArtPath ?? string.Empty);
            SetParameter(command, "@VideoPreviewPath", game.VideoPreviewPath ?? string.Empty);
            SetParameter(command, "@ThemePath", game.ThemePath ?? string.Empty);
            SetParameter(command, "@PlayerCount", game.PlayerCount);
            SetParameter(command, "@IsFavorite", game.IsFavorite ? 1 : 0);
            SetParameter(command, "@PlayTime", game.PlayTime);
            SetParameter(command, "@LastPlayed", game.LastPlayed?.ToString("o") ?? (object)DBNull.Value);
            SetParameter(command, "@TimesPlayed", game.TimesPlayed);
            SetParameter(command, "@CompletionStatus", (int)game.CompletionStatus);
            SetParameter(command, "@LaunchType", (int)game.LaunchType);
            SetParameter(command, "@EmulatorId", game.EmulatorId ?? string.Empty);
            SetParameter(command, "@EmulatorProfileId", game.EmulatorProfileId ?? string.Empty);
            SetParameter(command, "@LauncherId", game.LauncherId ?? string.Empty);
            SetParameter(command, "@CommandLineArgs", game.CommandLineArgs ?? string.Empty);
            SetParameter(command, "@Tags", JsonConvert.SerializeObject(game.Tags));
            SetParameter(command, "@Collections", JsonConvert.SerializeObject(game.Collections));
            SetParameter(command, "@IsTeknoParrotGame", game.IsTeknoParrotGame ? 1 : 0);
            SetParameter(command, "@TeknoParrotProfilePath", game.TeknoParrotProfilePath ?? string.Empty);
            SetParameter(command, "@TeknoParrotType", (int)game.TeknoParrotType);
        }

        private static void SetParameter(SqliteCommand command, string name, object value)
        {
            if (command.Parameters.Contains(name)) command.Parameters[name].Value = value;
            else command.Parameters.AddWithValue(name, value);
        }

        private SqliteCommand CreateInsertCommand(SqliteConnection connection, SqliteTransaction? transaction, Game game)
        {
            var command = new SqliteCommand(@"
                INSERT INTO Games (
                    Id, Title, Platform, Publisher, Developer, ReleaseYear, Genre, Description,
                    ExecutablePath, RomPath, BoxArtPath, CartArtPath, LogoPath, FanArtPath,
                    VideoPreviewPath, ThemePath, PlayerCount, IsFavorite, PlayTime, LastPlayed,
                    TimesPlayed, CompletionStatus, LaunchType, EmulatorId, EmulatorProfileId, LauncherId,
                    CommandLineArgs, Tags, Collections, IsTeknoParrotGame, TeknoParrotProfilePath,
                    TeknoParrotType
                ) VALUES (
                    @Id, @Title, @Platform, @Publisher, @Developer, @ReleaseYear, @Genre, @Description,
                    @ExecutablePath, @RomPath, @BoxArtPath, @CartArtPath, @LogoPath, @FanArtPath,
                    @VideoPreviewPath, @ThemePath, @PlayerCount, @IsFavorite, @PlayTime, @LastPlayed,
                    @TimesPlayed, @CompletionStatus, @LaunchType, @EmulatorId, @EmulatorProfileId, @LauncherId,
                    @CommandLineArgs, @Tags, @Collections, @IsTeknoParrotGame, @TeknoParrotProfilePath,
                    @TeknoParrotType)", connection, transaction);
            AddGameParameters(command, game);
            return command;
        }

        private Game ReadGameFromReader(SqliteDataReader reader)
        {
            return new Game
            {
                Id = ReadString(reader, "Id"),
                Title = ReadString(reader, "Title"),
                Platform = ReadString(reader, "Platform"),
                Publisher = ReadString(reader, "Publisher"),
                Developer = ReadString(reader, "Developer"),
                ReleaseYear = ReadNullableInt32(reader, "ReleaseYear"),
                Genre = ReadString(reader, "Genre"),
                Description = ReadString(reader, "Description"),
                ExecutablePath = ReadString(reader, "ExecutablePath"),
                RomPath = ReadString(reader, "RomPath"),
                BoxArtPath = ReadString(reader, "BoxArtPath"),
                CartArtPath = ReadString(reader, "CartArtPath"),
                LogoPath = ReadString(reader, "LogoPath"),
                FanArtPath = ReadString(reader, "FanArtPath"),
                VideoPreviewPath = ReadString(reader, "VideoPreviewPath"),
                ThemePath = ReadString(reader, "ThemePath"),
                PlayerCount = ReadInt32(reader, "PlayerCount", 1),
                IsFavorite = ReadInt32(reader, "IsFavorite") == 1,
                PlayTime = ReadDouble(reader, "PlayTime"),
                LastPlayed = ReadDateTime(reader, "LastPlayed"),
                TimesPlayed = ReadInt32(reader, "TimesPlayed"),
                CompletionStatus = (GameCompletionStatus)ReadInt32(reader, "CompletionStatus"),
                LaunchType = (LaunchType)ReadInt32(reader, "LaunchType"),
                EmulatorId = ReadString(reader, "EmulatorId"),
                EmulatorProfileId = ReadString(reader, "EmulatorProfileId"),
                LauncherId = ReadString(reader, "LauncherId"),
                CommandLineArgs = ReadString(reader, "CommandLineArgs"),
                Tags = ReadStringList(reader, "Tags"),
                Collections = ReadStringList(reader, "Collections"),
                IsTeknoParrotGame = ReadInt32(reader, "IsTeknoParrotGame") == 1,
                TeknoParrotProfilePath = ReadString(reader, "TeknoParrotProfilePath"),
                TeknoParrotType = (TeknoParrotGameType)ReadInt32(reader, "TeknoParrotType")
            };
        }

        private static string ReadString(SqliteDataReader reader, string column)
        {
            int ordinal = reader.GetOrdinal(column);
            return reader.IsDBNull(ordinal) ? string.Empty : reader.GetString(ordinal);
        }

        private static int ReadInt32(SqliteDataReader reader, string column, int defaultValue = 0)
        {
            int ordinal = reader.GetOrdinal(column);
            return reader.IsDBNull(ordinal) ? defaultValue : reader.GetInt32(ordinal);
        }

        private static int? ReadNullableInt32(SqliteDataReader reader, string column)
        {
            int ordinal = reader.GetOrdinal(column);
            return reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);
        }

        private static double ReadDouble(SqliteDataReader reader, string column)
        {
            int ordinal = reader.GetOrdinal(column);
            return reader.IsDBNull(ordinal) ? 0 : reader.GetDouble(ordinal);
        }

        private static DateTime? ReadDateTime(SqliteDataReader reader, string column)
        {
            string value = ReadString(reader, column);
            if (string.IsNullOrWhiteSpace(value)) return null;
            return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
                ? parsed
                : null;
        }

        private static List<string> ReadStringList(SqliteDataReader reader, string column)
        {
            string value = ReadString(reader, column);
            if (string.IsNullOrWhiteSpace(value)) return new List<string>();
            try { return JsonConvert.DeserializeObject<List<string>>(value) ?? new List<string>(); }
            catch (JsonException) { return new List<string>(); }
        }
    }
}
